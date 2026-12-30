using System;
using System.IO;

namespace PillDock
{
    // Errors only, unless a file named trace.on lies beside the settings: then trace.log also tells how quickly things went. Both start again when they
    // grow past 256 KB.
    static class Log
    {
        static readonly object gate = new object();
        public static readonly bool Tracing = File.Exists(Store.File("trace.on"));
        public static void Error(string where, Exception ex) => Write("error.log", $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} [{where}] {ex}\r\n");
        public static volatile string At; // what the app is busy with; it is written down when it is held up there
        public static void Trace(string what) { if (Tracing) Write("trace.log", $"{DateTime.Now:HH:mm:ss.fff} {what}\r\n"); }

        static void Write(string name, string line)
        {
            try
            {
                lock (gate)
                {
                    string at = Store.File(name); if (File.Exists(at) && new FileInfo(at).Length > 256 * 1024) File.Delete(at);
                    File.AppendAllText(at, line);
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
