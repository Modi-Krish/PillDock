using System;

namespace PillDock
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            // The watchdog never touches WPF, which keeps it small.
            if (args.Length == 2 && args[0] == Watchdog.Argument && int.TryParse(args[1], out int pid)) Watchdog.Run(pid);
            else if (args.Length == 2 && args[0] == Updater.Argument) Updater.Work(args[1] == "get"); // nor does the update helper
            else if (args.Length == 3 && args[0] == Updater.Takeover && int.TryParse(args[1], out int old)) Updater.Succeed(old, args[2]);
            else if (args.Length == 1 && args[0] == Setup.Probe) return; // "can you run at all?" Yes.
            else if (args.Length == 1 && args[0] == Setup.Remove) Setup.Uninstall();
            else if (args.Length > 0 && args[0] == Files.FilesApp.Argument && Pc.Able) Files.FilesApp.Run(args[1..]); // the file manager lives in a process of its own
            else RunApp();
        }
        static void RunApp()
        {
            if (!Pc.Able) { System.Windows.MessageBox.Show("PillDock needs Windows 11, or Windows 10 version 2004 or newer. Windows Update brings your PC there.", "PillDock"); return; } // .NET and the glass need it
            var app = new App(); app.InitializeComponent(); app.Run();
        }
    }
}
