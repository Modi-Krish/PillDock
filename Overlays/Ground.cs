using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // The glass of both settings windows. It goes with the place where the window stands: dark over something dark, light over something light, and clear enough
    // that the colours behind give it theirs. Whoever wants it always light or always dark can have that too.
    sealed class Ground : IDisposable
    {
        static readonly List<Ground> all = new List<Ground>(); static readonly DispatcherTimer later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1400) };
        static Ground() { later.Tick += (s, e) => { later.Stop(); foreach (var g in all.ToArray()) g.Look(); }; }
        // Another window came to the front, or the wallpaper changed. That one fades over, so it is looked at once more when it is done.
        public static void Stirred() { if (all.Count == 0) return; foreach (var g in all.ToArray()) g.Look(); later.Stop(); later.Start(); }
        internal static Func<RECT, double> Eye = PillOverlay.Brightness; internal static Func<List<Display>> Screens = Display.All; // the tests have a background and a screen of their own

        readonly Settings settings; GlassWindow window; double shade = -1; long flipped; int looks; bool gone;
        public bool Dark { get; private set; } public double Shade => shade; public event Action Turned; // from light to dark or back

        // Before there is a window one can still see what will be behind it.
        public Ground(Settings s, RECT where) { settings = s; if (Follows) shade = Eye(where); Dark = Wants(); }
        public void Under(GlassWindow w)
        {
            window = w; all.Add(this); settings.PropertyChanged += Changed; w.Closed += Dispose; w.StateChanged += Soon; w.Heard += (m, a, b) => { if (m == 0x232) Look(); }; // it was moved or sized
        }
        public void Dispose() { if (gone) return; gone = true; all.Remove(this); settings.PropertyChanged -= Changed; }

        bool Follows => settings.OwnTheme == GlassTheme.Adaptive;
        bool Wants() => !Follows ? settings.OwnTheme == GlassTheme.Dark : shade < 0 ? !FilesWindow.LightApps() : Dark ? shade < .56 : shade < .48; // a little stickiness, so that something in between doesn't flip it back and forth
        // Where light and dark are chosen by the background, the glass can be clearer: the text stands out in any case.
        public GlassLook Glass { get { double most = Follows ? Dark ? 70 : 62 : Dark ? 62 : 46; return new GlassLook { Transparency = Math.Min(settings.Transparency * (Follows ? .9 : .75), most), Blur = Math.Max(settings.Blur, 70), Shadow = settings.Shadow * .7, Border = settings.Border, Dark = Dark }; } }

        void Changed(object s, System.ComponentModel.PropertyChangedEventArgs e) { if (e.PropertyName is nameof(Settings.OwnTheme) or nameof(Settings.Transparency) or nameof(Settings.Blur) or nameof(Settings.Shadow) or nameof(Settings.Border)) { Settle(); if (e.PropertyName == nameof(Settings.OwnTheme)) Look(); } }
        void Settle() { if (gone) return; bool now = Wants(); if (now != Dark) { Dark = now; flipped = Stopwatch.GetTimestamp(); Turned?.Invoke(); } window?.Restyle(Glass); }
        void Soon() { later.Stop(); later.Start(); }

        // While it is there it hides what is behind it, so it looks at what lies around it. With nothing around it stays as it is.
        public async void Look()
        {
            if (gone || window == null || !Follows || Native.IsIconic(window.Handle)) return; int mine = ++looks; var a = window.Area; var d = Screens().FirstOrDefault(x => x.Bounds.Contains(new POINT { X = (a.Left + a.Right) / 2, Y = (a.Top + a.Bottom) / 2 })); if (d == null) return;
            var around = Beside(a, d.Bounds, d.Scale); if (around.Sum(r => (long)r.Width * r.Height) < 60L * (a.Width + a.Height) * d.Scale / 10) return; double now = await Task.Run(() => around.Sum(r => Eye(r) * r.Width * r.Height) / around.Sum(r => (double)r.Width * r.Height)); if (gone || mine != looks) return;
            shade = now; if (Wants() != Dark && flipped != 0 && Stopwatch.GetElapsedTime(flipped) < TimeSpan.FromSeconds(1.5)) { Soon(); return; } Settle(); // over a film it doesn't join in
        }
        // Strips on all four sides, outside its soft shadow and only as far as the screen goes.
        internal static List<RECT> Beside(RECT a, RECT screen, double scale)
        {
            int gap = (int)(44 * scale), wide = (int)(24 * scale); var o = new RECT(a.Left - gap - wide, a.Top - gap - wide, a.Right + gap + wide, a.Bottom + gap + wide); var strips = new[] { new RECT(o.Left, o.Top, o.Right, o.Top + wide), new RECT(o.Left, o.Bottom - wide, o.Right, o.Bottom), new RECT(o.Left, o.Top + wide, o.Left + wide, o.Bottom - wide), new RECT(o.Right - wide, o.Top + wide, o.Right, o.Bottom - wide) };
            return strips.Select(r => new RECT(Math.Max(r.Left, screen.Left), Math.Max(r.Top, screen.Top), Math.Min(r.Right, screen.Right), Math.Min(r.Bottom, screen.Bottom))).Where(r => r.Width > 4 && r.Height > 4).ToList();
        }

        // A place in the middle of the main display, a little above it, for a window of this size.
        public static RECT Middle(double wide, double high) { var d = Display.All().First(x => x.Primary); int w = (int)Math.Min(wide * d.Scale, d.Bounds.Width * .92), h = (int)Math.Min(high * d.Scale, d.Bounds.Height * .82), l = d.Bounds.Left + (d.Bounds.Width - w) / 2, t = d.Bounds.Top + (d.Bounds.Height - h) / 2 - (int)(10 * d.Scale); return new RECT(l, t, l + w, t + h); }
    }
}
