using System;
using System.Linq;
using System.Threading;
using Microsoft.Win32;

namespace PillDock.Glass
{
    // Whether Windows really shows what is behind the glass. It doesn't on a PC without a working graphics driver, over some remote connections and when its
    // transparency effects are off; the glass would then be black, with dark text on it if the wallpaper is light. Windows doesn't tell, so it is measured:
    // once, on the first pill that appears over something bright enough to tell. Without a live picture all glass is nearly solid.
    static class Backdrop
    {
        const string Name = "PillDock.Solid"; static EventWaitHandle sign; static bool sure; static string reason = Reason(false);
        public static bool Dead { get; private set; } = Told();
        public static bool Unknown => !sure && !Dead;
        public static event Action Changed; internal static double Seen { get; private set; }

        // PillDock Files is a process of its own and takes PillDock's word for it.
        static bool Told() { if (!EventWaitHandle.TryOpenExisting(Name, out var e)) return false; e.Dispose(); return true; }

        const int Points = 31;
        // How bright a strip of the screen is at each of its points from left to right, 0 to 1. Null when the screen can't be read, as while it is locked.
        public static double[] Strip(RECT r)
        {
            if (r.Width < 40 || r.Height < 1) return null; int rows = Math.Min(4, r.Height); var sum = new double[Points];
            try
            {
                using var all = new System.Drawing.Bitmap(r.Width, r.Height); using (var g = System.Drawing.Graphics.FromImage(all)) g.CopyFromScreen(r.Left, r.Top, 0, 0, all.Size); // in one go: every look at the screen takes a whole frame
                for (int p = 0; p < Points; p++) for (int y = 0; y < rows; y++) { var c = all.GetPixel((int)((p + .5) * r.Width / Points), (int)((y + .5) * r.Height / rows)); sum[p] += (.2126 * c.R + .7152 * c.G + .0722 * c.B) / 255 / rows; }
                return sum;
            }
            catch (System.ComponentModel.Win32Exception) { return null; }
        }

        // "before" is what was in that place without the glass, "beside" what is next to it now, in case a dark window came in between. "own" is the light the
        // glass adds by itself and "clear" how much it lets through; glass that is set to be nearly solid says nothing. Only points in front of something bright
        // count. Icons may cover a few of them, but never most.
        public static void Judge(double[] before, double[] beside, double[] now, double own, double clear)
        {
            if (!Unknown || before == null || now == null || clear < .3) return;
            var through = Enumerable.Range(0, Points).Where(i => before[i] >= .3 && (beside == null || beside[i] >= .3)).Select(i => (now[i] - own) / clear / before[i]).OrderBy(v => v).ToArray();
            if (through.Length < 8) return; Seen = through[through.Length / 2]; if (Seen > .5) sure = true; else if (Seen < .3) Set(true);
        }

        static void Set(bool dead)
        {
            if (Dead == dead) return; Dead = dead; if (dead) sign = new EventWaitHandle(false, EventResetMode.ManualReset, Name); else { sign?.Dispose(); sign = null; } Changed?.Invoke();
        }

        // What can change the answer while PillDock runs. True means: measure again.
        public static bool Recheck(bool saver) { string now = Reason(saver); if (now == reason) return false; reason = now; sure = false; Set(false); return true; }
        static string Reason(bool saver) { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return $"{k?.GetValue("EnableTransparency")} {saver} {Native.GetSystemMetrics(0x1000)}"; } // and whether this is a remote session
    }
}
