using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PillDock.Overlays
{
    // Wireless, captions, brightness, volume and battery. Shows what Windows reports and changes it directly.
    // Wi-Fi, Bluetooth and the sound output each have a page of their own, which takes the place of the first one.
    sealed class QuickPanel : StackPanel // a stack may grow past the window, which is how the panel learns its new height
    {
        readonly StackPanel home = new StackPanel(); public PanelPage Page { get; private set; } public PanelTile Wifi => wifi; public Button Speakers { get; private set; } public Button News { get; private set; }
        readonly SystemInfo info; readonly PanelTile wifi, bluetooth, airplane, saver, captions, access, quiet; public PanelTile Hush => quiet; public PanelTile Care { get; }
        readonly PanelSlider brightness = new PanelSlider("Brightness"), volume = new PanelSlider("Volume");
        readonly Button mute; readonly TextBlock battery; readonly Latest dim = new Latest(v => Brightness.Write(v));
        readonly System.Windows.Threading.DispatcherTimer settle = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };

        // The kind that belongs to the row of pills has small squares for what is only switched, and the ways to leave the PC.
        readonly PanelTile sound; PanelSquare hush, focus, night, cc; public IReadOnlyList<PanelSquare> Squares { get; } = Array.Empty<PanelSquare>();
        int checks;
        // For the self-test.
        public PanelTile Bluetooth => bluetooth; public PanelTile Captions => captions; public PanelSlider Dimmer => brightness; public PanelSlider Loudness => volume; public Button Mute => mute;

        public void Go(string where)
        {
            PanelPage next = where switch { "wifi" => new WifiPage(info, () => Go("home")), "bluetooth" => new BluetoothPage(info, () => Go("home")), "sound" => new SoundPage(info, () => Go("home")), "quiet" => new QuietPage(info, () => Go("home")), _ => null };
            bool first = Children.Count == 0, back = next == null; Children.Clear(); Page = next; var e = (FrameworkElement)next ?? home; Children.Add(e); if (first) return;
            // Pages come in from the right, and leave the way they came.
            var slide = new System.Windows.Media.TranslateTransform(); e.RenderTransform = slide; var ease = new System.Windows.Media.Animation.CubicEase(); var time = TimeSpan.FromMilliseconds(220 / Glass.Motion.Speed);
            slide.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, new System.Windows.Media.Animation.DoubleAnimation(back ? -36 : 36, 0, time) { EasingFunction = ease }); e.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, time));
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => { if (Page != null) Page.Back.Focus(); else wifi.Main.Focus(); })); if (back) Update();
        }

        public QuickPanel(SystemInfo info, string start = "quick", Func<bool> dark = null, Action done = null)
        {
            bool row = done != null; this.info = info; Margin = new Thickness(14);
            wifi = new PanelTile("\uE701", "Wi-Fi", () => Switch(wifi, info.WifiOn, info.SetWifi, "ms-settings:network-wifi"), () => Go("wifi"));
            bluetooth = new PanelTile("\uE702", "Bluetooth", () => Switch(bluetooth, info.BluetoothOn, info.SetBluetooth, "ms-settings:bluetooth"), () => Go("bluetooth"));
            airplane = new PanelTile("\uE709", "Airplane mode", () => Parts.Open("ms-settings:network-airplanemode"), null, false);
            saver = new PanelTile("\uEA95", Pc.Eleven ? "Energy saver" : "Battery saver", () => Parts.Open("ms-settings:batterysaver"), null, false);
            captions = new PanelTile("\uE7F0", "Live captions", () => { LiveCaptions.Toggle(); checks = 12; settle.Start(); }); // it takes a few seconds to come and go
            access = new PanelTile("\uE776", "Accessibility", () => Parts.Open("ms-settings:easeofaccess"), null, false);
            var tiles = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 };
            var night = new PanelTile("\uE706", "Night light", () => Parts.Open("ms-settings:nightlight"), null, false); night.Show(false, "Open settings"); // Windows 10 has no live captions
            foreach (var t in row ? new[] { wifi, bluetooth } : new[] { wifi, bluetooth, airplane, saver, Pc.Eleven ? captions : night, access }) tiles.Children.Add(t);
            home.Children.Add(tiles); quiet = new PanelTile("\uE708", "Do not disturb", () => _ = Quiet.On ? Quiet.Stop() : Quiet.Begin(null), () => Go("quiet")); var last = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2 }; Care = new PanelTile("\uE9D9", "PC care", () => App.Care(), null, false); Care.Show(false, CareWindow.Score is int score ? $"Score {score}" : "How it's doing"); if (!row) { last.Children.Add(quiet); last.Children.Add(Care); home.Children.Add(last); }
            else home.Children.Add(sound = new PanelTile("\uE767", "Sound", () => info.SetMuted(!info.Muted), () => Go("sound")));

            var sliders = new Border { CornerRadius = new CornerRadius(22), Margin = new Thickness(4, 8, 4, 4), Padding = new Thickness(6) }.Colour(Border.BackgroundProperty, "Tile"); var rows = new StackPanel(); sliders.Child = rows;
            mute = Parts.Button("Round", "\uE767", "Mute", () => info.SetMuted(!info.Muted));
            if (Brightness.Read() is int now) { brightness.Report(now); brightness.Moved += dim.Set; rows.Children.Add(Row(new Border { Width = 34, Height = 34, Child = Parts.Symbol("\uE706", 16) }, brightness, new Border { Width = 34 })); }
            volume.Moved += info.SetVolume; Speakers = Parts.Button("Round", "\uE76C", "Choose the sound output", () => Go("sound")); Speakers.FontSize = 11; Speakers.ToolTip = "Choose the sound output"; rows.Children.Add(Row(mute, volume, Speakers));
            home.Children.Add(sliders); Others(rows); if (row) { var squares = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4, Margin = new Thickness(0, 4, 0, 0) }; foreach (var q in Squares = Small().ToList()) squares.Children.Add(q); home.Children.Add(squares); }
            IEnumerable<PanelSquare> Small()
            {
                // What takes the screen for itself waits until the panel has gone.
                Action After(Action go) => async () => { done(); await System.Threading.Tasks.Task.Delay(260); go(); };
                yield return hush = new PanelSquare("\uE708", "Quiet", () => _ = Quiet.On ? Quiet.Stop() : Quiet.Begin(null), "Do not disturb"); yield return focus = new PanelSquare("\uE916", "Focus", () => { if (Countdown.On && Countdown.Focus) Countdown.Stop(); else Countdown.Start(TimeSpan.FromMinutes(25), true); }, "25 minutes without interruptions");
                yield return this.night = new PanelSquare("\uE771", "Dark", () => { DarkMode.Set(!DarkMode.On); checks = 3; settle.Start(); Update(); }, "Windows' dark mode"); yield return new PanelSquare("\uE924", "Screenshot", After(() => Parts.Open("ms-screenclip:")), "Choose a part of the screen");
                yield return new PanelSquare("\uEBC6", "Cast", After(() => Native.WinKey(0x4B)), "Wireless displays"); yield return new PanelSquare("\uE706", "Night light", () => Parts.Open("ms-settings:nightlight"), "Open its settings");
                if (Pc.Eleven) yield return cc = new PanelSquare("\uE7F0", "Captions", () => { LiveCaptions.Toggle(); checks = 12; settle.Start(); }, "Live captions"); else yield return new PanelSquare("\uE709", "Airplane", () => Parts.Open("ms-settings:network-airplanemode")); yield return new PanelSquare("\uE776", "Access", () => Parts.Open("ms-settings:easeofaccess"), "Accessibility settings");
            }

            battery = Parts.Text("", 12.5, false, "Quiet"); var foot = new DockPanel { Margin = new Thickness(12, 6, 4, 0) };
            var gear = Parts.Button("Round", "\uE713", "Windows settings", () => Parts.Open("ms-settings:")); DockPanel.SetDock(gear, Dock.Right); if (row) { var power = Parts.Power(dark, done); DockPanel.SetDock(power, Dock.Right); foot.Children.Add(power); } foot.Children.Add(gear);
            if (row) foreach (var (glyph, name, go) in new (string, string, Action)[] { ("\uE72E", "Lock", () => { done(); Account.Lock(); }), ("\uE9D9", "PC care", () => App.Care()) }) { var b = Parts.Button("Round", glyph, name, go); b.ToolTip = name; DockPanel.SetDock(b, Dock.Right); foot.Children.Add(b); } foot.Children.Add(battery); home.Children.Add(foot);

            // Only there while an update waits, or on the day one arrived.
            if (Updater.Ready || Updater.State.Updated > DateTime.Now.AddHours(-20))
            {
                bool ready = Updater.Ready; var app = (App)Application.Current; var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 8, 0) }; words.Children.Add(Parts.Text(ready ? $"PillDock {Updater.State.Latest} is ready" : "Updated to PillDock " + Setup.Version, 12.5, true)); words.Children.Add(Parts.Text(ready ? "It installs when you step away" : "See what changed", 11.5, false, "Quiet"));
                News = Parts.Button(ready ? "Main" : "Text", ready ? "Update now" : "What's new", ready ? "Update now" : "What's new", () => { if (ready) app.UpdateNow(); else app.ShowSettings(SettingsWindow.UpdatesPage); }); News.VerticalAlignment = VerticalAlignment.Center; var line = new DockPanel { Margin = new Thickness(6, 8, 10, 8) }; DockPanel.SetDock(News, Dock.Right); line.Children.Add(News); line.Children.Add(words); home.Children.Insert(0, new Border { CornerRadius = new CornerRadius(22), Margin = new Thickness(4, 2, 4, 6), Child = line }.Colour(Border.BackgroundProperty, "Tile"));
            }
            settle.Tick += (s, e) => { if (--checks <= 0) settle.Stop(); Update(); };
            info.Changed += Update; Quiet.Changed += Update; Countdown.Changed += Update; Unloaded += (s, e) => { info.Changed -= Update; Quiet.Changed -= Update; Countdown.Changed -= Update; settle.Stop(); }; Quiet.Look();
            Update(); Go(start);
        }

        // External monitors that can be dimmed get a slider each. Asking them takes a moment, so they join a little later.
        async void Others(StackPanel rows)
        {
            bool gone = false; System.Collections.Generic.List<Monitors.One> found = null; void Free() => System.Threading.Tasks.Task.Delay(1500).ContinueWith(t => found.ForEach(m => m.Dispose()));
            Unloaded += (s, e) => { if (gone) return; gone = true; if (found != null) Free(); }; found = await System.Threading.Tasks.Task.Run(Monitors.Find); if (gone) { Free(); return; } // closed before they had answered
            foreach (var m in found) { var s = new PanelSlider("Brightness of " + m.Name); s.Report(m.Now); var set = new Latest(m.Set); s.Moved += set.Set; rows.Children.Insert(rows.Children.Count - 1, Row(new Border { Width = 34, Height = 34, Child = Parts.Symbol("\uE7F4", 16), ToolTip = m.Name }, s, new Border { Width = 34 })); }
        }

        static DockPanel Row(FrameworkElement left, Slider s, FrameworkElement right)
        {
            var d = new DockPanel { Margin = new Thickness(0, 2, 0, 2) }; DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right); s.Margin = new Thickness(6, 0, 6, 0);
            d.Children.Add(left); d.Children.Add(right); d.Children.Add(s); return d;
        }

        // Flips a radio. If Windows refuses, its own page opens instead.
        async void Switch(PanelTile tile, bool on, Func<bool, System.Threading.Tasks.Task<bool>> set, string page)
        {
            tile.Show(!on, on ? "Turning off" : "Turning on"); tile.IsEnabled = false;
            bool done = await set(!on); tile.IsEnabled = true; if (!done) Parts.Open(page); Update();
        }

        public void Update()
        {
            if (wifi.IsEnabled) wifi.Show(info.WifiOn, !info.HasWifi ? "Not available" : !info.WifiOn ? "Off" : info.Network == Link.Wireless ? info.NetworkName : "Not connected");
            if (bluetooth.IsEnabled) bluetooth.Show(info.BluetoothOn, !info.HasBluetooth ? "Not available" : info.BluetoothOn ? "On" : "Off");
            if (sound != null)
            {
                sound.Show(info.Volume != null && !info.Muted, info.Volume == null ? "No output" : info.Muted ? "Muted" : info.Output?.Name ?? "On"); hush.Show(Quiet.On); focus.Show(Countdown.On && Countdown.Focus); night.Show(DarkMode.On); cc?.Show(LiveCaptions.Running);
            }
            else
            {
                quiet.Show(Quiet.On, Quiet.Words); bool flying = Airplane.On; airplane.Show(flying, flying ? "On" : "Off"); saver.Show(info.EnergySaver, info.EnergySaver ? "On" : "Off");
                bool said = LiveCaptions.Running; captions.Show(said, said ? "On" : "Off"); access.Show(false, "Open settings");
            }
            volume.IsEnabled = mute.IsEnabled = info.Volume != null; volume.Report(info.Volume ?? 0);
            mute.Content = Parts.Speaker(info); System.Windows.Automation.AutomationProperties.SetName(mute, info.Muted ? "Unmute" : "Mute");
            battery.Text = !info.HasBattery ? "On mains power" : $"Battery {info.BatteryPercent}%" + (info.Charging ? info.BatteryPercent >= 100 ? ", fully charged" : ", charging" : info.MinutesLeft is int m ? $", about {(m >= 60 ? m / 60 + " h " : "")}{m % 60} min left" : "");
        }
    }
}
