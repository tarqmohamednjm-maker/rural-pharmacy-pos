using System;
using System.Collections.Generic;
using System.Data.SQLite;
using System.IO;
using System.IO.Compression;
using RuralPharmacyPOS.Data;

namespace RuralPharmacyPOS.Services
{
    public sealed class BackupService
    {
        private readonly DbConnectionFactory _factory;

        public BackupService(DbConnectionFactory factory)
        {
            _factory = factory;
        }

        public List<DriveInfo> GetRemovableDrives()
        {
            var drives = new List<DriveInfo>();
            foreach (var d in DriveInfo.GetDrives())
            {
                if (d.DriveType == DriveType.Removable && d.IsReady)
                    drives.Add(d);
            }
            return drives;
        }

        public string CreateBackupSnapshot(string destinationDirectory)
        {
            return CreateCompressedSnapshot(destinationDirectory, "pharmacy_backup_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".db.gz", retainPolicy: false);
        }

        public string CreateAutomaticBackups(string destinationDirectory)
        {
            string localFile = CreateAutomaticSnapshot(destinationDirectory);
            foreach (var drive in GetRemovableDrives())
            {
                try
                {
                    string usbDir = Path.Combine(drive.RootDirectory.FullName, "PharmacyBackups");
                    Directory.CreateDirectory(usbDir);
                    string usbFile = Path.Combine(usbDir, Path.GetFileName(localFile));
                    File.Copy(localFile, usbFile, true);
                    RetainSmartSnapshots(usbDir);
                }
                catch (Exception ex)
                {
                    BackupWarning?.Invoke($"تعذر نسخ النسخة إلى {drive.RootDirectory.FullName}: {ex.Message}");
                }
            }
            return localFile;
        }

        public string CreateAutomaticSnapshot(string destinationDirectory)
        {
            string dailyName = $"auto_{DateTime.Now:yyyyMMdd}.db.gz";
            string result = CreateCompressedSnapshot(destinationDirectory, dailyName, retainPolicy: true);

            // Also maintain a weekly snapshot on Fridays (or if none exists for the current ISO week)
            string weeklyName = $"weekly_{GetWeekStamp(DateTime.Now)}.db.gz";
            string weeklyPath = Path.Combine(destinationDirectory, weeklyName);
            if (!File.Exists(weeklyPath))
                File.Copy(result, weeklyPath, true);

            RetainSmartSnapshots(destinationDirectory);
            return result;
        }

        public long GetDatabaseChangeVersion()
        {
            using (var conn = _factory.OpenConnection())
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = "PRAGMA data_version;";
                return Convert.ToInt64(cmd.ExecuteScalar());
            }
        }

        public void RestoreBackup(string backupFilePath)
        {
            if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
                throw new FileNotFoundException("ملف النسخة الاحتياطية غير موجود.", backupFilePath);

            string tempDb = Path.Combine(Path.GetTempPath(), $"restore_{Guid.NewGuid():N}.db");
            try
            {
                if (backupFilePath.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
                {
                    using (var fs = File.OpenRead(backupFilePath))
                    using (var gz = new GZipStream(fs, CompressionMode.Decompress))
                    using (var outFs = File.Create(tempDb))
                    {
                        gz.CopyTo(outFs);
                    }
                }
                else
                {
                    File.Copy(backupFilePath, tempDb, true);
                }

                // Validate SQLite database before overwriting live DB
                using (var srcConn = new SQLiteConnection($"Data Source={tempDb};Version=3;Read Only=True;"))
                {
                    srcConn.Open();
                    using (var checkCmd = srcConn.CreateCommand())
                    {
                        checkCmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='drugs';";
                        long count = Convert.ToInt64(checkCmd.ExecuteScalar());
                        if (count < 1)
                            throw new InvalidDataException("الملف المختار ليس قاعدة بيانات صيدلية صالحة.");
                    }

                    using (var destConn = _factory.OpenConnection())
                    {
                        srcConn.BackupDatabase(destConn, "main", "main", -1, null, 0);
                    }
                }
            }
            finally
            {
                try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
            }
        }

        public event Action<string> BackupWarning;

        private string CreateCompressedSnapshot(string destinationDirectory, string gzFileName, bool retainPolicy)
        {
            if (string.IsNullOrWhiteSpace(destinationDirectory))
                throw new ArgumentException("مسار النسخ الاحتياطي غير صالح.");

            Directory.CreateDirectory(destinationDirectory);
            string tempDb = Path.Combine(Path.GetTempPath(), $"bk_{Guid.NewGuid():N}.db");
            string destGzPath = Path.Combine(destinationDirectory, gzFileName);
            string tempGzPath = destGzPath + ".tmp";

            try
            {
                using (var sourceConn = _factory.OpenConnection())
                using (var destConn = new SQLiteConnection($"Data Source={tempDb};Version=3;"))
                {
                    destConn.Open();
                    sourceConn.BackupDatabase(destConn, "main", "main", -1, null, 0);
                }

                using (var inFs = File.OpenRead(tempDb))
                using (var outFs = File.Create(tempGzPath))
                using (var gz = new GZipStream(outFs, CompressionLevel.Optimal))
                {
                    inFs.CopyTo(gz);
                }

                if (File.Exists(destGzPath)) File.Delete(destGzPath);
                File.Move(tempGzPath, destGzPath);

                if (retainPolicy)
                    RetainSmartSnapshots(destinationDirectory);

                return destGzPath;
            }
            finally
            {
                try { if (File.Exists(tempDb)) File.Delete(tempDb); } catch { }
                try { if (File.Exists(tempGzPath)) File.Delete(tempGzPath); } catch { }
            }
        }

        private static string GetWeekStamp(DateTime dt)
        {
            int weekNum = System.Globalization.CultureInfo.InvariantCulture.Calendar.GetWeekOfYear(
                dt, System.Globalization.CalendarWeekRule.FirstFourDayWeek, DayOfWeek.Saturday);
            return $"{dt:yyyy}W{weekNum:00}";
        }

        private static void RetainSmartSnapshots(string directory)
        {
            // Keep latest 7 daily snapshots
            var daily = new DirectoryInfo(directory).GetFiles("auto_*.db.gz");
            Array.Sort(daily, (a, b) => b.Name.CompareTo(a.Name));
            for (int i = 7; i < daily.Length; i++)
                daily[i].Delete();

            // Keep latest 4 weekly snapshots
            var weekly = new DirectoryInfo(directory).GetFiles("weekly_*.db.gz");
            Array.Sort(weekly, (a, b) => b.Name.CompareTo(a.Name));
            for (int i = 4; i < weekly.Length; i++)
                weekly[i].Delete();

            // Clean up any legacy uncompressed auto_*.db files to reclaim disk space
            foreach (var legacy in new DirectoryInfo(directory).GetFiles("auto_*.db"))
            {
                try { legacy.Delete(); } catch { }
            }
        }
    }
}
