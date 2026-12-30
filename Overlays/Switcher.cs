using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // Alt+Tab in glass: every open window with its live picture, the one used last first. It shows itself only when Alt is held a little longer, so a
    // quick Alt+Tab just goes back and forth.
    sealed class Switcher : IDisposable
    {
        sealed class Card { public IntPtr Window; public string Source, Title; public RECT Box, Shot; public WindowPeek.Picture Picture; public SpriteVisual Face; }
        const double Tall = 150, Head = 30, Pad = 18, Gap = 14, Room = 46; const int Most = 40; readonly OverlayWindow window = new OverlayWindow("PillDock switcher"); readonly GlassCapsule glass = new GlassCapsule(28); readonly ContainerVisual stage, content; readonly SpriteVisual wash; readonly CompositionRoundedRectangleGeometry washShape; readonly Compositor C = GlassEngine.Compositor;
        readonly DispatcherTimer wait = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(110) }, fade = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(15) }; readonly System.Diagnostics.Stopwatch since = new System.Diagnostics.Stopwatch(); readonly List<Card> cards = new List<Card>(); readonly Settings settings; double scale = 1; Display display; GlassLook look; bool gone, on; int at;
        public bool IsOpen { get; private set; } public int Count => cards.Count; public int At => at; public RECT Area { get; private set; } public string Title(int i) => cards[i].Title; public IntPtr Of(int i) => cards[i].Window;

        public Switcher(Settings settings)
        {
            this.settings = settings; stage = C.CreateContainerVisual(); stage.RelativeSizeAdjustment = Vector2.One; stage.Opacity = 0; window.Root.Children.InsertAtTop(stage); stage.Children.InsertAtTop(glass.Visual); content = C.CreateContainerVisual(); content.RelativeSizeAdjustment = Vector2.One; stage.Children.InsertAtTop(content); wash = C.CreateSpriteVisual(); washShape = C.CreateRoundedRectangleGeometry(); wash.Clip = C.CreateGeometricClip(washShape); content.Children.InsertAtBottom(wash);
            wait.Tick += (s, e) => { wait.Stop(); if (on) Open(); }; fade.Tick += (s, e) => { double t = since.Elapsed.TotalMilliseconds / 140 * Motion.Speed; foreach (var c in cards) c.Picture?.Fade(t); if (t >= 1) fade.Stop(); };
            window.Message = (m, w, l) => { if (m is not (0x202 or 0x208)) return m is 0x201 or 0x203 or 0x207; var p = new POINT { X = (short)((long)l & 0xFFFF) + window.X, Y = (short)((long)l >> 16 & 0xFFFF) + window.Y }; int i = cards.FindIndex(c => c.Box.Contains(p)); if (i < 0) return true; at = i; if (m == 0x208) { AppTracker.Close(cards[i].Window); Cancel(); } else Done(); return true; };
        }
        float Px(double dip) => (float)Math.Round(dip * scale);

        public void Press(string what)
        {
            if (what == "done") { Done(); return; } if (what == "cancel") { Cancel(); return; } int by = what == "back" ? -1 : 1;
            if (!on) { var all = AppTracker.InOrder(); Drop(); cards.AddRange(all.Take(Most).Select(x => new Card { Window = x.window, Source = x.icon, Title = Native.Text(x.window) })); if (cards.Count == 0) return; on = true; at = AppTracker.InFront(cards[0].Window) ? 0 : -1; if (at < 0 && by < 0) at = 0; wait.Start(); }
            at = (at + by + cards.Count) % cards.Count; if (IsOpen) Mark(true);
        }
        void Done() { bool was = on; on = false; wait.Stop(); if (was && at >= 0 && at < cards.Count) { var h = cards[at].Window; Native.MayComeForward(); AppTracker.Activate(h); } Close(); }
        void Cancel() { on = false; wait.Stop(); Close(); }

        void Open()
        {
            Native.GetCursorPos(out var p); display = Display.All().FirstOrDefault(d => d.Bounds.Contains(p)) ?? Display.All()[0]; scale = display.Scale; var b = display.Bounds; var middle = new RECT(b.Left + b.Width / 4, b.Top + b.Height / 4, b.Right - b.Width / 4, b.Bottom - b.Height / 4);
            look = new GlassLook { Transparency = settings.Transparency * .7, Blur = Math.Max(settings.Blur, 50), Shadow = settings.Shadow, Border = settings.Border, Dark = settings.Theme == GlassTheme.Adaptive ? PillOverlay.Brightness(middle) < .5 : settings.Theme == GlassTheme.Dark }; IsOpen = true;
            foreach (var c in cards) { c.Picture = new WindowPeek.Picture(window.Handle, c.Window); c.Face = C.CreateSpriteVisual(); content.Children.InsertAtTop(c.Face); }
            // As large as fits. With many windows all pictures get smaller together.
            double most = b.Width / scale * .88 - 2 * Pad, tall = b.Height / scale * .8 - 2 * Pad; List<List<int>> rows; double[] wide; double k = 1.1;
            while (true)
            {
                k *= .92; wide = cards.Select(c => { var (w, h) = c.Picture.Size; return w < 200 && h < 60 || h == 0 ? 190 * k : Math.Clamp((double)w / h * Tall * k, 150 * k, 300 * k); }).ToArray(); rows = new List<List<int>> { new List<int>() }; double x = 0; for (int i = 0; i < cards.Count; i++) { if (x > 0 && x + wide[i] > most) { rows.Add(new List<int>()); x = 0; } rows[^1].Add(i); x += wide[i] + Gap; } if (rows.Count * (Head + Tall * k + Gap) - Gap <= tall || k < .3) break;
            }
            double line = Head + Tall * k, W = rows.Max(r => r.Sum(i => wide[i]) + (r.Count - 1) * Gap) + 2 * Pad, H = rows.Count * (line + Gap) - Gap + 2 * Pad - 6; int w0 = (int)Px(W), h0 = (int)Px(H), left = b.Left + (b.Width - w0) / 2, top = b.Top + (b.Height - h0) / 2, room = (int)Px(Room); Area = new RECT(left, top, left + w0, top + h0); window.SetBounds(left - room, top - room, w0 + 2 * room, h0 + 2 * room);
            for (int r = 0; r < rows.Count; r++) { double x = (W - (rows[r].Sum(i => wide[i]) + (rows[r].Count - 1) * Gap)) / 2, y = Pad - 6 + r * (line + Gap); foreach (int i in rows[r]) { var c = cards[i]; int l = left + (int)Px(x), t = top + (int)Px(y); c.Box = new RECT(l, t, l + (int)Px(wide[i]), t + (int)Px(line)); c.Shot = Fit(c, new RECT(l, t + (int)Px(Head), c.Box.Right, c.Box.Bottom)); Draw(c); x += wide[i] + Gap; } }
            glass.Visual.Offset = new Vector3(room, room, 0); glass.Visual.Size = new Vector2(w0, h0); glass.Apply(h0, scale, look); byte v = (byte)(look.Dark ? 255 : 0); wash.Brush = C.CreateColorBrush(global::Windows.UI.Color.FromArgb((byte)(look.Dark ? 52 : 34), v, v, v)); washShape.CornerRadius = new Vector2(Px(15)); Mark(false);
            window.Show(); window.ClickThrough = false; glass.Refresh(); stage.CenterPoint = new Vector3(window.Width / 2f, window.Height / 2f, 0); stage.Scale = new Vector3(.97f, .97f, 1); Motion.Zoom(stage, 1, 200); Motion.Fade(stage, 1, 110); foreach (var c in cards) { c.Picture.Fade(0); c.Picture.Place(c.Shot); } since.Restart(); fade.Start();
        }
        static RECT Fit(Card c, RECT box) { var (w, h) = c.Picture.Size; if (w < 200 && h < 60 || h == 0) return box; double k = Math.Min((double)box.Width / w, (double)box.Height / h); int fw = Math.Min(box.Width, (int)Math.Round(w * k)), fh = Math.Min(box.Height, (int)Math.Round(h * k)), l = box.Left + (box.Width - fw) / 2, t = box.Top + (box.Height - fh) / 2; return new RECT(l, t, l + fw, t + fh); }
        void Mark(bool glide)
        {
            var b = cards[at].Box.Grow((int)Px(7), (int)Px(4), (int)Px(7), (int)Px(7)); var spot = new Vector3(b.Left - window.X, b.Top - window.Y, 0); var size = new Vector2(b.Width, b.Height); washShape.Size = size; if (glide) { Motion.Move(wash, spot, 180); Motion.Stretch(wash, size, 180); } else { wash.StopAnimation("Offset"); wash.StopAnimation("Size"); wash.Offset = spot; wash.Size = size; }
        }
        void Draw(Card c)
        {
            double w = c.Box.Width / scale, h = c.Box.Height / scale; byte v = (byte)(look.Dark ? 255 : 18); var ink = new SolidColorBrush(Color.FromArgb(235, v, v, v)); bool small = c.Picture.Size is var (pw, ph) && (pw < 200 && ph < 60 || ph == 0);
            Icons.Get(c.Source, icon =>
            {
                if (gone || !IsOpen || !cards.Contains(c)) return; var old = c.Face.Brush;
                c.Face.Brush = GlassEngine.Draw(c.Box.Width, c.Box.Height, scale, dc =>
                {
                    if (icon != null) dc.DrawImage(icon, new Rect(3, 6, 18, 18)); var t = new FormattedText(c.Title, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.Medium, FontStretches.Normal), 12.5, ink, 1) { MaxTextWidth = Math.Max(10, w - 30), MaxLineCount = 1, Trimming = TextTrimming.CharacterEllipsis }; dc.DrawText(t, new Point(27, 15 - t.Height / 2));
                    if (small) { dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(28, v, v, v)), null, new Rect(0, Head, w, h - Head), 9, 9); if (icon != null) dc.DrawImage(icon, new Rect(w / 2 - 24, Head + (h - Head) / 2 - 24, 48, 48)); }
                }); GlassEngine.Free(old); c.Face.Size = new Vector2(c.Box.Width, c.Box.Height); c.Face.Offset = new Vector3(c.Box.Left - window.X, c.Box.Top - window.Y, 0);
            }, 64);
        }
        void Drop() { foreach (var c in cards) { c.Picture?.Dispose(); if (c.Face != null) { content.Children.Remove(c.Face); GlassEngine.Free(c.Face.Brush); c.Face.Dispose(); } } cards.Clear(); }
        void Close() { if (!IsOpen) { Drop(); return; } IsOpen = false; fade.Stop(); window.ClickThrough = true; foreach (var c in cards) { c.Picture?.Dispose(); c.Picture = null; } Motion.WhenDone(() => Motion.Fade(stage, 0, 90, Ease.In), () => { if (gone || IsOpen || on) return; Drop(); window.Hide(); }); }
        public void Dispose() { if (gone) return; gone = true; wait.Stop(); fade.Stop(); Drop(); window.Dispose(); }
    }
}
