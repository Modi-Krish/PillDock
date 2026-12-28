using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Microsoft.Win32;

namespace PillDock.Glass
{
    // Whether Windows really shows what is behind the glass. It doesn't on a PC without a working graphics driver, over some remote connections and when its
    // transparency effects are off; the glass would then be black, with dark text on it if the wallpaper is light. Windows doesn't tell, so it is measured:
    // once, on the first pill that appears over something bright enough to tell. Without a live picture all glass is nearly solid.
    static class Backdrop
    {
        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr h); [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] static extern uint GetPixel(IntPtr dc, int x, int y);

        const string Name = "PillDock.Solid"; static EventWaitHandle sign; static bool sure; static string reason = Reason(false);
        public static bool Dead { get; private set; } = Told();
        public static bool Unknown => !sure && !Dead;
        public static event Action Changed;

        // PillDock Files is a process of its own and takes PillDock's word for it.
        static bool Told() { if (!EventWaitHandle.TryOpenExisting(Name, out var e)) return false; e.Dispose(); return true; }

        // "before" is how bright it was in that place without the glass, "own" is the light the glass adds by itself. All from 0 to 1.
        public static void Judge(double before, double own, RECT row)
        {
            if (!Unknown || before < .3 || row.Width < 40) return; double through = Middle(row) - own;
            if (through > .35 * before) sure = true; else if (through < .15 * before) Set(true);
        }

        // Icons and text cover a part of the row, but never most of it.
        static double Middle(RECT row)
        {
            var dc = GetDC(IntPtr.Zero); try { var all = Enumerable.Range(0, 31).Select(i => { uint p = GetPixel(dc, row.Left + (int)((i + .5) * row.Width / 31), (row.Top + row.Bottom) / 2); return (.2126 * (p & 255) + .7152 * (p >> 8 & 255) + .0722 * (p >> 16 & 255)) / 255; }).OrderBy(v => v).ToArray(); return all[15]; }
            finally { ReleaseDC(IntPtr.Zero, dc); }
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
