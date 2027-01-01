using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // The bottom dock: Start, Search, pinned apps, then other open apps. As a row of pills there are others on both sides of it.
    sealed class DockOverlay : BottomOverlay
    {
        enum Kind { Start, Search, App, Divider }

        sealed class Tile
        {
            public Kind Kind; public string Key, Name; public Pin Pin; public OpenApp App;
            public ContainerVisual Slot; public SpriteVisual Icon, Glow, Dot, Bar;
            public float Width, Center;           // at rest, from the left end of the pill
            public string DrawnIcon; public int Mark = -1; public float Rest = float.NaN, Size = 1;
        }

        const double Zoomed = 1.6, HoverZoom = 1.14, Reach = 2.6; // Reach: how many icons away the wave ends
        readonly AppTracker apps; readonly Action openSettings;
        readonly SpriteVisual label;
        List<Tile> tiles = new List<Tile>();
        Tile hot; bool pressed;
        float icon, height, contentWidth, endRoom; double cursor = double.NaN, last;
        readonly CompositionPropertySet wave; readonly Stopwatch left = Stopwatch.StartNew();
        CompositionBrush glow; readonly CompositionBrush[] dots = new CompositionBrush[4], bars = new CompositionBrush[4], alertBars = new CompositionBrush[4]; // by number of windows, 1 to 3
        const double MarkWide = 48;
        // A hill stands on the bottom edge itself, and its sides reach out beyond the icons.
        bool Hilly => S.DockHill && !S.DockRow; double Under => Hilly ? 0 : S.DockMargin; double Drawn => Math.Min(S.DockIcon, S.DockTall - 14);
        float Foot => Hilly ? Glass.Side - Px((S.DockTall - Drawn) / 2 + 1) : 0; // the flat top begins just before the first icon
        Islands row; readonly SystemInfo info; readonly Clips clips; readonly Action fullScreen; readonly ContainerVisual beside; internal Islands Row => row;
        // The pictures of open windows: they come after a short rest on an icon, and wait a moment before they go.
        WindowPeek peek; readonly System.Windows.Threading.DispatcherTimer rest = new System.Windows.Threading.DispatcherTimer(), away = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(260) }; Tile hushed; // no pictures again right after a click
        internal WindowPeek Peek => peek;
        public override void Tidy() { base.Tidy(); if (peek != null && !peek.IsOpen) { peek.Dispose(); peek = null; } if (hot == null) Forget(); }


        public DockOverlay(Settings s, Display d, MenuHost menus, AppTracker apps, Action openSettings, SystemInfo info = null, Clips clips = null, Action fullScreen = null) : base("PillDock dock", s, d, menus)
        {
            this.apps = apps; this.openSettings = openSettings; this.info = info; this.clips = clips; this.fullScreen = fullScreen; beside = C.CreateContainerVisual(); beside.RelativeSizeAdjustment = Vector2.One; Stage.Children.InsertAtBottom(beside);
            wave = C.CreatePropertySet(); foreach (var name in new[] { "Cursor", "Lag", "Amount", "Reach", "More", "Room", "Left", "Width" }) wave.InsertScalar(name, 0);
            label = C.CreateSpriteVisual(); label.Opacity = 0;
            rest.Tick += (a, b) => { rest.Stop(); OpenPeek(); }; away.Tick += (a, b) => { away.Stop(); peek?.Close(); }; Hide.Changed += on => { if (!on) { rest.Stop(); peek?.Close(); } row?.Show(on); };
            apps.Changed += AppsChanged; Apply();
        }
        public override void Dispose() { apps.Changed -= AppsChanged; rest.Stop(); away.Stop(); peek?.Dispose(); row?.Dispose(); base.Dispose(); }

        void AppsChanged()
        {
            Arrange(Hide.Shown ? 320 : 0); if (peek?.IsOpen != true) return;
            var a = apps.Apps.FirstOrDefault(x => x.Key == peek.Key); if (a == null) peek.Close(); else peek.Update(a);
        }

        // ---- pictures of open windows

        void WantPeek()
        {
            rest.Stop(); if (hushed != hot) hushed = null;
            if (hot?.App == null || !S.Previews || PanelOpen || hushed != null) return;
            if (peek?.IsOpen == true && peek.Key == hot.App.Key) return;
            rest.Interval = TimeSpan.FromMilliseconds(peek?.IsOpen == true ? 110 : 330); rest.Start(); // quicker from one app to the next, but not while just crossing over
        }
        void OpenPeek()
        {
            if (hot?.App == null || !Hide.Shown || PanelOpen) return; apps.Refresh(); if (hot?.App == null) return;
            if (peek == null) { peek = new WindowPeek(); peek.Closed += () => { if (!Gone) ShowLabel(); }; } away.Stop();
            var look = new GlassLook { Transparency = S.Transparency * .72, Blur = Math.Max(S.Blur, 40), Shadow = S.Shadow, Border = S.Border, Dark = Look.Dark };
            peek.Show(hot.App, PillOnScreen.Left + (int)hot.Center, PillOnScreen.Top - (int)Above(10), Display, look); ShowLabel();
        }
        // Clear of icons that grow out of the dock.
        float Above(double gap) => Math.Max(Px(gap), S.Magnify ? (float)(icon * Zoomed + (height - icon) / 2 - height) + Px(6) : 0);
        protected override void Passing(POINT p)
        {
            if (peek?.IsOpen != true) return;
            bool inside = peek.PointerMoved(p); var a = peek.Area; var path = new RECT(a.Left, a.Top - (int)Px(6), a.Right, PillOnScreen.Top + (int)Px(4)); // the way up from the icon
            if (inside || path.Contains(p) || hot?.App != null && hot.App.Key == peek.Key) away.Stop(); else if (!away.IsEnabled) away.Start();
        }

        // ---- layout

        protected override void Layout()
        {
            // Full display width, with room above for magnified icons, the name label and the shadow.
            int room = (int)Px(S.DockIcon * (Zoomed - 1) + 78), h = (int)Px(S.DockTall) + (int)Px(Under) + room;
            var b = Display.Bounds; Window.SetBounds(b.Left, b.Bottom - h, b.Width, h);
            height = Px(S.DockTall); Pill.Top = room; Pill.Bottom = room + (int)height;
            bool pills = S.DockRow && info != null; if (pills && row == null) { row = new Islands(S, info, beside, wave, Formula, Start0, End0, Reached); row.Changed += RowChanged; row.Show(Hide.Shown); } else if (!pills && row != null) { row.Dispose(); row = null; }
            foreach (var t in tiles) Remove(t, false);
            tiles.Clear(); hot = null; hushed = null; rest?.Stop(); peek?.Close(); pressed = false; cursor = double.NaN; Motion.To(wave, "Amount", 0, 0); label.StopAnimation("Offset"); Motion.Fade(label, 0, 1); label.Parent?.Children.Remove(label);
        }

        // Icons look the same on light and dark glass, so those that are there stay; everything else is drawn anew.
        protected override void Repaint()
        {
            Glass.Slope = Hilly ? S.DockSlope / 100 : 0; Glass.Apply(height, Scale, Look); BindGlass(); Forget(); row?.Repaint(Scale, height, Pill.Top, Look);
            var before = dots.Concat(bars).Concat(alertBars).Append(glow).ToList(); foreach (var t in tiles) t.Mark = -1;
            glow = Soft(48, Colors.White, .85); DrawMarks(); Arrange(0); before.ForEach(GlassEngine.Free);
            if (label.Parent == null) Content.Children.InsertAtTop(label); if (hot != null) ShowLabel();
        }

        void DrawMarks()
        {
            var accent = new global::Windows.UI.ViewManagement.UISettings().GetColorValue(Look.Dark ? global::Windows.UI.ViewManagement.UIColorType.AccentLight2 : global::Windows.UI.ViewManagement.UIColorType.Accent);
            // One dot for each open window, three at most. The app in front has a bar, and dots beside it for its other windows.
            var plain = Look.Dark ? Color.FromArgb(215, 255, 255, 255) : Color.FromArgb(170, 20, 22, 28);
            for (int n = 1; n <= 3; n++) { dots[n] = Mark(4, plain, 0, n - 1, plain); bars[n] = Mark(16, Color.FromRgb(accent.R, accent.G, accent.B), .9, n - 1, plain); alertBars[n] = Mark(16, Color.FromRgb(255, 149, 0), 1, n - 1, plain); }

            // A tiny capsule, with an optional halo, and up to two dots after it.
            CompositionBrush Mark(double w, Color color, double halo, int more, Color other) => GlassEngine.Upload(Halo(w, color, halo, more, other), (int)Px(MarkWide), (int)Px(16), Scale);
            static System.Windows.Media.Visual Halo(double w, Color color, double halo, int more, Color other)
            {
                var root = new System.Windows.Media.ContainerVisual(); var fill = new SolidColorBrush(color);
                double all = w + more * 7, at = (MarkWide - all) / 2; var shape = new Rect(at, 6, w, 4);
                if (halo > 0)
                {
                    var g = new DrawingVisual { Opacity = halo, Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 7 } };
                    using (var dc = g.RenderOpen()) dc.DrawRoundedRectangle(fill, null, shape, 2, 2);
                    root.Children.Add(g);
                }
                var core = new DrawingVisual(); using (var dc = core.RenderOpen()) { dc.DrawRoundedRectangle(fill, null, shape, 2, 2); for (int i = 0; i < more; i++) dc.DrawEllipse(new SolidColorBrush(other), null, new Point(at + w + 5 + i * 7, 8), 2, 2); }
                root.Children.Add(core); return root;
            }
        }

        CompositionBrush Soft(double size, Color color, double strength) => GlassEngine.Draw((int)Px(size), (int)Px(size), Scale, dc =>
        {
            var g = new RadialGradientBrush();
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(255 * strength), color.R, color.G, color.B), 0));
            g.GradientStops.Add(new GradientStop(Color.FromArgb((byte)(90 * strength), color.R, color.G, color.B), .5));
            g.GradientStops.Add(new GradientStop(Color.FromArgb(0, color.R, color.G, color.B), 1));
            dc.DrawRectangle(g, null, new Rect(0, 0, size, size));
        });

        static bool Matches(Pin p, OpenApp a) =>
            (p.Aumid != null && string.Equals(p.Aumid, a.Aumid, StringComparison.OrdinalIgnoreCase)) ||
            (p.Path != null && a.Exe != null && string.Equals(Path.GetFileName(p.Path), Path.GetFileName(a.Exe), StringComparison.OrdinalIgnoreCase));

        // Brings the tiles in line with pins and open apps, gliding everything to its new place.
        void Arrange(double ms)
        {
            var want = new List<Tile> { Want(Kind.Start, "start", "Start") };
            if (S.ShowSearch) want.Add(Want(Kind.Search, "search", "Search"));
            var open = apps.Apps.ToList();
            foreach (var p in S.Pins)
            {
                var running = open.FirstOrDefault(a => Matches(p, a)); if (running != null) open.Remove(running);
                var t = Want(Kind.App, "app:" + (p.Aumid ?? Path.GetFileName(p.Path)).ToLowerInvariant(), p.Name); t.Pin = p; t.App = running; want.Add(t);
            }
            if (open.Count > 0) want.Add(Want(Kind.Divider, "divider", null));
            foreach (var a in open) { var t = Want(Kind.App, "app:" + a.Key.ToLowerInvariant(), a.Name); t.Pin = null; t.App = a; want.Add(t); }

            Tile Want(Kind kind, string key, string name)
            {
                var t = tiles.FirstOrDefault(x => x.Key == key) ?? new Tile { Kind = kind, Key = key };
                t.Name = name; return t;
            }
            foreach (var gone in tiles.Except(want).ToList()) { if (hot == gone) { hot = null; ShowLabel(); } Remove(gone, ms > 0); }
            tiles = want;

            // Size: gaps follow the icon, and the end padding equals the space above and below it.
            double unit = 1, size = Drawn, gap = Math.Max(8, size * .30), pad = (S.DockTall - size) / 2 + 2 - gap / 2;
            double Total(double k) => 2 * pad + tiles.Sum(t => t.Kind == Kind.Divider ? gap * k : (size + gap) * k);
            double available = Display.Bounds.Width / Scale - 48 - 2 * Math.Max(0, Foot) / Scale;
            var (leftSide, rightSide) = row?.Fit(Px(Total(1)), available * Scale) ?? (0, 0); available -= (leftSide + rightSide) / Scale;
            if (Total(1) > available) unit = (available - 2 * pad) / (Total(1) - 2 * pad);
            double spread = row != null ? 0 : Math.Max(0, Math.Min(S.DockWidth, available) - Total(unit)) / tiles.Count;
            icon = Px(size * unit);
            float x = Px(pad);
            foreach (var t in tiles)
            {
                t.Width = Px((t.Kind == Kind.Divider ? gap : size + gap) * unit + spread); t.Center = (float)Math.Floor(x + t.Width / 2); x += t.Width;
            }
            contentWidth = x + Px(pad);
            Pill.Left = (int)Math.Round((Window.Width - contentWidth - leftSide - rightSide) / 2 + leftSide); Pill.Right = Pill.Left + (int)contentWidth;

            // Large icons at either end push the glass out a little, so they clear its round corner.
            endRoom = S.Magnify && !Hilly ? Math.Max(0, height * .45f - Px((pad + gap / 2) * Zoomed)) : 0;
            wave.InsertScalar("Reach", (float)(Reach * Px((size + gap) * unit + spread))); wave.InsertScalar("More", (float)(Zoomed - 1)); wave.InsertScalar("Room", endRoom);
            foreach (var t in tiles) { bool isNew = t.Slot == null; if (isNew) Build(t, ms > 0); Paint(t); }
            Place(ms); row?.Place(ms);
        }

        void Build(Tile t, bool animate)
        {
            t.Slot = C.CreateContainerVisual();
            if (t.Kind != Kind.Divider)
            {
                t.Glow = C.CreateSpriteVisual(); t.Glow.Opacity = 0; t.Slot.Children.InsertAtTop(t.Glow);
                t.Dot = C.CreateSpriteVisual(); t.Dot.Opacity = 0; t.Slot.Children.InsertAtTop(t.Dot);
                t.Bar = C.CreateSpriteVisual(); t.Bar.Opacity = 0; t.Slot.Children.InsertAtTop(t.Bar);
            }
            t.Icon = C.CreateSpriteVisual(); t.Slot.Children.InsertAtTop(t.Icon);
            Content.Children.InsertAtBottom(t.Slot);
            var own = t.Slot.Properties; own.InsertScalar("Rest", t.Rest = t.Center); own.InsertScalar("Size", t.Size = animate ? .5f : 1);
            if (animate) { t.Slot.Opacity = 0; Motion.Fade(t.Slot, 1, 240); }
            t.Slot.StartAnimation("Offset", Formula($"Vector3(w.Left + t.Rest + {Push("t.Rest")}, 0, 0)", own));
            if (t.Kind == Kind.Divider) return;
            foreach (var v in new[] { t.Icon, t.Glow }) v.StartAnimation("Scale", Formula($"Vector3({IconScale}, {IconScale}, 1)", own));
            // The more an icon rises, the more shadow it casts on the glass and what is behind it.
            var shadow = C.CreateDropShadow(); shadow.SourcePolicy = CompositionDropShadowSourcePolicy.InheritFromVisualContent;
            shadow.Color = global::Windows.UI.Color.FromArgb(255, 0, 0, 0); shadow.BlurRadius = Px(9); shadow.Offset = new Vector3(0, Px(3), 0);
            shadow.StartAnimation("Opacity", Formula($"Clamp(({IconScale} - 1) * 0.75, 0, 0.42)", own)); t.Icon.Shadow = shadow;
        }

        void Remove(Tile t, bool animate)
        {
            if (t.Slot == null) return;
            var slot = t.Slot; var icon = t.Icon; void Drop() { if (Gone) return; slot.Parent?.Children.Remove(slot); if (t.Kind != Kind.Divider) GlassEngine.Free(icon.Brush); slot.Dispose(); }
            if (animate) Motion.WhenDone(() => { Motion.Fade(slot, 0, 180); Motion.To(slot.Properties, "Size", .5f, 200, Ease.In); }, Drop); else Drop();
        }


        void Paint(Tile t)
        {
            float top = Pill.Top + (float)Math.Round((height - icon) / 2);
            if (t.Kind == Kind.Divider)
            {
                float h = Px(S.DockTall * .42); t.Icon.Size = new Vector2(Math.Max(1, Px(1)), h);
                t.Icon.Offset = new Vector3(-(float)Math.Floor(t.Icon.Size.X / 2), Pill.Top + (float)Math.Round((height - h) / 2), 0);
                byte v = (byte)(Dark ? 255 : 0); Change(t.Icon, C.CreateColorBrush(global::Windows.UI.Color.FromArgb(56, v, v, v))); return;
            }
            t.Icon.Size = new Vector2(icon); t.Icon.Offset = new Vector3(-(float)Math.Round(icon / 2), top, 0); t.Icon.CenterPoint = new Vector3(icon / 2, icon, 0);
            float g = icon * 1.7f; t.Glow.Brush = glow; t.Glow.Size = new Vector2(g); t.Glow.Offset = new Vector3(-g / 2, top + icon / 2 - g / 2, 0); t.Glow.CenterPoint = new Vector3(g / 2, (g + icon) / 2, 0);

            // Indicators sit midway between the icon and the lower rim.
            float my = Pill.Top + height - (height - icon) / 4 - Px(8);
            foreach (var m in new[] { t.Dot, t.Bar }) { m.Size = new Vector2(Px(MarkWide), Px(16)); m.Offset = new Vector3(-(float)Math.Round(Px(MarkWide) / 2), (float)Math.Round(my), 0); m.CenterPoint = new Vector3(Px(MarkWide) / 2, Px(8), 0); }
            int mark = t.App == null ? 0 : t.App.Attention ? 3 : t.App.Active ? 2 : 1;
            int count = Math.Clamp(t.App?.Windows.Count ?? 1, 1, 3); t.Dot.Brush = dots[count]; t.Bar.Brush = (mark == 3 ? alertBars : bars)[count];
            if (mark != t.Mark)
            {
                t.Mark = mark; Motion.Fade(t.Dot, mark == 1 ? 1 : 0, 200);
                if (mark == 3) Motion.Pulse(t.Bar, .35f, 1, 1400, 6); else Motion.Fade(t.Bar, mark == 2 ? 1 : 0, 240);
                Motion.Zoom(t.Bar, mark >= 2 ? 1 : .3f, 280);
            }

            string source = t.Kind == Kind.App ? IconSource(t) : t.Key; string stamp = $"{source}|{icon}|{(t.Kind == Kind.Search ? Dark : false)}";
            if (t.DrawnIcon == stamp) return;
            t.DrawnIcon = stamp;
            // Drawn larger than shown, so icons stay sharp while magnified.
            int px = (int)Math.Ceiling(icon * (S.Magnify ? Zoomed : HoverZoom)); double k = px / (double)icon * Scale, side = icon / Scale;
            if (t.Kind == Kind.Start) Change(t.Icon, GlassEngine.Draw(px, px, k, dc => DrawStart(dc, side)));
            else if (t.Kind == Kind.Search) Change(t.Icon, GlassEngine.Draw(px, px, k, dc => DrawSearch(dc, side, Dark)));
            else Icons.Get(source, image =>
            {
                if (Gone || t.DrawnIcon != stamp || !tiles.Contains(t)) return;
                Change(t.Icon, GlassEngine.Draw(px, px, k, dc => { if (image != null) dc.DrawImage(image, new Rect(side * .02, side * .02, side * .96, side * .96)); else DrawFallback(dc, side, t.Name); }));
            });
        }

        static string IconSource(Tile t) => t.Pin == null ? t.App.IconSource : t.App?.Aumid != null ? t.App.IconSource : Installed(t.Pin) ? @"shell:AppsFolder\" + t.Pin.Aumid : t.Pin.Path;
        static readonly Dictionary<string, bool> installed = new Dictionary<string, bool>();
        static bool Installed(Pin p)
        {
            if (p.Aumid == null) return false;
            if (!installed.TryGetValue(p.Aumid, out bool yes)) installed[p.Aumid] = yes = Icons.DisplayName(@"shell:AppsFolder\" + p.Aumid) != null;
            return yes;
        }

        static void DrawStart(DrawingContext dc, double s)
        {
            double pane = s * .385, gap = s * .05, o = (s - 2 * pane - gap) / 2;
            var fill = new LinearGradientBrush(Color.FromRgb(108, 210, 255), Color.FromRgb(0, 103, 210), 45) { MappingMode = BrushMappingMode.Absolute, StartPoint = new Point(o, o), EndPoint = new Point(s - o, s - o) };
            foreach (var (x, y) in new[] { (0, 0), (1, 0), (0, 1), (1, 1) }) dc.DrawRoundedRectangle(fill, null, new Rect(o + x * (pane + gap), o + y * (pane + gap), pane, pane), s * .035, s * .035);
        }
        static void DrawSearch(DrawingContext dc, double s, bool dark)
        {
            var pen = new Pen(Ink(dark, .92), s * .085) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawEllipse(null, pen, new Point(s * .44, s * .44), s * .235, s * .235);
            dc.DrawLine(pen, new Point(s * .615, s * .615), new Point(s * .80, s * .80));
        }
        static void DrawFallback(DrawingContext dc, double s, string name)
        {
            dc.DrawRoundedRectangle(new LinearGradientBrush(Color.FromRgb(120, 130, 150), Color.FromRgb(78, 86, 104), 90), null, new Rect(s * .06, s * .06, s * .88, s * .88), s * .2, s * .2);
            var text = Text((name ?? "?").Substring(0, 1).ToUpperInvariant(), s * .46, Brushes.White); dc.DrawText(text, new Point((s - text.Width) / 2, (s - text.Height) / 2));
        }
        static FormattedText Text(string s, double size, Brush ink) => new FormattedText(s, System.Globalization.CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal), size, ink, 1);

        // ---- magnification and hover

        // The wave is one smooth curve around the cursor. How far a point moves is the area under that curve between
        // it and the cursor, so whatever is under the cursor stays there and icons, gaps and glass always agree.
        // The compositor works all of this out itself for every frame; the app only tells it where the cursor is.
        static string Span(string x) => $"Clamp(({x} - w.Cursor - w.Lag) / w.Reach, -1, 1)";
        static string Swell(string x) => $"(w.Amount * Square(Cos(1.5707963 * {Span(x)})))";
        static string Push(string x) => $"(w.Amount * w.More * w.Reach * ({Span(x)} / 2 + Sin(3.1415927 * {Span(x)}) / 6.2831853))";
        static readonly string IconScale = $"(t.Size * (1 + w.More * {Swell("t.Rest")}))";

        ExpressionAnimation Formula(string text, CompositionPropertySet tile = null)
        {
            var e = C.CreateExpressionAnimation(text); e.SetReferenceParameter("w", wave); if (tile != null) e.SetReferenceParameter("t", tile); return e;
        }

        static readonly string Start0 = $"({Push("0")} - w.Room * {Swell("0")})", End0 = $"({Push("w.Width")} + w.Room * {Swell("w.Width")})"; // how far the wave pushes both ends of the glass
        void BindGlass()
        {
            string start = Start0, end = End0; var at = Formula($"Vector3(w.Left + {start} - foot, top, 0)"); at.SetScalarParameter("top", Pill.Top); at.SetScalarParameter("foot", Foot); Glass.Visual.StartAnimation("Offset", at);
            var size = Formula($"Vector2(w.Width + {end} - {start} + 2 * foot, height)"); size.SetScalarParameter("height", height); size.SetScalarParameter("foot", Foot); Glass.Visual.StartAnimation("Size", size);
        }

        // Moves tiles and glass to where they rest; the wave rides on top.
        void Place(double ms)
        {
            foreach (var t in tiles)
            {
                if (t.Rest != t.Center) Motion.To(t.Slot.Properties, "Rest", t.Rest = t.Center, ms);
                Resize(t, 320);
            }
            Motion.To(wave, "Left", Pill.Left, ms); Motion.To(wave, "Width", contentWidth, ms);
        }

        void Resize(Tile t, double ms)
        {
            if (t.Kind == Kind.Divider) return;
            float size = (float)((t == hot && !S.Magnify ? HoverZoom : 1) * (t == hot && pressed ? .92 : 1));
            if (t.Size != size) Motion.To(t.Slot.Properties, "Size", t.Size = size, ms);
        }

        protected override void Hover(POINT? at)
        {
            if (row != null) { var part = at is POINT q ? row.At(q.X, Pill.Left, Pill.Right) : null; if (part != null) at = null; if (row.Aim(part)) { if (part != null && hot == null) ShowLabel(); else if (part == null && hot == null) Motion.Fade(label, 0, 120); } }
            double x = at is POINT p ? Math.Clamp(p.X - Pill.Left, 0, contentWidth) : double.NaN;
            if (x.Equals(cursor)) return;
            bool entering = double.IsNaN(cursor); cursor = x;
            if (S.Magnify)
            {
                if (double.IsNaN(x)) { Motion.To(wave, "Amount", 0, 260, Ease.Soft); left.Restart(); }
                else if (!entering) Follow();
                else
                {
                    // Coming back while the last wave is still settling: glide over from there instead of jumping.
                    double lag = left.ElapsedMilliseconds < 300 / Motion.Speed ? last - x : 0;
                    Follow(); Motion.To(wave, "Lag", (float)lag, 0); if (lag != 0) Motion.To(wave, "Lag", 0, 220);
                    Motion.To(wave, "Amount", 1, 280);
                }
            }
            Tile next = null; if (!double.IsNaN(x)) foreach (var t in tiles) if (t.Kind != Kind.Divider && (next == null || Math.Abs(t.Center - x) < Math.Abs(next.Center - x))) next = t;
            if (next == hot) return;
            var before = hot; hot = next; pressed = false;
            if (before != null) { Motion.Fade(before.Glow, 0, 240); Resize(before, 260); }
            if (hot != null) { Motion.Fade(hot.Glow, Dark ? .30f : .75f, 160); Resize(hot, 220); }
            ShowLabel(); WantPeek();
        }

        // The wave sits exactly under the pointer; anything slower feels like dragging it along.
        void Follow() => wave.InsertScalar("Cursor", (float)(last = cursor));

        // Names are drawn once and kept while the pointer goes back and forth.
        Vector2 labelSize; readonly Dictionary<string, (CompositionSurfaceBrush picture, Vector2 size)> names = new Dictionary<string, (CompositionSurfaceBrush, Vector2)>();
        void Forget() { label.Brush = null; foreach (var n in names.Values) GlassEngine.Free(n.picture); names.Clear(); }
        // Keeps the name centred just above its icon, however large the icon is at that moment. Whole pixels keep it sharp.
        void BindLabel()
        {
            var e = Formula($"Vector3(Round(w.Left + t.Rest + {Push("t.Rest")} - half), Round(Min(top, foot - icon * {IconScale}) - tall), 0)", hot.Slot.Properties);
            e.SetScalarParameter("half", labelSize.X / 2); e.SetScalarParameter("tall", labelSize.Y + Px(1)); e.SetScalarParameter("top", Pill.Top);
            e.SetScalarParameter("foot", Pill.Top + (float)Math.Round((height - icon) / 2) + icon); e.SetScalarParameter("icon", icon); label.StartAnimation("Offset", e);
        }

        void ShowLabel()
        {
            var part = hot == null ? row?.Hot : null; string name = part?.Name ?? hot?.Name;
            if (name == null || PanelOpen || peek?.IsOpen == true) { Motion.Fade(label, 0, 120); return; } // the name would cover an open panel
            if (!names.TryGetValue(name, out var n)) { if (names.Count > 60) Forget(); names[name] = n = DrawName(name); }
            label.Brush = n.picture; label.Size = labelSize = n.size; if (part == null) BindLabel(); else { label.StopAnimation("Offset"); label.Offset = new Vector3((float)Math.Round(Math.Clamp(Middle(part) - labelSize.X / 2, 0, Math.Max(0, Window.Width - labelSize.X))), Pill.Top - labelSize.Y - Px(1), 0); }
            Motion.Fade(label, 1, 110);
        }

        // ---- the pills beside it

        // Where a part of them is, in window pixels.
        float Middle(Islands.Part p) { foreach (var (i, from, _) in row.Places(Pill.Left, Pill.Right)) if (i == p.Of) return from + (float)((p.From + p.To) / 2 * Scale); return (Pill.Left + Pill.Right) / 2f; }
        void RowChanged() { if (!Gone) Arrange(Hide.Shown ? 320 : 0); }
        internal override IEnumerable<RECT> Aside => row == null ? base.Aside : row.Places(PillOnScreen.Left, PillOnScreen.Right).Select(p => new RECT((int)p.from, PillOnScreen.Top, (int)p.to, PillOnScreen.Bottom));
        protected override RECT Whole { get { var r = PillOnScreen; if (row != null) foreach (var p in Aside) r = new RECT(Math.Min(r.Left, p.Left), r.Top, Math.Max(r.Right, p.Right), r.Bottom); return r; } }

        // Something in them was clicked.
        void Reached(string what, Islands.Part part)
        {
            if (what is "care" or "clean") { App.Care(what == "care" ? "home" : what); return; } if (what.StartsWith("ms-")) { Parts.Open(what); return; }
            int at = Window.X + (int)Math.Round(part == null ? (Pill.Left + Pill.Right) / 2f : Middle(part)); double room = (PillOnScreen.Top - Px(12) - Display.Bounds.Top) / Scale - 12;
            var (name, wide) = what is "day" or "notices" ? ("day", DayPanel.Wide) : (what, GlassPanel.Narrow); if (what == "notices" && PanelOpen && Panel.Showing == "day" && Panel.Content is DayPanel d && d.Tab != "notices") { d.Turn("notices"); return; }
            TogglePanel(name, () => what switch { "day" or "notices" => new DayPanel(info, clips, S, room, fullScreen, openSettings, what == "notices" ? what : null, () => Panel.Dark, () => Panel.Close(false)), "work" => new WorkPanel(), "media" => new MediaStack(info, () => { Panel?.Close(false); fullScreen?.Invoke(); }, true), _ => new QuickPanel(info, what, () => Panel.Dark, () => Panel.Close(false)) }, wide, Px(12), at);
        }
        public void OpenWork() { if (row != null && (!PanelOpen || Panel.Showing != "work")) Reached("work", row.Shown.FirstOrDefault(i => i.Key == "work")?.Parts.FirstOrDefault()); }
        (CompositionSurfaceBrush, Vector2) DrawName(string name)
        {
            var text = Text(name, 12.5, Ink(Dark)); text.MaxTextWidth = 260; text.MaxLineCount = 1; text.Trimming = TextTrimming.CharacterEllipsis;
            const double edge = 8; double w = Math.Ceiling(text.WidthIncludingTrailingWhitespace) + 24, h = 28;
            var size = new Vector2(Px(w + 2 * edge), Px(h + 2 * edge));
            var root = new System.Windows.Media.ContainerVisual(); var box = new Rect(edge, edge, w, h);
            var shadow = new DrawingVisual { Effect = new System.Windows.Media.Effects.BlurEffect { Radius = 8 } }; using (var dc = shadow.RenderOpen()) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(70, 0, 0, 0)), null, new Rect(edge, edge + 1.5, w, h), h / 2, h / 2);
            var body = new DrawingVisual();
            using (var dc = body.RenderOpen())
            {
                byte v = (byte)(Dark ? 40 : 250);
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(242, v, v, (byte)(Dark ? 48 : 253))), new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 1 / Scale), box, h / 2, h / 2);
                dc.DrawText(text, new Point(edge + 12, edge + (h - text.Height) / 2));
            }
            root.Children.Add(shadow); root.Children.Add(body);
            return (GlassEngine.Upload(root, (int)size.X, (int)size.Y, Scale), size);
        }

        protected override void Press(bool down) { row?.Press(down); if (pressed != down) { pressed = down; if (hot != null) Resize(hot, down ? 90 : 260); } }

        // ---- actions

        protected override void Click(int button)
        {
            if (row?.Hot is Islands.Part part) { if (button == 1) { part.Click?.Invoke(); ShowLabel(); } return; }
            if (hot == null) return; rest.Stop(); hushed = hot; peek?.Close();
            if (hot.Kind == Kind.Start) { Launcher("start"); return; }
            if (hot.Kind == Kind.Search) { Launcher("search"); return; }
            Panel?.Close(false);
            if (hot.App != null && button == 1) { apps.Refresh(); if (hot?.App != null) AppTracker.Toggle(hot.App); }
            else Launch(hot);
        }

        protected override float PanelGap => Math.Max(Px(12), S.Magnify ? (float)(icon * Zoomed + (height - icon) / 2 - height) + Px(8) : 0);
        protected override void PanelChanged() => ShowLabel();
        protected override (double, float)? PanelsWill => (LauncherPanel.Wide, PanelGap);

        static bool IsFolderIcon(string path) => string.Equals(System.IO.Path.GetFileName(path), "explorer.exe", StringComparison.OrdinalIgnoreCase);
        void Launch(Tile t)
        {
            if (S.FilesFromDock && IsFolderIcon(t.Pin?.Path ?? t.App?.Exe)) { Files.FilesApp.Launch(); return; }
            string target = t.Pin == null ? t.App.IconSource : Installed(t.Pin) ? @"shell:AppsFolder\" + t.Pin.Aumid : t.Pin.Path;
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is FileNotFoundException) { Log.Error("launch " + target, ex); MessageBox.Show($"Windows couldn't open {t.Name}.\n\n{ex.Message}", "PillDock"); }
        }

        protected override ContextMenu Menu()
        {
            var m = new ContextMenu(); var t = hot; rest.Stop(); hushed = hot; peek?.Close(); var part = t == null ? row?.Hot : null;
            if (part?.Setting is string set) { m.Items.Add(MenuHost.Item("Hide this pill", () => typeof(Settings).GetProperty(set).SetValue(S, false), "\uED1A")); m.Items.Add(new Separator()); }
            if (t?.Kind == Kind.App)
            {
                if (t.App != null)
                {
                    foreach (var w in t.App.Windows.Take(8)) { var h = w; m.Items.Add(MenuHost.Item(Native.Text(h), () => AppTracker.Activate(h), "\uE737")); }
                    m.Items.Add(new Separator());
                }
                m.Items.Add(MenuHost.Item(t.App == null ? "Open " + t.Name : "New window", () => Launch(t), "\uE8A7"));
                if (t.Pin == null) m.Items.Add(MenuHost.Item("Pin to dock", () => { S.Pins.Add(new Pin { Name = t.Name, Path = t.App.Exe, Aumid = t.App.Aumid }); S.PinsEdited(); }, "\uE718"));
                else
                {
                    int i = S.Pins.IndexOf(t.Pin);
                    if (i > 0) m.Items.Add(MenuHost.Item("Move left", () => Shift(i, -1), "\uE76B"));
                    if (i < S.Pins.Count - 1) m.Items.Add(MenuHost.Item("Move right", () => Shift(i, 1), "\uE76C"));
                    m.Items.Add(MenuHost.Item("Unpin from dock", () => { S.Pins.Remove(t.Pin); S.PinsEdited(); }, "\uE77A"));
                }
                if (t.App != null) m.Items.Add(MenuHost.Item(t.App.Windows.Count > 1 ? $"Close all {t.App.Windows.Count} windows" : "Close window", () => t.App.Windows.ForEach(AppTracker.Close), "\uE8BB"));
                m.Items.Add(new Separator());
            }
            else if (t?.Kind == Kind.Start) { m.Items.Add(MenuHost.Item("Windows Start menu", () => Native.WinKey(), "\uE71D")); m.Items.Add(new Separator()); }
            else if (t?.Kind == Kind.Search) { m.Items.Add(MenuHost.Item("Windows search", () => { Native.WinKey(0x53); Hide.Dismiss(); }, "\uE721")); m.Items.Add(new Separator()); }
            foreach (var p in Phone.Phones.All) m.Items.Add(MenuHost.Item("Send files to " + p.Name, () => Phone.Phones.Pick(p), "\uE8EA"));
            m.Items.Add(MenuHost.Item("Task Manager", AppTracker.TaskManager, "\uE9D2"));
            m.Items.Add(MenuHost.Item("PC care", () => App.Care(), "\uE9D9"));
            m.Items.Add(MenuHost.Item("PillDock settings", openSettings, "\uE713"));
            m.Items.Add(MenuHost.Item("Exit PillDock", () => Application.Current.Shutdown(), "\uE7E8"));
            return m;

            void Shift(int i, int by) { var p = S.Pins[i]; S.Pins.RemoveAt(i); S.Pins.Insert(i + by, p); S.PinsEdited(); }
        }
        protected override POINT MenuSpot() => new POINT { X = hot == null && row?.Hot is Islands.Part part ? Window.X + (int)Middle(part) : PillOnScreen.Left + (int)(hot?.Center ?? contentWidth / 2), Y = PillOnScreen.Top + (int)Px(6) };
        public void PinsChanged() => Arrange(Hide.Shown ? 320 : 0);

        public override List<POINT> TestCenters() => tiles.Where(t => t.Kind != Kind.Divider).Select(t => new POINT { X = PillOnScreen.Left + (int)t.Center, Y = (PillOnScreen.Top + PillOnScreen.Bottom) / 2 }).ToList();

        internal POINT TestSpot(string app) => new POINT { X = PillOnScreen.Left + (int)(tiles.FirstOrDefault(t => t.App?.Key == app)?.Center ?? 0), Y = (PillOnScreen.Top + PillOnScreen.Bottom) / 2 };

        // ---- auto-hide areas

        protected override RECT TriggerArea()
        {
            var b = Display.Bounds; var p = Whole; int slack = b.Width / 10;
            return new RECT(Math.Max(b.Left, p.Left - slack), b.Bottom - 2, Math.Min(b.Right, p.Right + slack), b.Bottom + 1);
        }
        protected override RECT KeepArea()
        {
            int side = (int)Px(24) + (S.Magnify ? (int)(icon * 1.2) : 0), up = (int)Px(20) + (S.Magnify ? (int)(icon * (Zoomed - 1)) : 0);
            var p = Whole; var r = new RECT(p.Left - side, p.Top - up, p.Right + side, Display.Bounds.Bottom + 1);
            if (peek?.IsOpen == true) { var a = peek.Area.Grow((int)Px(12), (int)Px(12), (int)Px(12), 0); r = new RECT(Math.Min(r.Left, a.Left), Math.Min(r.Top, a.Top), Math.Max(r.Right, a.Right), r.Bottom); } return r;
        }
        protected override bool Hit(POINT p)
        {
            var r = PillOnScreen; if (row != null) foreach (var one in Aside) if (new RECT(one.Left, one.Top, one.Right, Display.Bounds.Bottom + 1).Contains(p)) return true;
            // Includes the gap down to the screen edge, so throwing the pointer at the edge still hits an icon.
            if (S.Magnify && !double.IsNaN(cursor)) r = r.Grow((int)endRoom, (int)Math.Max(0, icon * Zoomed + (height - icon) / 2 - height), (int)endRoom, 0);
            r.Bottom = Display.Bounds.Bottom + 1; return r.Contains(p);
        }
        // A dock that stays on screen keeps the windows above it, unless it is meant to float over them.
        protected override void ConfigureHide()
        {
            KeepRoom(apps, S.DockRoom && !S.DockAutoHide, (int)Px(S.DockTall) + (int)Px(Under) + (int)Px(Math.Max(4, Under)), S.DockBlend);
            // Where another display goes on below, the pointer often just passes through, so only a longer rest there counts.
            Hide.Configure(S.DockAutoHide, Inner ? Math.Max(200, S.RevealDelay) : S.RevealDelay, S.HideDelay, Inner ? 0 : S.RevealDelay * .4);
        }
        internal override IEnumerable<RECT> Covering() { var all = base.Covering(); return peek?.IsOpen == true ? all.Append(peek.Area.Grow((int)Px(40), 0, (int)Px(40), 0)) : all; }
        protected override void BeforeReveal() => apps.Refresh();
    }
}
