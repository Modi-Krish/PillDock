using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace PillDock
{
    // Puts the one file in a lasting place in the user's own folder, with an entry in Start and in Installed apps, and takes all of it away again.
    // Nothing here needs administrator rights.
    static class Setup
    {
        const string Key = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\PillDock"; public const string Remove = "--uninstall", Probe = "--probe", ExitEvent = "PillDock.Exit";
        public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Programs\PillDock");
        public static string Home => Path.Combine(Folder, "PillDock.exe");
        static string Shortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PillDock.lnk"); static string FilesShortcut => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "PillDock Files.lnk");

        // The published program is one file. A copy built from source has its libraries beside it and is left where it is.
        public static bool OneFile { get; } = string.IsNullOrEmpty(typeof(Setup).Assembly.Location);
        public static bool Installed => string.Equals(Environment.ProcessPath, Home, StringComparison.OrdinalIgnoreCase);
        public static string Version => typeof(Setup).Assembly.GetName().Version.ToString(3);
        public static Version Parse(string s) => System.Version.TryParse(s, out var v) ? new Version(v.Major, v.Minor, Math.Max(0, v.Build)) : new Version(0, 0, 0);

        // Copies the program over and starts the copy. This one can then end.
        public static void Install(bool withWindows)
        {
            Directory.CreateDirectory(Folder); Bundle.Unpack(Environment.ProcessPath, Home); Register(); Startup.Set(withWindows, Home); Answers(Home); Process.Start(new ProcessStartInfo(Home, "--installed") { UseShellExecute = false })?.Dispose();
        }

        // Starts a freshly written file once, just to see it answer. Virus scanners look at a new program before they let it run, so this also gets that over with.
        public static bool Answers(string path)
        {
            for (int i = 0; ; i++)
                try { using var p = Process.Start(new ProcessStartInfo(path, Probe) { UseShellExecute = false, CreateNoWindow = true }); return p.WaitForExit(60000) && p.ExitCode == 0; }
                catch (System.ComponentModel.Win32Exception ex) when (i < 8 && ex.NativeErrorCode is 5 or 32) { Thread.Sleep(700); }
        }

        // Also run after every update, so that Installed apps shows the right version.
        public static void Register()
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(Key))
                {
                    k.SetValue("DisplayName", "PillDock"); k.SetValue("DisplayVersion", Version); k.SetValue("Publisher", "Modi Krish"); k.SetValue("DisplayIcon", Home); k.SetValue("InstallLocation", Folder); k.SetValue("UninstallString", $"\"{Home}\" {Remove}"); k.SetValue("URLInfoAbout", Updater.Page);
                    k.SetValue("NoModify", 1); k.SetValue("NoRepair", 1); k.SetValue("EstimatedSize", (int)(new FileInfo(Home).Length / 1024));
                }
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")); var l = shell.CreateShortcut(Shortcut); l.TargetPath = Home; l.WorkingDirectory = Folder; l.Description = "Glass dock, status pill and Start"; l.Save(); var f = shell.CreateShortcut(FilesShortcut); f.TargetPath = Home; f.Arguments = Files.FilesApp.Argument; f.WorkingDirectory = Folder; f.Description = "Glass file manager"; f.IconLocation = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "imageres.dll") + ",3"; f.Save();
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is COMException) { Log.Error("register", ex); }
        }

        // Called by Installed apps. The running copy is asked to end first, which gives the Windows taskbar back.
        public static void Uninstall()
        {
            var answer = System.Windows.MessageBox.Show("Remove PillDock from this PC?\n\nYour Windows taskbar comes back. Choose Yes to delete your PillDock settings and calendar notes too, or No to keep them.", "PillDock", System.Windows.MessageBoxButton.YesNoCancel, System.Windows.MessageBoxImage.Question);
            if (answer == System.Windows.MessageBoxResult.Cancel || answer == System.Windows.MessageBoxResult.None) return; TakeAway(answer == System.Windows.MessageBoxResult.Yes);
            System.Windows.MessageBox.Show("PillDock has been removed.", "PillDock");
        }
        internal static void TakeAway(bool data)
        {
            for (int i = 0; i < 20 && !Files.FilesApp.MakeWay(); i++) Thread.Sleep(500); AskToEnd(); Files.Default.Set(false); Startup.Forget(Home); // folders open in File Explorer again
            foreach (var link in new[] { Shortcut, FilesShortcut }) if (File.Exists(link)) File.Delete(link); Registry.CurrentUser.DeleteSubKeyTree(Key, false);
            TaskbarGlass.LeaveNothing();
            if (data) foreach (var f in new[] { "settings.json", "notes.json", "error.log", "taskbar.state", "taskbar.hide", "update.json", "files.json", "files.unfinished", "phones.json", "phones.key" }) try { File.Delete(Store.File(f)); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            if (data) try { Directory.Delete(Store.Folder); } catch (IOException) { } // only when nothing else is in it
            // A running program can't delete itself, so Windows does it a moment later.
            if (Directory.Exists(Folder)) Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), $"/c ping -n 4 127.0.0.1 >nul & del /q \"{Folder}\\PillDock.*\" & rmdir \"{Folder}\"") { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetTempPath() })?.Dispose();
        }
        // Asks a running copy to end, which gives the taskbar back. False if it is too old to understand or doesn't react.
        public static bool AskToEnd()
        {
            Files.FilesApp.MakeWay(); if (Running(out _) == null) return true; if (!EventWaitHandle.TryOpenExisting(ExitEvent, out var e)) return false; e.Set(); e.Dispose();
            for (int i = 0; i < 80; i++) { if (Running(out _) == null) return true; Thread.Sleep(150); } return false;
        }
        // The version of the copy that runs now, or null.
        public static Version Running(out string path)
        {
            path = null; Version v = null;
            foreach (var p in Process.GetProcessesByName("PillDock")) using (p) if (p.Id != Environment.ProcessId) try { path = p.MainModule.FileName; v = Parse(p.MainModule.FileVersionInfo.FileVersion); } catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is InvalidOperationException) { }
            return v;
        }
    }
}
