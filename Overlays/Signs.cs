using System;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // What the status pill and the row of pills both draw. "k" is how large it is beside a pill of ordinary height.
    static class Signs
    {
        public static readonly FontFamily Symbols = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Words = new FontFamily("Segoe UI Variable Text, Segoe UI");
        public static FormattedText Type(string s, FontFamily f, double size, Brush ink, FontWeight weight) => new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(f, FontStyles.Normal, weight, FontStretches.Normal), size, ink, 1);

        public static string Wifi(int bars) => bars switch { >= 4 => "\uE701", 3 => "\uE874", 2 => "\uE873", _ => "\uE872" };
        public static string Volume(int v, bool muted) => muted || v == 0 ? "\uE74F" : v < 34 ? "\uE993" : v < 67 ? "\uE994" : "\uE995";

        // Fills up from the top to the right. One that "empties" goes the other way round, as time does that runs out.
        public static void Ring(DrawingContext dc, Point c, double r, double thick, double part, Brush back, Brush tone, bool empties = false)
        {
            dc.DrawEllipse(null, new Pen(back, thick), c, r, r); if (part <= 0) return; double turn = Math.Min(.9999, part) * 2 * Math.PI, side = empties ? -1 : 1; var arc = new StreamGeometry();
            using (var g = arc.Open()) { g.BeginFigure(new Point(c.X, c.Y - r), false, false); g.ArcTo(new Point(c.X + side * r * Math.Sin(turn), c.Y - r * Math.Cos(turn)), new Size(r, r), 0, turn > Math.PI, empties ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false); }
            dc.DrawGeometry(null, new Pen(tone, thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, arc);
        }

        public const double BatteryWide = 24;
        public static void Battery(DrawingContext dc, double x, double mid, double k, int percent, bool charging, bool dark, Brush ink, Brush edge)
        {
            double bw = BatteryWide * k, bh = 12 * k, top = mid - bh / 2, full = bw - 4 * k; var level = charging ? new SolidColorBrush(Color.FromRgb(48, 209, 88)) : percent <= 20 ? new SolidColorBrush(Color.FromRgb(255, 69, 58)) : ink;
            dc.DrawRoundedRectangle(null, new Pen(edge, 1.1 * k), new Rect(x + .55 * k, top + .55 * k, bw - 1.1 * k, bh - 1.1 * k), 3.6 * k, 3.6 * k);
            dc.DrawRoundedRectangle(edge, null, new Rect(x + bw + 1 * k, mid - 2.1 * k, 1.7 * k, 4.2 * k), .9 * k, .9 * k);
            dc.DrawRoundedRectangle(level, null, new Rect(x + 2 * k, top + 2 * k, Math.Max(2.4 * k, full * percent / 100), bh - 4 * k), 2 * k, 2 * k); if (!charging) return;
            // Bolt with a hairline of glass around it, so it reads on the green.
            var bolt = Geometry.Parse("M 5.6,0 L 0,7.4 L 4,7.4 L 2.7,13 L 8.6,5.2 L 4.6,5.2 Z").Clone(); bolt.Transform = new MatrixTransform(k * .92, 0, 0, k * .92, x + bw / 2 - 4 * k, mid - 6 * k);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(dark ? Color.FromArgb(200, 24, 26, 32) : Color.FromArgb(150, 20, 90, 40)), 1.8 * k) { LineJoin = PenLineJoin.Round }, bolt); dc.DrawGeometry(Brushes.White, null, bolt);
        }

        // The cover of a song, or a note where there is none.
        public static void Cover(DrawingContext dc, Rect spot, BitmapSource art, double k, Brush back, Brush ink)
        {
            if (art == null) { dc.DrawRoundedRectangle(back, null, spot, 7 * k, 7 * k); var note = Type("\uE8D6", Symbols, 13 * k, ink, FontWeights.Normal); dc.DrawText(note, new Point(spot.X + (spot.Width - note.Width) / 2, spot.Y + (spot.Height - note.Height) / 2)); return; }
            double f = Math.Max(spot.Width / art.PixelWidth, spot.Height / art.PixelHeight), w = art.PixelWidth * f, t = art.PixelHeight * f; dc.PushClip(new RectangleGeometry(spot, 7 * k, 7 * k)); dc.DrawImage(art, new Rect(spot.X + (spot.Width - w) / 2, spot.Y + (spot.Height - t) / 2, w, t)); dc.Pop();
        }

        public static Brush Camera(bool dark) => new SolidColorBrush(dark ? Color.FromRgb(76, 217, 100) : Color.FromRgb(24, 140, 50));
        public static Brush Microphone(bool dark) => new SolidColorBrush(dark ? Color.FromRgb(255, 176, 74) : Color.FromRgb(190, 96, 0));
        public static SolidColorBrush Timer(bool focus) => new SolidColorBrush(focus ? Color.FromRgb(191, 120, 255) : Color.FromRgb(255, 159, 10));
    }

    // Four small bars beside the name of a song, which move with the sound. They stand still when nothing plays and cost nothing while they are out of sight.
    sealed class SoundBars
    {
        public const double Wide = 17; readonly Compositor C = GlassEngine.Compositor; readonly SystemInfo info; readonly SpriteVisual[] bars = new SpriteVisual[4]; readonly CompositionPropertySet tall; Vector4 heights = new Vector4(.22f);
        readonly DispatcherTimer beat = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) }; readonly Random any = new Random(); float loud; string look;

        public SoundBars(ContainerVisual into, SystemInfo info)
        {
            this.info = info; tall = C.CreatePropertySet(); tall.InsertVector4("Bars", heights); // the heights of all four move together, in one go
            for (int i = 0; i < bars.Length; i++) { bars[i] = C.CreateSpriteVisual(); bars[i].Opacity = 0; into.Children.InsertAtTop(bars[i]); var e = C.CreateExpressionAnimation($"Vector3(1, t.Bars.{"XYZW"[i]}, 1)"); e.SetReferenceParameter("t", tall); bars[i].StartAnimation("Scale", e); }
            beat.Tick += (s, e) => Beat();
        }
        public void Move(bool on) { if (!on) beat.Stop(); else if (!beat.IsEnabled) beat.Start(); }
        public void Forget() => look = null; // a new graphics device begins without any pictures
        public void Hide() { Move(false); foreach (var b in bars) b.Opacity = 0; }

        // "x" and "mid" are pixels; the bars stand around "mid".
        public void Show(float x, float mid, double k, double scale, Color tint, bool dark)
        {
            float Px(double dip) => (float)Math.Round(dip * scale); var c = dark ? tint : Color.FromRgb((byte)(tint.R * .62), (byte)(tint.G * .62), (byte)(tint.B * .62)); float w = Px(2.6 * k), h = Px(14 * k); string now = $"{c} {w} {h}"; bool anew = now != look; look = now;
            for (int i = 0; i < bars.Length; i++)
            {
                var v = bars[i]; v.Opacity = 1; if (anew) { var old = v.Brush; v.Brush = GlassEngine.Draw((int)w, (int)h, 1, dc => dc.DrawRoundedRectangle(new SolidColorBrush(c), null, new Rect(0, 0, w, h), w / 2, w / 2)); GlassEngine.Free(old); }
                v.Size = new Vector2(w, h); v.CenterPoint = new Vector3(w / 2, h / 2, 0); v.Offset = new Vector3(x + Px(i * 4.4 * k), mid - h / 2, 0);
            }
        }

        void Beat()
        {
            float now = (float)Math.Min(1, Math.Pow(info.Audio.Level, .6) * 1.2); loud += (now - loud) * (now > loud ? .8f : .45f);
            float To(float most) => Math.Clamp(.2f + loud * (.45f + .55f * (float)any.NextDouble()) * most, .2f, 1); var to = new Vector4(To(.78f), To(1), To(1), To(.78f));
            if (Vector4.Distance(to, heights) < .015f) return; heights = to; // nothing to be heard: nothing to draw
            var a = C.CreateVector4KeyFrameAnimation(); a.InsertKeyFrame(1, to); a.Duration = TimeSpan.FromMilliseconds(110); tall.StartAnimation("Bars", a);
        }
    }
}
