using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using RuralPharmacyPOS.UI;
using RuralPharmacyPOS.Services;

namespace RuralPharmacyPOS
{
    internal static class Program
    {
        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (s, e) => HandleException(e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
            {
                if (e.ExceptionObject is Exception ex)
                    HandleException(ex);
            };

            try
            {
                var ctx = new AppContext();
                var automaticBackup = new AutoBackupService(ctx.Backup, Path.Combine(AppDomain.CurrentDomain.BaseDirectory, ctx.LocalBackupDir));
                automaticBackup.BackupFailed += ex => LogException(ex);
                automaticBackup.Start();
                try
                {
                    Application.Run(new MainShellForm(ctx));
                }
                finally
                {
                    automaticBackup.StopAndBackup();
                    automaticBackup.Dispose();
                }
            }
            catch (Exception ex)
            {
                HandleException(ex);
            }
        }

        private static void HandleException(Exception ex)
        {
            try
            {
                LogException(ex);
            }
            catch
            {
                // Ignore logging failure so user still sees friendly message
            }

            MessageBox.Show(
                "حدث خطأ غير متوقع، يرجى إعادة المحاولة أو استعادة النسخة الاحتياطية.\n\n" + ex.Message,
                "تنبيه",
                MessageBoxButtons.OK,
                MessageBoxIcon.Error,
                MessageBoxDefaultButton.Button1,
                MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign);
        }

        private static void LogException(Exception ex)
        {
            try
            {
                string logDir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "logs");
                Directory.CreateDirectory(logDir);
                string logFile = Path.Combine(logDir, $"error_{DateTime.Now:yyyyMMdd}.txt");
                File.AppendAllText(logFile, $"[{DateTime.Now:HH:mm:ss}] {ex}\r\n\r\n");
            }
            catch (Exception logException)
            {
                System.Diagnostics.Trace.WriteLine(logException);
            }
        }
    }
}
