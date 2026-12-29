using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using WColor = Windows.UI.Color;

namespace PillDock.Overlays
{
    // The strip along the edge of the screen in which a dock or status pill stands that is always there. Windows keeps other windows out of it, so their
    // buttons are never covered, and where a window ends at the strip, its own colour goes on to the edge of the screen. With no window there, the wallpaper
    // shows and the strip isn't there at all.
    sealed class EdgeStrip : IDisposable
    {
        delegate bool EnumProc(IntPtr h, IntPtr l); delegate void WinEvent(IntPtr hook, uint what, IntPtr window, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc cb, IntPtr l);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr h, ref POINT p);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEvent proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int attr, out RECT r, int size);

        // One stretch of the strip, in pixels from the left end of the screen.
        internal readonly struct Part
        {
            public readonly int From, To, Colour, Up; // Up: how many rows of the window above it are covered too
            public Part(int from, int to, int colour, int up = 0) { From = from; To = to; Colour = colour; Up = up; }
            public bool Lies(Part o) => From == o.From && To == o.To && Up == o.Up; public override string ToString() => $"{From}-{To} #{Colour:X6}";
        }

        const uint Heard = 0x8011; // how Windows tells us about changes to the free space
        readonly PillOverlay owner; readonly bool top; readonly AppTracker apps; readonly OverlayWindow window; readonly Compositor C = GlassEngine.Compositor;
        readonly DispatcherTimer look = new DispatcherTimer(DispatcherPriority.Input); readonly WinEvent moved; readonly IntPtr hook; ContainerVisual shown; readonly List<SpriteVisual> sprites = new List<SpriteVisual>();
        List<Part> parts = new List<Part>(); Display display; int height, raised; bool blend, gone, busy; DateTime lively, changed; RECT area;

        public IReadOnlyList<Part> Parts => parts; public RECT Area => area; public bool OnScreen => window.Visible;

        public EdgeStrip(PillOverlay owner, AppTracker apps, bool top)
        {
            this.owner = owner; this.apps = apps; this.top = top; window = new OverlayWindow(top ? "PillDock ceiling" : "PillDock floor"); look.Tick += (s, e) => Look(); settle.Tick += (s, e) => Hold(); apps.ForegroundChanged += Soon; apps.Changed += Soon; owner.Hide.Changed += Standing;
            moved = (h, what, w, obj, child, thread, time) => Soon(); hook = SetWinEventHook(0x000A, 0x0017, IntPtr.Zero, moved, 0, 0, 0); // a window was moved, sized, minimised or brought back
            window.Message = (m, w, l) =>
            {
                if (m == Heard) { if ((int)w == 1 && !settle.IsEnabled) settle.Start(); return true; }
                if (m == 0x205) { owner.OpenMenu(); return true; }
                return m is 0x201 or 0x202 or 0x203 or 0x204; // a click beside the dock must not reach the desktop and take the focus from the app
            };
        }

        public void Place(Display d, int high, bool carryOn)
        {
            var b = d.Bounds; var to = top ? new RECT(b.Left, b.Top, b.Right, b.Top + high) : new RECT(b.Left, b.Bottom - high, b.Right, b.Bottom); display = d; blend = carryOn; height = high;
            if (!to.Equals(area)) { area = to; raised = 0; window.SetBounds(to.Left, to.Top, to.Width, to.Height); Show(new List<Part>(), 0); }
            // While somebody drags a slider the windows don't have to follow every step.
            if (first) { first = false; Hold(); } else { settle.Stop(); settle.Start(); } Standing(owner.Hide.Shown); Soon();
        }

        // Asks Windows to keep the strip free, unless it does already: every request makes Windows lay out all windows again and tell everybody, us included.
        // That the space is free now proves nothing by itself: the taskbar of Windows may be what keeps it, just before it goes.
        bool first = true; RECT asked; readonly DispatcherTimer settle = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(220) };
        public void Hold(bool anew = false) { settle.Stop(); if (gone || !anew && asked.Equals(area) && display.Free(top) == Line(area, top)) return; asked = area; NativeTaskbar.Reserve(window.Handle, area, top, Heard); }
        static int Line(RECT area, bool top) => top ? area.Bottom : area.Top; // where the windows end

        void Standing(bool on) { if (gone) return; if (on && blend) Soon(); else { look.Stop(); Show(new List<Part>(), on ? 160 : 0); } }

        // ---- when to look

        // Something has just happened: look a few times in quick succession, because windows glide to their new place and pages take a moment to draw.
        public void Soon() { if (gone || !blend || !owner.Hide.Shown) return; lively = DateTime.UtcNow; look.Interval = TimeSpan.FromMilliseconds(40); look.Start(); }
        void Pace()
        {
            var calm = DateTime.UtcNow - lively; bool used = PlayerScreen.Idle < TimeSpan.FromSeconds(2.5), fresh = DateTime.UtcNow - changed < TimeSpan.FromSeconds(3);
            look.Interval = TimeSpan.FromMilliseconds(calm.TotalMilliseconds < 700 ? 110 : used ? fresh ? 250 : 600 : 3000);
        }

        async void Look()
        {
            if (gone || busy) return; busy = true; var a = area; double scale = display.Scale; var cover = owner.Covering().ToList(); int before = parts.Count == 0 ? -1 : parts.OrderByDescending(p => p.To - p.From).First().Colour;
            try { var now = await Task.Run(() => Read(a, top, scale, cover, before)); if (gone || !blend || !owner.Hide.Shown || !a.Equals(area)) return; if (now != null) Show(now, 170); }
            catch (Exception ex) { Log.Error("floor", ex); }
            finally { busy = false; if (!gone && look.IsEnabled) Pace(); }
        }

        // ---- what to show

        void Show(List<Part> now, double ms)
        {
            if (now.Count == parts.Count && now.Zip(parts, (a, b) => a.Lies(b) && a.Colour == b.Colour).All(x => x)) return; changed = DateTime.UtcNow;
            bool same = now.Count == parts.Count && now.Zip(parts, (a, b) => a.Lies(b)).All(x => x); parts = now; int up = now.Count == 0 ? 0 : now.Max(p => p.Up);
            if (same) for (int i = 0; i < now.Count; i++) Tint((CompositionColorBrush)sprites[i].Brush, Colour(now[i].Colour), ms);
            else
            {
                var old = shown; sprites.Clear(); shown = C.CreateContainerVisual(); shown.RelativeSizeAdjustment = Vector2.One;
                if (old != null && now.Count > 0 && up != raised && !top) old.Offset = new Vector3(0, up - raised, 0); // the window is about to begin higher or lower
                foreach (var p in now) { var s = C.CreateSpriteVisual(); s.Offset = new Vector3(p.From, top ? 0 : up - p.Up, 0); s.Size = new Vector2(p.To - p.From, height + p.Up); s.Brush = C.CreateColorBrush(Colour(p.Colour)); shown.Children.InsertAtTop(s); sprites.Add(s); }
                window.Root.Children.InsertAtTop(shown); if (ms > 0) { shown.Opacity = 0; Motion.Fade(shown, 1, ms); }
                if (old != null)
                {
                    void Drop() { if (gone) return; window.Root.Children.Remove(old); old.Dispose(); if (parts.Count == 0) window.Hide(); }
                    // The new colours come in over the old ones, which only go by themselves when nothing takes their place.
                    if (ms <= 0) Drop(); else if (now.Count == 0) Motion.WhenDone(() => Motion.Fade(old, 0, ms), Drop); else Motion.WhenDone(() => Motion.Fade(old, .999f, ms * 1.2), Drop);
                }
            }
            if (now.Count > 0 && (!window.Visible || up != raised)) { raised = up; window.Behind(owner.Handle, area.Left, top ? area.Top : area.Top - up, area.Width, area.Height + up); } else if (now.Count == 0 && ms <= 0) window.Hide();
            window.ClickThrough = now.Count == 0; owner.Recolour();
        }
        void Tint(CompositionColorBrush b, WColor to, double ms) { if (ms <= 0) { b.StopAnimation("Color"); b.Color = to; return; } var a = C.CreateColorKeyFrameAnimation(); a.InsertKeyFrame(1, to); a.Duration = TimeSpan.FromMilliseconds(ms); b.StartAnimation("Color", a); }
        static WColor Colour(int c) => WColor.FromArgb(255, (byte)(c >> 16), (byte)(c >> 8), (byte)c);

        // How bright the strip is behind a part of the screen, or null where the wallpaper shows.
        public double? Bright(RECT r)
        {
            double sum = 0; int wide = 0; foreach (var p in parts) { int n = Math.Min(p.To + area.Left, r.Right) - Math.Max(p.From + area.Left, r.Left); if (n > 0) { sum += n * (.2126 * (p.Colour >> 16 & 255) + .7152 * (p.Colour >> 8 & 255) + .0722 * (p.Colour & 255)) / 255; wide += n; } }
            return wide * 2 > r.Width ? sum / wide : null;
        }

        // ---- what is there

        // Windows that end where the strip begins, from front to back, and the colours along that edge. Null when the screen can't be read.
        static List<Part> Read(RECT area, bool top, double scale, List<RECT> cover, int before)
        {
            int line = Line(area, top), way = top ? -1 : 1; // everything below is told for a strip at the bottom; at the top it is the same the other way round
            int slack = (int)Math.Ceiling(2 * scale); var free = new List<(int from, int to)> { (0, area.Width) }; var mine = new List<(int from, int to, int up)>();
            EnumWindows((h, l) =>
            {
                if (!Native.IsWindowVisible(h) || Native.IsIconic(h) || h == Native.GetShellWindow() || (Native.GetWindowLong(h, -20) & 0x8000080) != 0 || Native.Cloaked(h)) return true; // 0x8000080: tool windows and ones that never take the focus
                if (DwmGetWindowAttribute(h, 9, out RECT r, 16) != 0 && !Native.GetWindowRect(h, out r)) return true;
                int past = ((top ? r.Top : r.Bottom) - line) * way, tall = (line - (top ? r.Bottom : r.Top)) * way; bool ends = Math.Abs(past) <= slack || IsZoomed(h) && past >= -slack && past <= 12 * scale; if (!ends || tall < 40 * scale) return true;
                int a = Math.Max(0, r.Left - area.Left), b = Math.Min(area.Width, r.Right - area.Left); if (a < slack + 1) a = 0; if (b > area.Width - slack - 1) b = area.Width; if (b - a < 40 * scale) return true;
                // Browsers and the programs built like them leave the last two rows empty while a taskbar hides at that edge, so that the pointer can call it up. That
                // shows as a dark line between them and the strip. A snapped window has its own thin edge there. Nothing in those rows can be used, so they are covered.
                var foot = new POINT(); int up = GetClientRect(h, out var c) && ClientToScreen(h, ref foot) ? (line - (top ? foot.Y : foot.Y + c.Bottom)) * way : 0; if (up < 0 || up > Math.Ceiling(3 * scale)) up = 0;
                // A window further back only counts where none in front of it already does.
                foreach (var f in free.ToList()) { int x = Math.Max(a, f.from), y = Math.Min(b, f.to); if (y - x < 8) continue; mine.Add((x, y, up)); free.Remove(f); if (x > f.from) free.Add((f.from, x)); if (y < f.to) free.Add((y, f.to)); }
                return free.Count > 0;
            }, IntPtr.Zero);
            if (mine.Count == 0) return mine.Select(m => default(Part)).ToList();
            int[] row; try { row = Row(area.Left, line - (top ? 0 : 1) - way * (mine.Max(m => m.up) + (int)Math.Round(2 * scale)), area.Width); } catch (System.ComponentModel.Win32Exception) { return null; }
            var hidden = new bool[area.Width]; foreach (var c in cover) for (int x = Math.Max(0, c.Left - area.Left); x < Math.Min(area.Width, c.Right - area.Left); x++) hidden[x] = true;
            var all = new List<Part>(); foreach (var (from, to, up) in mine.OrderBy(m => m.from)) foreach (var p in Colours(row, hidden, from, to, scale, before)) if (all.Count > 0 && all[^1].To == p.From && all[^1].Colour == p.Colour && all[^1].Up == up) all[^1] = new Part(all[^1].From, p.To, p.Colour, up); else all.Add(new Part(p.From, p.To, p.Colour, up));
            return all;
        }

        static int[] Row(int x, int y, int wide)
        {
            using var b = new System.Drawing.Bitmap(wide, 1, System.Drawing.Imaging.PixelFormat.Format32bppRgb); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size);
            var bits = b.LockBits(new System.Drawing.Rectangle(0, 0, wide, 1), System.Drawing.Imaging.ImageLockMode.ReadOnly, b.PixelFormat); var row = new int[wide]; Marshal.Copy(bits.Scan0, row, 0, wide); b.UnlockBits(bits); for (int i = 0; i < wide; i++) row[i] &= 0xFFFFFF; return row;
        }

        static bool Near(int a, int b, int by) => Math.Abs((a >> 16 & 255) - (b >> 16 & 255)) <= by && Math.Abs((a >> 8 & 255) - (b >> 8 & 255)) <= by && Math.Abs((a & 255) - (b & 255)) <= by;

        // One window: mostly a single colour, the one there is most of. A bar down its left or right side keeps its own. What lies in the middle, such as
        // pictures and text that happen to be cut off there, never makes stripes.
        internal static List<Part> Colours(int[] row, bool[] hidden, int from, int to, double scale, int before)
        {
            var runs = new List<(int from, int to, int colour)>(); int least = (int)(24 * scale);
            for (int i = from; i < to;)
            {
                if (hidden[i]) { i++; continue; } int j = i + 1; while (j < to && !hidden[j] && Near(row[j], row[i], 4)) j++;
                if (j - i >= least) runs.Add((i, j, row[(i + j) / 2])); i = j;
            }
            int seen = 0; for (int i = from; i < to; i++) if (!hidden[i]) seen++; if (seen == 0) return new List<Part> { new Part(from, to, before < 0 ? row[(from + to) / 2] : before) };
            var kinds = new List<(int colour, int wide)>(); foreach (var r in runs) { int k = kinds.FindIndex(q => Near(q.colour, r.colour, 4)); if (k < 0) kinds.Add((r.colour, r.to - r.from)); else kinds[k] = (kinds[k].colour, kinds[k].wide + r.to - r.from); }
            // A picture all along the edge has no colour of its own, so it is their mixture.
            if (kinds.Sum(k => k.wide) < seen * .3) { long r = 0, g = 0, b = 0; for (int i = from; i < to; i++) if (!hidden[i]) { r += row[i] >> 16 & 255; g += row[i] >> 8 & 255; b += row[i] & 255; } return new List<Part> { new Part(from, to, (int)(r / seen) << 16 | (int)(g / seen) << 8 | (int)(b / seen)) }; }
            var most = kinds.OrderByDescending(k => k.wide).First(); var was = kinds.FirstOrDefault(k => before >= 0 && Near(k.colour, before, 4)); int main = was.wide > most.wide * .8 ? was.colour : most.colour; // two that take turns don't make it flicker
            var all = new List<Part>(); int left = from, right = to; int edge = (int)(14 * scale), bar = (int)(44 * scale);
            var first = runs.FirstOrDefault(r => r.from <= from + edge); if (first.to - first.from >= bar && !Near(first.colour, main, 4)) { left = first.to; all.Add(new Part(from, left, first.colour)); }
            var last = runs.LastOrDefault(r => r.to >= to - edge); if (last.to - last.from >= bar && last.from > left && !Near(last.colour, main, 4)) { right = last.from; }
            all.Add(new Part(left, right, main)); if (right < to) all.Add(new Part(right, to, last.colour)); return all;
        }

        public void Dispose()
        {
            if (gone) return; gone = true; look.Stop(); settle.Stop(); UnhookWinEvent(hook); apps.ForegroundChanged -= Soon; apps.Changed -= Soon; owner.Hide.Changed -= Standing; window.Hide();
            // The space is given back before the window that holds it goes.
            NativeTaskbar.Free(window.Handle); NativeTaskbar.WhenSettled(window.Dispose);
        }
    }
}
