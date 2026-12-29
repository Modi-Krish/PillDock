using System;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace PillDock
{
    // A tiny second process that puts the Windows taskbar back if PillDock dies without doing so itself,
    // for example when it is ended from Task Manager. After a crash it also starts PillDock again.
    static class Watchdog
    {
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern uint WaitForSingleObject(IntPtr h, uint ms);
        [DllImport("kernel32.dll")] static extern bool GetExitCodeProcess(IntPtr h, out int code);

        public const string Argument = "--watchdog";

        static Process mine;
        public static void Launch() => mine = Process.Start(new ProcessStartInfo(Environment.ProcessPath, $"{Argument} {Environment.ProcessId}") { UseShellExecute = false, CreateNoWindow = true });
        // Before an update takes over: the new copy brings its own, and this one would give the taskbar back in between.
        public static void Dismiss() { try { if (mine?.HasExited == false) { mine.Kill(); mine.WaitForExit(2000); } } catch (Exception ex) when (ex is InvalidOperationException || ex is System.ComponentModel.Win32Exception) { } }

        public static void Run(int pid)
        {
            try
            {
                const uint SYNCHRONIZE = 0x100000, QUERY_LIMITED = 0x1000, FOREVER = 0xFFFFFFFF;
                var started = Stopwatch.StartNew(); int code = 0;
                var app = OpenProcess(SYNCHRONIZE | QUERY_LIMITED, false, pid);
                if (app != IntPtr.Zero) { Thrift.Sleep(); WaitForSingleObject(app, FOREVER); GetExitCodeProcess(app, out code); }
                if (code != 0) Toasts.GiveBack(); if (code == 0 && !NativeTaskbar.Changed) return; // clean exit
                NativeTaskbar.GiveBack(); NativeTaskbar.Restore(true); // glass on the taskbar goes by itself when we are gone
                // Crashes end with an NTSTATUS error or a .NET exception code (0xC... or 0xE...); being ended on purpose gives 1 or -1.
                // Never loop on a crash at startup.
                if ((uint)code is >= 0xC0000000 and < 0xF0000000 && started.Elapsed > TimeSpan.FromSeconds(30)) Process.Start(Environment.ProcessPath)?.Dispose();
            }
            catch (Exception ex) { Log.Error("watchdog", ex); }
        }
    }
}
