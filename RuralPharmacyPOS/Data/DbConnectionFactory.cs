using System;
using System.Data.SQLite;
using System.IO;

namespace RuralPharmacyPOS.Data
{
    public sealed class DbConnectionFactory
    {
        private readonly string _connectionString;

        public string DatabasePath { get; }

        public DbConnectionFactory(string databasePath)
        {
            DatabasePath = Path.GetFullPath(databasePath);
            var builder = new SQLiteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Version = 3,
                Pooling = true,
                FailIfMissing = false
            };
            _connectionString = builder.ConnectionString;
        }

        public SQLiteConnection OpenConnection()
        {
            var conn = new SQLiteConnection(_connectionString);
            conn.Open();
            using (var cmd = conn.CreateCommand())
            {
                cmd.CommandText = @"
                    PRAGMA journal_mode = WAL;
                    PRAGMA synchronous = NORMAL;
                    PRAGMA temp_store = MEMORY;
                    PRAGMA cache_size = -16000;
                    PRAGMA mmap_size = 67108864;
                    PRAGMA foreign_keys = ON;
                    PRAGMA busy_timeout = 3000;";
                cmd.ExecuteNonQuery();
            }
            using (var mode = conn.CreateCommand())
            {
                mode.CommandText = "PRAGMA journal_mode;";
                string journalMode = Convert.ToString(mode.ExecuteScalar(), System.Globalization.CultureInfo.InvariantCulture);
                if (!string.Equals(journalMode, "wal", StringComparison.OrdinalIgnoreCase))
                {
                    conn.Dispose();
                    throw new InvalidOperationException("تعذر تفعيل وضع WAL لقاعدة البيانات.");
                }
            }
            return conn;
        }
    }
}
