using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;

namespace PillDock.Overlays
{
    // The position in a song: a line, a glowing knob to drag, and hills above the played part that rise with the real sound.
    sealed class WaveSeek : FrameworkElement
    {
        public Color Tint { set { if (tint == value) return; tint = value; Colours(); InvalidateVisual(); } }
        public bool CanSeek { set { can = value; Cursor = value ? Cursors.Hand : null; Focusable = value; } get => can; }
        public event Action<double> Sought;  // 0..1, when the user lets go
        public double Position { get; private set; } public double Hills { get; private set; }

        readonly double size; Color tint = NowPlaying.Plain; bool can, known; double drag = -1, phase, over; Brush line, near, far, rest; RadialGradientBrush glow; static readonly Brush knob = Frozen(Colors.White, 1);
        static Brush Frozen(Color c, double a) { var b = new SolidColorBrush(Color.FromArgb((byte)(255 * a), c.R, c.G, c.B)); b.Freeze(); return b; }

        public WaveSeek(double size = 1)
        {
            this.size = size; Height = 40 * size; Focusable = false; FocusVisualStyle = null; AutomationProperties.SetName(this, "Position"); Colours();
            GotKeyboardFocus += (s, e) => InvalidateVisual(); LostKeyboardFocus += (s, e) => InvalidateVisual();
        }
        void Colours()
        {
            line = Frozen(tint, 1); near = Frozen(tint, .55); far = Frozen(Color.FromRgb((byte)((tint.R + 510) / 3), (byte)((tint.G + 510) / 3), (byte)((tint.B + 510) / 3)), .42); rest = Frozen(Colors.White, .32);
            glow = new RadialGradientBrush(Color.FromArgb(150, tint.R, tint.G, tint.B), Color.FromArgb(0, tint.R, tint.G, tint.B)); glow.Freeze();
        }

        // One step of movement. The hills follow the sound quickly upwards and settle slowly.
        public void Step(double at, bool hasLength, double level, double seconds)
        {
            Position = Math.Clamp(at, 0, 1); known = hasLength; double want = Math.Min(1, Math.Pow(level, .55) * 1.15); Hills += (want - Hills) * Math.Min(1, seconds * (want > Hills ? 14 : 4)); if (Hills < .004) Hills = 0;
            phase += seconds * 1.7; over += ((IsMouseOver && can || drag >= 0 ? 1 : 0) - over) * Math.Min(1, seconds * 14); InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, y = 25 * size, r = (9.5 + 1.5 * over) * size, half = 2.4 * size; dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); if (w < 4 * r) return;
            // Without a length (a radio stream, some apps) the whole line is the wave.
            double x = known ? r + (w - 2 * r) * (drag >= 0 ? drag : Position) : w;
            if (known && x + r + 4 * size < w) dc.DrawRoundedRectangle(rest, null, new Rect(x + r + 3 * size, y - half, w - x - r - 3 * size, 2 * half), half, half);
            if (Hills > 0 && x > 24 * size) { dc.DrawGeometry(far, null, Hill(x, y, 1.9, .9, .0, 15)); dc.DrawGeometry(near, null, Hill(x, y, 1.35, -.7, 2.1, 11)); }
            dc.DrawRoundedRectangle(line, null, new Rect(0, y - half, Math.Max(2 * half, x), 2 * half), half, half);
            if (!known) return;
            dc.DrawEllipse(glow, null, new Point(x, y), r * 1.9, r * 1.9); dc.DrawEllipse(knob, null, new Point(x, y), r, r); dc.DrawEllipse(line, null, new Point(x, y), r - 2.3 * size, r - 2.3 * size);
            if (IsKeyboardFocused) dc.DrawEllipse(null, new Pen(knob, 1.5), new Point(x, y), r + 3, r + 3);
        }
        Geometry Hill(double to, double y, double waves, double speed, double shift, double high)
        {
            var g = new StreamGeometry(); const int N = 44;
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(0, y), true, true); var p = new Point[N];
                for (int i = 0; i < N; i++) { double t = (i + 1.0) / (N + 1), ends = Math.Pow(Math.Sin(Math.PI * t), .8), h = .5 + .5 * Math.Sin(waves * 2 * Math.PI * t + phase * speed + shift); p[i] = new Point(to * t, y - high * size * Hills * ends * h); }
                c.PolyLineTo(p, true, true); c.LineTo(new Point(to, y), true, false);
            }
            g.Freeze(); return g;
        }

        void Aim(MouseEventArgs e) { double r = 11 * size; drag = Math.Clamp((e.GetPosition(this).X - r) / Math.Max(1, ActualWidth - 2 * r), 0, 1); InvalidateVisual(); }
        public double Dragging => drag; // where the hand is, or below zero
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { if (!can || !known) return; Focus(); CaptureMouse(); Aim(e); e.Handled = true; }
        protected override void OnMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Aim(e); }
        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { if (!IsMouseCaptured) return; Go(drag); ReleaseMouseCapture(); e.Handled = true; }
        protected override void OnLostMouseCapture(MouseEventArgs e) { drag = -1; InvalidateVisual(); }
        void Go(double to) { Position = to; Sought?.Invoke(to); InvalidateVisual(); }
        public Func<double> Five = () => .02; // five seconds as a part of the whole
        protected override void OnKeyDown(KeyEventArgs e) { int by = e.Key is Key.Right or Key.Up ? 1 : e.Key is Key.Left or Key.Down ? -1 : 0; if (by == 0 || !can || !known) return; Go(Math.Clamp(Position + by * Five(), 0, 1)); e.Handled = true; }

        protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);
        sealed class Peer : FrameworkElementAutomationPeer, IRangeValueProvider
        {
            readonly WaveSeek o; public Peer(WaveSeek o) : base(o) { this.o = o; }
            protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;
            public override object GetPattern(PatternInterface p) => p == PatternInterface.RangeValue ? this : base.GetPattern(p);
            public bool IsReadOnly => !o.can; public double LargeChange => 10; public double SmallChange => 1; public double Maximum => 100; public double Minimum => 0; public double Value => o.Position * 100; public void SetValue(double v) => o.Go(Math.Clamp(v / 100, 0, 1));
        }
    }

    // One line of text that wanders past when it doesn't fit, and fades at both ends while it does.
    sealed class Marquee : FrameworkElement
    {
        readonly double size; readonly bool centred; FormattedText text; string words = ""; double moved, wait = 2.5; const double Gap = 46;
        public Marquee(double size, bool centred = false) { this.size = size; this.centred = centred; Height = Math.Ceiling(size * 1.42); }
        public string Text { get => words; set { if (words == value) return; words = value ?? ""; text = null; moved = 0; wait = 2.5; AutomationProperties.SetName(this, words); InvalidateVisual(); } }
        FormattedText Laid => text ??= new FormattedText(words, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, Brushes.White, 1);
        public bool Moves => ActualWidth > 0 && Laid.WidthIncludingTrailingWhitespace > ActualWidth + 1;

        public void Step(double seconds)
        {
            if (!Moves) return;
            if (wait > 0) { wait -= seconds; return; }
            moved += seconds * 30; if (moved >= Laid.WidthIncludingTrailingWhitespace + Gap) { moved = 0; wait = 2.5; } InvalidateVisual();
        }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight; if (w <= 0 || words.Length == 0) return; var t = Laid; double y = (h - t.Height) / 2, all = t.WidthIncludingTrailingWhitespace;
            if (!Moves) { dc.DrawText(t, new Point(centred ? (w - all) / 2 : 0, y)); return; }
            double fade = Math.Min(.12, 18 / w); var mask = new LinearGradientBrush { EndPoint = new Point(w, 0), MappingMode = BrushMappingMode.Absolute };
            mask.GradientStops.Add(new GradientStop(moved > 0 ? Colors.Transparent : Colors.White, 0)); mask.GradientStops.Add(new GradientStop(Colors.White, fade)); mask.GradientStops.Add(new GradientStop(Colors.White, 1 - fade)); mask.GradientStops.Add(new GradientStop(Colors.Transparent, 1)); mask.Freeze();
            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h))); dc.PushOpacityMask(mask); dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            dc.DrawText(t, new Point(-moved, y)); dc.DrawText(t, new Point(-moved + all + Gap, y)); dc.Pop(); dc.Pop();
        }
    }
}
