using System;
using System.IO;
using System.Threading;

namespace RuralPharmacyPOS.Services
{
    public sealed class AutoBackupService : IDisposable
    {
        private static readonly TimeSpan Interval = TimeSpan.FromHours(2);
        private readonly BackupService _backup;
        private readonly string _destinationDirectory;
        private Timer _timer;
        private readonly object _backupLock = new object();
        private long _lastBackedUpVersion = -1;

        public event Action<Exception> BackupFailed;

        public AutoBackupService(BackupService backup, string destinationDirectory)
        {
            _backup = backup ?? throw new ArgumentNullException(nameof(backup));
            _destinationDirectory = Path.GetFullPath(destinationDirectory);
            _backup.BackupWarning += message => BackupFailed?.Invoke(new IOException(message));
        }

        public void Start()
        {
            RunBackup(force: true);
            _timer = new Timer(_ => RunBackup(force: false), null, Interval, Interval);
        }

        public void StopAndBackup()
        {
            var timer = Interlocked.Exchange(ref _timer, null);
            timer?.Dispose();
            RunBackup(force: false);
        }

        private void RunBackup(bool force)
        {
            lock (_backupLock)
            {
                try
                {
                    long currentVersion = _backup.GetDatabaseChangeVersion();
                    if (!force && currentVersion == _lastBackedUpVersion)
                        return;

                    _backup.CreateAutomaticBackups(_destinationDirectory);
                    _lastBackedUpVersion = currentVersion;
                }
                catch (Exception ex)
                {
                    BackupFailed?.Invoke(ex);
                }
            }
        }

        public void Dispose()
        {
            var timer = Interlocked.Exchange(ref _timer, null);
            timer?.Dispose();
        }
    }
}
