using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // A page inside the quick panel: back, a title, its switch, and a list that keeps itself up to date.
    abstract class PanelPage : StackPanel
    {
        protected readonly SystemInfo Info; protected readonly StackPanel List = new StackPanel(); readonly Button again; readonly RotateTransform turn = new RotateTransform(); readonly DispatcherTimer soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; bool searching;
        public ToggleButton Switch { get; } public Button Back { get; } public Dictionary<string, PanelRow> Rows { get; } = new Dictionary<string, PanelRow>();
        protected bool Here { get; private set; }

        protected PanelPage(SystemInfo info, string title, Action back, string more, string page, bool flips = true, bool looks = true)
        {
            Info = info; var head = new DockPanel { Margin = new Thickness(2, 0, 6, 8), Height = 36 };
            Back = Parts.Button("Round", "\uE72B", "Back", back); Back.FontSize = 13; DockPanel.SetDock(Back, Dock.Left); head.Children.Add(Back);
            if (flips)
            {
                Switch = new ToggleButton { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) }; Switch.SetResourceReference(StyleProperty, "Switch"); AutomationProperties.SetName(Switch, title); DockPanel.SetDock(Switch, Dock.Right); head.Children.Add(Switch);
                Switch.Click += async (s, e) => { bool to = Switch.IsChecked == true; Switch.IsEnabled = false; bool done = await Flip(to); Switch.IsEnabled = true; if (!done) Switch.IsChecked = !to; Refresh(); };
                again = Parts.Button("Round", "\uE72C", "Look again", Search); again.FontSize = 14; again.ToolTip = "Look again"; again.RenderTransform = turn; again.RenderTransformOrigin = new Point(.5, .5); DockPanel.SetDock(again, Dock.Right); if (looks) head.Children.Add(again);
            }
            var name = Parts.Text(title, 15, true); name.Margin = new Thickness(6, 0, 0, 1); head.Children.Add(name); Children.Add(head);
            Children.Add(new ScrollViewer { Content = List, MaxHeight = 380, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            var foot = Parts.Button("Row", Parts.Text(more, 11.5, false, "Quiet"), more, () => Parts.Open(page)); foot.Padding = new Thickness(12, 5, 12, 6); foot.HorizontalAlignment = HorizontalAlignment.Left; foot.Margin = new Thickness(2, 6, 0, -4); Children.Add(foot);
            soon.Tick += (s, e) => { soon.Stop(); if (Here) Refresh(); };
            Loaded += (s, e) => { Here = true; info.Changed += Refresh; Begin(); Refresh(); }; Unloaded += (s, e) => { Here = false; info.Changed -= Refresh; soon.Stop(); End(); Spin(false); }; // an endless turn would go on unseen
        }
        // Many reports arrive in a burst, from any thread; the list is brought up to date once.
        protected void Later() => Dispatcher.BeginInvoke(new Action(() => { if (Here && !soon.IsEnabled) soon.Start(); }));

        protected abstract Task<bool> Flip(bool on); protected abstract void Begin(); protected abstract void End(); protected abstract void Search(); public abstract void Refresh();

        protected void Spin(bool on)
        {
            if (on == searching || again == null) return;
            searching = on; again.IsEnabled = !on; if (on && Here) turn.BeginAnimation(RotateTransform.AngleProperty, new DoubleAnimation(0, 360, TimeSpan.FromMilliseconds(1100)) { RepeatBehavior = RepeatBehavior.Forever }); else turn.BeginAnimation(RotateTransform.AngleProperty, null);
        }

        // Puts rows in order without disturbing one that is being used.
        protected void Arrange(List<UIElement> wanted)
        {
            var open = Rows.Values.FirstOrDefault(r => r.IsKeyboardFocusWithin || r.Busy);
            if (open != null && wanted.Contains(open) && List.Children.Contains(open)) { foreach (var e in wanted) if (!List.Children.Contains(e)) List.Children.Add(e); foreach (var e in List.Children.Cast<UIElement>().Where(e => !wanted.Contains(e)).ToList()) List.Children.Remove(e); return; }
            if (List.Children.Cast<UIElement>().SequenceEqual(wanted)) return;
            List.Children.Clear(); foreach (var e in wanted) List.Children.Add(e);
        }
        protected PanelRow Row(string key, Action<PanelRow> press) { if (Rows.TryGetValue(key, out var r)) return r; r = new PanelRow(); var it = r; r.Head.Click += (s, e) => press(it); return Rows[key] = r; }
        protected void Only(PanelRow r) { foreach (var o in Rows.Values) if (o != r) o.Fold(); }
        protected static TextBlock Heading(string s) { var t = Parts.Text(s, 12, true, "Quiet"); t.Margin = new Thickness(12, 8, 0, 5); return t; }
        protected static TextBlock Remark(string s) { var t = Parts.Text(s, 12.5, false, "Quiet"); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(24, 16, 24, 18); return t; }
        // Asks once more on the same button before something is lost.
        public static Button Careful(string text, string sure, Action act)
        {
            Button b = null; bool asked = false; b = Parts.Button("Text", text, text, () => { if (asked) act(); else { asked = true; b.Content = sure; AutomationProperties.SetName(b, sure); } }); b.LostKeyboardFocus += (s, e) => { asked = false; b.Content = text; }; return b;
        }
    }

    // A network or device. Pressing it opens the space below its name, where everything about it happens.
    sealed class PanelRow : Border
    {
        readonly TextBlock faint = Parts.Symbol("", 16), symbol = Parts.Symbol("", 16), side = Parts.Symbol("", 12, "Quiet"), name = Parts.Text("", 13, true), detail = Parts.Text("", 11.5, false, "Quiet"); readonly StackPanel body = new StackPanel { Margin = new Thickness(12, 0, 12, 12), Visibility = Visibility.Collapsed }; string said, told; // told: how the last attempt went, kept until the next one
        public Button Head { get; } public StackPanel Body => body; public bool Open => body.Visibility == Visibility.Visible; public bool Busy { get; private set; } public string Detail => detail.Text; public object Item;

        public PanelRow()
        {
            CornerRadius = new CornerRadius(18); Margin = new Thickness(4, 0, 4, 5); this.Colour(BackgroundProperty, "Tile"); faint.Opacity = .32; detail.TextWrapping = TextWrapping.Wrap;
            var picture = new Grid { Width = 26 }; picture.Children.Add(faint); picture.Children.Add(symbol); var words = new StackPanel { Margin = new Thickness(9, 0, 6, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(name); words.Children.Add(detail);
            var row = new DockPanel(); DockPanel.SetDock(picture, Dock.Left); DockPanel.SetDock(side, Dock.Right); row.Children.Add(picture); row.Children.Add(side); row.Children.Add(words); Head = Parts.Button("Row", row, "", () => { }); Head.Padding = new Thickness(11, 7, 15, 8); Shape.SetCorner(Head, new CornerRadius(18));
            var all = new StackPanel(); all.Children.Add(Head); all.Children.Add(body); Child = all;
        }
        public void Show(string glyph, string under, string title, string about, string mark, bool on)
        {
            symbol.Text = glyph; faint.Text = under ?? ""; name.Text = title; side.Text = mark ?? ""; symbol.Colour(TextBlock.ForegroundProperty, on ? "Accent" : "Ink"); said = about; if (!Busy) detail.Text = on ? about : told ?? about; AutomationProperties.SetName(Head, title + ", " + detail.Text);
        }
        public void Working(string what) { Busy = what != null; if (Busy) told = null; detail.Text = what ?? said; body.IsEnabled = !Busy; }
        public void Tell(string what) { Busy = false; body.IsEnabled = true; told = detail.Text = what; }
        public void Fold() { if (Busy) return; body.Visibility = Visibility.Collapsed; body.Children.Clear(); }
        public void Unfold(params UIElement[] parts) { if (!Busy) { told = null; detail.Text = said; } body.Children.Clear(); foreach (var p in parts) body.Children.Add(p); body.Visibility = Visibility.Visible; body.IsEnabled = true; }
        public static StackPanel Side(params Button[] all) { var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right }; foreach (var b in all) { b.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(b); } return row; }
    }

    sealed class WifiPage : PanelPage
    {
        DispatcherTimer rescan; bool first = true;
        public WifiPage(SystemInfo info, Action back) : base(info, "Wi-Fi", back, "More Wi-Fi settings", "ms-settings:network-wifi") { }

        protected override Task<bool> Flip(bool on) => Info.SetWifi(on);
        protected override void Begin() { Wireless.Changed += Later; rescan = new DispatcherTimer { Interval = TimeSpan.FromSeconds(12) }; rescan.Tick += (s, e) => { if (Info.WifiOn && !Rows.Values.Any(r => r.Busy)) _ = Wireless.Scan(); }; rescan.Start(); Search(); }
        protected override void End() { Wireless.Changed -= Later; rescan.Stop(); }
        protected override async void Search() { if (!Info.WifiOn && Wireless.Samples == null) return; Spin(true); await Wireless.Scan(); await Task.Delay(Wireless.Samples != null ? 300 : 4200); Spin(false); if (Here) Refresh(); }

        bool wasOn;
        public override async void Refresh()
        {
            bool on = Info.WifiOn || Wireless.Samples != null; if (Switch.IsEnabled) Switch.IsChecked = on; if (on && !wasOn && !first) Search(); wasOn = on; first = false;
            if (!on) { Rows.Clear(); Arrange(new List<UIElement> { Remark(Info.HasWifi ? "Wi-Fi is off" : "This PC has no Wi-Fi") }); return; }
            List<WifiNetwork> all; try { all = await Wireless.Nearby(); } catch (Exception ex) { Log.Error("wifi list", ex); return; }
            if (!Here) return;
            var show = new List<UIElement>();
            foreach (var w in all.Where(w => w.Connected || w.Quality > 0).Take(24))
            {
                var r = Row(w.Name, Press); r.Item = w; string safe = w.Lock == WifiLock.Open ? "Open, not protected" : w.Lock == WifiLock.Work ? "Work or school network" : "Protected";
                r.Show(w.Bars switch { 4 => "\uE701", 3 => "\uE874", 2 => "\uE873", _ => "\uE872" }, w.Bars < 4 ? "\uE701" : null, w.Name, w.Connected ? "Connected" : w.Saved ? "Saved" : safe, w.Connected ? "\uE73E" : w.Lock == WifiLock.Open ? null : "\uE72E", w.Connected);
                if (show.Count == 0 && w.Connected) { show.Add(r); if (all.Count > 1) show.Add(nearby ??= Heading("Nearby networks")); } else show.Add(r);
            }
            foreach (var gone in Rows.Where(p => !show.Contains(p.Value) && !p.Value.Busy).Select(p => p.Key).ToList()) Rows.Remove(gone);
            if (show.Count == 0)
            {
                if (Wireless.Blocked) { var ask = Parts.Button("Text", "Open location settings", "Open location settings", () => Parts.Open("ms-settings:privacy-location")); ask.HorizontalAlignment = HorizontalAlignment.Center; ask.Margin = new Thickness(0, 0, 0, 14); show.Add(Remark("Windows only shows networks to apps while location access for desktop apps is on.")); show.Add(ask); }
                else show.Add(Remark("Looking for networks\u2026"));
            }
            Arrange(show);
        }
        TextBlock nearby;

        void Press(PanelRow r)
        {
            if (r.Busy) return; if (r.Open) { r.Fold(); return; }
            Only(r); var w = (WifiNetwork)r.Item; Button Do(string text, Action a, bool main = false) => Parts.Button(main ? "Main" : "Text", text, text + " " + w.Name, a);
            if (w.Connected) { var leave = Do("Disconnect", async () => { r.Working("Disconnecting\u2026"); await Wireless.Leave(w); await Task.Delay(600); r.Working(null); r.Fold(); Refresh(); }); r.Unfold(w.Saved ? PanelRow.Side(Forget(r, w), leave) : PanelRow.Side(leave)); }
            else if (w.Saved) r.Unfold(PanelRow.Side(Forget(r, w), Do("Connect", () => Join(r, w, null, true), true)));
            else if (w.Lock == WifiLock.Work) r.Unfold(PanelRow.Side(Do("Sign in through Windows", () => Parts.Open("ms-settings:network-wifi"))));
            else AskToJoin(r, w);
        }
        Button Forget(PanelRow r, WifiNetwork w) => Careful("Forget", "Forget its password?", async () => { r.Working("Forgetting\u2026"); await Wireless.Forget(w); r.Working(null); r.Fold(); Refresh(); });

        public PasswordBox Secret { get; private set; } public Button Go { get; private set; }
        void AskToJoin(PanelRow r, WifiNetwork w)
        {
            var self = new ToggleButton { IsChecked = true }; self.SetResourceReference(StyleProperty, "Switch"); AutomationProperties.SetName(self, "Connect automatically"); var keep = new DockPanel { Margin = new Thickness(4, 0, 0, 10) }; DockPanel.SetDock(self, Dock.Right); keep.Children.Add(self); keep.Children.Add(Parts.Text("Connect automatically", 12.5));
            string typed() => Secret == null ? null : Secret.Visibility == Visibility.Visible ? Secret.Password : clear.Text; Secret = null; clear = null;
            Go = Parts.Button("Main", "Connect", "Connect to " + w.Name, () => Join(r, w, typed(), self.IsChecked == true)); if (w.Lock == WifiLock.Open) { r.Unfold(keep, PanelRow.Side(Go)); return; }

            Secret = new PasswordBox { MaxLength = 63 }; clear = new TextBox { MaxLength = 63, Visibility = Visibility.Collapsed }; var go = Go; foreach (var f in new Control[] { Secret, clear }) { f.SetResourceReference(StyleProperty, "Field"); AutomationProperties.SetName(f, "Password for " + w.Name); f.KeyDown += (s, e) => { if (e.Key == Key.Enter && go.IsEnabled) { e.Handled = true; Join(r, w, typed(), self.IsChecked == true); } }; }
            Secret.SetResourceReference(PasswordBox.CaretBrushProperty, "Ink"); clear.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); var say = Parts.Text("Password", 13, false, "Quiet"); say.Margin = new Thickness(16, 0, 0, 1); say.IsHitTestVisible = false; void Enough() { go.IsEnabled = typed().Length >= 5; say.Visibility = typed().Length == 0 ? Visibility.Visible : Visibility.Collapsed; } Secret.PasswordChanged += (s, e) => Enough(); clear.TextChanged += (s, e) => Enough(); Enough();
            var eye = Parts.Button("Round", "\uE7B3", "Show password", () => { bool show = Secret.Visibility == Visibility.Visible; if (show) clear.Text = Secret.Password; else { Secret.Password = clear.Text; clear.Clear(); } Secret.Visibility = show ? Visibility.Collapsed : Visibility.Visible; clear.Visibility = show ? Visibility.Visible : Visibility.Collapsed; (show ? (Control)clear : Secret).Focus(); }); eye.Width = eye.Height = 30; eye.FontSize = 13; eye.HorizontalAlignment = HorizontalAlignment.Right; eye.Margin = new Thickness(0, 0, 4, 0);
            var field = new Grid { Margin = new Thickness(0, 0, 0, 10) }; field.Children.Add(Secret); field.Children.Add(clear); field.Children.Add(say); field.Children.Add(eye); r.Unfold(field, keep, PanelRow.Side(Go)); Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Secret?.Focus()));
        }
        TextBox clear;

        async void Join(PanelRow r, WifiNetwork w, string password, bool byItself)
        {
            r.Working("Connecting\u2026"); var result = await Wireless.Join(w, password, byItself); r.Working(null); if (!Here) return;
            if (result == WifiResult.Connected) { Secret?.Clear(); clear?.Clear(); r.Fold(); Refresh(); return; }
            if (result == WifiResult.WrongPassword) { if (!r.Open || Secret == null || !r.Body.IsAncestorOf(Secret)) { w.Profile = null; AskToJoin(r, w); } else (Secret.Visibility == Visibility.Visible ? (Control)Secret : clear).Focus(); }
            if (result == WifiResult.NeedsSettings) r.Unfold(PanelRow.Side(Parts.Button("Text", "Continue in Windows settings", "Continue in Windows settings", () => Parts.Open("ms-settings:network-wifi"))));
            r.Tell(result switch { WifiResult.WrongPassword => "That password didn't work", WifiResult.OutOfReach => "Couldn't reach it. Move closer and try again", WifiResult.NeedsSettings => "This network needs more than a password", _ => "Couldn't connect. Try again" });
        }
    }

    sealed class BluetoothPage : PanelPage
    {
        readonly Nearby radio = new Nearby(); TextBlock mine, around, hint;
        public BluetoothPage(SystemInfo info, Action back) : base(info, "Bluetooth", back, "More Bluetooth settings", "ms-settings:bluetooth") { }

        protected override Task<bool> Flip(bool on) => Info.SetBluetooth(on);
        protected override void Begin() { radio.Changed += Later; Search(); }
        protected override void End() { radio.Changed -= Later; radio.Stop(); }
        protected override void Search() { if (Info.BluetoothOn || Nearby.Samples != null) radio.Search(); Refresh(); }

        bool wasOn = true;
        public override void Refresh()
        {
            bool on = Info.BluetoothOn || Nearby.Samples != null; if (Switch.IsEnabled) Switch.IsChecked = on; if (on && !wasOn) { wasOn = true; radio.Search(); } wasOn = on;
            if (!on) { radio.Stop(); Spin(false); Rows.Clear(); Arrange(new List<UIElement> { Remark(Info.HasBluetooth ? "Bluetooth is off" : "This PC has no Bluetooth") }); return; }
            Spin(radio.Searching && Nearby.Samples == null); var show = new List<UIElement>(); var all = radio.Devices();
            foreach (var d in all)
            {
                if (d.Paired && show.Count == 0) show.Add(mine ??= Heading("Your devices")); if (!d.Paired && !show.Contains(around)) show.Add(around ??= Heading("Nearby devices"));
                var r = Row(d.Id, Press); r.Item = d; r.Show(d.Glyph, null, d.Name, d.Connected ? "Connected" : d.Paired ? "Not connected" : d.What, d.Connected ? "\uE73E" : d.Paired ? null : "\uE710", d.Connected); show.Add(r);
            }
            foreach (var gone in Rows.Where(p => !show.Contains(p.Value) && !p.Value.Busy).Select(p => p.Key).ToList()) Rows.Remove(gone);
            if (!all.Any(d => !d.Paired)) { hint ??= Remark(""); hint.Text = radio.Searching ? "Looking for devices\u2026" : "No new devices in reach. Put the one you want in pairing mode; it appears here by itself."; if (!show.Contains(around)) show.Add(around ??= Heading("Nearby devices")); show.Add(hint); }
            Arrange(show);
        }

        void Press(PanelRow r)
        {
            if (r.Busy) return; if (r.Open) { r.Fold(); return; }
            Only(r); var d = (NearbyDevice)r.Item; if (!d.Paired) { Pair(r, d); return; }
            var remove = Careful("Remove", "Remove this device?", async () => { r.Working("Removing\u2026"); bool ok = false; try { ok = await radio.Remove(d); } catch (System.Runtime.InteropServices.COMException ex) { Log.Error("bluetooth remove", ex); } r.Working(null); r.Fold(); if (ok) Refresh(); else r.Tell("Couldn't remove it"); });
            if (d.Audio) r.Unfold(PanelRow.Side(remove, Parts.Button(d.Connected ? "Text" : "Main", d.Connected ? "Disconnect" : "Connect", (d.Connected ? "Disconnect " : "Connect ") + d.Name, () => Link(r, d, !d.Connected))));
            else { var why = Parts.Text(d.Connected ? "Switch the device off to disconnect it." : "Connects by itself when it is switched on and near.", 12, false, "Quiet"); why.TextWrapping = TextWrapping.Wrap; why.Margin = new Thickness(2, 0, 0, 10); r.Unfold(why, PanelRow.Side(remove)); }
        }

        async void Link(PanelRow r, NearbyDevice d, bool on)
        {
            r.Working(on ? "Connecting\u2026" : "Disconnecting\u2026"); bool ok = await radio.Connect(d, on); r.Working(null); if (!Here) return;
            if (ok) { r.Fold(); Refresh(); } else r.Tell(on ? "Couldn't connect. Is it switched on and near?" : "Couldn't disconnect it");
        }

        async void Pair(PanelRow r, NearbyDevice d)
        {
            r.Working("Pairing\u2026"); string wrong = await radio.Pair(d, (step, pin) => Dispatcher.Invoke(() => Ask(r, step, pin))); r.Working(null); if (!Here) return;
            r.Fold(); if (wrong != null) r.Tell(wrong); else Refresh();
        }
        public Button Yes { get; private set; }
        Task<string> Ask(PanelRow r, PairStep step, string pin)
        {
            var answer = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously); if (!Here) { answer.SetResult(null); return answer.Task; }
            Unloaded += (s, e) => answer.TrySetResult(null); // closing the panel is a no
            var words = Parts.Text(step switch { PairStep.Confirm => "Does the other device show the same code?", PairStep.ShowPin => "Type this code on the other device:", _ => "Type the code from the other device, often 0000 or 1234:" }, 12.5); words.TextWrapping = TextWrapping.Wrap; words.Margin = new Thickness(2, 0, 0, 8);
            var code = Parts.Text(pin ?? "", 26, true); code.HorizontalAlignment = HorizontalAlignment.Center; code.Margin = new Thickness(0, 0, 0, 10); void Done(string a) { answer.TrySetResult(a); r.Working("Pairing\u2026"); }
            if (step == PairStep.ShowPin) { r.Unfold(words, code); answer.SetResult(""); return answer.Task; }
            var no = Parts.Button("Text", "Cancel", "Cancel pairing", () => Done(null));
            if (step == PairStep.Confirm) { Yes = Parts.Button("Main", "Yes, pair", "Yes, pair", () => Done("")); r.Unfold(words, code, PanelRow.Side(no, Yes)); }
            else { var box = new TextBox { MaxLength = 16, Margin = new Thickness(0, 0, 0, 10) }; box.SetResourceReference(StyleProperty, "Field"); box.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); AutomationProperties.SetName(box, "Pairing code"); Yes = Parts.Button("Main", "Pair", "Pair", () => Done(box.Text.Trim())); box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Done(box.Text.Trim()); } }; r.Unfold(words, box, PanelRow.Side(no, Yes)); box.Focus(); }
            return answer.Task;
        }
    }

    // Quiet for a while, or until one says so.
    sealed class QuietPage : PanelPage
    {
        readonly TextBlock now = Parts.Text("", 12.5, false, "Quiet"); public List<Button> Choices { get; } = new List<Button>();
        public QuietPage(SystemInfo info, Action back) : base(info, "Do not disturb", back, "More notification settings", "ms-settings:notifications", true, false)
        {
            now.Margin = new Thickness(12, 0, 12, 8); now.TextWrapping = TextWrapping.Wrap; List.Children.Add(now);
            foreach (var (name, _, end) in Quiet.Choices) { var b = Parts.Button("Row", Parts.Text(name, 13), name, () => _ = Quiet.Begin(end())); b.Padding = new Thickness(14, 10, 14, 11); b.Margin = new Thickness(4, 0, 4, 5); b.SetResourceReference(Control.BackgroundProperty, "Tile"); Choices.Add(b); List.Children.Add(b); }
        }
        protected override async Task<bool> Flip(bool on) { if (on) await Quiet.Begin(null); else await Quiet.Stop(); return true; }
        protected override void Begin() { Quiet.Changed += Refresh; Quiet.Look(); } protected override void End() => Quiet.Changed -= Refresh; protected override void Search() { }
        public override void Refresh() { Switch.IsChecked = Quiet.On; now.Text = Quiet.On ? $"{Quiet.Words}. New notifications wait quietly in the list." : "New notifications wait quietly in the list. Calls and alarms still come through, as chosen in Windows."; }
    }

    sealed class SoundPage : PanelPage
    {
        public OutputList Outputs { get; }
        public SoundPage(SystemInfo info, Action back) : base(info, "Sound output", back, "More sound settings", "ms-settings:sound", false) { Outputs = new OutputList(info) { Margin = new Thickness(4, 0, 4, 0) }; List.Children.Add(Outputs); }
        protected override Task<bool> Flip(bool on) => Task.FromResult(false); protected override void Begin() { } protected override void End() { } protected override void Search() { } public override void Refresh() { }
    }
}
