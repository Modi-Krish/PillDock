using System;
using System.IO;

namespace PillDock
{
    // Errors only; restarted when it grows past 256 KB.
    static class Log
    {
        static readonly string FilePath = Store.File("error.log");
        static readonly object gate = new object();
        public static void Error(string where, Exception ex)
        {
            try
            {
                lock (gate)
                {
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 256 * 1024) File.Delete(FilePath);
                    File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{where}] {ex}\r\n");
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
