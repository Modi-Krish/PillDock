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
            else RunApp();
        }
        static void RunApp()
        {
            if (!OperatingSystem.IsWindowsVersionAtLeast(10, 0, 22000)) { System.Windows.MessageBox.Show("PillDock needs Windows 11.", "PillDock"); return; } // the live glass came with it
            var app = new App(); app.InitializeComponent(); app.Run();
        }
    }
}
