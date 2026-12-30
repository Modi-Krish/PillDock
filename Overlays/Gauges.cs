using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PillDock.Overlays
{
    // A ring that fills up to its value, which glides there.
    sealed class Ring : FrameworkElement
    {
        static readonly DependencyProperty AtProperty = DependencyProperty.Register("At", typeof(double), typeof(Ring), new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));
        public double Thick = 11; public Color? Tint; double value;
        public double Value { get => value; set { if (Math.Abs(value - this.value) < .002) return; this.value = value; BeginAnimation(AtProperty, new DoubleAnimation(value, TimeSpan.FromMilliseconds(650 / Glass.Motion.Speed)) { EasingFunction = new CubicEase() }); } }
        protected override void OnRender(DrawingContext dc)
        {
            double r = Math.Min(ActualWidth, ActualHeight) / 2 - Thick / 2, at = Math.Clamp((double)GetValue(AtProperty), 0, 1); if (r <= 0) return; var c = new Point(ActualWidth / 2, ActualHeight / 2);
            dc.DrawEllipse(null, new Pen((Brush)TryFindResource("Track"), Thick), c, r, r); if (at < .004) return; var pen = new Pen(Tint is Color t ? new SolidColorBrush(t) : (Brush)TryFindResource("Accent"), Thick) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            if (at > .999) { dc.DrawEllipse(null, pen, c, r, r); return; } double a = at * 2 * Math.PI; var g = new StreamGeometry(); using (var s = g.Open()) { s.BeginFigure(new Point(c.X, c.Y - r), false, false); s.ArcTo(new Point(c.X + r * Math.Sin(a), c.Y - r * Math.Cos(a)), new Size(r, r), 0, a > Math.PI, SweepDirection.Clockwise, true, false); } dc.DrawGeometry(null, pen, g);
        }
    }

    // The last minute as a line. With "Top" at 0 it is as tall as its highest point.
    sealed class Curve : FrameworkElement
    {
        const int Points = 60; readonly List<double> one = new List<double>(), two = new List<double>(); public double Top = 1;
        public void Add(double a, double? b = null) { Push(one, a); if (b is double x) Push(two, x); InvalidateVisual(); static void Push(List<double> l, double v) { l.Add(v); if (l.Count > Points) l.RemoveAt(0); } }
        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight - 2, top = Top > 0 ? Top : Math.Max(20000, one.Concat(two).DefaultIfEmpty(0).Max() * 1.15); if (w < 4 || h < 4) return; var accent = ((SolidColorBrush)TryFindResource("Accent")).Color; Line(two, (Brush)TryFindResource("Quiet"), false); Line(one, new SolidColorBrush(accent), true);
            void Line(List<double> l, Brush ink, bool fill)
            {
                if (l.Count < 2) return; Point At(int i) => new Point(w - (l.Count - 1 - i) * w / (Points - 1), 1 + h * (1 - Math.Clamp(l[i] / top, 0, 1))); var line = new StreamGeometry(); var below = new StreamGeometry();
                using (var a = line.Open()) using (var b = below.Open()) { var p = At(0); a.BeginFigure(p, false, false); b.BeginFigure(new Point(p.X, h + 2), true, true); b.LineTo(p, false, false); for (int i = 1; i < l.Count; i++) { var q = At(i); var m = (p.X + q.X) / 2; foreach (var g in new[] { a, b }) g.BezierTo(new Point(m, p.Y), new Point(m, q.Y), q, true, true); p = q; } b.LineTo(new Point(p.X, h + 2), false, false); }
                if (fill) dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(90, accent.R, accent.G, accent.B), Color.FromArgb(4, accent.R, accent.G, accent.B), 90), null, below); dc.DrawGeometry(null, new Pen(ink, fill ? 1.8 : 1.2) { LineJoin = PenLineJoin.Round }, line);
            }
        }
    }

    // A thin bar for how full something is.
    sealed class Fill : FrameworkElement
    {
        double part; bool tight; public void Report(double part, bool tight = false) { if (part == this.part && tight == this.tight) return; this.part = part; this.tight = tight; InvalidateVisual(); }
        public Fill() { Height = 6; }
        protected override void OnRender(DrawingContext dc) { double r = ActualHeight / 2; dc.DrawRoundedRectangle((Brush)TryFindResource("Track"), null, new Rect(RenderSize), r, r); if (part > 0) dc.DrawRoundedRectangle(tight ? new SolidColorBrush(Color.FromRgb(255, 105, 92)) : (Brush)TryFindResource("Accent"), null, new Rect(0, 0, Math.Max(ActualHeight, ActualWidth * Math.Min(1, part)), ActualHeight), r, r); }
    }
}
