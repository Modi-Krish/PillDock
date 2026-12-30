using System;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;
using WColor = Windows.UI.Color;

namespace PillDock.Glass
{
    class GlassLook
    {
        public double Transparency = 85;   // 0 solid .. 100 clear
        public double Blur = 30;           // 0 .. 100, on top of the blur Windows always applies
        public double Shadow = 60;         // 0 .. 100
        public bool Border = true;
        public bool Dark;
    }

    // The liquid-glass material. Bottom to top: soft shadow, live backdrop bent at the rim,
    // the same backdrop undistorted in the middle, a tint, then highlights and border.
    // Everything follows Visual.Size, so the width can animate freely on the GPU.
    sealed class GlassCapsule
    {
        const double ShadowRoom = 40; // DIPs kept free around the capsule for its shadow
        // How a curved rim shows the picture: the very edge mirrors it, then it is stretched outwards.
        static readonly (double inset, float bend)[] Rim = { (0, -1f), (2.2, 1.7f), (4.4, 1.3f) };
        // A panel is too tall to mirror; its edge only stretches a little.
        static readonly (double inset, float bend)[] PanelRim = { (0, 1.07f), (2.2, 1.045f), (4.4, 1.02f) };
        // A sheet is a whole window. Its edge isn't bent: Windows only renews the copy that takes when the glass itself changes, not when the window
        // moves over something else, and the edge would go on showing the old place.
        static readonly (double inset, float bend)[] SheetRim = { };
        const double ClearInset = 7, SheetEnd = 72;

        readonly Compositor c = GlassEngine.Compositor;
        readonly SpriteVisual backdrop, tint, shine, shadow;
        readonly CompositionSurfaceBrush[] bends = new CompositionSurfaceBrush[3];
        readonly CompositionRoundedRectangleGeometry[] shapes = new CompositionRoundedRectangleGeometry[5];
        readonly double[] insets = new double[5];
        readonly ContainerVisual[] holders = new ContainerVisual[5]; readonly Windows.UI.Composition.Visual[] cut = new Windows.UI.Composition.Visual[5];
        readonly CompositionColorBrush tintBrush;
        readonly CompositionEffectBrush glass;
        readonly (double inset, float bend)[] rim; double corner; readonly bool sheet;
        float height, blur; double scale;

        public ContainerVisual Visual { get; }
        public float Height => height; public double Own { get; private set; } public double Clear { get; private set; } // how bright its tint alone is and how much gets past it, 0 to 1
        // Above 0 the glass is a hill standing on the ground, or hanging from the ceiling, instead of a capsule: how wide each side is for its height. The sides
        // are part of its width.
        public double Slope; public bool Hangs; public float Side => (float)Math.Round(Slope * height); bool Hilly => Slope > 0;
        public SpriteVisual Shadow => shadow; // a sheet leaves it out, so that it can lie in a window of its own

        // Without a corner radius the ends are fully round.
        public GlassCapsule(double corner = 0, bool sheet = false)
        {
            this.corner = corner; this.sheet = sheet; rim = sheet ? SheetRim : corner > 0 ? PanelRim : Rim;
            Visual = c.CreateContainerVisual();
            shadow = Full(c.CreateSpriteVisual()); if (!sheet) Visual.Children.InsertAtTop(shadow);

            // Host backdrop = the live, blurred picture of whatever is behind the window.
            var graph = D2DEffect.Saturation("Vivid", D2DEffect.Blur("Blur", new CompositionEffectSourceParameter("behind"), 0), 1.5f);
            glass = c.CreateEffectFactory(graph, new[] { "Blur.BlurAmount" }).CreateBrush();
            glass.SetSourceParameter("behind", c.CreateHostBackdropBrush());
            backdrop = Full(c.CreateSpriteVisual()); backdrop.Brush = glass;

            // Windows can't bend the backdrop itself, but it can bend a live copy of our sprite.
            var copy = c.CreateVisualSurface(); copy.SourceVisual = backdrop;
            var follow = c.CreateExpressionAnimation("v.Size"); follow.SetReferenceParameter("v", Visual);
            copy.StartAnimation("SourceSize", follow);
            for (int i = 0; i < rim.Length; i++)
            {
                bends[i] = c.CreateSurfaceBrush(copy); bends[i].Stretch = CompositionStretch.Fill;
                var ring = Full(c.CreateSpriteVisual()); ring.Brush = bends[i];
                Visual.Children.InsertAtTop(Clip(ring, i, rim[i].inset));
            }
            var middle = Full(c.CreateContainerVisual()); middle.Children.InsertAtTop(backdrop);
            Visual.Children.InsertAtTop(Clip(middle, rim.Length, sheet ? 0 : ClearInset));

            tint = Full(c.CreateSpriteVisual()); tintBrush = c.CreateColorBrush(); tint.Brush = tintBrush;
            Visual.Children.InsertAtTop(Clip(tint, rim.Length + 1, 0));
            shine = Full(c.CreateSpriteVisual()); Visual.Children.InsertAtTop(shine);
        }

        static T Full<T>(T v) where T : Windows.UI.Composition.Visual { v.RelativeSizeAdjustment = Vector2.One; return v; }

        // Each layer lies in a holder of its own, because a hill takes two cuts.
        ContainerVisual Clip(Windows.UI.Composition.Visual v, int index, double inset)
        {
            insets[index] = inset; var holder = holders[index] = Full(c.CreateContainerVisual()); holder.Children.InsertAtTop(cut[index] = v);
            shapes[index] = c.CreateRoundedRectangleGeometry();
            v.Clip = c.CreateGeometricClip(shapes[index]); v.BorderMode = CompositionBorderMode.Soft; return holder;
        }

        // The left side stays where it is, the right side moves along with the width.
        const int Reach = 8192; bool hill;
        void CutHill(int i, float inset)
        {
            holders[i].Clip = c.CreateGeometricClip(c.CreatePathGeometry(Glass.Slope.Half(Side, height, inset, false, Hangs, Reach))); holders[i].BorderMode = CompositionBorderMode.Soft;
            var right = c.CreateGeometricClip(c.CreatePathGeometry(Glass.Slope.Half(Side, height, inset, true, Hangs, Reach))); var e = c.CreateExpressionAnimation("Vector2(v.Size.X, 0)"); e.SetReferenceParameter("v", Visual); right.StartAnimation("Offset", e); cut[i].Clip = right;
        }

        public void Apply(double heightPx, double dpiScale, GlassLook look)
        {
            height = (float)heightPx; scale = dpiScale;
            if (!sheet) Visual.Size = new Vector2(Visual.Size.X, height);
            for (int i = 0; i < shapes.Length; i++)
            {
                if (shapes[i] == null) continue;
                float inset = (float)(insets[i] * scale); if (Hilly) { bool bent = i < rim.Length; holders[i].IsVisible = !bent; if (!bent) CutHill(i, 0); continue; } // no bent edge: it stands in front of windows all day, and Windows renews such copies only when the glass itself changes
                if (hill) { holders[i].IsVisible = true; holders[i].Clip = null; cut[i].Clip = c.CreateGeometricClip(shapes[i]); }
                shapes[i].Offset = new Vector2(inset); shapes[i].CornerRadius = new Vector2(Math.Max(0, (corner > 0 ? (float)(corner * scale) : height / 2) - inset));
                var e = c.CreateExpressionAnimation("Vector2(Max(0, v.Size.X - inset * 2), Max(0, v.Size.Y - inset * 2))");
                e.SetReferenceParameter("v", Visual); e.SetScalarParameter("inset", inset);
                shapes[i].StartAnimation("Size", e);
            }
            hill = Hilly;
            for (int i = 0; i < rim.Length; i++)
            {
                bends[i].CenterPoint = new Vector2(corner > 0 ? Visual.Size.X / 2 : 0, height / 2); bends[i].Scale = new Vector2(corner > 0 ? rim[i].bend : 1, rim[i].bend);
            }
            Restyle(look);
        }

        // Only for a sheet: a new size costs nothing but this, because its light and border are drawn once and stretched in the middle.
        public void Resize(Vector2 size)
        {
            height = size.Y; Visual.Size = size;
        }
        public void Reshape(double newCorner, GlassLook look) { corner = Math.Max(.01, newCorner); Apply(height, scale, look); Resize(Visual.Size); }

        public void Restyle(GlassLook look)
        {
            blur = (float)(look.Blur * .3 * scale); glass.Properties.StopAnimation("Blur.BlurAmount"); glass.Properties.InsertScalar("Blur.BlurAmount", blur); Refresh();
            double solid = 1 - look.Transparency / 100;
            // Even fully clear glass keeps a trace of tint so icons and text stay readable.
            byte a = Backdrop.Dead ? (byte)242 : (byte)(255 * (look.Dark ? .20 + .72 * solid : .08 + .84 * solid));
            tintBrush.Color = look.Dark ? Backdrop.Dead ? WColor.FromArgb(a, 34, 36, 46) : WColor.FromArgb(a, 16, 18, 24) : WColor.FromArgb(a, 248, 250, 255); Own = a / 255.0 * (look.Dark ? .07 : .98); Clear = 1 - a / 255.0;
            DrawChrome(look);
        }

        // Windows may leave the bent copy of a new window empty until its source changes. Letting the glass
        // settle into focus while it appears redraws the source for a moment, which fills the rim every time.
        // A hill has no such copies, and there it would only keep the graphics card busy.
        public void Refresh(int ms = 500)
        {
            if (Hilly || rim.Length == 0) return;
            var a = c.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(0, blur + 1); a.InsertKeyFrame(1, blur);
            a.Duration = TimeSpan.FromMilliseconds(ms); glass.Properties.StartAnimation("Blur.BlurAmount", a);
        }

        // The capsule ends are drawn once at exact pixels; only the straight middle stretches. Until new pictures are ready the ones before do, stretched to
        // the new size, so nothing waits for them.
        bool late; GlassLook lastLook; volatile int drawing; string drawn;
        void DrawChrome(GlassLook look)
        {
            if (!GlassEngine.CanDraw)
            {
                lastLook = look; if (late) return; late = true; shine.Opacity = 0; shadow.Opacity = 0;
                GlassEngine.NowCanDraw += () => { DrawChrome(lastLook); Motion.Fade(shine, 1, 350); Motion.Fade(shadow, 1, 350); }; return;
            }
            // Exactly what is there already needs no drawing. A new graphics device begins with empty pictures.
            string what = $"{height} {corner} {Side} {Hangs} {scale} {look.Dark} {look.Border} {look.Shadow} {GlassEngine.Turn}"; if (what == drawn) return; drawn = what; int mine = ++drawing;
            look = new GlassLook { Dark = look.Dark, Border = look.Border, Shadow = look.Shadow }; // the one given may change meanwhile
            bool hilly = Hilly, hangs = Hangs; double h = sheet ? 2 * SheetEnd + 8 : height / scale, r = hilly ? Side / scale : corner > 0 ? corner : h / 2, px = 1 / scale, room = Math.Round(ShadowRoom * scale) / scale, w = Math.Round((2 * r + 8) * scale) / scale;
            double end = Math.Min(1, 64 / h); // light falls off over the same distance on tall glass
            Geometry Shape(double inset) => hilly ? Glass.Slope.Hill(room, room, w, h, r, inset, true, hangs) : new RectangleGeometry(new Rect(room + inset, room + inset, w - 2 * inset, h - 2 * inset), Math.Max(0, r - inset), Math.Max(0, r - inset));
            Brush Tone(byte shade, double o) => new SolidColorBrush(Color.FromArgb((byte)(255 * o), shade, shade, shade));
            Brush White(Point from, Point to, params (double at, double o)[] stops)
            {
                var g = new LinearGradientBrush { StartPoint = from, EndPoint = to };
                foreach (var (at, o) in stops) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * o), 255, 255, 255), at));
                return g;
            }
            // Along a hill the edge comes out of the ground: nothing at the very foot, all of it at the top.
            Brush Rising(byte shade, double o)
            {
                var g = new LinearGradientBrush { StartPoint = new Point(room, 0), EndPoint = new Point(room + w, 0), MappingMode = BrushMappingMode.Absolute };
                foreach (var (at, k) in new[] { (0, 0d), (.42 * r, .7), (r, 1), (w - r, 1), (w - .42 * r, .7), (w, 0) }) g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * o * k), shade, shade, shade), at / w));
                return g;
            }
            Point top = new Point(0, 0), bottom = new Point(0, 1), across = new Point(1, 1);
            int pw = (int)Math.Round((w + 2 * room) * scale), ph = (int)Math.Round((h + 2 * room) * scale);

            System.Windows.Media.Visual Dim()
            {
                var shade = new Layers(); double s = look.Shadow / 100;
                if (s > 0)
                {
                    if (hilly) shade.Add(dc => dc.DrawGeometry(Tone(0, .40 * s), null, Shape(2)), 16, 2); // it stands on the ground, so there is no light below it
                    else shade.Add(dc => dc.DrawGeometry(Tone(0, .46 * s), null, Shape(2)), 30, 9);
                    shade.Add(dc => dc.DrawGeometry(Tone(0, .28 * s), null, Shape(.5)), 7, 2);
                }
                // Only outside the glass, so the shadow never dirties the backdrop.
                shade.Clip = Geometry.Combine(new RectangleGeometry(new Rect(0, 0, w + 2 * room, h + 2 * room)), Shape(px * .5), GeometryCombineMode.Exclude, null, .001, ToleranceType.Absolute); return shade;
            }
            System.Windows.Media.Visual Bright()
            {
                double lift = look.Dark ? .55 : 1; var light = new Layers { Clip = Shape(0) };
                if (hilly)
                {
                    Pen Line(byte tone, double o, double wide) => new Pen(Rising(tone, o), wide); Geometry Edge(double inset) => Glass.Slope.Hill(room, room, w, h, r, inset, false, hangs);
                    light.Add(dc => dc.DrawGeometry(White(hangs ? bottom : top, hangs ? top : bottom, (0, .30 * lift), (.30 * end, .10 * lift), (.65 * end, .02), (1, .03)), null, Shape(0)));
                    light.Add(dc => dc.DrawGeometry(null, Line(255, .42 * lift, 3), Edge(1.2)), 6);
                    if (look.Border) light.Add(dc => { dc.DrawGeometry(null, Line(0, look.Dark ? .34 : .30, px), Edge(px * .5)); dc.DrawGeometry(null, Line(255, look.Dark ? .66 : .95, px * 1.1), Edge(px * (look.Dark ? 1.05 : 1.6))); });
                    return light;
                }
                // Light through the body: bright shoulder, clear belly, faint bounce from below.
                light.Add(dc => dc.DrawGeometry(White(top, bottom, (0, .30 * lift), (.25 * end, .10 * lift), (.55 * end, 0), (1 - .18 * end, .02), (1, .15 * lift)), null, Shape(0)));
                // Inner glow hugging the rim.
                light.Add(dc => dc.DrawGeometry(null, new Pen(Tone(255, .34 * lift), 3), Shape(1.2)), 6);
                // Specular streaks where the light source catches the upper left and leaves at the lower right.
                light.Add(dc => dc.DrawGeometry(null, new Pen(White(top, across, (0, .9 * lift), (.34, .30 * lift), (.5, 0), (.68, .10 * lift), (1, .7 * lift)), 1.3), Shape(2)), 1.4);
                if (look.Border)
                    light.Add(dc =>
                    {
                        dc.DrawGeometry(null, new Pen(Tone(0, look.Dark ? .34 : .12), px), Shape(px * .5));
                        dc.DrawGeometry(null, new Pen(White(top, across, (0, .95), (.30, .62), (.5, .26), (.72, .36), (1, .80)), px * 1.1), Shape(px * 1.05));
                    });
                return light;
            }
            GlassEngine.Upload(new Func<System.Windows.Media.Visual>[] { Dim, Bright }, pw, ph, scale, () => mine == drawing, both => { Place(shadow, both[0]); Place(shine, both[1]); });

            void Place(SpriteVisual v, CompositionSurfaceBrush picture)
            {
                var grid = c.CreateNineGridBrush(); grid.Source = picture;
                float side = (float)Math.Round((room + r + 2) * scale), roomPx = (float)Math.Round(room * scale);
                grid.LeftInset = side; grid.RightInset = side;
                if (corner > 0) { float end = sheet ? (float)Math.Round((room + SheetEnd) * scale) : side; grid.TopInset = end; grid.BottomInset = end; }
                var old = v.Brush; v.Brush = grid; GlassEngine.Free(old);
                v.Offset = new Vector3(-roomPx, -roomPx, 0); v.Size = new Vector2(2 * roomPx, 2 * roomPx);
            }
        }

        // For glass that goes while its window stays. A picture that is still being drawn for it is thrown away.
        public void Drop() { drawing++; foreach (var v in new[] { shine, shadow }) { var old = v.Brush; v.Brush = null; GlassEngine.Free(old); } }

        // A stack of drawings, each optionally blurred and dropped down a little.
        sealed class Layers : System.Windows.Media.ContainerVisual
        {
            public void Add(Action<DrawingContext> draw, double blur = 0, double down = 0)
            {
                var v = new DrawingVisual { Offset = new System.Windows.Vector(0, down) };
                if (blur > 0) v.Effect = new BlurEffect { Radius = blur, KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Quality };
                using (var dc = v.RenderOpen()) draw(dc);
                Children.Add(v);
            }
        }
    }
}
