using System;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PillDock.Files;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock
{
    // What can be set, on glass like that of PillDock Files, but lighter.
    public partial class SettingsWindow : Border
    {
        readonly Settings settings; readonly GlassWindow window; readonly Ground ground; bool shut; bool dark => ground.Dark; internal Ground Ground => ground; internal GlassWindow Window => window; public event Action Closed;
        StackPanel card;
        internal const int PhonePage = 7, UpdatesPage = 8;
        public bool Preview => PreviewSwitch.IsChecked == true;
        public event Action PreviewChanged;

        public SettingsWindow(Settings s)
        {
            var place = Ground.Middle(860, 690); settings = s; DataContext = s; ground = new Ground(s, place); InitializeComponent(); Colours(Resources, dark); GlassWindow.Drags(Top);
            window = new GlassWindow("PillDock settings", this, ground.Glass) { Smallest = new Size(700, 460) };
            Button Round(string glyph, string name, Action click) { var b = new Button { Content = glyph, ToolTip = name, Focusable = false }; b.SetResourceReference(StyleProperty, "Round"); AutomationProperties.SetName(b, name); b.Click += (a, e) => click(); Frame.Children.Add(b); return b; }
            Round("\uE921", "Minimise", window.Minimise); var full = Round("\uE922", "Maximise", window.ToggleFull); Round("\uE8BB", "Close", Close); window.StateChanged += () => { full.Content = window.Full ? "\uE923" : "\uE922"; full.ToolTip = window.Full ? "Restore" : "Maximise"; };
            PreviewKeyDown += (a, e) => { if (e.Key == System.Windows.Input.Key.Escape && !e.Handled) { e.Handled = true; Close(); } };
            ground.Under(window); ground.Turned += () => { if (shut) return; Colours(Resources, dark); Dispatcher.BeginInvoke(new Action(() => { if (!shut) Nav_Changed(null, null); })); }; window.Closed += () => { shut = true; Closed?.Invoke(); }; Nav.SelectedIndex = 0; window.Place(place.Left, place.Top, place.Width, place.Height);
        }
        public IntPtr Handle => window.Handle;
        public void Show() => window.Show(); public void Close() { if (!shut) window.Close(); }
        public void Activate() { if (Native.IsIconic(Handle)) Native.ShowWindowAsync(Handle, 9); Native.SetForegroundWindow(Handle); }

        // The names the styles use, for glass instead of for a solid window.
        static void Colours(ResourceDictionary to, bool dark)
        {
            Parts.Colours(to, dark); void Put(string name, byte a, byte v) => to[name] = new SolidColorBrush(Color.FromArgb(a, v, v, v)); byte ink = (byte)(dark ? 255 : 0);
            Put("Card", (byte)(dark ? 24 : 128), 255); Put("Chosen", (byte)(dark ? 58 : 235), 255); Put("Press", (byte)(dark ? 34 : 16), ink); Put("PressOver", (byte)(dark ? 54 : 30), ink); Put("NavOver", (byte)(dark ? 20 : 84), 255); Put("NavOn", (byte)(dark ? 40 : 170), 255); Put("Bar", (byte)(dark ? 70 : 60), ink); Put("BarOver", (byte)(dark ? 120 : 110), ink); Put("Track", (byte)(dark ? 62 : 46), ink); Put("Line", (byte)(dark ? 28 : 20), ink); Put("Read", (byte)(dark ? 214 : 212), (byte)(dark ? 255 : 16));
            to["Main"] = to["Accent"]; var a = ((SolidColorBrush)to["Accent"]).Color; to["MainOver"] = new SolidColorBrush(Color.FromArgb(220, a.R, a.G, a.B));
        }
        Brush Tone(string name) => (Brush)Resources[name];
        internal static ResourceDictionary Look() => (ResourceDictionary)Application.LoadComponent(new Uri("/PillDock;component/SettingsLook.xaml", UriKind.Relative));
        void Preview_Changed(object sender, RoutedEventArgs e) => PreviewChanged?.Invoke();

        void Nav_Changed(object sender, SelectionChangedEventArgs e)
        {
            Page.Children.Clear(); if (e != null) Scroller.ScrollToTop();
            switch (Nav.SelectedIndex)
            {
                case 0:
                    // Our dock and the Windows taskbar in our glass follow the same settings; what only one of them can do is only shown there.
                    bool ours = settings.Taskbar == TaskbarKind.Dock; const string Row0 = nameof(Settings.DockRow); void Not(Action rows, bool first = false) { if (ours) When(Row0, false, rows, first); else rows(); } Card("Taskbar"); Kind(); if (settings.Taskbar == TaskbarKind.Windows) { Note(Pc.GlassTaskbar ? "Choose PillDock or Windows in glass to change how it looks." : "Choose PillDock to change how it looks."); break; }
                    if (ours)
                    {
                        Card("Shape"); Shapes(false); Not(() => When(nameof(Settings.DockHill), true, () => Slide("Slope", nameof(Settings.DockSlope), 40, 320, "{0:0}%", "Low is steep, high is long and soft.")));
                        When(Row0, true, () =>
                        {
                            Toggle("Free space", "On the drive with Windows. A click opens the cleaner.", nameof(Settings.RowDrive)); Toggle("Memory", null, nameof(Settings.RowMemory)); Toggle("Processor", "With a line for the last minute.", nameof(Settings.RowProcessor));
                            Toggle("Wi-Fi, volume, battery and time", "A click opens quick settings, or your day.", nameof(Settings.RowStatus)); When(nameof(Settings.RowStatus), true, () => Toggle("Status pill at the top as well", "The row already shows the same, so the pill at the top stays away.", nameof(Settings.StatusToo)));
                            Toggle("What is playing", null, nameof(Settings.RowSong)); Toggle("Codes from messages", "A code that has just come waits there for three minutes. One click copies it. Needs notifications in glass, on the Status pill page.", nameof(Settings.RowCode)); Toggle("Timer", "While one runs.", nameof(Settings.RowTimer));
                        });
                    }
                    Card(ours ? "Dock" : "Behaviour"); Toggle("Hide automatically", ours ? "Slides away until you rest the pointer on the bottom edge. Off keeps it there all the time." : "Slides away until you rest the pointer on the bottom edge. This is the setting of Windows itself, and it goes back to what it was when the glass goes.", nameof(Settings.DockAutoHide));
                    if (ours) When(nameof(Settings.DockAutoHide), false, () =>
                    {
                        Toggle("Keep windows above the dock", "Maximised windows end above it, so it never covers their buttons. Off lets it float over them.", nameof(Settings.DockRoom));
                        When(nameof(Settings.DockRoom), true, () => Toggle("Carry on the app's colour", "The strip beside the dock takes the colour at the bottom of the window above it. Off shows your wallpaper there.", nameof(Settings.DockBlend)));
                    });
                    Card("Size and position"); if (ours) When(Row0, true, () => { Slide("Height", nameof(Settings.RowHeight), 36, 72, "{0:0} px"); Slide("Icon size", nameof(Settings.RowIcon), 18, 52, "{0:0} px"); Below(); }, true);
                    Not(() => { Slide("Height", nameof(Settings.DockHeight), 44, 104, "{0:0} px"); Slide("Icon size", nameof(Settings.IconSize), 20, 72, "{0:0} px"); Slide("Minimum width", nameof(Settings.DockWidth), 0, 1800, "{0:0} px", "At 0 it fits its icons."); if (ours) When(nameof(Settings.DockHill), false, Below); else Below(); }, true); void Below() => Slide("Space below", nameof(Settings.DockMargin), 0, 60, "{0:0} px");
                    Card("Icons"); Toggle("Magnify on hover", "Icons swell under the pointer, like the Mac dock.", nameof(Settings.Magnify)); if (ours) { Toggle("Show open windows", "Rest on an app to see a small live picture of each window it has open.", nameof(Settings.Previews)); Toggle("Search button", null, nameof(Settings.ShowSearch)); }
                    Card("Start"); Toggle("Show the linked phone", "Your phone's battery, shortcuts and latest items beside Start, from Phone Link.", nameof(Settings.ShowPhone));
                    if (ours) Note("Right-click an icon in the dock to pin, unpin or move it."); break;
                case 1:
                    if (settings.RowTells) { Card("Row of pills"); Toggle("Status pill at the top as well", "Your dock is a row of pills and already shows the same, so this one stays away.", nameof(Settings.StatusToo)); }
                    Card("Shape"); Shapes(true); When(nameof(Settings.StatusHill), true, () => Slide("Slope", nameof(Settings.StatusSlope), 40, 320, "{0:0}%", "Low is steep, high is long and soft."));
                    Card("Status pill"); Toggle("Show the status pill", "Notifications, Bluetooth, Wi-Fi, volume, battery, date and time.", nameof(Settings.StatusEnabled));
                    Toggle("Hide automatically", "Slides away until you rest the pointer on the top edge where it sits. Off keeps it there all the time.", nameof(Settings.StatusAutoHide));
                    When(nameof(Settings.StatusAutoHide), false, () =>
                    {
                        Toggle("Keep windows below it", "Maximised windows begin below it, so it never covers their tabs and buttons. Off lets it float over them.", nameof(Settings.StatusRoom));
                        When(nameof(Settings.StatusRoom), true, () => Toggle("Carry on the app's colour", "The strip beside it takes the colour at the top of the window below. Off shows your wallpaper there.", nameof(Settings.StatusBlend)));
                    });
                    Toggle("Camera and microphone", "A sign in the pill while a program uses one of them.", nameof(Settings.ShowSenses));
                    Toggle("Show what just changed", "The volume, the charger, a USB drive or a finished download, for a moment.", nameof(Settings.ShowMoments));
                    Toggle("Show what is playing", "The song in the pill, and its card above your notifications.", nameof(Settings.ShowMedia));
                    Choice("Full-screen player", "Appears by itself when you leave the PC alone while music plays. Esc or a click beside it closes it.", settings.PlayerAfter, v => settings.PlayerAfter = v, v => v switch { PlayerWait.Never => "Never", PlayerWait.TwoMinutes => "2 min", _ => "5 min" });
                    Card("Notifications"); Toggle("Show new notifications in glass", "They drop down from the top with the same buttons Windows gives them. Off leaves them to Windows.", nameof(Settings.NoticePopups)); When(nameof(Settings.NoticePopups), true, () => Choice("Sound", "For apps that send theirs silently. The others keep the sound of Windows.", settings.NoticeSound, v => { settings.NoticeSound = v; Chime.Play(v); })); Hush();
                    Card("Size and position"); Slide("Height", nameof(Settings.StatusHeight), 28, 60, "{0:0} px"); When(nameof(Settings.StatusHill), false, () => Slide("Space above", nameof(Settings.StatusTop), 0, 80, "{0:0} px"));
                    Choice("Position", "In the middle of the top edge, or in its right corner.", settings.StatusPlace, v => { settings.StatusPlace = v; Nav_Changed(null, null); });
                    if (settings.StatusPlace == PillPlace.Right) Slide("Space to the right", nameof(Settings.StatusRight), 0, 400, "{0:0} px"); break;
                case 2:
                    Card("PillDock Files"); Toggle("Open from the folder icon in the dock", "Off opens File Explorer from there.", nameof(Settings.FilesFromDock)); DefaultFiles(); Buttons(("Open PillDock Files", () => Files.FilesApp.Launch()));
                    Card("Good to know"); foreach (var (keys, what) in new[] { ("Space", "Look into a file without opening it"), ("Ctrl+F", "Search here; Enter also looks in all folders below"), ("Ctrl+T", "New tab"), ("Ctrl+Shift+D", "Two folders side by side"), ("F2", "Rename, also many at once"), ("Ctrl+Z", "Take back what was moved, renamed or deleted") }) Row(what, null, new TextBlock { Text = keys, Foreground = Tone("Quiet") }); break;
                case 3:
                    Card("Instead of Windows"); Toggle("Start with the Windows key", "Off gives the key back to the Windows Start menu.", nameof(Settings.WindowsKey)); Toggle("Alt+Tab", "All open windows as live pictures in glass.", nameof(Settings.SwitchWindows)); Toggle("Emoji with Win and .", null, nameof(Settings.EmojiKey)); Toggle("What you copied with Win+V", null, nameof(Settings.ClipKey)); Toggle("Windows settings in glass", "Win+I and the gears open PillDock's light version. Off opens the one of Windows.", nameof(Settings.GlassSettings));
                    Card("Privacy"); Toggle("Remember what I copy", "The last 25 things, in memory only. What password managers mark as private is never kept.", nameof(Settings.ClipHistory)); Note("While a program with administrator rights is in front, Windows answers these keys itself."); break;
                case 4:
                    Card("Theme"); Choice("Glass", "Adaptive picks light or dark from what is behind each pill.", settings.Theme, v => settings.Theme = v); Choice("Settings windows", "This one and the settings of Windows. Background picks light or dark from what is behind them.", settings.OwnTheme, v => settings.OwnTheme = v, v => v == GlassTheme.Adaptive ? "Background" : v.ToString(), "Own");
                    Card("Material"); Slide("Transparency", nameof(Settings.Transparency), 0, 100, "{0:0}%"); Slide("Extra blur", nameof(Settings.Blur), 0, 100, "{0:0}%", "Added to the blur Windows always applies.");
                    Slide("Shadow", nameof(Settings.Shadow), 0, 100, "{0:0}%"); Toggle("Glass border", null, nameof(Settings.Border)); break;
                case 5:
                    Card("Movement"); Slide("Animation speed", nameof(Settings.AnimationSpeed), 40, 250, "{0:0}%"); Slide("Wait before showing", nameof(Settings.RevealDelay), 0, 1000, "{0:0} ms", "How long the pointer rests at the edge. Pushing on against the bottom edge brings the dock at once."); Slide("Wait before hiding", nameof(Settings.HideDelay), 100, 5000, "{0:0} ms");
                    Card("System"); Toggle("Show on every display", "Off shows the pills on the main display only.", nameof(Settings.AllDisplays)); StartWithWindows();
                    Card(null); Buttons(("Reset to defaults", settings.Reset), ("Exit PillDock", () => Application.Current.Shutdown())); break;
                case 6:
                    Card("Windows taskbar"); Kind(); if (!Pc.GlassTaskbar) { Note(NoGlass); TaskbarSettings(); break; } Slide("Corner roundness", nameof(Settings.Roundness), 20, 100, "{0:0}%"); Toggle("Magnify on hover", "Icons swell under the pointer, like in our dock.", nameof(Settings.Magnify));
                    Toggle("Tray and clock", "The status pill at the top already shows the time, Wi-Fi, volume and battery. Without that pill they always stay.", nameof(Settings.TaskbarTray)); Toggle("Weather and widgets", null, nameof(Settings.TaskbarWidgets));
                    Note("With the glass on, every button is still the one from Windows. Transparency, blur and shadow come from the Glass page. Light or dark follows Windows, so the clock stays readable.");
                    TaskbarSettings(); break;
            }
            if (Nav.SelectedIndex == PhonePage) Phones();
            if (Nav.SelectedIndex == UpdatesPage) Updates();
            Page.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160)));
        }

        // ---- the phone

        readonly System.Windows.Threading.DispatcherTimer counting = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; TextBlock rest; bool called;
        void Phones()
        {
            if (!called) { called = true; Phone.Phones.Changed += Rang; counting.Tick += (s, e) => { if (Nav.SelectedIndex != PhonePage) { counting.Stop(); return; } if (Phone.Phones.Code == null) Nav_Changed(null, null); else rest.Text = Left(); }; Closed += () => { Phone.Phones.Changed -= Rang; counting.Stop(); Phone.Phones.EndPairing(); }; }
            counting.Stop(); Card("Android phone"); Toggle("Use your phone with this PC", "Share files both ways, and use the phone as mouse, keyboard and remote control, or to lock the PC. Off closes the door completely.", nameof(Settings.PhoneRemote));
            When(nameof(Settings.PhoneRemote), true, () =>
            {
                Toggle("Also by Bluetooth", Phone.Phones.Radio ? "For when the phone and this PC share no Wi-Fi. Pair the two once in the Bluetooth settings of Windows." : settings.PhoneBluetooth ? "Works once Bluetooth is there and switched on. Until then, only Wi-Fi does." : "Now only through the same Wi-Fi.", nameof(Settings.PhoneBluetooth));
                Toggle("Share screens", "Shows this screen on the phone, where you can touch it, and the phone's screen in a window here. PillDock says so whenever a phone begins to look. Only by Wi-Fi.", nameof(Settings.PhoneScreen));
                if (Phone.Phones.Problem is string wrong) Row("It doesn't work yet", wrong, new TextBlock());
                if (Phone.Phones.Code is string code)
                {
                    var big = new TextBlock { Text = code[..4] + " " + code[4..], FontSize = 30, FontWeight = FontWeights.SemiBold, FontFamily = new FontFamily("Cascadia Mono, Consolas") }; Row("Type this code into the app", "It works once. Show it to nobody else: whoever has it can use this PC.", big);
                    rest = new TextBlock { Foreground = Tone("Quiet"), Text = Left() }; Row("If the app doesn't find this PC", "Type in its address: " + string.Join(" or ", Phone.Host.Addresses().Take(3)), rest); counting.Start(); Buttons(("Cancel", Phone.Phones.EndPairing));
                }
                else Buttons(("Pair a phone", Phone.Phones.BeginPairing), ("Get the app", () => Overlays.Parts.Open(Updater.Page + "/tree/main/android#readme")));
            });
            if (!settings.PhoneRemote) return; var phones = Phone.Phones.All; if (phones.Count > 0) Card("Paired phones");
            foreach (var p in phones)
            {
                int waiting = Phone.Phones.Waiting(p.Id); var both = new StackPanel { Orientation = Orientation.Horizontal }; void Press(string text, Action run) { var b = new Button { Content = text, Margin = new Thickness(8, 0, 0, 0) }; AutomationProperties.SetName(b, text + ": " + p.Name); b.Click += (s, e) => run(); both.Children.Add(b); }
                Press("Send files", () => Phone.Phones.Pick(p)); Press("Remove", () => Phone.Phones.Forget(p.Id)); string seen = Catalog.When(p.Seen);
                Row(p.Name, (Phone.Phones.IsHere(p.Id) ? "Connected" : "Last seen " + char.ToLower(seen[0]) + seen[1..]) + (waiting > 0 ? $". {waiting} {(waiting == 1 ? "file waits" : "files wait")} until you open the app" : ""), both);
            }
            Note("Files from the phone land in your Downloads folder. Windows may ask once whether PillDock may use the network: allow it, or the phone can't get through. The phone can't unlock the PC, and it can't control programs with administrator rights, such as the Task Manager.");
            static string Left() { var t = Phone.Phones.Until - DateTime.UtcNow; return t <= TimeSpan.Zero ? "" : $"{(int)t.TotalMinutes}:{t.Seconds:00} left"; }
        }
        void Rang() => Dispatcher.BeginInvoke(new Action(() => { if (!shut && Nav.SelectedIndex == PhonePage) Nav_Changed(null, null); }));

        // ---- updates

        readonly System.Windows.Threading.DispatcherTimer watching = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; TextBlock news; Border filled; bool wired;
        // For the self-test.
        internal string News => news?.Text; internal Button CheckButton { get; private set; } internal Button RestartButton { get; private set; }

        void Updates()
        {
            if (!wired) { wired = true; Updater.Changed += Again; watching.Tick += (s, e) => Follow(); Closed += () => { Updater.Changed -= Again; watching.Stop(); }; }
            var u = Updater.State; Card("PillDock " + Setup.Version); news = new TextBlock { Foreground = Tone("Quiet"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 2) }; card.Children.Add(news);
            filled = new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tone("Accent"), HorizontalAlignment = HorizontalAlignment.Left, Width = 0 }; card.Children.Add(new Border { Height = 4, CornerRadius = new CornerRadius(2), Background = Tone("Line"), Margin = new Thickness(0, 8, 0, 0), Child = filled, Visibility = Updater.Busy ? Visibility.Visible : Visibility.Collapsed });
            var row = new WrapPanel { Margin = new Thickness(0, 12, 0, 12) }; CheckButton = new Button { Content = Updater.Busy ? "Looking\u2026" : "Check now", IsEnabled = !Updater.Busy, Margin = new Thickness(0, 0, 10, 0) }; CheckButton.Click += (s, e) => _ = Updater.Check(true); RestartButton = null;
            if (Updater.Ready) { RestartButton = new Button { Content = "Update now", Margin = new Thickness(0, 0, 10, 0) }; RestartButton.SetResourceReference(StyleProperty, "Primary"); RestartButton.Click += (s, e) => ((App)Application.Current).UpdateNow(); row.Children.Add(RestartButton); }
            row.Children.Add(CheckButton); if (Updater.Newer && !Updater.CanInstall) { var get = new Button { Content = "Open the download page" }; get.Click += (s, e) => Overlays.Parts.Open(Updater.Page + "/releases/latest"); row.Children.Add(get); } card.Children.Add(row);
            Toggle("Update automatically", "Looks for a new version every few hours and installs it when you are not using the PC.", nameof(Settings.AutoUpdate)); Follow(); if (Updater.Busy) watching.Start(); else watching.Stop();
            if (!string.IsNullOrWhiteSpace(u.Notes)) { Card(Updater.Newer ? "New in " + u.Latest : "What's new"); var n = WelcomeWindow.Write(u.Notes); n.Margin = new Thickness(0, 10, 0, 6); card.Children.Add(n); }
            Card("About"); Buttons(("Website", () => Overlays.Parts.Open(Updater.Site)), ("Source code", () => Overlays.Parts.Open(Updater.Page)), ("Terms", ShowTerms));
        }

        // Beside the settings, on the same glass.
        void ShowTerms()
        {
            var root = new Border { Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)), CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; root.Resources.MergedDictionaries.Add(Look()); Colours(root.Resources, dark); System.Windows.Documents.TextElement.SetFontFamily(root, new FontFamily("Segoe UI Variable Text, Segoe UI")); System.Windows.Documents.TextElement.SetFontSize(root, 14); root.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Ink");
            var terms = new GlassWindow("PillDock terms", root, ground.Glass, Handle) { Smallest = new Size(420, 320) }; var close = new Button { Content = "\uE8BB", Focusable = false, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center }; close.SetResourceReference(StyleProperty, "Round"); AutomationProperties.SetName(close, "Close"); close.Click += (s, e) => terms.Close();
            var top = GlassWindow.Drags(new DockPanel { Height = 54, Background = new SolidColorBrush(Color.FromArgb(1, 128, 128, 128)) }); DockPanel.SetDock(close, Dock.Right); top.Children.Add(close); top.Children.Add(new TextBlock { Text = "Terms", FontSize = 16, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 0, 0) });
            var all = new DockPanel(); DockPanel.SetDock(top, Dock.Top); all.Children.Add(top); all.Children.Add(new ScrollViewer { Padding = new Thickness(26, 2, 20, 20), Margin = new Thickness(0, 0, 6, 10), VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = WelcomeWindow.Write(Terms.Text) }); root.Child = all; root.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; terms.Close(); } };
            var a = window.Area; int w = (int)(620 * window.Scale), h = (int)(640 * window.Scale); terms.Place(a.Left + (a.Width - w) / 2, a.Top + (a.Height - h) / 2, w, h); terms.Show();
        }
        void Again() { if (Nav.SelectedIndex == UpdatesPage) Nav_Changed(null, null); }
        void Follow()
        {
            var u = Updater.State; double done = Updater.Progress; if (filled?.Parent is Border b && b.ActualWidth > 0) filled.Width = b.ActualWidth * done;
            news.Text = Updater.Busy ? done > 0 ? $"Downloading the new version, {done:0%}" : "Asking GitHub for the newest version" : u.Error != null ? u.Error + ". It is tried again later." : Updater.Ready ? $"Version {u.Latest} is ready. It installs by itself when you step away, or right now if you like." : Updater.Newer && u.Skip == u.Latest ? $"Version {u.Latest} didn't start properly here, so PillDock went back to this one." : Updater.Newer ? $"Version {u.Latest} is out." + (Updater.CanInstall ? "" : Setup.OneFile ? " PillDock can't write to its folder, so please replace the file yourself." : " This copy was built from source, so it doesn't update itself.") : u.Checked == default ? "Not checked yet" : "You have the newest version. Last checked " + char.ToLower(Catalog.When(u.Checked)[0]) + Catalog.When(u.Checked).Substring(1) + ".";
        }

        // ---- building blocks

        void Card(string title)
        {
            if (title != null) Page.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Margin = new Thickness(4, Page.Children.Count == 0 ? 0 : 20, 0, 8) });
            card = new StackPanel(); Page.Children.Add(new Border { Background = Tone("Card"), CornerRadius = new CornerRadius(14), Padding = new Thickness(18, 4, 18, 4), Margin = new Thickness(0, title == null ? 20 : 0, 0, 0), Child = card });
        }
        void Note(string text) => Page.Children.Add(new TextBlock { Text = text, Foreground = Tone("Quiet"), FontSize = 13, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4, 12, 0, 0) });

        void Row(string title, string hint, FrameworkElement control)
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 18, 0) };
            words.Children.Add(new TextBlock { Text = title });
            if (hint != null) words.Children.Add(new TextBlock { Text = hint, FontSize = 12, Foreground = Tone("Quiet"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var row = new DockPanel { Margin = new Thickness(0, 11, 0, 11) }; DockPanel.SetDock(control, Dock.Right); control.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(control); row.Children.Add(words);
            if (card.Children.Count > 0 || card.Parent is StackPanel && card.Tag == null) card.Children.Add(new Border { Height = 1, Background = Tone("Line") });
            card.Children.Add(row); AutomationProperties.SetName(control, title);
        }

        // Rows that only mean something while another setting is on, or off. "First" says that nothing stands above them.
        void When(string property, bool on, Action rows, bool first = false)
        {
            var outer = card; var inner = new StackPanel { Tag = first ? "first" : null }; outer.Children.Add(inner); card = inner; rows(); card = outer; inner.SetBinding(VisibilityProperty, new Binding(property) { Converter = new Same(v => (bool)v == on ? Visibility.Visible : Visibility.Collapsed, null) });
        }
        sealed class Same : IValueConverter
        {
            readonly Func<object, object> to, back; public Same(Func<object, object> to, Func<object, object> back) { this.to = to; this.back = back; }
            public object Convert(object v, Type t, object p, System.Globalization.CultureInfo c) => to(v); public object ConvertBack(object v, Type t, object p, System.Globalization.CultureInfo c) => back(v);
        }

        // The shapes of the dock or the status pill, each with a small drawing of itself at the edge of the screen.
        void Shapes(bool top)
        {
            var row = new System.Windows.Controls.Primitives.UniformGrid { Columns = top ? 4 : 5, Margin = new Thickness(-8, 10, -8, 10) }; Color tone = ((SolidColorBrush)Resources["Ink"]).Color;
            foreach (DockShape shape in Enum.GetValues(typeof(DockShape)))
            {
                if (top && shape == DockShape.Row) continue;
                const double w = 104, h = 17, foot = 34; double side = shape switch { DockShape.Soft => 34, DockShape.Medium => 22, _ => 11 }, body = 44 + 2 * side; var ink = new SolidColorBrush(Color.FromArgb(225, tone.R, tone.G, tone.B)); var fill = new SolidColorBrush(Color.FromArgb((byte)(dark ? 40 : 26), tone.R, tone.G, tone.B)); bool pills = shape == DockShape.Row;
                var draw = new DrawingGroup(); draw.Children.Add(new GeometryDrawing(Brushes.Transparent, null, new RectangleGeometry(new Rect(0, 0, w + 24, foot + 2)))); draw.Children.Add(new GeometryDrawing(null, new Pen(new SolidColorBrush(Color.FromArgb(90, tone.R, tone.G, tone.B)), 1.4), new LineGeometry(new Point(0, foot + .7), new Point(w + 24, foot + .7)))); if (top) draw.Transform = new ScaleTransform(1, -1);
                if (pills) foreach (var (x, wide) in new[] { (6.0, 24.0), (34, 60), (98, 24) }) draw.Children.Add(new GeometryDrawing(fill, new Pen(ink, 1.4), new RectangleGeometry(new Rect(x, foot - h - 4, wide, h), h / 2, h / 2)));
                else if (shape == DockShape.Pill) draw.Children.Add(new GeometryDrawing(fill, new Pen(ink, 1.4), new RectangleGeometry(new Rect((w + 24 - 66) / 2, foot - h - 4, 66, h), h / 2, h / 2)));
                else { double left = (w + 24 - body) / 2; draw.Children.Add(new GeometryDrawing(fill, null, Glass.Slope.Hill(left, foot - h, body, h, side, 0, true))); draw.Children.Add(new GeometryDrawing(null, new Pen(ink, 1.4), Glass.Slope.Hill(left, foot - h, body, h, side, 0, false))); }
                for (int i = -1; i <= 1; i++) draw.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point((w + 24) / 2 + i * 12, foot - h / 2 - (shape == DockShape.Pill || pills ? 4 : 0)), 2.6, 2.6)));
                if (pills) foreach (double x in new[] { 13.0, 23, 105, 115 }) draw.Children.Add(new GeometryDrawing(ink, null, new EllipseGeometry(new Point(x, foot - h / 2 - 4), 1.7, 1.7)));
                string name = shape switch { DockShape.Row => "Row of pills", DockShape.Pill => "Pill", DockShape.Soft => "Soft slope", DockShape.Medium => "Medium slope", _ => "Steep slope" };
                var face = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; face.Children.Add(new Image { Source = new DrawingImage(draw), Height = 38, Stretch = Stretch.Uniform }); face.Children.Add(new TextBlock { Text = name, FontSize = top ? 12.5 : 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 5, 0, 1) });
                var r = new RadioButton { Content = face, GroupName = top ? "StatusShape" : "Shape", Margin = new Thickness(top ? 4 : 1, 0, top ? 4 : 1, 0), HorizontalContentAlignment = HorizontalAlignment.Center }; AutomationProperties.SetName(r, name);
                r.SetBinding(RadioButton.IsCheckedProperty, new Binding(top ? nameof(Settings.StatusShape) : nameof(Settings.Shape)) { Converter = new Same(v => shape.Equals(v), v => (bool)v ? shape : Binding.DoNothing) }); row.Children.Add(r);
            }
            card.Children.Add(row);
        }

        void Toggle(string title, string hint, string property) { var c = new CheckBox(); c.SetBinding(CheckBox.IsCheckedProperty, new Binding(property)); Row(title, hint, c); }

        void Slide(string title, string property, double min, double max, string format, string hint = null)
        {
            var s = new Slider { Minimum = min, Maximum = max, Width = 200, SmallChange = (max - min) / 50, LargeChange = (max - min) / 10 }; s.SetBinding(Slider.ValueProperty, new Binding(property));
            var v = new TextBlock { Width = 62, TextAlignment = TextAlignment.Right, Foreground = Tone("Quiet"), VerticalAlignment = VerticalAlignment.Center }; v.SetBinding(TextBlock.TextProperty, new Binding(property) { StringFormat = format });
            var both = new StackPanel { Orientation = Orientation.Horizontal }; both.Children.Add(s); both.Children.Add(v); Row(title, hint, both); AutomationProperties.SetName(s, title);
        }

        // Which taskbar there is: ours, the one from Windows in our glass, or the plain one.
        void Kind() => Choice("Use", settings.Taskbar switch { TaskbarKind.Dock => "PillDock's own dock takes the place of the Windows taskbar.", TaskbarKind.Glass => "The Windows taskbar with PillDock's glass.", _ => "The Windows taskbar as it comes." }, settings.Taskbar, v => { settings.Taskbar = v; Dispatcher.BeginInvoke(new Action(() => Nav_Changed(null, null))); }, v => v switch { TaskbarKind.Dock => "PillDock", TaskbarKind.Glass => Pc.GlassTaskbar ? "Windows in glass" : null, _ => "Plain Windows" });
        void TaskbarSettings() { Card(null); Buttons(("Windows taskbar settings", () => Process.Start(new ProcessStartInfo("ms-settings:taskbar") { UseShellExecute = true }))); }
        static string NoGlass => !Pc.Eleven ? "Glass for the Windows taskbar itself needs Windows 11. PillDock's own dock has the same glass and works here too."
            : "This PC has an ARM processor, and this PillDock is the one for Intel and AMD. Glass for the Windows taskbar comes with the ARM version, which the next update brings by itself.";

        void Choice<T>(string title, string hint, T now, Action<T> pick, Func<T, string> name = null, string group = null) where T : struct, Enum
        {
            var bar = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (T t in Enum.GetValues(typeof(T)))
            {
                string label = name == null ? t.ToString() : name(t); if (label == null) continue; // not on this PC
                var r = new RadioButton { Content = label, GroupName = group ?? typeof(T).Name, IsChecked = t.Equals(now) }; r.Checked += (s, e) => pick(t); bar.Children.Add(r);
            }
            Row(title, hint, new Border { Background = Tone("Line"), CornerRadius = new CornerRadius(10), Padding = new Thickness(3), Child = bar });
        }

        // Do not disturb, with how long it still lasts.
        bool hears;
        void Hush()
        {
            if (!hears) { hears = true; Quiet.Changed += Heard; Closed += () => Quiet.Changed -= Heard; Quiet.Look(); }
            var c = new CheckBox { IsChecked = Quiet.On }; c.Click += (s, e) => _ = c.IsChecked == true ? Quiet.Begin(null) : Quiet.Stop(); Row("Do not disturb", Quiet.On ? Quiet.Words + ". New notifications wait quietly in the list." : "New notifications wait quietly in the list. Choose a time and it ends by itself.", c);
            var row = new WrapPanel { Margin = new Thickness(0, 0, 0, 10) }; foreach (var (name, brief, end) in Quiet.Choices) if (end() is DateTime) { var b = new Button { Content = brief, Margin = new Thickness(0, 0, 8, 0) }; AutomationProperties.SetName(b, "Do not disturb: " + name); b.Click += (s, e) => _ = Quiet.Begin(end()); row.Children.Add(b); } card.Children.Add(row);
        }
        void Heard() { if (Nav.SelectedIndex == 1) Nav_Changed(null, null); }

        void StartWithWindows()
        {
            var c = new CheckBox { IsChecked = Startup.Enabled }; c.Click += (s, e) => { Startup.Enabled = c.IsChecked == true; c.IsChecked = Startup.Enabled; };
            Row("Start with Windows", null, c);
        }

        // This changes how Windows opens folders, so it is only done when somebody asks for it here.
        void DefaultFiles()
        {
            bool here = Setup.Installed; var c = new CheckBox { IsChecked = Files.Default.On, IsEnabled = here || Files.Default.On }; c.Click += (s, e) => { try { Files.Default.Set(c.IsChecked == true); } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.IO.IOException || ex is System.Security.SecurityException) { Log.Error("default", ex); } c.IsChecked = Files.Default.On; };
            Row("Open all folders in PillDock Files", here ? "Also Win+E, the Recycle Bin and “show in folder” in other programs. Off brings File Explorer back." : "Only for an installed PillDock.", c);
        }

        void Buttons(params (string text, Action run)[] all)
        {
            var row = new WrapPanel { Margin = new Thickness(0, 10, 0, 10) };
            foreach (var (text, run) in all) { var b = new Button { Content = text, Margin = new Thickness(0, 0, 10, 0) }; b.Click += (s, e) => { run(); if (IsLoaded) Nav_Changed(null, null); }; row.Children.Add(b); }
            card.Children.Add(row);
        }
    }
}
