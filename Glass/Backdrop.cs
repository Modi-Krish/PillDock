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

        // "before" is how bright it was in that place without the glass, "own" is the light the glass adds by itself, "clear" how much it lets through. All
        // from 0 to 1. Glass that is set to be nearly solid says nothing.
        public static void Judge(double before, double own, double clear, RECT row)
        {
            if (!Unknown || before < .3 || clear < .3 || row.Width < 40) return; double through;
            try { through = Seen = (Middle(row) - own) / clear; } catch (System.ComponentModel.Win32Exception) { return; } // the screen was just locked, or Windows is asking for permission; next time then
            if (through > .35 * before) sure = true; else if (through < .2 * before) Set(true);
        }

        // Icons and text cover a part of the row, but never most of it.
        static double Middle(RECT row)
        {
            // Asking the screen for one point after another would take a whole frame each.
            using var line = new System.Drawing.Bitmap(row.Width, 1); using (var g = System.Drawing.Graphics.FromImage(line)) g.CopyFromScreen(row.Left, (row.Top + row.Bottom) / 2, 0, 0, line.Size);
            return Enumerable.Range(0, 31).Select(i => { var c = line.GetPixel((int)((i + .5) * row.Width / 31), 0); return (.2126 * c.R + .7152 * c.G + .0722 * c.B) / 255; }).OrderBy(v => v).ElementAt(15);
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
