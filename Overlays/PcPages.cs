using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // The pages of the settings in glass.
    sealed partial class PcSettings
    {
        StackPanel Make(string page) => page switch { "display" => Screens(), "sound" => Sounds(), "network" => Network(), "bluetooth" => Devices(), "looks" => Looks(), "apps" => Apps(), "power" => Power(), "storage" => Storage(), "mouse" => Hands(), "time" => Time(), "access" => Access(), "privacy" => Privacy(), "update" => Update(), _ => Home() };
        static UniformGrid Two(params UIElement[] all) { var g = new UniformGrid { Columns = 2 }; foreach (var e in all) g.Children.Add(e); return g; }

        // ---- home

        public PanelTile Wifi { get; private set; }
        StackPanel Home()
        {
            var page = new StackPanel(); Card(page, null); var name = Parts.Text(Machine, 19, true); var what = Quiet0(About.Windows, 12.5); var chip = Quiet0(Meter.Processor, 12.5); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; foreach (var t in new[] { name, what, chip }) words.Children.Add(t); what.Margin = new Thickness(0, 3, 0, 0);
            var sign = new Border { Width = 74, Height = 74, CornerRadius = new CornerRadius(24), Margin = new Thickness(0, 0, 18, 0), Child = Parts.Symbol("\uE7F8", 34) }.Colour(Border.BackgroundProperty, "Track"); var top = new DockPanel { Margin = new Thickness(14, 12, 14, 12) }; var rename = Act("Rename", () => Parts.Open("ms-settings:about")); rename.VerticalAlignment = VerticalAlignment.Center; rename.ToolTip = "In the settings of Windows"; DockPanel.SetDock(sign, Dock.Left); DockPanel.SetDock(rename, Dock.Right); top.Children.Add(sign); top.Children.Add(rename); top.Children.Add(words); card.Children.Add(top);

            PanelTile wifi = null, blue = null, sound = null, night = null, hush = null, battery = null; async void Switch(PanelTile t, bool on, Func<bool, Task<bool>> set, string to) { t.Show(!on, on ? "Turning off" : "Turning on"); t.IsEnabled = false; bool done = await set(!on); t.IsEnabled = true; if (!done) Parts.Open(to); Show(); }
            wifi = Wifi = new PanelTile("\uE701", "Wi-Fi", () => Switch(wifi, info.WifiOn, info.SetWifi, "ms-settings:network-wifi"), () => Go("network")); blue = new PanelTile("\uE702", "Bluetooth", () => Switch(blue, info.BluetoothOn, info.SetBluetooth, "ms-settings:bluetooth"), () => Go("bluetooth")); sound = new PanelTile("\uE767", "Sound", () => info.SetMuted(!info.Muted), () => Go("sound"));
            night = new PanelTile("\uE771", "Dark mode", () => { Shine.Dark = !Shine.Dark; Restyle(); Show(); }, () => Go("looks")); hush = new PanelTile("\uE708", "Do not disturb", () => _ = Quiet.On ? Quiet.Stop() : Quiet.Begin(null)); battery = new PanelTile("\uE83F", "Power & battery", () => Go("power"), null, false, true); var tiles = Two(wifi, blue, sound, night, hush, battery); tiles.Margin = new Thickness(0, 8, 0, 0); page.Children.Add(tiles);
            void Show()
            {
                if (wifi.IsEnabled) wifi.Show(info.WifiOn, !info.HasWifi ? "Not available" : !info.WifiOn ? "Off" : info.Network == Link.Wireless ? info.NetworkName : "Not connected"); if (blue.IsEnabled) blue.Show(info.BluetoothOn, !info.HasBluetooth ? "Not available" : info.BluetoothOn ? "On" : "Off"); sound.Show(info.Volume != null && !info.Muted, info.Volume == null ? "No output" : info.Muted ? "Muted" : $"{info.Volume}%");
                night.Show(Shine.Dark, Shine.Dark ? "On" : "Off"); hush.Show(Quiet.On, Quiet.Words); battery.Show(false, !info.HasBattery ? "On mains power" : $"{info.BatteryPercent}%" + (info.Charging ? ", charging" : ""));
            }
            Card(page, "How it is doing"); string root = Vitals.Root; var bar = new Fill { Width = 210 }; var space = Row($"Space on {root.TrimEnd('\\')}", " ", bar, "\uEDA2"); var memory = Row("Memory", " ", null, "\uE964"); bool waits = Doctor.WaitsForRestart(); Way(waits ? "Windows is waiting for a restart" : "Windows Update", waits ? "To finish an update" : "No restart is waiting", "\uE895", null, () => Go("update")); Way("PC care", CareWindow.Score is int n ? $"Score {n} of 100" : "How the PC is doing, and a cleaner", "\uE9D9", null, () => App.Care());
            void Numbers() { if (Vitals.All == 0) return; bar.Report(Vitals.Full, Vitals.Full > .9); space.Text = $"{Meter.Size(Vitals.Free)} free of {Meter.Size(Vitals.All)}"; memory.Text = $"{Meter.Size(Vitals.MemoryUsed)} of {Meter.Size(Vitals.MemoryAll)} in use"; } Numbers();
            Show(); While(page, () => { info.Changed += Show; Quiet.Changed += Show; Vitals.Changed += Numbers; Vitals.Watch(true); Quiet.Look(); }, () => { info.Changed -= Show; Quiet.Changed -= Show; Vitals.Changed -= Numbers; Vitals.Watch(false); }); return page;
        }

        // ---- display

        DispatcherTimer undo; (int w, int h, int hz)? steady; public Button KeepIt { get; private set; } public List<Screen0> Seen { get; private set; } = new List<Screen0>();
        StackPanel Screens()
        {
            var page = new StackPanel(); var asks = new StackPanel(); Card(page, null); page.Children.Insert(0, asks); if (Brightness.Read() is int light) Slide("Brightness", null, 0, 100, () => light, v => Brightness.Write(v), v => v + "%"); Way("Night light", "Warmer colours in the evening", "\uE706", "\uE8A7", () => Parts.Open("ms-settings:nightlight")); var first = card; Others();
            Seen = Screen0.All(); foreach (var one in Seen)
            {
                var s = one; Card(page, s.Name); var set = card; Button size = null, rate = null;
                size = Drop("Resolution", "The first one is the sharpest.", () => $"{s.Now.w} × {s.Now.h}", () => s.Sizes.Take(12).Select((m, i) => ($"{m.w} × {m.h}" + (i == 0 ? "  (recommended)" : ""), m == (s.Now.w, s.Now.h), (Action)(() => Change(s, m.w, m.h, s.Now.hz)))));
                rate = Drop("Refresh rate", "More moves smoother, less saves battery.", () => s.Now.hz + " Hz", () => s.Rates.Take(12).Select(r => (r + " Hz", r == s.Now.hz, (Action)(() => Change(s, s.Now.w, s.Now.h, r)))));
            }
            More(page, ("\uE8A3", "Size of text and apps", "display"), ("\uE9F9", "HDR and colour", "display-advanced"), ("\uE7F4", "Several displays", "display"), ("\uE7FC", "Graphics", "display-advancedgraphics")); return page;

            // Goes back by itself, in case nothing can be seen any more. While one is being tried and another is chosen, it still goes back to the first.
            void Change(Screen0 s, int w, int h, int hz)
            {
                if (s.Now == (w, h, hz)) return; var was = steady ?? s.Now; undo?.Stop(); asks.Children.Clear(); if (!s.Try(w, h, hz)) { asks.Children.Add(Say("Windows didn't take that setting.")); steady = null; return; } steady = was; int left = 15; var text = Parts.Text("", 13.5, true); var why = Quiet0("Without an answer it goes back by itself."); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(text); words.Children.Add(why);
                void Done(bool keep) { undo.Stop(); steady = null; asks.Children.Clear(); if (keep) s.Keep(); else s.Try(was.w, was.h, was.hz); if (!keep && !shut && at == "display") Go("display"); }
                var no = Act("Go back", () => Done(false)); KeepIt = Act("Keep it", () => Done(true), true); KeepIt.Margin = new Thickness(8, 0, 0, 0); var two = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; two.Children.Add(no); two.Children.Add(KeepIt); var row = new DockPanel { Margin = new Thickness(14, 11, 12, 11) }; DockPanel.SetDock(two, Dock.Right); row.Children.Add(two); row.Children.Add(words);
                asks.Children.Add(new Border { CornerRadius = new CornerRadius(20), Margin = new Thickness(4, 0, 4, 10), Child = row }.Colour(Border.BackgroundProperty, "TileOver")); void Count() => text.Text = $"Keep this display setting? {left}"; Count(); undo = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; undo.Tick += (a, b) => { if (--left <= 0) Done(false); else Count(); }; undo.Start(); scroll.ScrollToTop();
                undo.Tag = (Action)(() => s.Try(was.w, was.h, was.hz));
            }
            // External monitors answer a moment later.
            async void Others()
            {
                List<Monitors.One> found = null; bool gone = false; page.Unloaded += (s, e) => { if (gone) return; gone = true; if (found != null) _ = Task.Delay(1500).ContinueWith(t => found.ForEach(m => m.Dispose())); }; found = await Task.Run(Monitors.Find); if (gone) { found.ForEach(m => m.Dispose()); return; }
                foreach (var m in found) { var back = card; card = first; Slide("Brightness of " + m.Name, null, 0, 100, () => m.Now, m.Set, v => v + "%"); card = back; }
            }
        }

        // ---- sound

        public PanelSlider Loudness { get; private set; }
        StackPanel Sounds()
        {
            var page = new StackPanel(); Card(page, null); Loudness = Slide("Volume", null, 0, 100, () => info.Volume ?? 0, info.SetVolume, v => v + "%"); var mute = Flip("Mute", null, () => info.Muted, info.SetMuted); var say = (TextBlock)((StackPanel)Loudness.Parent).Children[1];
            Card(page, "Plays through"); card.Children.Add(new OutputList(info) { Margin = new Thickness(2) }); Card(page, "Heard right now"); var apps = new StackPanel(); card.Children.Add(apps); string drawn = null;
            void Show()
            {
                Loudness.IsEnabled = mute.IsEnabled = info.Volume != null; Loudness.Report(info.Volume ?? 0); if (!Loudness.IsMouseCaptured) say.Text = info.Volume is int v ? v + "%" : ""; mute.IsChecked = info.Muted; var all = info.Media.All.Where(t => t.Playing).Select(t => (t.App, (SoundApp)null)).Concat(info.Sounding.Select(a => (a.Name, a))).ToList(); string key = string.Join("|", all.Select(a => a.Item1 + a.Item2?.Muted)); if (key == drawn) return; drawn = key; apps.Children.Clear(); var back = card; card = apps;
                foreach (var (name, app) in all) if (app == null) Row(name, "Playing", null, "\uE8D6"); else Flip(name, app.Muted ? "Muted" : null, () => !app.Muted, on => _ = info.MuteApp(app, !on), "\uE767"); if (all.Count == 0) Row("Nothing", "Apps that play something appear here.", null, "\uE74F"); card = back;
            }
            More(page, ("\uE720", "Microphone", "sound"), ("\uE9E9", "Volume of each app", "apps-volume"), ("\uE772", "All sound devices", "sound-devices")); Show(); While(page, () => { info.Changed += Show; info.Listen(true); info.Refresh(); }, () => { info.Changed -= Show; info.Listen(false); }); return page;
        }

        // ---- network and Bluetooth, with the lists the quick settings have

        FrameworkElement Within(PanelPage p) { p.Back.Visibility = Visibility.Collapsed; p.Margin = new Thickness(6, 4, 2, 4); return p; }
        StackPanel Network()
        {
            var page = new StackPanel(); Card(page, null); var now = Row(" ", " ", null, "\uE774"); var name = (TextBlock)((StackPanel)now.Parent).Children[0]; Card(page, null); card.Children.Add(Within(new WifiPage(info, () => { })));
            void Show() { name.Text = info.Network == Link.Offline ? "Not connected" : info.NetworkName ?? "Connected"; now.Visibility = Visibility.Visible; now.Text = info.Network == Link.Wired ? "By cable" : info.Network == Link.Wireless ? info.WifiBars >= 3 ? "Wi-Fi, good signal" : "Wi-Fi, weak signal" : "Choose a network below, or plug in a cable"; }
            More(page, ("\uE839", "Cable (Ethernet)", "network-ethernet"), ("\uE705", "VPN", "network-vpn"), ("\uE88A", "Mobile hotspot", "network-mobilehotspot"), ("\uE709", "Airplane mode", "network-airplanemode"), ("\uE774", "Proxy", "network-proxy")); Show(); While(page, () => info.Changed += Show, () => info.Changed -= Show); return page;
        }
        StackPanel Devices() { var page = new StackPanel(); Card(page, null); card.Children.Add(Within(new BluetoothPage(info, () => { }))); More(page, ("\uE749", "Printers and scanners", "printers"), ("\uE88E", "USB", "usb"), ("\uE8EA", "Phone Link", "mobile-devices"), ("\uE768", "AutoPlay", "autoplay")); return page; }

        // ---- personalisation

        public List<Button> Pictures { get; } = new List<Button>();
        StackPanel Looks()
        {
            var page = new StackPanel(); Card(page, "Wallpaper"); var shelf = new WrapPanel { Margin = new Thickness(6, 7, 6, 2) }; card.Children.Add(shelf); var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 4, 0, 9) }; row.Children.Add(Act("Choose a picture", Choose)); card.Children.Add(row); Fill();
            Card(page, "Colours and movement"); Flip("Dark apps", "Files, browsers and most other programs follow it.", () => Shine.DarkApps, v => { Shine.DarkApps = v; Restyle(); }, "\uE771"); Flip("Dark Windows", "The taskbar of Windows, its Start and its panels.", () => Shine.DarkWindows, v => Shine.DarkWindows = v, "\uE7F8"); Flip("Transparency", "Lets the surfaces of Windows shine through a little.", () => Shine.Transparent, v => Shine.Transparent = v, "\uE81E"); Flip("Animations", "Windows that glide and fade. PillDock follows this as well.", () => Knobs.Animations, v => Knobs.Animations = v, "\uE945");
            Card(page, "PillDock"); Way("How PillDock looks", "Dock, status pill and glass", "\uE790", null, () => App.Current0?.ShowSettings()); More(page, ("\uE790", "Accent colour", "colors"), ("\uE72E", "Lock screen", "lockscreen"), ("\uE771", "Themes", "themes"), ("\uE8D2", "Fonts", "fonts"), ("\uE8FC", "Start of Windows", "personalization-start")); return page;

            async void Fill()
            {
                var all = await Task.Run(() => { var l = new List<(string path, BitmapSource small)>(); foreach (var p in Samples ?? Knobs.Wallpapers()) try { l.Add((p, Small(p))); } catch (Exception ex) when (ex is IOException || ex is NotSupportedException || ex is FileFormatException || ex is UnauthorizedAccessException) { } return l; }); if (shut) return; shelf.Children.Clear(); Pictures.Clear(); string now = Samples?.FirstOrDefault() ?? Knobs.Wallpaper;
                foreach (var (path, small) in all)
                {
                    bool on = string.Equals(path, now, StringComparison.OrdinalIgnoreCase); var picture = new Border { Width = 124, Height = 74, CornerRadius = new CornerRadius(13), Background = new ImageBrush(small) { Stretch = Stretch.UniformToFill } }; var frame = new Border { CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2.5), Padding = new Thickness(2), Child = picture, BorderBrush = Brushes.Transparent }; if (on) frame.Colour(Border.BorderBrushProperty, "Accent");
                    string p = path; var b = Parts.Button("Row", frame, on ? "The wallpaper now" : "Use this wallpaper", () => { if (Samples == null && Knobs.Hang(p)) Fill(); }); b.Padding = new Thickness(1); b.Margin = new Thickness(2); Shape.SetCorner(b, new CornerRadius(17)); b.ToolTip = Path.GetFileName(path); Pictures.Add(b); shelf.Children.Add(b);
                }
                if (all.Count == 0) shelf.Children.Add(Say("No picture is used right now."));
            }
            void Choose() { var d = new Microsoft.Win32.OpenFileDialog { Title = "Choose a wallpaper", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.webp;*.heic" }; try { d.InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures); } catch (ArgumentException) { } if (d.ShowDialog() == true && Knobs.Hang(d.FileName)) Fill(); }
        }
        internal static List<string> Samples; // the pictures of the self-test don't show the user's own
        static BitmapSource Small(string path) { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.CreateOptions = BitmapCreateOptions.IgnoreColorProfile; b.DecodePixelWidth = 260; b.UriSource = new Uri(path); b.EndInit(); b.Freeze(); return b; }

        // ---- apps

        public List<Installed> Programs0 { get; private set; } = new List<Installed>(); internal static List<Installed> ProgramSamples; public TextBox Sieve { get; private set; } public StackPanel ProgramRows { get; private set; }
        StackPanel Apps()
        {
            var page = new StackPanel(); Card(page, null); Way("Starts with Windows", "Choose what may start by itself", "\uE768", null, () => App.Care("start")); Way("Default apps", "Which program opens what", "\uE71D", "\uE8A7", () => Parts.Open("ms-settings:defaultapps")); Way("Apps from the Store", "Windows removes these itself", "\uE719", "\uE8A7", () => Parts.Open("ms-settings:appsfeatures"));
            Card(page, "Installed programs"); var top = new Grid { Margin = new Thickness(4, 4, 4, 6) }; Sieve = new TextBox(); Sieve.SetResourceReference(FrameworkElement.StyleProperty, "Field"); Sieve.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); AutomationProperties.SetName(Sieve, "Find a program"); var hint = Parts.Text("Looking…", 13, false, "Quiet"); hint.Margin = new Thickness(16, 0, 0, 1); hint.IsHitTestVisible = false; top.Children.Add(Sieve); top.Children.Add(hint); card.Children.Add(top); var rows = ProgramRows = new StackPanel(); card.Children.Add(rows); int most = 30; Sieve.TextChanged += (s, e) => { hint.Visibility = Sieve.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; most = 30; Show(); };
            More(page, ("\uE8F1", "Optional features", "optionalfeatures"), ("\uE774", "Apps for websites", "appsforwebsites")); Read(); return page;

            async void Read() { var all = ProgramSamples ?? await Task.Run(Programs.All); if (shut) return; Programs0 = all; hint.Text = $"Find one of {all.Count} programs"; Show(); }
            void Show()
            {
                rows.Children.Clear(); string q = Sieve.Text.Trim(); var fit = Programs0.Where(p => q.Length == 0 || p.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || p.Maker?.Contains(q, StringComparison.CurrentCultureIgnoreCase) == true).ToList(); var back = card; card = rows;
                foreach (var one in fit.Take(most))
                {
                    var p = one; var gone = PanelPage.Careful("Uninstall", "Really uninstall?", () => Programs.Uninstall(p)); gone.SetResourceReference(Control.BackgroundProperty, "Track"); gone.Padding = new Thickness(13, 5, 13, 6); var size = Parts.Text(p.Size > 0 ? Meter.Size(p.Size) : "", 12, false, "Quiet"); size.Margin = new Thickness(0, 0, 12, 0); var right = new StackPanel { Orientation = Orientation.Horizontal }; right.Children.Add(size); right.Children.Add(gone);
                    var picture = new Image { Width = 26, Height = 26 }; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality); var none = Parts.Symbol("\uECAA", 17); var both = new Grid { Width = 36, HorizontalAlignment = HorizontalAlignment.Left }; picture.HorizontalAlignment = none.HorizontalAlignment = HorizontalAlignment.Left; both.Children.Add(none); both.Children.Add(picture); if (p.Icon != null) Icons.Get(p.Icon, i => { if (i != null) { picture.Source = i; none.Visibility = Visibility.Collapsed; } }, 64);
                    Row(p.Name, string.Join(", ", new[] { p.Maker, p.Version }.Where(x => !string.IsNullOrWhiteSpace(x))), right); var line = (DockPanel)card.Children[^1]; DockPanel.SetDock(both, Dock.Left); line.Children.Insert(0, both);
                }
                if (fit.Count > most) { int left = fit.Count - most; Way($"Show {left} more", null, "\uE70D", "\uE70D", () => { most += 200; Show(); }); } if (fit.Count == 0 && Programs0.Count > 0) Row($"Nothing is called “{q}”", null, null); card = back;
            }
        }

        // ---- power

        StackPanel Power()
        {
            var page = new StackPanel(); Card(page, null); TextBlock left = null; Ring ring = null; TextBlock part = null;
            if (info.HasBattery) { ring = new Ring { Width = 64, Height = 64, Thick = 7 }; part = Parts.Text("", 17, true); part.HorizontalAlignment = HorizontalAlignment.Center; var both = new Grid { Margin = new Thickness(12, 10, 18, 10) }; both.Children.Add(ring); both.Children.Add(part); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text("Battery", 15, true)); left = Quiet0(" ", 12.5); words.Children.Add(left); var row = new DockPanel(); DockPanel.SetDock(both, Dock.Left); row.Children.Add(both); row.Children.Add(words); card.Children.Add(row); }
            if (Rest.Mode is int) Pick("Power mode", "Fast needs more energy and makes the fans busier.", new[] { "Saves energy", "Balanced", "Fast" }, () => Rest.Mode ?? 1, v => Rest.SetMode(v));
            foreach (bool plugged in info.HasBattery ? new[] { false, true } : new[] { true }) { bool ac = plugged; Card(page, !info.HasBattery ? "Rest" : ac ? "Plugged in" : "On battery"); foreach (bool screen in new[] { true, false }) { bool dim = screen; if (Rest.After(dim, ac) is int) Drop(dim ? "Screen goes dark after" : "PC sleeps after", null, () => Long(Rest.After(dim, ac) ?? 0), () => new[] { 60, 120, 180, 300, 600, 900, 1200, 1800, 3600, 7200, 18000, 0 }.Select(s => (Long(s), s == Rest.After(dim, ac), (Action)(() => Rest.SetAfter(dim, ac, s))))); } }
            More(page, ("\uEC0A", "Energy saver and battery use", "batterysaver"), ("\uE7E8", "Lid and power button", "powersleep"));
            void Show() { if (ring == null) return; ring.Value = info.BatteryPercent / 100.0; part.Text = info.BatteryPercent.ToString(CultureInfo.CurrentCulture); left.Text = info.Charging ? info.BatteryPercent >= 100 ? "Full, on mains power" : "Charging" : info.MinutesLeft is int m ? $"About {(m >= 60 ? m / 60 + " h " : "")}{m % 60} min left" : "On battery"; } Show(); While(page, () => info.Changed += Show, () => info.Changed -= Show); return page;
        }
        static string Long(int s) => s == 0 ? "Never" : s < 3600 ? s % 60 == 0 ? $"{s / 60} min" : $"{s} s" : s == 3600 ? "1 hour" : s % 3600 == 0 ? $"{s / 3600} hours" : $"{s / 3600} h {s % 3600 / 60} min";

        // ---- storage

        StackPanel Storage()
        {
            var page = new StackPanel(); Card(page, "Drives"); var drives = card; Fill(); Card(page, null); Way("Clean up", "Caches, old installers and leftovers. Most of it can be put back.", "\uE74D", null, () => App.Care("clean")); More(page, ("\uEDA2", "Storage Sense", "storagesense"), ("\uE8B7", "Where new things are saved", "savelocations"), ("\uE8F1", "Disks and volumes", "disksandvolumes"), ("\uE777", "Backup", "backup")); return page;
            async void Fill() { var all = await Task.Run(Meter.Drives); if (shut) return; var back = card; card = drives; foreach (var d in all) { var f = new Fill { Width = 230 }; f.Report(d.Full, d.Full > .88); Row($"{d.Name} ({d.Root.TrimEnd('\\')})", $"{Meter.Size(d.Free)} free of {Meter.Size(d.All)}", f, "\uEDA2"); Way("What takes the space there", null, "\uE8B7", null, () => Files.FilesApp.Launch(d.Root)); } card = back; }
        }

        // ---- mouse and keyboard

        StackPanel Hands()
        {
            var page = new StackPanel(); Card(page, "Mouse"); Slide("Pointer speed", null, 1, 20, () => Knobs.PointerSpeed, v => Knobs.PointerSpeed = v, v => v.ToString()); Slide("Scrolling", "Lines for one step of the wheel.", 1, 20, () => Math.Clamp(Knobs.ScrollLines, 1, 20), v => Knobs.ScrollLines = v, v => v == 1 ? "1 line" : v + " lines"); Pick("Main button", "The other one opens menus.", new[] { "Left", "Right" }, () => Knobs.RightHandButton ? 1 : 0, v => Knobs.RightHandButton = v == 1); Flip("Enhance pointer precision", "Fast movements go further. Many players switch it off.", () => Knobs.Precise, v => Knobs.Precise = v);
            Card(page, "Keyboard"); Slide("Repeats after", "How long a key is held before it repeats.", 0, 3, () => 3 - Knobs.RepeatDelay, v => Knobs.RepeatDelay = 3 - v, v => new[] { "1 s", "¾ s", "½ s", "¼ s" }[v]); Slide("Repeats", "How fast it then goes.", 0, 31, () => Knobs.RepeatSpeed, v => Knobs.RepeatSpeed = v, v => v < 8 ? "Slowly" : v < 24 ? "Medium" : "Fast");
            Card(page, "PillDock"); Way("Keys that PillDock answers", "Windows key, Alt+Tab, Win+V, Win+I", "\uE765", null, () => App.Current0?.ShowSettings(3)); More(page, ("\uEFA5", "Touchpad", "devices-touchpad"), ("\uE8B0", "Look of the pointer", "easeofaccess-mousepointer"), ("\uE765", "Typing and corrections", "typing"), ("\uE8D2", "Keyboard layouts", "regionlanguage")); return page;
        }

        // ---- time

        StackPanel Time()
        {
            var page = new StackPanel(); Card(page, null); var clock = Parts.Text("", 34, true); var date = Quiet0("", 13); var words = new StackPanel { Margin = new Thickness(14, 8, 14, 12) }; words.Children.Add(clock); words.Children.Add(date); card.Children.Add(words); var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; void Show() { clock.Text = DateTime.Now.ToString("T", CultureInfo.CurrentCulture); date.Text = DateTime.Now.ToString("D", CultureInfo.CurrentCulture) + ", " + (TimeZoneInfo.Local.IsDaylightSavingTime(DateTime.Now) ? TimeZoneInfo.Local.DaylightName : TimeZoneInfo.Local.StandardName); } tick.Tick += (s, e) => Show(); Show();
            Flip("24-hour clock", "13:00 instead of 1:00 PM, in Windows and here.", () => Hours.All24, v => { Hours.Set(v); Show(); }, "\uE823"); More(page, ("\uE787", "Date, time and time zone", "dateandtime"), ("\uE8D2", "Language and region", "regionlanguage"), ("\uE720", "Speech", "speech")); While(page, tick.Start, tick.Stop); return page;
        }

        // ---- accessibility

        StackPanel Access()
        {
            var page = new StackPanel(); Card(page, null); if (Pc.Eleven) { ToggleButton c = null; c = Flip("Live captions", "What is spoken on this PC, written on the screen. It takes a few seconds to come.", () => LiveCaptions.Running, v => { LiveCaptions.Toggle(); Later(c); }, "\uE7F0"); }
            Flip("Animations", "Off makes everything appear at once.", () => Knobs.Animations, v => Knobs.Animations = v, "\uE945"); Flip("Transparency", "Off makes the surfaces of Windows solid.", () => Shine.Transparent, v => Shine.Transparent = v, "\uE81E");
            More(page, ("\uE8D2", "Size of text", "easeofaccess-display"), ("\uE8A3", "Magnifier", "easeofaccess-magnifier"), ("\uE8B0", "Mouse pointer", "easeofaccess-mousepointer"), ("\uE793", "Contrast", "easeofaccess-highcontrast"), ("\uE790", "Colour filters", "easeofaccess-colorfilter"), ("\uE8EC", "Narrator", "easeofaccess-narrator"), ("\uE765", "Keyboard", "easeofaccess-keyboard")); return page;
            async void Later(ToggleButton b) { for (int i = 0; i < 10 && !shut; i++) { await Task.Delay(700); b.IsChecked = LiveCaptions.Running; } }
        }

        // ---- privacy

        StackPanel Privacy()
        {
            var page = new StackPanel(); Card(page, "In use right now"); var now = card; void Show() { now.Children.Clear(); var back = card; card = now; foreach (var w in Senses.Camera) Row(Senses.Name(w), "Uses the camera", null, "\uE722"); foreach (var w in Senses.Microphone) Row(Senses.Name(w), "Uses the microphone", null, "\uE720"); if (Senses.Camera.Count + Senses.Microphone.Count == 0) Row("Nothing", "No program uses the camera or the microphone.", null, "\uE73E"); card = back; } Show();
            Card(page, "Who may use what"); foreach (var (glyph, name, to) in new[] { ("\uE722", "Camera", "privacy-webcam"), ("\uE720", "Microphone", "privacy-microphone"), ("\uE81D", "Location", "privacy-location"), ("\uEA8F", "Notifications", "privacy-notifications"), ("\uE8B7", "Files", "privacy-broadfilesystemaccess") }) Way(name, null, glyph, "\uE8A7", () => Parts.Open("ms-settings:" + to));
            Card(page, "Security"); Way("Windows Security", "Virus protection and firewall", "\uE83D", "\uE8A7", () => Parts.Open("windowsdefender:")); Way("Sign-in options", "PIN, fingerprint and password", "\uE8D7", "\uE8A7", () => Parts.Open("ms-settings:signinoptions")); Way("Find my device", null, "\uE707", "\uE8A7", () => Parts.Open("ms-settings:findmydevice")); More(page, ("\uE9D9", "Diagnostics and feedback", "privacy-feedback"), ("\uE713", "Everything about privacy", "privacy")); While(page, () => Senses.Changed += Show, () => Senses.Changed -= Show); return page;
        }

        // ---- updates

        StackPanel Update()
        {
            var page = new StackPanel(); Card(page, null); bool waits = Doctor.WaitsForRestart(); var up = TimeSpan.FromMilliseconds(Environment.TickCount64); Row(waits ? "A restart finishes the last update" : "No restart is waiting", $"On for {(up.TotalDays >= 1 ? $"{(int)up.TotalDays} d " : "")}{up.Hours} h {up.Minutes} min", waits ? PanelPage.Careful("Restart", "Restart now?", Account.Restart) : null, waits ? "\uE777" : "\uE73E"); Row("This PC", About.Windows, null, "\uE977");
            Way("Look for updates", "Windows looks and shows what it finds", "\uE895", "\uE8A7", () => Parts.Open("ms-settings:windowsupdate-action")); Card(page, "PillDock"); Way("PillDock " + Setup.Version, Updater.Ready ? $"Version {Updater.State.Latest} is ready" : "Its own updates", "\uE896", null, () => App.Current0?.ShowSettings(SettingsWindow.UpdatesPage));
            More(page, ("\uE81C", "Earlier updates", "windowsupdate-history"), ("\uE769", "Pause and active hours", "windowsupdate"), ("\uE777", "Recovery", "recovery"), ("\uE8D7", "Activation", "activation")); return page;
        }
    }
}
