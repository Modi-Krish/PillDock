using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace PillDock
{
    // How full the drive with Windows is, and how busy memory and processor are, for the row of pills. It is read every two seconds, and only while the row is
    // in sight; the drive changes slowly and is asked less often.
    static class Vitals
    {
        public const int Points = 26; static readonly Meter meter = new Meter(); static DispatcherTimer tick; static int watchers, turn; static bool reading;
        public static double Cpu { get; private set; } public static double Memory { get; private set; } public static double MemoryUsed { get; private set; } public static double MemoryAll { get; private set; }
        public static string Root { get; } = Path.GetPathRoot(Environment.SystemDirectory); public static long Free { get; private set; } public static long All { get; private set; } public static double Full => All > 0 ? 1 - (double)Free / All : 0;
        public static readonly List<double> Lately = new List<double>(); // the processor
        public static event Action Changed;

        public static void Watch(bool on)
        {
            watchers = Math.Max(0, watchers + (on ? 1 : -1)); if (watchers == 0) { tick?.Stop(); return; } if (!on || tick?.IsEnabled == true) return;
            if (tick == null) { tick = new DispatcherTimer(); tick.Tick += (s, e) => Read(); } turn = 0; tick.Interval = TimeSpan.FromMilliseconds(400); tick.Start(); Read(); // the first reading after a while only starts the count
        }

        static async void Read()
        {
            if (reading) return; reading = true; bool drive = turn % 15 == 0; int mine = turn++; if (mine == 1) tick.Interval = TimeSpan.FromSeconds(2);
            try
            {
                var (r, free, all) = await Task.Run(() => { long f = 0, a = 0; if (drive) try { var d = new DriveInfo(Root); f = d.AvailableFreeSpace; a = d.TotalSize; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { } return (meter.Read(true), f, a); });
                Memory = r.Memory; MemoryUsed = r.MemoryUsed; MemoryAll = r.MemoryAll; if (all > 0) { Free = free; All = all; } if (mine > 0) { Cpu = r.Cpu; Lately.Add(Cpu); if (Lately.Count > Points) Lately.RemoveAt(0); }
            }
            catch (Exception ex) { Log.Error("vitals", ex); tick.Stop(); return; } finally { reading = false; }
            Changed?.Invoke();
        }

        internal static void Pretend(double cpu, double used, double all, long free, long size, IEnumerable<double> lately) { Cpu = cpu; Memory = used / all; MemoryUsed = used; MemoryAll = all; Free = free; All = size; Lately.Clear(); Lately.AddRange(lately); Changed?.Invoke(); } // for pictures
    }
}
