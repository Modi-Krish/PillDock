using System;
using System.Collections.Generic;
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
    // The pill at the top of the screen: what is playing, notifications, Bluetooth, Wi-Fi, volume, battery, date and time.
    sealed class StatusOverlay : PillOverlay
    {

        readonly SystemInfo info; readonly Action openSettings; readonly AppTracker apps;
        // Upside down it hangs from the top edge itself, and its sides reach out beyond what is in it.
        bool Hilly => S.StatusHill; double Above => Hilly ? 0 : S.StatusTop; float Foot => Hilly ? Math.Max(0, (float)Math.Round(S.StatusSlope / 100 * Px(S.StatusHeight)) - Px(9 * S.StatusHeight / 38)) : 0;
        float Beside => Math.Max(Px(S.StatusRight), Foot); // in the corner there has to be room for its side
        readonly SpriteVisual face, badge, charge, wash; readonly SoundBars bars;
        readonly Action fullScreen;
        readonly CompositionRoundedRectangleGeometry washShape;
        readonly DispatcherTimer minute = new DispatcherTimer();
        (double from, double to, Action click)[] parts = Array.Empty<(double, double, Action)>();
        // The first three are always there. The others exist only while they have something to show.
        const int Bell = 0, Quick = 1, Date = 2, Wifi = 3, Bluetooth = 4, Media = 5, Work = 6, Timer = 7, Sense = 8;
        // While a timer runs the pill counts the seconds, in step with it.
        readonly DispatcherTimer second = new DispatcherTimer(DispatcherPriority.Normal);
        void Count() { second.Stop(); if (!Countdown.On || Countdown.Paused || !Hide.Shown) return; second.Interval = TimeSpan.FromMilliseconds(Countdown.Left.TotalMilliseconds % 1000 + 12); second.Start(); }
        void TimerChanged() { Count(); InfoChanged(); }
        int hot = -1, seenNotifications; bool wasCharging; string drawn;
        float height;

        protected override int Edge => -1;
        bool Centred => S.StatusPlace == PillPlace.Centre;
        protected override bool PanelsCentred => Centred;

        public StatusOverlay(Settings s, Display d, MenuHost menus, SystemInfo info, AppTracker apps, Action openSettings, Action fullScreen) : base("PillDock status", s, d, menus)
        {
            this.info = info; this.apps = apps; this.openSettings = openSettings; this.fullScreen = fullScreen;
            wash = C.CreateSpriteVisual(); wash.Opacity = 0; washShape = C.CreateRoundedRectangleGeometry(); wash.Clip = C.CreateGeometricClip(washShape);
            face = C.CreateSpriteVisual(); badge = C.CreateSpriteVisual(); badge.Scale = Vector3.Zero; charge = C.CreateSpriteVisual(); charge.Opacity = 0;
            foreach (var v in new[] { wash, face, charge, badge }) Content.Children.InsertAtTop(v);
            bars = new SoundBars(Content, info);
            Countdown.Changed += TimerChanged; Senses.Changed += InfoChanged; second.Tick += (a, b) => { Draw(320); Count(); }; Hide.Changed += on => Count();
            info.Changed += InfoChanged; Quiet.Changed += InfoChanged; info.Media.Changed += InfoChanged; Works.Changed += InfoChanged; minute.Tick += (a, b) => Tick();
            Hide.Changed += on => { info.Listen(on); if (on) { info.Refresh(); Tick(); Charge(true); bars.Move(parts[Media].click != null); } else { minute.Stop(); bars.Move(false); } };
            Apply();
        }
        public override void Dispose() { Countdown.Changed -= TimerChanged; Senses.Changed -= InfoChanged; second.Stop(); info.Changed -= InfoChanged; Quiet.Changed -= InfoChanged; info.Media.Changed -= InfoChanged; Works.Changed -= InfoChanged; if (Hide.Shown) info.Listen(false); minute.Stop(); bars.Move(false); base.Dispose(); }

        protected override (double, float)? PanelsWill => (GlassPanel.Narrow, Px(10));
        void Toggle(string name) => TogglePanel(name, () => name switch
        {
            "quick" or "wifi" or "bluetooth" => new QuickPanel(info, name),
            "work" => new WorkPanel(),
            "media" => new MediaStack(info, Expand, true),
            _ => new NoticePanel(info, S.ShowMedia ? Expand : null, Display.Bounds.Height / Scale - Above - S.StatusHeight - 10, name == "date"),
        }, GlassPanel.Narrow, Px(10));
        public void OpenWork() { if (!PanelOpen || Panel.Showing != "work") Toggle("work"); }
        void Expand() { Panel?.Close(false); fullScreen(); }

        void InfoChanged() => Draw(Hide.Shown ? 320 : 0);
        // Wakes once a minute, on the minute, and only while visible.
        void Tick() { var now = DateTime.Now; minute.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond); minute.Start(); Draw(320); }

        protected override void Layout()
        {
            var b = Display.Bounds; int w = Math.Min(b.Width, (int)Px(720 * Math.Max(1, S.StatusHeight / 38)) + (Centred ? 0 : (int)Beside) + (Hilly ? 2 * (int)(Foot + Px(20)) : 0)), h = (int)Px(Above + S.StatusHeight + 64);
            Window.SetBounds(Centred ? b.Left + (b.Width - w) / 2 : b.Right - w, b.Top, w, h);
            height = Px(S.StatusHeight); Pill.Top = (int)Px(Above); Pill.Bottom = Pill.Top + (int)height;
        }

        protected override void Repaint()
        {
            Glass.Hangs = true; Glass.Slope = Hilly ? S.StatusSlope / 100 : 0; Glass.Apply(height, Scale, Look); drawn = null; bars.Forget();
            byte v = (byte)(Dark ? 255 : 0); Change(wash, C.CreateColorBrush(global::Windows.UI.Color.FromArgb((byte)(Dark ? 34 : 22), v, v, v))); double k = S.StatusHeight / 38;
            Change(charge, GlassEngine.Draw((int)Px((ChargeWide + 2 * Halo) * k), (int)Px((ChargeTall + 2 * Halo) * k), Scale, dc =>
            {
                for (int i = 5; i >= 1; i--) dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb(22, 48, 209, 88)), null, new Rect((Halo - i * 1.4) * k, (Halo - i * 1.4) * k, (ChargeWide + 2.8 * i) * k, (ChargeTall + 2.8 * i) * k), (4 + i * 1.4) * k, (4 + i * 1.4) * k);
            }));
            Change(badge, GlassEngine.Draw((int)Px(12), (int)Px(12), Scale, dc => dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 69, 58)), new Pen(new SolidColorBrush(Color.FromArgb(120, 255, 255, 255)), .8), new Point(6, 6), 3.4, 3.4)));
            badge.Size = new Vector2(Px(12)); badge.CenterPoint = new Vector3(Px(6), Px(6), 0);
            Draw(0);
        }
        const double ChargeWide = Signs.BatteryWide, ChargeTall = 12, Halo = 8; // the glow around the battery

        void Draw(double ms)
        {
            double h = S.StatusHeight, k = h / 38, mid = h / 2, icon = 15.5 * k, size = 13 * k, gap = 11 * k, end = 16 * k;
            var now = DateTime.Now; string date = now.ToString("ddd d MMM", CultureInfo.CurrentCulture), time = now.ToShortTimeString();
            var song = S.ShowMedia && info.Media.Playing ? info.Media.Current : null; var other = S.ShowMedia && song == null ? info.Sounding.FirstOrDefault(a => !a.Muted) : null;
            int work = Works.Now.Count == 0 ? -1 : (int)(Works.Part * 100); string clock = Countdown.On ? Countdown.Words : null; bool cam = S.ShowSenses && Senses.Camera.Count > 0, mic = S.ShowSenses && Senses.Microphone.Count > 0; string key = $"{work}|{clock}{Countdown.Paused}{Countdown.Focus}|{cam}{mic}|{song?.Title}{song?.Art?.GetHashCode()}{song?.Tint}{other?.Name}|{info.Notifications > 0}{Quiet.On}|{info.HasBluetooth}{info.BluetoothOn}|{info.Network}{info.WifiBars}|{info.Volume}{info.Muted}|{info.HasBattery}{info.BatteryPercent}{info.Charging}|{date}|{time}|{Dark}|{h}|{Scale}";
            if (key == drawn) return;
            drawn = key;

            var ink = Ink(Dark, .95); var faint = Ink(Dark, .32); double x = end, badgeAt = 0, fillFrom = 0;
            var group = new DrawingGroup(); var found = new List<(double, double, Action)>(new (double, double, Action)[Sense + 1]); double barsAt = -1;
            using (var dc = group.Open())
            {
                // Symbols share one em box, so centring that box keeps them all on the same line.
                void Symbol(string glyph, Brush b, string under = null)
                {
                    foreach (var (g, brush) in new[] { (under, faint), (glyph, b) })
                    {
                        if (g == null) continue;
                        var t = Signs.Type(g, Signs.Symbols, icon, brush, FontWeights.Normal); dc.DrawText(t, new Point(x + (icon - t.Width) / 2, mid - t.Height / 2));
                    }
                    x += icon;
                }
                void Word(string s, FontWeight w, Brush b) { var t = Signs.Type(s, Signs.Words, size, b, w); dc.DrawText(t, new Point(x, mid - t.Height / 2)); x += t.WidthIncludingTrailingWhitespace; }

                double left = end - 8 * k;
                if (song != null || other != null)
                {
                    // Its cover, its name as far as it fits, and bars that move with the sound.
                    double side = 24 * k; x -= 6 * k; Signs.Cover(dc, new Rect(x, mid - side / 2, side, side), song?.Art, k, Ink(Dark, .16), ink);
                    x += side + 8 * k; var name = Signs.Type(song?.Title ?? other.Name, Signs.Words, size, ink, FontWeights.Medium); name.MaxTextWidth = 128 * k; name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis; dc.DrawText(name, new Point(x, mid - name.Height / 2)); x += name.Width + 9 * k;
                    barsAt = x; x += 17 * k; found[Media] = (left, x + gap / 2, () => Toggle("media")); left = x + gap / 2; x += gap;
                }
                if (work >= 0)
                {
                    // A ring that fills while PillDock Files is copying.
                    double rad = 7.6 * k; Signs.Ring(dc, new Point(x + rad, mid), rad, 2.4 * k, work / 100.0, Ink(Dark, .25), new SolidColorBrush(Color.FromRgb(10, 132, 255)));
                    x += 2 * rad + 6 * k; Word(work + "%", FontWeights.Medium, ink); found[Work] = (left, x + gap / 2, () => Toggle("work")); left = x + gap / 2; x += gap;
                }
                if (clock != null)
                {
                    // A ring that empties, and the time that is left.
                    double rad = 7.6 * k; var tone = Signs.Timer(Countdown.Focus); if (Countdown.Paused) tone.Opacity = .45; Signs.Ring(dc, new Point(x + rad, mid), rad, 2.4 * k, 1 - Countdown.Part, Ink(Dark, .25), tone, true);
                    x += 2 * rad + 6 * k; Word(clock, FontWeights.SemiBold, Countdown.Paused ? Ink(Dark, .6) : ink); found[Timer] = (left, x + gap / 2, () => Toggle("date")); left = x + gap / 2; x += gap;
                }
                if (cam || mic)
                {
                    if (cam) { Symbol("\uE722", Signs.Camera(Dark)); if (mic) x += 5 * k; } if (mic) Symbol("\uE720", Signs.Microphone(Dark));
                    found[Sense] = (left, x + gap / 2, () => Parts.Open(cam ? "ms-settings:privacy-webcam" : "ms-settings:privacy-microphone")); left = x + gap / 2; x += gap;
                }
                badgeAt = x + icon * .80; Symbol(Quiet.On ? "\uE708" : "\uEA8F", ink); found[Bell] = (left, x + gap / 2, () => Toggle("notices"));
                x += gap; double from = x - gap / 2;
                if (info.HasBluetooth) { Symbol("\uE702", info.BluetoothOn ? ink : faint); double to = x + (gap - 2 * k) / 2; found[Bluetooth] = (from, to, () => Toggle("bluetooth")); from = to; x += gap - 2 * k; }
                if (info.Network == Link.Wireless) Symbol(Signs.Wifi(info.WifiBars), ink, "\uE701");
                else if (info.Network == Link.Wired) Symbol("\uE839", ink); else Symbol("\uF384", faint);
                found[Wifi] = (from, x + gap / 2, () => Toggle(info.HasWifi ? "wifi" : "quick")); from = x + gap / 2; x += gap;
                if (info.Volume is int v) { Symbol(Signs.Volume(v, info.Muted), info.Muted ? Ink(Dark, .55) : ink, info.Muted || v == 0 ? null : "\uE995"); x += gap; }
                if (info.HasBattery)
                {
                    int p = info.BatteryPercent; Signs.Battery(dc, x, mid, k, p, info.Charging, Dark, ink, Ink(Dark, .50)); fillFrom = x; x += Signs.BatteryWide * k + 7.5 * k; Word(p.ToString(CultureInfo.CurrentCulture) + "%", FontWeights.Medium, ink); x += gap;
                }
                found[Quick] = (from, x - gap / 2, () => Toggle("quick"));
                x += 3 * k; double start = x; Word(date, FontWeights.Medium, Ink(Dark, .72)); x += 8 * k; Word(time, FontWeights.SemiBold, ink);
                found[Date] = (start - 7 * k, x + 8 * k, () => Toggle("date"));
            }
            parts = found.ToArray();

            int width = (int)Px(x + end); bool resized = Pill.Right - Pill.Left != width;
            Pill.Left = Centred ? (Window.Width - width) / 2 : Window.Width - (int)Beside - width; Pill.Right = Pill.Left + width;
            Change(face, GlassEngine.Draw(width, (int)height, Scale, dc => dc.DrawDrawing(group)));
            face.Size = new Vector2(width, height); face.Offset = new Vector3(Pill.Left, Pill.Top, 0);
            var pos = new Vector3(Pill.Left - Foot, Pill.Top, 0); var box = new Vector2(width + 2 * Foot, height);
            if (ms > 0 && resized) { Motion.Move(Glass.Visual, pos, ms); Motion.Stretch(Glass.Visual, box, ms); }
            else if (resized || ms == 0) { Glass.Visual.StopAnimation("Offset"); Glass.Visual.StopAnimation("Size"); Glass.Visual.Offset = pos; Glass.Visual.Size = box; }

            if (resized && hot >= 0) { if (parts[hot].click == null) hot = -1; Wash(hot, ms > 0); } // the part under the pointer has moved
            if (barsAt < 0) bars.Hide(); else { bars.Show(Pill.Left + Px(barsAt), Pill.Top + Px(mid), k, Scale, song?.Tint ?? NowPlaying.Plain, Dark); bars.Move(Hide.Shown); }
            badge.Offset = new Vector3(Pill.Left + Px(badgeAt) - Px(6), Pill.Top + Px(mid - icon * .36) - Px(6), 0);
            if (info.Notifications > 0 != seenNotifications > 0) Motion.Zoom(badge, info.Notifications > 0 ? 1 : 0, 360);
            seenNotifications = info.Notifications;

            charge.Size = new Vector2(Px((ChargeWide + 2 * Halo) * k), Px((ChargeTall + 2 * Halo) * k)); charge.Offset = new Vector3(Pill.Left + Px(fillFrom - Halo * k), Pill.Top + Px(mid - (ChargeTall / 2 + Halo) * k), 0);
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
            int next = -1; if (hot >= parts.Length) hot = -1;
            if (at is POINT p) { double x = (p.X - Pill.Left) / Scale; next = Array.FindIndex(parts, r => r.click != null && x >= r.from && x < r.to); }
            if (next == hot) return;
            Wash(next, hot >= 0); hot = next;
        }
        void Wash(int next, bool glide)
        {
            if (next >= 0)
            {
                var r = parts[next]; float inset = Px(5), left = Px(r.from), w = Px(r.to) - left; var spot = new Vector3(Pill.Left + left, Pill.Top + inset, 0); var size = new Vector2(w, height - 2 * inset);
                washShape.CornerRadius = new Vector2(size.Y / 2);
                if (!glide) { wash.StopAnimation("Offset"); wash.StopAnimation("Size"); wash.Offset = spot; wash.Size = size; } else { Motion.Move(wash, spot, 240); Motion.Stretch(wash, size, 240); }
                var follow = C.CreateExpressionAnimation("v.Size"); follow.SetReferenceParameter("v", wash); washShape.StartAnimation("Size", follow);
            }
            Motion.Fade(wash, next >= 0 ? 1 : 0, 160);
        }
        protected override void Press(bool down) { if (hot >= 0) Motion.Fade(wash, down ? .45f : 1, down ? 60 : 200); }
        protected override void Click(int button) { if (hot >= 0 && button == 1) parts[hot].click?.Invoke(); }

        protected override ContextMenu Menu()
        {
            var m = new ContextMenu();
            m.Items.Add(MenuHost.Item(Pc.Eleven ? "Windows quick settings" : "Windows action centre", () => Native.WinKey(0x41), "\uE9E9")); // in Windows 10 both are one
            if (Pc.Eleven) m.Items.Add(MenuHost.Item("Windows notifications", () => Native.WinKey(0x4E), "\uEA8F"));
            m.Items.Add(new Separator());
            foreach (var p in Phone.Phones.All) m.Items.Add(MenuHost.Item("Send files to " + p.Name, () => Phone.Phones.Pick(p), "\uE8EA"));
            m.Items.Add(MenuHost.Item("Task Manager", AppTracker.TaskManager, "\uE9D2"));
            m.Items.Add(MenuHost.Item("PC care", () => App.Care(), "\uE9D9"));
            m.Items.Add(MenuHost.Item("PillDock settings", openSettings, "\uE713"));
            m.Items.Add(MenuHost.Item("Exit PillDock", () => Application.Current.Shutdown(), "\uE7E8"));
            return m;
        }

        public override System.Collections.Generic.List<POINT> TestCenters() => parts.Select((r, i) => i == Quick && r.to - r.from < 1 ? parts[Wifi] : r).Select(r => new POINT { X = PillOnScreen.Left + (int)Px((r.from + r.to) / 2), Y = (PillOnScreen.Top + PillOnScreen.Bottom) / 2 }).ToList();
        protected override POINT MenuSpot() { var r = hot < 0 ? (0d, 0d, null) : parts[hot]; return new POINT { X = PillOnScreen.Left + (int)Px((r.Item1 + r.Item2) / 2), Y = PillOnScreen.Bottom - (int)Px(6) }; }
        // In the middle only the very first row of pixels counts: browser tabs and title bars start right below it.
        protected override RECT TriggerArea() { var b = Display.Bounds; var p = PillOnScreen; return Centred ? new RECT(p.Left, b.Top - 1, p.Right, b.Top + 1) : new RECT(Math.Max(b.Left, p.Left), b.Top - 1, b.Right + 1, b.Top + 2); }
        protected override RECT KeepArea() => PillOnScreen.Grow((int)Px(24), (int)Px(Above) + 2, (int)Px(Centred ? 24 : S.StatusRight) + 2, (int)Px(22));
        // And it takes a slightly longer rest there, and no push counts, so throwing the pointer at a tab doesn't bring the pill up.
        protected override void ConfigureHide()
        {
            KeepRoom(apps, S.StatusRoom && !S.StatusAutoHide, (int)Px(Above) + (int)Px(S.StatusHeight) + (int)Px(Math.Max(4, Above)), S.StatusBlend);
            Hide.Configure(S.StatusAutoHide, Math.Max(Inner ? 200 : 0, S.RevealDelay + (Centred ? 100 : 0)), S.HideDelay);
        }
    }
}
