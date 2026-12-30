using System;
using System.Diagnostics;
using System.Threading;
using System.Windows.Threading;

namespace PillDock
{
    // Only while tracing: writes down whenever the app was held up, so that a report of "it stutters" says when and for how long. Once a minute it also notes
    // what PillDock uses.
    static class Pulse
    {
        const int Every = 25, Noticeable = 30; // milliseconds

        public static void Start()
        {
            if (!Log.Tracing) return; var ui = Dispatcher.CurrentDispatcher; using var first = Process.GetCurrentProcess(); double cpu = first.TotalProcessorTime.TotalMilliseconds; Log.Trace($"PillDock {Setup.Version} started, {(DateTime.Now - first.StartTime).TotalMilliseconds:0} ms until here");
            new Thread(() =>
            {
                var heard = new AutoResetEvent(false); Action beat = () => heard.Set(); long minute = Environment.TickCount64;
                while (!ui.HasShutdownStarted)
                {
                    Thread.Sleep(Every); long from = Stopwatch.GetTimestamp(); ui.BeginInvoke(DispatcherPriority.Send, beat); if (!heard.WaitOne(3000)) { Log.Trace($"held up for more than 3 s: {Log.At}"); heard.WaitOne(); }
                    double ms = Stopwatch.GetElapsedTime(from).TotalMilliseconds; if (ms > Noticeable) Log.Trace($"held up for {ms:0} ms: {Log.At}");
                    if (Environment.TickCount64 - minute < 60000) continue; minute = Environment.TickCount64; using var p = Process.GetCurrentProcess(); double now = p.TotalProcessorTime.TotalMilliseconds;
                    Log.Trace($"in the last minute {(now - cpu) / 600:0.00}% of a core; {p.WorkingSet64 >> 20} MB in use, {p.PrivateMemorySize64 >> 20} MB of its own, {p.HandleCount} handles"); cpu = now;
                }
            }) { IsBackground = true, Name = "Pulse" }.Start();
        }
    }
}
