using System;
using System.IO;

namespace Keyviz.Services
{
    public static class DiagLog
    {
        private static readonly object WriteLock = new object();
        private static string LogPath => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "keyviz.log");

        public static string FilePath => LogPath;

        public static void Reset()
        {
            try
            {
                lock (WriteLock)
                {
                    File.WriteAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] Keyviz Native starting (BaseDir={AppDomain.CurrentDomain.BaseDirectory}, LocalAppData='{Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData)}', AppData='{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}'){Environment.NewLine}");
                }
            }
            catch { }
        }

        public static void Write(string message)
        {
            try
            {
                lock (WriteLock)
                {
                    File.AppendAllText(LogPath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] {message}{Environment.NewLine}");
                }
            }
            catch { }
        }
    }
}
