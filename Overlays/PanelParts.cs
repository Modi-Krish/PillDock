using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace PillDock.Overlays
{
    // How round a panel button is (half its height makes a circle), and whether it lights up by itself under the pointer.
    public static class Shape
    {
        public static readonly DependencyProperty LightProperty = DependencyProperty.RegisterAttached("Light", typeof(double), typeof(Shape), new PropertyMetadata(1.0));
        public static double GetLight(DependencyObject o) => (double)o.GetValue(LightProperty);
        public static void SetLight(DependencyObject o, double v) => o.SetValue(LightProperty, v);

        public static readonly DependencyProperty CornerProperty = DependencyProperty.RegisterAttached("Corner", typeof(CornerRadius), typeof(Shape), new PropertyMetadata(new CornerRadius(17)));
        public static CornerRadius GetCorner(DependencyObject o) => (CornerRadius)o.GetValue(CornerProperty);
        public static void SetCorner(DependencyObject o, CornerRadius r) => o.SetValue(CornerProperty, r);
    }

    // Building blocks shared by the glass panels.
    static class Parts
    {
        public static T Colour<T>(this T e, DependencyProperty p, string brush) where T : FrameworkElement { e.SetResourceReference(p, brush); return e; }

        public static TextBlock Text(string s, double size = 13, bool strong = false, string ink = "Ink") =>
            new TextBlock { Text = s, FontSize = size, FontWeight = strong ? FontWeights.SemiBold : FontWeights.Normal, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }.Colour(TextBlock.ForegroundProperty, ink);

        public static TextBlock Symbol(string glyph, double size = 16, string ink = "Ink")
        {
            var t = new TextBlock { Text = glyph, FontSize = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }.Colour(TextBlock.ForegroundProperty, ink);
            t.SetResourceReference(TextBlock.FontFamilyProperty, "Symbols"); return t;
        }

        public static Button Button(string style, object content, string name, Action click)
        {
            var b = new Button { Content = content }; b.SetResourceReference(FrameworkElement.StyleProperty, style); AutomationProperties.SetName(b, name); b.Click += (s, e) => { if (e.OriginalSource == b) click?.Invoke(); }; return b; // a button may lie inside another one, which must not take the click for its own
        }

        // The button that opens the ways to leave the PC.
        public static Button Power(Func<bool> dark, Action done)
        {
            var b = Button("Round", "\uE7E8", "Power", null); b.VerticalAlignment = VerticalAlignment.Center;
            b.Click += (s, e) =>
            {
                var m = new ContextMenu { PlacementTarget = b, Placement = PlacementMode.Top, HorizontalOffset = -150 }; MenuHost.Dress(m, dark());
                void Way(string text, string glyph, Action go) => m.Items.Add(MenuHost.Item(text, () => { done(); go(); }, glyph));
                Way("Lock", "\uE72E", Account.Lock); Way("Sleep", "\uE708", Account.Sleep); Way("Sign out", "\uF3B1", Account.SignOut); m.Items.Add(new Separator()); Way("Restart", "\uE777", Account.Restart); Way("Shut down", "\uE7E8", Account.TurnOff); m.IsOpen = true; MenuHost.Current = m;
            };
            return b;
        }

        // Everything drawn on glass takes its colours from here, for light or dark glass.
        public static void Colours(ResourceDictionary to, bool dark)
        {
            void Put(string name, byte a, byte v) => to[name] = new SolidColorBrush(Color.FromArgb(a, v, v, v));
            Put("Ink", 255, (byte)(dark ? 250 : 20)); Put("Quiet", (byte)(dark ? 190 : 184), (byte)(dark ? 255 : 16));
            Put("Tile", (byte)(dark ? 30 : 105), 255); Put("TileOver", (byte)(dark ? 52 : 165), 255); Put("Over", (byte)(dark ? 30 : 88), 255);
            Put("Track", (byte)(dark ? 56 : 38), (byte)(dark ? 255 : 0)); Put("Line", (byte)(dark ? 34 : 26), (byte)(dark ? 255 : 0));
            if (dark) foreach (var tip in new[] { "TipBack", "TipInk", "TipEdge" }) to.Remove(tip); else { to["TipBack"] = new SolidColorBrush(Color.FromArgb(246, 252, 252, 254)); to["TipInk"] = new SolidColorBrush(Color.FromRgb(24, 26, 32)); to["TipEdge"] = new SolidColorBrush(Color.FromArgb(30, 0, 0, 0)); }
            var a = new Windows.UI.ViewManagement.UISettings().GetColorValue(dark ? Windows.UI.ViewManagement.UIColorType.AccentLight2 : Windows.UI.ViewManagement.UIColorType.Accent);
            to["Accent"] = new SolidColorBrush(Color.FromRgb(a.R, a.G, a.B));
            to["OnAccent"] = new SolidColorBrush(.299 * a.R + .587 * a.G + .114 * a.B > 150 ? Color.FromRgb(16, 18, 24) : Colors.White);
        }

        public static string Speaker(SystemInfo i) => i.Muted || i.Volume is null or 0 ? "\uE74F" : i.Volume < 34 ? "\uE993" : i.Volume < 67 ? "\uE994" : "\uE995";

        // The program a notification came from. Those of Windows itself often name a part of it that can't be opened, so they lead to the page they are about.
        public static void OpenSender(string app)
        {
            if (string.IsNullOrEmpty(app)) return; string shell = @"shell:AppsFolder\" + app; Open(Icons.DisplayName(shell) != null ? shell : SenderPage(app));
        }
        internal static string SenderPage(string app)
        {
            foreach (var (part, page) in new[] { ("Defender", "windowsdefender:"), ("Security", "windowsdefender:"), ("Update", "ms-settings:windowsupdate"), ("StartupApp", "ms-settings:startupapps"), ("Bth", "ms-settings:bluetooth"), ("Bluetooth", "ms-settings:bluetooth"), ("Print", "ms-settings:printers"), ("Disk", "ms-settings:storagesense"), ("Battery", "ms-settings:batterysaver"), ("AutoPlay", "ms-settings:autoplay") }) if (app.Contains(part, StringComparison.OrdinalIgnoreCase)) return page;
            return "ms-settings:notifications";
        }

        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is System.IO.FileNotFoundException) { Log.Error("open " + target, ex); }
        }
    }

    // A square with a symbol and its name below. It is lit while what it switches is on.
    sealed class PanelSquare : Button
    {
        readonly TextBlock symbol, name; readonly string title;
        public PanelSquare(string glyph, string title, Action click, string tip = null)
        {
            this.title = title; SetResourceReference(StyleProperty, "Row"); Height = 66; Margin = new Thickness(4); Shape.SetCorner(this, new CornerRadius(20)); symbol = Parts.Symbol(glyph, 17); name = Parts.Text(title, 11); name.HorizontalAlignment = HorizontalAlignment.Center; name.Margin = new Thickness(2, 6, 2, 0);
            var both = new StackPanel(); both.Children.Add(symbol); both.Children.Add(name); Content = both; if (tip != null) ToolTip = tip; Click += (s, e) => click(); Show(false);
        }
        public bool Lit { get; private set; }
        public void Show(bool on) { Lit = on; SetResourceReference(BackgroundProperty, on ? "Accent" : "Tile"); foreach (var t in new[] { symbol, name }) t.Colour(TextBlock.ForegroundProperty, on ? "OnAccent" : "Ink"); AutomationProperties.SetName(this, on ? title + ", on" : title); }
    }

    // A slider that jumps to the pointer and follows it from wherever it is pressed.
    sealed class PanelSlider : Slider
    {
        public event Action<int> Moved;    // only when the user moves it
        DateTime touched; bool own;
        public PanelSlider(string name) { AutomationProperties.SetName(this, name); Maximum = 100; SmallChange = 2; LargeChange = 10; SetResourceReference(StyleProperty, typeof(Slider)); }

        // Reports from Windows are ignored while a hand is on the slider, or it would fight back.
        public void Report(int value) { if (IsMouseCaptured || DateTime.UtcNow - touched < TimeSpan.FromMilliseconds(500)) return; own = true; Value = value; own = false; }
        protected override void OnValueChanged(double was, double now) { base.OnValueChanged(was, now); if (own || (int)Math.Round(was) == (int)Math.Round(now)) return; touched = DateTime.UtcNow; Moved?.Invoke((int)Math.Round(now)); }

        void Aim(MouseEventArgs e) { double half = ActualHeight / 2; Value = Math.Clamp((e.GetPosition(this).X - half) / Math.Max(1, ActualWidth - 2 * half), 0, 1) * Maximum; }
        protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e) { Focus(); CaptureMouse(); Aim(e); e.Handled = true; }
        protected override void OnPreviewMouseMove(MouseEventArgs e) { if (IsMouseCaptured) Aim(e); }
        protected override void OnPreviewMouseLeftButtonUp(MouseButtonEventArgs e) { if (IsMouseCaptured) { ReleaseMouseCapture(); e.Handled = true; } }
        protected override void OnMouseWheel(MouseWheelEventArgs e) { Value = Math.Clamp(Value + Math.Sign(e.Delta) * 2, 0, Maximum); e.Handled = true; }
    }

    // A capsule with a round symbol, a name and its state. It switches something or opens a Windows page. With a page of its own
    // (Wi-Fi, Bluetooth) the symbol is the switch and the rest opens that page.
    sealed class PanelTile : Border
    {
        readonly Border disc; readonly TextBlock symbol, state; readonly ButtonBase main; readonly string name;
        public ButtonBase Main => main; public ToggleButton Flip { get; }
        public string State => state.Text;

        public PanelTile(string glyph, string name, Action click, Action more = null, bool switches = true, bool inside = false) // "inside": what it opens is ours
        {
            this.name = name; CornerRadius = new CornerRadius(28); Height = 56; Margin = new Thickness(4); this.Colour(BackgroundProperty, "Tile");
            symbol = Parts.Symbol(glyph, 17); disc = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Child = symbol }; state = Parts.Text("", 11.5, false, "Quiet");
            var words = new StackPanel { Margin = new Thickness(9, 0, 2, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(name, 12.5, true)); words.Children.Add(state);
            var row = new DockPanel(); bool paged = more != null; TranslateTransform nudge = null; if (!paged) { DockPanel.SetDock(disc, Dock.Left); row.Children.Add(disc); }
            else { var go = Parts.Symbol("\uE76C", 11, "Quiet"); go.RenderTransform = nudge = new TranslateTransform(); go.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(go, Dock.Right); row.Children.Add(go); }
            if (!switches) { var go = Parts.Symbol(inside ? "\uE76C" : "\uE8A7", 11, "Quiet"); go.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(go, Dock.Right); row.Children.Add(go); }
            row.Children.Add(words);
            main = switches && !paged ? new ToggleButton() : new Button(); main.Content = row; main.Padding = new Thickness(8, 0, 0, 0); main.SetResourceReference(StyleProperty, "Row"); main.Height = 56; Shape.SetLight(main, 0);
            // Windows decides whether a switch really moved, so it only changes when Windows reports it.
            var all = new DockPanel();
            if (paged)
            {
                Flip = new ToggleButton { Content = disc, Padding = new Thickness(0), Width = 38, Height = 38, Margin = new Thickness(8, 0, -6, 0), VerticalAlignment = VerticalAlignment.Center, HorizontalContentAlignment = HorizontalAlignment.Center }; Flip.SetResourceReference(StyleProperty, "Row"); Shape.SetCorner(Flip, new CornerRadius(19)); Shape.SetLight(Flip, 0); main.Padding = new Thickness(5, 0, 0, 0);
                Flip.Click += (s, e) => { Flip.IsChecked = on; click(); }; main.Click += (s, e) => more(); DockPanel.SetDock(Flip, Dock.Left); all.Children.Add(Flip);
            }
            else main.Click += (s, e) => { if (main is ToggleButton t) t.IsChecked = on; click(); };
            all.Children.Add(main);
            // The whole capsule lights up as one. Pointing at the symbol lifts the symbol, which is what a click there switches; the arrow leans towards its page.
            var light = new Border { CornerRadius = CornerRadius, Opacity = 0, IsHitTestVisible = false }.Colour(BackgroundProperty, "Over"); var stack = new Grid(); stack.Children.Add(light); stack.Children.Add(all); Child = stack;
            var lift = new ScaleTransform(); disc.RenderTransform = lift; disc.RenderTransformOrigin = new Point(.5, .5); var held = (FrameworkElement)Flip ?? this;
            static void Go(Animatable what, DependencyProperty p, double to, double ms) => what.BeginAnimation(p, new DoubleAnimation(to, TimeSpan.FromMilliseconds(ms)) { EasingFunction = new CubicEase() });
            void Light(bool on) => light.BeginAnimation(OpacityProperty, new DoubleAnimation(on ? 1 : 0, TimeSpan.FromMilliseconds(on ? 120 : 240))); void Lift(bool on) { Go(lift, ScaleTransform.ScaleXProperty, on ? 1.08 : 1, on ? 160 : 240); Go(lift, ScaleTransform.ScaleYProperty, on ? 1.08 : 1, on ? 160 : 240); }
            MouseEnter += (s, e) => Light(true); MouseLeave += (s, e) => Light(false); held.MouseEnter += (s, e) => Lift(true); held.MouseLeave += (s, e) => Lift(false);
            if (nudge != null) { main.MouseEnter += (s, e) => Go(nudge, TranslateTransform.XProperty, 3, 160); main.MouseLeave += (s, e) => Go(nudge, TranslateTransform.XProperty, 0, 240); }
            Show(false, "");
        }

        bool on;
        public void Show(bool isOn, string text)
        {
            on = isOn; if (main is ToggleButton t) t.IsChecked = isOn; state.Text = text; main.ToolTip = text?.Length > 13 ? text : null; AutomationProperties.SetName(main, name + ", " + text); if (Flip != null) { Flip.IsChecked = isOn; Flip.ToolTip = isOn ? "Turn off" : "Turn on"; AutomationProperties.SetName(Flip, name); }
            disc.Colour(Border.BackgroundProperty, isOn ? "Accent" : "Track"); symbol.Colour(TextBlock.ForegroundProperty, isOn ? "OnAccent" : "Ink");
        }
    }
}
