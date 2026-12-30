using System;
using System.Collections.Generic;
using System.Linq;

namespace PillDock
{
    enum Remedy { None, CleanUp, Launches, Space, Restart, Disk, Memory }
    sealed class Finding { public string Title, Detail; public int Cost; public Remedy Fix; }
    // What is known about the PC. What isn't known stays null and is never guessed.
    sealed class Facts { public List<Drive> Drives; public List<(string name, string health)> Disks; public long? Junk; public int? Launches; public double? Memory, Wear; public TimeSpan? Up; public bool? Restart; }

    // Turns what is known into a number from 0 to 100, and says for every missing point where it went.
    static class Doctor
    {
        public static (int score, string word, List<Finding> findings) Judge(Facts f)
        {
            var all = new List<Finding>(); void Add(int cost, string title, string detail, Remedy fix) => all.Add(new Finding { Cost = cost, Title = title, Detail = detail, Fix = fix }); const double GB = 1L << 30;
            foreach (var d in f.Drives ?? new List<Drive>()) { string n = d.Root.TrimEnd('\\'); double free = 1 - d.Full; if (free < .05 || d.Free < 5 * GB) Add(25, $"{n} is almost full", $"{Meter.Size(d.Free)} left", Remedy.Space); else if (free < .12) Add(10, $"{n} is getting full", $"{Meter.Size(d.Free)} left", Remedy.Space); }
            foreach (var (name, health) in f.Disks ?? new List<(string, string)>()) if (health == "Unhealthy") Add(40, $"{name} may fail soon", "Copy what matters to you to another place now", Remedy.Disk); else if (health == "Warning") Add(20, $"{name} reports a problem", "Make sure you have a copy of your files", Remedy.Disk);
            if (f.Junk is long j) { if (j > 8 * GB) Add(10, "A lot can be cleaned up", Meter.Size(j), Remedy.CleanUp); else if (j > 2 * GB) Add(5, "Some space can be cleaned up", Meter.Size(j), Remedy.CleanUp); }
            if (f.Launches is int n0) { if (n0 > 14) Add(12, "Many programs start with Windows", $"{n0} of them", Remedy.Launches); else if (n0 > 8) Add(5, "Some programs start with Windows", $"{n0} of them", Remedy.Launches); }
            if (f.Memory is double m) { if (m > .92) Add(10, "Memory is nearly full", $"{m:P0} in use", Remedy.Memory); else if (m > .85) Add(4, "Memory is getting tight", $"{m:P0} in use", Remedy.Memory); }
            if (f.Restart == true) Add(6, "Windows is waiting for a restart", "To finish an update", Remedy.Restart); else if (f.Up is TimeSpan up && up.TotalDays > 14) Add(4, "It has been on for a long time", $"{(int)up.TotalDays} days without a restart", Remedy.Restart);
            if (f.Wear is double w && w < .6) Add(6, "The battery has aged", $"It holds {w:P0} of what it once did", Remedy.None);
            int score = Math.Clamp(100 - all.Sum(x => x.Cost), 5, 100); return (score, score >= 90 ? "In great shape" : score >= 75 ? "In good shape" : score >= 55 ? "Could do with some care" : "Needs attention", all.OrderByDescending(x => x.Cost).ToList());
        }
        public static bool WaitsForRestart() { using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired"); return k != null; }
    }
}
