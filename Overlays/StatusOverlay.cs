using System;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;

namespace PillDock.Overlays
{
    // The pill at the top of the screen: notifications, Bluetooth, Wi-Fi, volume, battery, date and time.
    sealed class StatusOverlay : PillOverlay
    {
        static readonly FontFamily Symbols = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), Words = new FontFamily("Segoe UI Variable Text, Segoe UI");

        readonly SystemInfo info; readonly Action openSettings;
        readonly SpriteVisual face, badge, charge, wash;
        readonly CompositionRoundedRectangleGeometry washShape;
        readonly DispatcherTimer minute = new DispatcherTimer();
        (double from, double to, Action click)[] parts = Array.Empty<(double, double, Action)>();
        int hot = -1, seenNotifications; bool wasCharging; string drawn;
        float height;

        protected override int Edge => -1;
        bool Centred => S.StatusPlace == PillPlace.Centre;
        protected override bool PanelsCentred => Centred;

        public StatusOverlay(Settings s, Display d, MenuHost menus, SystemInfo info, Action openSettings) : base("PillDock status", s, d, menus)
        {
            this.info = info; this.openSettings = openSettings;
            wash = C.CreateSpriteVisual(); wash.Opacity = 0; washShape = C.CreateRoundedRectangleGeometry(); wash.Clip = C.CreateGeometricClip(washShape);
            face = C.CreateSpriteVisual(); badge = C.CreateSpriteVisual(); badge.Scale = Vector3.Zero; charge = C.CreateSpriteVisual(); charge.Opacity = 0;
            foreach (var v in new[] { wash, face, charge, badge }) Content.Children.InsertAtTop(v);
            info.Changed += InfoChanged; minute.Tick += (a, b) => Tick();
            Hide.Changed += on => { if (on) { info.Refresh(); Tick(); Charge(true); } else minute.Stop(); };
            Apply();
        }
        public override void Dispose() { info.Changed -= InfoChanged; minute.Stop(); base.Dispose(); }

        void Toggle(string name) => TogglePanel(name, () => name == "quick" ? new QuickPanel(info) : new NoticePanel(info), GlassPanel.Narrow, Px(10));

        void InfoChanged() => Draw(Hide.Shown ? 320 : 0);
        // Wakes once a minute, on the minute, and only while visible.
        void Tick() { var now = DateTime.Now; minute.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond); minute.Start(); Draw(320); }

        protected override void Layout()
        {
            var b = Display.Bounds; int w = Math.Min(b.Width, (int)Px(620 + (Centred ? 0 : S.StatusRight))), h = (int)Px(S.StatusTop + S.StatusHeight + 64);
            Window.SetBounds(Centred ? b.Left + (b.Width - w) / 2 : b.Right - w, b.Top, w, h);
            height = Px(S.StatusHeight); Pill.Top = (int)Px(S.StatusTop); Pill.Bottom = Pill.Top + (int)height;
        }

        protected override void Repaint()
        {
            Glass.Apply(height, Scale, Look); drawn = null;
            byte v = (byte)(Dark ? 255 : 0); wash.Brush = C.CreateColorBrush(global::Windows.UI.Color.FromArgb((byte)(Dark ? 34 : 22), v, v, v));
            badge.Brush = GlassEngine.Draw((int)Px(12), (int)Px(12), Scale, dc => dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 69, 58)), new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), .8), new Point(6, 6), 3.4, 3.4));
            badge.Size = new Vector2(Px(12)); badge.CenterPoint = new Vector3(Px(6), Px(6), 0);
            Draw(0);
        }

        FormattedText Type(string s, FontFamily f, double size, Brush ink, FontWeight weight) =>
            new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface(f, FontStyles.Normal, weight, FontStretches.Normal), size, ink, 1);

        void Draw(double ms)
        {
            double h = S.StatusHeight, k = h / 38, mid = h / 2, icon = 15.5 * k, size = 13 * k, gap = 11 * k, end = 16 * k;
            var now = DateTime.Now; string date = now.ToString("ddd d MMM", CultureInfo.CurrentCulture), time = now.ToShortTimeString();
            string key = $"{info.Notifications > 0}|{info.HasBluetooth}{info.BluetoothOn}|{info.Network}{info.WifiBars}|{info.Volume}{info.Muted}|{info.HasBattery}{info.BatteryPercent}{info.Charging}|{date}|{time}|{Dark}|{h}|{Scale}";
            if (key == drawn) return;
            drawn = key;

            var ink = Ink(Dark, .95); var faint = Ink(Dark, .32); double x = end, badgeAt = 0, fillFrom = 0;
            var group = new DrawingGroup(); var found = new (double, double, Action)[3];
            using (var dc = group.Open())
            {
                // Symbols share one em box, so centring that box keeps them all on the same line.
                void Symbol(string glyph, Brush b, string under = null)
                {
                    foreach (var (g, brush) in new[] { (under, faint), (glyph, b) })
                    {
                        if (g == null) continue;
                        var t = Type(g, Symbols, icon, brush, FontWeights.Normal); dc.DrawText(t, new Point(x + (icon - t.Width) / 2, mid - t.Height / 2));
                    }
                    x += icon;
                }
                void Word(string s, FontWeight w, Brush b) { var t = Type(s, Words, size, b, w); dc.DrawText(t, new Point(x, mid - t.Height / 2)); x += t.WidthIncludingTrailingWhitespace; }

                badgeAt = x + icon * .80; Symbol("\uEA8F", ink); found[0] = (end - 8 * k, x + gap / 2, () => Toggle("notices"));
                double from = x + gap / 2; x += gap;
                if (info.HasBluetooth) { Symbol("\uE702", info.BluetoothOn ? ink : faint); x += gap - 2 * k; }
                if (info.Network == Link.Wireless) Symbol(info.WifiBars switch { >= 4 => "\uE701", 3 => "\uE874", 2 => "\uE873", _ => "\uE872" }, ink, "\uE701");
                else if (info.Network == Link.Wired) Symbol("\uE839", ink); else Symbol("\uF384", faint);
                x += gap;
                if (info.Volume is int v) { Symbol(info.Muted || v == 0 ? "\uE74F" : v < 34 ? "\uE993" : v < 67 ? "\uE994" : "\uE995", info.Muted ? Ink(Dark, .55) : ink, info.Muted || v == 0 ? null : "\uE995"); x += gap; }
                if (info.HasBattery)
                {
                    double bw = 24 * k, bh = 12 * k, top = mid - bh / 2, full = bw - 4 * k; int p = info.BatteryPercent;
                    var level = info.Charging ? new SolidColorBrush(Color.FromRgb(48, 209, 88)) : p <= 20 ? new SolidColorBrush(Color.FromRgb(255, 69, 58)) : ink;
                    dc.DrawRoundedRectangle(null, new Pen(Ink(Dark, .50), 1.1 * k), new Rect(x + .55 * k, top + .55 * k, bw - 1.1 * k, bh - 1.1 * k), 3.6 * k, 3.6 * k);
                    dc.DrawRoundedRectangle(Ink(Dark, .50), null, new Rect(x + bw + 1 * k, mid - 2.1 * k, 1.7 * k, 4.2 * k), .9 * k, .9 * k);
                    dc.DrawRoundedRectangle(level, null, new Rect(x + 2 * k, top + 2 * k, Math.Max(2.4 * k, full * p / 100), bh - 4 * k), 2 * k, 2 * k);
                    fillFrom = x;
                    if (info.Charging)
                    {
                        // Bolt with a hairline of glass around it, so it reads on the green.
                        var bolt = Geometry.Parse("M 5.6,0 L 0,7.4 L 4,7.4 L 2.7,13 L 8.6,5.2 L 4.6,5.2 Z").Clone();
                        bolt.Transform = new MatrixTransform(k * .92, 0, 0, k * .92, x + bw / 2 - 4 * k, mid - 6 * k);
                        dc.DrawGeometry(null, new Pen(new SolidColorBrush(Dark ? Color.FromArgb(200, 24, 26, 32) : Color.FromArgb(150, 20, 90, 40)), 1.8 * k) { LineJoin = PenLineJoin.Round }, bolt);
                        dc.DrawGeometry(Brushes.White, null, bolt);
                    }
                    x += bw + 7.5 * k; Word(p.ToString(CultureInfo.CurrentCulture) + "%", FontWeights.Medium, ink); x += gap;
                }
                found[1] = (from, x - gap / 2, () => Toggle("quick"));
                x += 3 * k; double start = x; Word(date, FontWeights.Medium, Ink(Dark, .72)); x += 8 * k; Word(time, FontWeights.SemiBold, ink);
                found[2] = (start - 7 * k, x + 8 * k, () => Toggle("notices"));
            }
            parts = found;

            int width = (int)Px(x + end); bool resized = Pill.Right - Pill.Left != width;
            Pill.Left = Centred ? (Window.Width - width) / 2 : Window.Width - (int)Px(S.StatusRight) - width; Pill.Right = Pill.Left + width;
            var old = face.Brush; face.Brush = GlassEngine.Draw(width, (int)height, Scale, dc => dc.DrawDrawing(group)); old?.Dispose();
            face.Size = new Vector2(width, height); face.Offset = new Vector3(Pill.Left, Pill.Top, 0);
            var pos = new Vector3(Pill.Left, Pill.Top, 0); var box = new Vector2(width, height);
            if (ms > 0 && resized) { Motion.Move(Glass.Visual, pos, ms); Motion.Stretch(Glass.Visual, box, ms); }
            else if (resized || ms == 0) { Glass.Visual.StopAnimation("Offset"); Glass.Visual.StopAnimation("Size"); Glass.Visual.Offset = pos; Glass.Visual.Size = box; }

            badge.Offset = new Vector3(Pill.Left + Px(badgeAt) - Px(6), Pill.Top + Px(mid - icon * .36) - Px(6), 0);
            if (info.Notifications > 0 != seenNotifications > 0) Motion.Zoom(badge, info.Notifications > 0 ? 1 : 0, 360);
            seenNotifications = info.Notifications;

            double cw = 24 * k, ch = 12 * k, halo = 8 * k;
            charge.Brush = GlassEngine.Draw((int)Px(cw + 2 * halo), (int)Px(ch + 2 * halo), Scale, dc =>
            {
                for (int i = 5; i >= 1; i--) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(22, 48, 209, 88)), null, new Rect(halo - i * 1.4 * k, halo - i * 1.4 * k, cw + 2.8 * i * k, ch + 2.8 * i * k), (4 + i * 1.4) * k, (4 + i * 1.4) * k);
            });
            charge.Size = new Vector2(Px(cw + 2 * halo), Px(ch + 2 * halo)); charge.Offset = new Vector3(Pill.Left + Px(fillFrom - halo), Pill.Top + Px(mid - ch / 2 - halo), 0);
            Charge(false);
        }

        // A few slow breaths of green when power is connected or the pill appears; not endless, to spare the GPU.
        void Charge(bool shown)
        {
            bool on = info.HasBattery && info.Charging && info.BatteryPercent < 100;
            if (on && (shown || !wasCharging)) Motion.Pulse(charge, 0, .9f, 2200, 4); else if (!on && wasCharging) Motion.Fade(charge, 0, 200);
            wasCharging = on;
        }

        protected override void Hover(POINT? at)
        {
            int next = -1;
            if (at is POINT p) { double x = (p.X - Pill.Left) / Scale; next = Array.FindIndex(parts, r => x >= r.from && x < r.to); }
            if (next == hot) return;
            if (next >= 0)
            {
                var r = parts[next]; float inset = Px(5), left = Px(r.from), w = Px(r.to) - left; var spot = new Vector3(Pill.Left + left, Pill.Top + inset, 0); var size = new Vector2(w, height - 2 * inset);
                washShape.CornerRadius = new Vector2(size.Y / 2);
                if (hot < 0) { wash.StopAnimation("Offset"); wash.StopAnimation("Size"); wash.Offset = spot; wash.Size = size; } else { Motion.Move(wash, spot, 240); Motion.Stretch(wash, size, 240); }
                var follow = C.CreateExpressionAnimation("v.Size"); follow.SetReferenceParameter("v", wash); washShape.StartAnimation("Size", follow);
            }
            Motion.Fade(wash, next >= 0 ? 1 : 0, 160); hot = next;
        }
        protected override void Press(bool down) { if (hot >= 0) Motion.Fade(wash, down ? .45f : 1, down ? 60 : 200); }
        protected override void Click(int button) { if (hot >= 0 && button == 1) parts[hot].click(); }

        protected override ContextMenu Menu()
        {
            var m = new ContextMenu();
            m.Items.Add(MenuHost.Item("Windows quick settings", () => Native.WinKey(0x41), "\uE9E9"));
            m.Items.Add(MenuHost.Item("Windows notifications", () => Native.WinKey(0x4E), "\uEA8F"));
            m.Items.Add(new Separator());
            m.Items.Add(MenuHost.Item("PillDock settings", openSettings, "\uE713"));
            m.Items.Add(MenuHost.Item("Exit PillDock", () => Application.Current.Shutdown(), "\uE7E8"));
            return m;
        }

        public override System.Collections.Generic.List<POINT> TestCenters() => parts.Select(r => new POINT { X = PillOnScreen.Left + (int)Px((r.from + r.to) / 2), Y = (PillOnScreen.Top + PillOnScreen.Bottom) / 2 }).ToList();
        protected override POINT MenuSpot() { var r = hot < 0 ? (0d, 0d, null) : parts[hot]; return new POINT { X = PillOnScreen.Left + (int)Px((r.Item1 + r.Item2) / 2), Y = PillOnScreen.Bottom - (int)Px(6) }; }
        // In the middle only the very first row of pixels counts: browser tabs and title bars start right below it.
        protected override RECT TriggerArea() { var b = Display.Bounds; var p = PillOnScreen; return Centred ? new RECT(p.Left, b.Top - 1, p.Right, b.Top + 1) : new RECT(Math.Max(b.Left, p.Left), b.Top - 1, b.Right + 1, b.Top + 2); }
        protected override RECT KeepArea() => PillOnScreen.Grow((int)Px(24), (int)Px(S.StatusTop) + 2, (int)Px(Centred ? 24 : S.StatusRight) + 2, (int)Px(22));
        // And it takes a slightly longer rest there, so reaching for a tab doesn't bring the pill up.
        protected override void ConfigureHide() => Hide.Configure(S.StatusAutoHide, S.RevealDelay + (Centred ? 150 : 0), S.HideDelay);
    }
}
