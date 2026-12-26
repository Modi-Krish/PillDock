using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using PillDock.Files;

namespace PillDock.Overlays
{
    // Copying, moving and packing in PillDock Files, with its pause and stop buttons, below the pill.
    sealed class WorkPanel : StackPanel
    {
        readonly Dictionary<int, (TextBlock now, TextBlock text, Border bar, Button hold)> rows = new Dictionary<int, (TextBlock, TextBlock, Border, Button)>(); readonly TextBlock none; public int Rows => rows.Count;
        public WorkPanel()
        {
            Margin = new Thickness(14); var head = Parts.Text("Files", 15, true); head.Margin = new Thickness(8, 2, 0, 8); Children.Add(head); none = Parts.Text("Everything is done.", 13, false, "Quiet"); none.Margin = new Thickness(8, 4, 8, 10); Children.Add(none); Works.Changed += Update; Unloaded += (s, e) => Works.Changed -= Update; Update();
        }
        void Update()
        {
            foreach (var id in rows.Keys.Where(k => Works.Now.All(r => r.Id != k)).ToList()) { Children.Remove((UIElement)((FrameworkElement)rows[id].now.Parent).Parent); rows.Remove(id); }
            foreach (var r in Works.Now)
            {
                if (!rows.TryGetValue(r.Id, out var x))
                {
                    int id = r.Id; var page = new StackPanel(); var top = new DockPanel(); Button Round(string glyph, string name, Action run) { var b = Parts.Button("Round", glyph, name, run); b.Width = b.Height = 30; b.FontSize = 12; b.ToolTip = name; DockPanel.SetDock(b, Dock.Right); top.Children.Add(b); return b; }
                    Round("\uE711", "Stop", () => Works.Wish(id, "stop")); var hold = Round("\uE769", "Pause", () => Works.Wish(id, Works.Now.Find(n => n.Id == id)?.Paused == true ? "go" : "pause")); top.Children.Add(Parts.Text(r.Title, 13, true)); var now = Parts.Text("", 12, false, "Quiet"); var text = Parts.Text("", 12, false, "Quiet"); var fill = new Border { CornerRadius = new CornerRadius(3), HorizontalAlignment = HorizontalAlignment.Left }.Colour(Border.BackgroundProperty, "Accent");
                    var line = new Grid { Height = 6, Margin = new Thickness(0, 8, 0, 8) }; line.Children.Add(new Border { CornerRadius = new CornerRadius(3) }.Colour(Border.BackgroundProperty, "Track")); line.Children.Add(fill); page.Children.Add(top); page.Children.Add(now); page.Children.Add(line); page.Children.Add(text); Children.Add(new Border { Child = page, CornerRadius = new CornerRadius(20), Padding = new Thickness(16, 9, 10, 13), Margin = new Thickness(0, 4, 0, 4) }.Colour(Border.BackgroundProperty, "Tile")); rows[r.Id] = x = (now, text, fill, hold);
                }
                x.now.Text = r.Now; x.text.Text = $"{r.Part:0%}   ·   {r.Text}"; x.bar.Width = 346 * r.Part; x.hold.Content = r.Paused ? "\uE768" : "\uE769"; x.hold.ToolTip = r.Paused ? "Go on" : "Pause";
            }
            none.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }
}
