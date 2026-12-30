using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // Starts a timer, or a stretch of time to concentrate in, and shows how much of it is left.
    sealed class TimerCard : Border
    {
        public const double Tall = 58; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) }; readonly Ring ring = new Ring { Width = 30, Height = 30, Thick = 4 }; readonly TextBlock time = Parts.Text("", 17, true), what = Parts.Text("", 11.5, false, "Quiet"); readonly Button pause, stop; readonly DockPanel runs = new DockPanel(), rests = new DockPanel();
        public List<Button> Choices { get; } = new List<Button>(); public Button Hold => pause; public Button End => stop; public string Time => time.Text; public bool Running => runs.Visibility == Visibility.Visible;

        public TimerCard()
        {
            Height = Tall - 8; CornerRadius = new CornerRadius(22); Margin = new Thickness(4, 0, 4, 8); Padding = new Thickness(14, 0, 8, 0); this.Colour(BackgroundProperty, "Tile");
            var two = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; pause = Parts.Button("Round", "\uE769", "Pause", Countdown.Pause); stop = Parts.Button("Round", "\uE711", "Stop the timer", Countdown.Stop); foreach (var b in new[] { pause, stop }) { b.FontSize = 12; b.Margin = new Thickness(4, 0, 0, 0); two.Children.Add(b); }
            var words = new StackPanel { Margin = new Thickness(12, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(time); words.Children.Add(what); DockPanel.SetDock(two, Dock.Right); DockPanel.SetDock(ring, Dock.Left); runs.Children.Add(two); runs.Children.Add(ring); runs.Children.Add(words);
            var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center }; foreach (var (name, minutes, focus) in new[] { ("5 min", 5, false), ("15 min", 15, false), ("Focus 25", 25, true) }) { var b = Parts.Button(focus ? "Main" : "Text", name, focus ? "Focus for 25 minutes, without interruptions" : $"Timer for {minutes} minutes", () => Countdown.Start(TimeSpan.FromMinutes(minutes), focus)); if (focus) b.ToolTip = "Do not disturb is on meanwhile"; b.Padding = new Thickness(12, 6, 12, 7); b.Margin = new Thickness(5, 0, 0, 0); Choices.Add(b); row.Children.Add(b); }
            DockPanel.SetDock(row, Dock.Right); rests.Children.Add(row); var sign = Parts.Symbol("\uE916", 17); sign.HorizontalAlignment = HorizontalAlignment.Left; DockPanel.SetDock(sign, Dock.Left); rests.Children.Add(sign); var title = Parts.Text("Timer", 13, true); title.Margin = new Thickness(11, 0, 0, 1); rests.Children.Add(title);
            var both = new Grid(); both.Children.Add(runs); both.Children.Add(rests); Child = both; tick.Tick += (s, e) => Show(); Loaded += (s, e) => { Countdown.Changed += Show; Show(); }; Unloaded += (s, e) => { Countdown.Changed -= Show; tick.Stop(); }; Show();
        }
        void Show()
        {
            bool on = Countdown.On; runs.Visibility = on ? Visibility.Visible : Visibility.Collapsed; rests.Visibility = on ? Visibility.Collapsed : Visibility.Visible; tick.IsEnabled = on && !Countdown.Paused && IsLoaded; if (!on) return;
            time.Text = Countdown.Words; ring.Value = 1 - Countdown.Part; pause.Content = Countdown.Paused ? "\uE768" : "\uE769"; pause.ToolTip = Countdown.Paused ? "Go on" : "Pause"; what.Text = (Countdown.Focus ? "Focus" : "Timer") + (Countdown.Paused ? ", paused" : $", until {DateTime.Now + Countdown.Left:t}");
        }
    }
}
