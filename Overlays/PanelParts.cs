using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace PillDock.Overlays
{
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
            var b = new Button { Content = content }; b.SetResourceReference(FrameworkElement.StyleProperty, style); AutomationProperties.SetName(b, name); b.Click += (s, e) => click(); return b;
        }

        public static void Open(string target)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception || ex is System.IO.FileNotFoundException) { Log.Error("open " + target, ex); }
        }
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

    // A capsule with a round symbol, a name and its state. It either switches something, or opens a Windows page.
    sealed class PanelTile : Border
    {
        readonly Border disc; readonly TextBlock symbol, state; readonly ButtonBase main; readonly string name;
        public ButtonBase Main => main;
        public string State => state.Text;

        public PanelTile(string glyph, string name, Action click, Action more = null, bool switches = true)
        {
            this.name = name; CornerRadius = new CornerRadius(28); Height = 56; Margin = new Thickness(4); this.Colour(BackgroundProperty, "Tile");
            symbol = Parts.Symbol(glyph, 17); disc = new Border { Width = 38, Height = 38, CornerRadius = new CornerRadius(19), Child = symbol }; state = Parts.Text("", 11.5, false, "Quiet");
            var words = new StackPanel { Margin = new Thickness(9, 0, 2, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(Parts.Text(name, 12.5, true)); words.Children.Add(state);
            var row = new DockPanel(); DockPanel.SetDock(disc, Dock.Left); row.Children.Add(disc);
            if (!switches) { var go = Parts.Symbol("\uE8A7", 11, "Quiet"); go.Margin = new Thickness(0, 0, 14, 0); DockPanel.SetDock(go, Dock.Right); row.Children.Add(go); }
            row.Children.Add(words);
            main = switches ? new ToggleButton() : new Button(); main.Content = row; main.Padding = new Thickness(8, 0, 0, 0); main.SetResourceReference(StyleProperty, "Row"); main.Height = 56;
            // Windows decides whether a switch really moved, so it only changes when Windows reports it.
            main.Click += (s, e) => { if (main is ToggleButton t) t.IsChecked = on; click(); };
            var all = new DockPanel();
            if (more != null) { var m = Parts.Button("Round", "\uE76C", name + " settings", more); m.FontSize = 11; m.Width = 30; m.Margin = new Thickness(0, 0, 6, 0); DockPanel.SetDock(m, Dock.Right); all.Children.Add(m); }
            all.Children.Add(main); Child = all; Show(false, "");
        }

        bool on;
        public void Show(bool isOn, string text)
        {
            on = isOn; if (main is ToggleButton t) t.IsChecked = isOn; state.Text = text; main.ToolTip = text?.Length > 13 ? text : null; AutomationProperties.SetName(main, name + ", " + text);
            disc.Colour(Border.BackgroundProperty, isOn ? "Accent" : "Track"); symbol.Colour(TextBlock.ForegroundProperty, isOn ? "OnAccent" : "Ink");
        }
    }
}
