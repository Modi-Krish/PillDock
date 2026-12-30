using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // Small live pictures of an app's open windows, above its icon in the dock. It never takes the focus. Windows itself draws the pictures,
    // as it does for its own taskbar; they are shown and nothing is kept.
    sealed class WindowPeek : IDisposable
    {
        // One live picture in a window of its own, because Windows rounds the corners of windows, not of pictures.
        internal sealed class Picture : IDisposable
        {
            delegate IntPtr WndProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
            [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct WNDCLASS { public uint Style; public WndProc Proc; public int ClsExtra, WndExtra; public IntPtr Instance, Icon, Cursor, Background; public string Menu, Name; }
            [StructLayout(LayoutKind.Sequential, Pack = 1)] struct PROPS { public int Flags; public RECT To, From; public byte Opacity; public int Visible, ClientOnly; }
            [StructLayout(LayoutKind.Sequential)] struct SIZE { public int W, H; }
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern ushort RegisterClass(ref WNDCLASS c);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateWindowEx(int ex, string cls, string title, int style, int x, int y, int w, int h, IntPtr parent, IntPtr menu, IntPtr inst, IntPtr param);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr DefWindowProc(IntPtr h, uint msg, IntPtr w, IntPtr l);
            [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr h);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hgt, uint flags);
            [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr GetModuleHandle(string name);
            [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
            [DllImport("dwmapi.dll")] static extern int DwmRegisterThumbnail(IntPtr to, IntPtr from, out IntPtr thumb);
            [DllImport("dwmapi.dll")] static extern int DwmUnregisterThumbnail(IntPtr thumb);
            [DllImport("dwmapi.dll")] static extern int DwmQueryThumbnailSourceSize(IntPtr thumb, out SIZE s);
            [DllImport("dwmapi.dll")] static extern int DwmUpdateThumbnailProperties(IntPtr thumb, ref PROPS p);

            static readonly WndProc proc = (h, m, w, l) => m == 0x84 ? (IntPtr)(-1) : DefWindowProc(h, m, w, l); // clicks go to the glass below
            static bool registered; readonly IntPtr window; IntPtr thumb;

            public Picture(IntPtr owner, IntPtr source)
            {
                if (!registered) { var c = new WNDCLASS { Proc = proc, Name = "PillDock.Picture", Instance = GetModuleHandle(null) }; RegisterClass(ref c); registered = true; }
                window = CreateWindowEx(0x8 | 0x80 | 0x200000 | 0x8000000, "PillDock.Picture", "PillDock picture", unchecked((int)0x80000000), 0, 0, 1, 1, owner, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero); // topmost, tool window, no pixels of its own, never active
                int round = 2, none = unchecked((int)0xFFFFFFFE), on = 1; DwmSetWindowAttribute(window, 33, ref round, 4); DwmSetWindowAttribute(window, 34, ref none, 4); DwmSetWindowAttribute(window, 12, ref on, 4);
                if (DwmRegisterThumbnail(window, source, out thumb) != 0) thumb = IntPtr.Zero;
            }
            public (int w, int h) Size => thumb != IntPtr.Zero && DwmQueryThumbnailSourceSize(thumb, out var s) == 0 ? (s.W, s.H) : (0, 0);
            public void Place(RECT r)
            {
                SetWindowPos(window, (IntPtr)(-1), r.Left, r.Top, r.Width, r.Height, 0x10 | 0x40); if (thumb == IntPtr.Zero) return;
                var p = new PROPS { Flags = 1 | 8, To = new RECT(0, 0, r.Width, r.Height), Visible = 1 }; DwmUpdateThumbnailProperties(thumb, ref p);
            }
            public void Fade(double to) { if (thumb == IntPtr.Zero) return; var p = new PROPS { Flags = 4, Opacity = (byte)(255 * Math.Clamp(to, 0, 1)) }; DwmUpdateThumbnailProperties(thumb, ref p); }
            public void Dispose() { if (thumb != IntPtr.Zero) DwmUnregisterThumbnail(thumb); thumb = IntPtr.Zero; DestroyWindow(window); }
        }

        sealed class Card { public IntPtr Window; public string Title; public RECT Box, Shot; public Picture Picture; public SpriteVisual Face; public bool Small; }

        const double Tall = 118, Head = 30, Pad = 12, Gap = 8, Room = 46; // DIPs: picture height, title row, space around, between, for the shadow
        readonly OverlayWindow window = new OverlayWindow("PillDock windows"); readonly GlassCapsule glass = new GlassCapsule(22); readonly Compositor C = GlassEngine.Compositor; readonly ContainerVisual stage, content; readonly SpriteVisual wash, cross; readonly CompositionRoundedRectangleGeometry washShape;
        readonly DispatcherTimer fade = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }, check = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; readonly System.Diagnostics.Stopwatch since = new System.Diagnostics.Stopwatch();
        readonly List<Card> cards = new List<Card>(); Display display; GlassLook look; OpenApp app; int centre, foot; int hot = -1; bool overCross; double scale = 1; CompositionBrush crossPlain, crossHot; bool gone;

        public bool IsOpen { get; private set; } public string Key { get; private set; } public RECT Area { get; private set; } // on screen
        public event Action Closed;
        // For the self-test.
        public int Count => cards.Count; public RECT Shot(int i) => cards[i].Shot; public string Title(int i) => cards[i].Title; public RECT Cross(int i) => CrossOf(cards[i]); public IntPtr Of(int i) => cards[i].Window; public IntPtr Handle => window.Handle; public int Left => window.X; public int Top => window.Y;

        public WindowPeek()
        {
            stage = C.CreateContainerVisual(); stage.RelativeSizeAdjustment = Vector2.One; stage.Opacity = 0; window.Root.Children.InsertAtTop(stage); stage.Children.InsertAtTop(glass.Visual); content = C.CreateContainerVisual(); content.RelativeSizeAdjustment = Vector2.One; stage.Children.InsertAtTop(content);
            wash = C.CreateSpriteVisual(); wash.Opacity = 0; washShape = C.CreateRoundedRectangleGeometry(); wash.Clip = C.CreateGeometricClip(washShape); content.Children.InsertAtBottom(wash); cross = C.CreateSpriteVisual(); cross.Opacity = 0; content.Children.InsertAtTop(cross);
            window.Message = OnMessage; fade.Tick += (s, e) => { double t = since.Elapsed.TotalMilliseconds / 150 * Motion.Speed; foreach (var c in cards) c.Picture.Fade(t); if (t >= 1) fade.Stop(); }; check.Tick += (s, e) => Look();
        }

        float Px(double dip) => (float)Math.Round(dip * scale);

        // Opens above (centreX, bottom). While it is open for one app, showing another one glides over to it.
        public void Show(OpenApp a, int centreX, int bottom, Display d, GlassLook how)
        {
            bool glide = IsOpen && display?.Handle == d.Handle && scale == d.Scale; app = a; Key = a.Key; centre = centreX; foot = bottom; display = d; look = how; scale = d.Scale; hot = -1; Motion.Fade(wash, 0, 1); Motion.Fade(cross, 0, 1);
            byte v = (byte)(look.Dark ? 255 : 0); wash.Brush = C.CreateColorBrush(global::Windows.UI.Color.FromArgb((byte)(look.Dark ? 34 : 22), v, v, v)); cross.Brush = null; GlassEngine.Free(crossPlain); GlassEngine.Free(crossHot); crossPlain = DrawCross(false); crossHot = DrawCross(true);
            var live = a.Windows.Where(Native.IsWindow).ToList(); if (live.Count == 0) { Close(); return; }
            foreach (var c in cards) Drop(c); cards.Clear(); foreach (var h in live) cards.Add(Make(h));
            // The window spans the display, so the glass can move freely inside it; empty parts let clicks through.
            int h2 = Math.Max(1, (int)(Px(Room) + 2.6 * Px(Tall + Head + 2 * Pad + Room))); int top = Math.Max(d.Bounds.Top, foot - h2); window.SetBounds(d.Bounds.Left, top, d.Bounds.Width, foot - top + (int)Px(Room)); IsOpen = true; Arrange(glide ? 260 : 0);
            window.Show(); if (!glide) { glass.Refresh(); stage.CenterPoint = new Vector3(centre - window.X, foot - window.Y, 0); stage.StopAnimation("Offset"); stage.Offset = new Vector3(0, Px(8), 0); stage.Scale = new Vector3(.96f, .96f, 1); Motion.Move(stage, Vector3.Zero, 260); Motion.Zoom(stage, 1, 260); Motion.Fade(stage, 1, 130); }
            foreach (var c in cards) { c.Picture.Fade(0); c.Picture.Place(c.Shot); } since.Restart(); fade.Start(); check.Start();
        }

        Card Make(IntPtr h) { var c = new Card { Window = h, Title = Native.Text(h), Picture = new Picture(window.Handle, h), Face = C.CreateSpriteVisual() }; content.Children.InsertAbove(c.Face, wash); return c; }
        void Drop(Card c) { c.Picture.Dispose(); Away(c); }
        void Away(Card c) { content.Children.Remove(c.Face); GlassEngine.Free(c.Face.Brush); c.Face.Dispose(); }

        // Pictures keep the shape of their window. If they don't fit side by side, all of them get smaller.
        void Arrange(double ms)
        {
            double avail = display.Bounds.Width / scale - 40, k = 1; double[] wide; int rows = 1;
            while (true)
            {
                wide = cards.Select(c => { var (w, h) = c.Picture.Size; c.Small = w < 200 && h < 60; return c.Small || h == 0 ? 170 * k : Math.Clamp((double)w / h * Tall * k, 136 * k, 226 * k); }).ToArray(); double all = wide.Sum() + (cards.Count - 1) * Gap + 2 * Pad;
                if (all <= avail || k <= .5) { if (all > avail) { rows = 2; } break; } k *= .9;
            }
            // Two rows at most. Windows beyond that are still in the icon's menu.
            var lines = new List<List<int>> { new List<int>() }; double x = 0; for (int i = 0; i < cards.Count; i++) { if (x > 0 && x + wide[i] + 2 * Pad > avail) { if (lines.Count == rows) break; lines.Add(new List<int>()); x = 0; } lines[^1].Add(i); x += wide[i] + Gap; }
            int shown = lines.Sum(l => l.Count); while (cards.Count > shown) { Drop(cards[^1]); cards.RemoveAt(cards.Count - 1); }
            double tall = Tall * k, line = Head + tall, inner = lines.Max(l => l.Sum(i => wide[i]) + (l.Count - 1) * Gap), W = inner + 2 * Pad, H = lines.Count * line + (lines.Count - 1) * Gap + 2 * Pad - 4;
            int w0 = (int)Px(W), h0 = (int)Px(H), left = Math.Clamp(centre - w0 / 2, display.Bounds.Left + (int)Px(10), Math.Max(display.Bounds.Left + (int)Px(10), display.Bounds.Right - (int)Px(10) - w0)); var was = Area; Area = new RECT(left, foot - h0, left + w0, foot);
            for (int r = 0; r < lines.Count; r++)
            {
                double at = (W - (lines[r].Sum(i => wide[i]) + (lines[r].Count - 1) * Gap)) / 2, y = Pad - 4 + r * (line + Gap);
                foreach (int i in lines[r]) { var c = cards[i]; int l = left + (int)Px(at), t = Area.Top + (int)Px(y); c.Box = new RECT(l, t, l + (int)Px(wide[i]), t + (int)Px(line)); c.Shot = Fit(c, new RECT(l, t + (int)Px(Head), c.Box.Right, c.Box.Bottom)); DrawFace(c); at += wide[i] + Gap; }
            }
            var pos = new Vector3(Area.Left - window.X, Area.Top - window.Y, 0); var size = new Vector2(w0, h0); if (glass.Height != h0 || ms == 0) { glass.Visual.StopAnimation("Size"); if (ms > 0) glass.Visual.Size = new Vector2(was.Width, h0); glass.Apply(h0, scale, look); }
            if (ms > 0) { Motion.Move(glass.Visual, pos, ms); Motion.Stretch(glass.Visual, size, ms); } else { glass.Visual.StopAnimation("Offset"); glass.Visual.StopAnimation("Size"); glass.Visual.Offset = pos; glass.Visual.Size = size; }
        }

        // Extremely wide or tall windows leave some room beside or above their picture.
        static RECT Fit(Card c, RECT box)
        {
            var (w, h) = c.Picture.Size; if (w == 0 || h == 0 || c.Small) return box; double k = Math.Min((double)box.Width / w, (double)box.Height / h); int fw = Math.Min(box.Width, (int)Math.Round(w * k)), fh = Math.Min(box.Height, (int)Math.Round(h * k)); if (box.Width - fw <= 2) fw = box.Width; if (box.Height - fh <= 2) fh = box.Height;
            int l = box.Left + (box.Width - fw) / 2, t = box.Top + (box.Height - fh) / 2; return new RECT(l, t, l + fw, t + fh);
        }

        void DrawFace(Card c)
        {
            double w = c.Box.Width / scale, h = c.Box.Height / scale; bool front = c.Window == Native.GetForegroundWindow(); byte v = (byte)(look.Dark ? 255 : 18); var ink = new SolidColorBrush(Color.FromArgb((byte)(front ? 255 : 214), v, v, v)); string source = app.IconSource, title = c.Title;
            Icons.Get(source, icon =>
            {
                if (gone || !cards.Contains(c) || c.Title != title) return; var old = c.Face.Brush;
                c.Face.Brush = GlassEngine.Draw(c.Box.Width, c.Box.Height, scale, dc =>
                {
                    if (icon != null) dc.DrawImage(icon, new Rect(5, 7, 16, 16)); var t = Text(title, 12, ink, front ? FontWeights.SemiBold : FontWeights.Normal); t.MaxTextWidth = Math.Max(10, w - 28 - 28); t.MaxLineCount = 1; t.Trimming = TextTrimming.CharacterEllipsis; dc.DrawText(t, new Point(27, 15 - t.Height / 2));
                    // A window whose picture Windows doesn't have shows its app instead.
                    if (c.Small || c.Picture.Size.h == 0) { var box = new Rect(0, Head, w, h - Head); dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(28, v, v, v)), null, box, 9, 9); if (icon != null) dc.DrawImage(icon, new Rect(w / 2 - 20, Head + (h - Head) / 2 - 30, 40, 40)); var m = Text("Minimised", 11.5, ink, FontWeights.Normal); dc.DrawText(m, new Point((w - m.Width) / 2, Head + (h - Head) / 2 + 18)); }
                }); GlassEngine.Free(old);
                c.Face.Size = new Vector2(c.Box.Width, c.Box.Height); c.Face.Offset = new Vector3(c.Box.Left - window.X, c.Box.Top - window.Y, 0);
            }, 64);
        }
        static FormattedText Text(string s, double size, Brush ink, FontWeight weight) => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal), size, ink, 1);
        CompositionBrush DrawCross(bool over) => GlassEngine.Draw((int)Px(22), (int)Px(22), scale, dc =>
        {
            byte v = (byte)(look.Dark || over ? 255 : 20); if (over) dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(232, 65, 55)), null, new Point(11, 11), 10, 10); var pen = new Pen(new SolidColorBrush(Color.FromArgb(235, v, v, v)), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; dc.DrawLine(pen, new Point(7.4, 7.4), new Point(14.6, 14.6)); dc.DrawLine(pen, new Point(14.6, 7.4), new Point(7.4, 14.6));
        });
        RECT CrossOf(Card c) { int s = (int)Px(22); return new RECT(c.Box.Right - s - (int)Px(2), c.Box.Top + (int)Px(4), c.Box.Right - (int)Px(2), c.Box.Top + (int)Px(4) + s); }

        // Titles change, windows close and new ones open while this is looked at.
        void Look()
        {
            if (!IsOpen) return; bool changed = false;
            foreach (var c in cards.Where(c => !Native.IsWindow(c.Window) || !Native.IsWindowVisible(c.Window)).ToList()) { Drop(c); cards.Remove(c); changed = true; }
            if (cards.Count == 0) { Close(); return; }
            foreach (var c in cards) { string now = Native.Text(c.Window); if (now != c.Title) { c.Title = now; DrawFace(c); } }
            if (changed) Reflow();
        }
        public void Update(OpenApp a)
        {
            if (!IsOpen) return; app = a; var add = a.Windows.Where(h => !cards.Any(c => c.Window == h)).ToList(); foreach (var h in add) cards.Add(Make(h)); Look(); if (IsOpen && add.Count > 0) Reflow();
        }
        void Reflow() { hot = -1; Motion.Fade(wash, 0, 100); Motion.Fade(cross, 0, 60); Arrange(220); foreach (var c in cards) c.Picture.Place(c.Shot); since.Restart(); fade.Start(); }

        // ---- pointer

        public bool PointerMoved(POINT p)
        {
            bool inside = IsOpen && Area.Contains(p); window.ClickThrough = !inside; Hover(inside ? cards.FindIndex(c => c.Box.Grow((int)Px(Gap / 2), (int)Px(4), (int)Px(Gap / 2), (int)Px(4)).Contains(p)) : -1, p); return inside;
        }
        void Hover(int next, POINT p)
        {
            bool over = next >= 0 && CrossOf(cards[next]).Contains(p); if (next == hot && over == overCross) return;
            if (next != hot)
            {
                if (next >= 0)
                {
                    var b = cards[next].Box.Grow((int)Px(5), (int)Px(3), (int)Px(5), (int)Px(6)); var spot = new Vector3(b.Left - window.X, b.Top - window.Y, 0); var size = new Vector2(b.Width, b.Height); washShape.CornerRadius = new Vector2(Px(13)); washShape.Size = size; bool glide = hot >= 0; if (glide) Motion.Move(wash, spot, 220); else { wash.StopAnimation("Offset"); wash.Offset = spot; } wash.Size = size;
                    var x = CrossOf(cards[next]); cross.Offset = new Vector3(x.Left - window.X, x.Top - window.Y, 0); cross.Size = new Vector2(x.Width, x.Height);
                }
                Motion.Fade(wash, next >= 0 ? 1 : 0, 140); Motion.Fade(cross, next >= 0 ? 1 : 0, 120);
            }
            hot = next; overCross = over; cross.Brush = over ? crossHot : crossPlain;
        }
        bool OnMessage(uint msg, IntPtr w, IntPtr l)
        {
            if (msg is not (0x202 or 0x208)) return msg is 0x201 or 0x203 or 0x207; // left and middle button, on release
            var p = new POINT { X = (short)((long)l & 0xFFFF) + window.X, Y = (short)((long)l >> 16 & 0xFFFF) + window.Y }; PointerMoved(p); if (hot < 0) return true; var h = cards[hot].Window;
            if (msg == 0x208 || overCross) AppTracker.Close(h); else { Close(); Native.MayComeForward(); AppTracker.Activate(h); } return true;
        }

        public void Close()
        {
            if (!IsOpen) return; IsOpen = false; Key = null; hot = -1; window.ClickThrough = true; fade.Stop(); check.Stop(); foreach (var c in cards) c.Picture.Dispose(); var old = cards.ToList(); cards.Clear();
            Motion.WhenDone(() => { Motion.Fade(stage, 0, 110, Ease.In); Motion.Move(stage, new Vector3(0, Px(6), 0), 120, Ease.In); }, () => { if (gone) return; old.ForEach(Away); if (!IsOpen) window.Hide(); }); Closed?.Invoke();
        }
        public void Dispose() { if (gone) return; gone = true; fade.Stop(); check.Stop(); foreach (var c in cards) c.Picture.Dispose(); cards.Clear(); window.Dispose(); }
    }
}
