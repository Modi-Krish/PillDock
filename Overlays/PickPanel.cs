using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using PillDock.Files;

namespace PillDock.Overlays
{
    // Win+. for emoji and Win+V for what was copied. Choosing something puts it where the cursor was.
    sealed class PickPanel : StackPanel
    {
        public const double Wide = 420; readonly TextBox search; readonly ListBox list = new ListBox(); readonly Action<object> chosen; readonly Clips clips; readonly StackPanel groups = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 0, 0, 6) }; readonly TextBlock none; readonly Border off; int group; static readonly List<string> recent = new List<string>();
        public ListBox List => list; public TextBox Search => search; public string Kind { get; }
        static readonly string[] glyphs = { "😀", "🌿", "🍎", "⚽", "🚗", "💡", "❤️" };

        public PickPanel(string kind, Clips clips, Settings settings, Action<object> chosen)
        {
            Kind = kind; this.chosen = chosen; this.clips = clips; bool emoji = kind == "emoji"; Margin = new Thickness(12); search = new TextBox(); search.SetResourceReference(StyleProperty, "Field"); search.SetResourceReference(TextBox.CaretBrushProperty, "Ink"); search.Margin = new Thickness(2, 2, 2, 10); AutomationProperties.SetName(search, emoji ? "Search emoji" : "Search what was copied"); var top = new Grid(); top.Children.Add(search); var hint = Parts.Text(emoji ? "Search emoji" : "Search what was copied", 13, false, "Quiet"); hint.Margin = new Thickness(18, 0, 0, 8); hint.IsHitTestVisible = false; top.Children.Add(hint);
            if (!emoji) { var clear = Parts.Button("Text", "Clear all", "Clear all", clips.Clear); clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Margin = new Thickness(0, 0, 8, 8); clear.Focusable = false; top.Children.Add(clear); } Children.Add(top);
            if (emoji) { for (int i = 0; i < glyphs.Length; i++) { int n = i; var pic = new Image { Width = 20, Height = 20 }; Emoji.Draw(glyphs[i], p => pic.Source = p); var b = Parts.Button("Row", pic, Emoji.Groups[i], () => { group = n; search.Text = ""; Fill(); }); b.Width = 46; b.Height = 32; b.HorizontalContentAlignment = HorizontalAlignment.Center; b.Focusable = false; b.ToolTip = Emoji.Groups[i]; Shape.SetCorner(b, new CornerRadius(16)); b.Margin = new Thickness(0, 0, 8, 0); groups.Children.Add(b); } Children.Add(groups); }
            list.SetResourceReference(StyleProperty, emoji ? "EmojiList" : "ClipList"); list.Height = 330; AutomationProperties.SetName(list, emoji ? "Emoji" : "Copied"); if (emoji) { var f = new FrameworkElementFactory(typeof(TilePanel)); f.SetValue(TilePanel.WideProperty, 48.0); f.SetValue(TilePanel.TallProperty, 48.0); list.ItemsPanel = new ItemsPanelTemplate(f); } list.PreviewMouseLeftButtonUp += (s, e) => { for (var o = e.OriginalSource as DependencyObject; o != null && o != list; o = o is Visual ? VisualTreeHelper.GetParent(o) : LogicalTreeHelper.GetParent(o)) { if (o is Button) return; if (o is ListBoxItem i) { Choose(i.Content); return; } } }; list.Loaded += (s, e) => { if (FilesWindow.Find<ScrollViewer>(list) is ScrollViewer v) Glide.Attach(v); };
            none = Parts.Text("", 13, false, "Quiet"); none.HorizontalAlignment = HorizontalAlignment.Center; none.TextWrapping = TextWrapping.Wrap; none.TextAlignment = TextAlignment.Center; none.MaxWidth = 300; none.IsHitTestVisible = false; var middle = new Grid(); middle.Children.Add(list); middle.Children.Add(none); Children.Add(middle);
            if (!emoji) { var say = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(30, 0, 30, 0) }; var t = Parts.Text("Remember what you copy?", 15, true); t.HorizontalAlignment = HorizontalAlignment.Center; say.Children.Add(t); var u = Parts.Text($"PillDock can keep the last {Clips.Most} things you copied, so you can paste them again. They stay in memory on this PC and are gone when PillDock ends. What password managers mark as private is never kept.", 12.5, false, "Quiet"); u.TextWrapping = TextWrapping.Wrap; u.TextAlignment = TextAlignment.Center; u.Margin = new Thickness(0, 8, 0, 14); say.Children.Add(u); var go = Parts.Button("Main", "Switch it on", "Switch it on", () => { settings.ClipHistory = true; Fill(); }); go.HorizontalAlignment = HorizontalAlignment.Center; say.Children.Add(go); off = new Border { Child = say }; middle.Children.Add(off); }
            search.TextChanged += (s, e) => { hint.Visibility = search.Text.Length > 0 ? Visibility.Collapsed : Visibility.Visible; Fill(); }; search.PreviewKeyDown += Keys; Loaded += (s, e) => search.Focus(); clips.Changed += Fill; Unloaded += (s, e) => clips.Changed -= Fill; Fill();
        }

        async void Fill()
        {
            string text = search.Text.Trim(); if (Kind == "emoji")
            {
                var all = await Task.Run(() => Emoji.Find(text)); if (text != search.Text.Trim()) return; if (text.Length == 0) { all = all.Where(e => e.Group == group).ToList(); if (group == 0) { var known = Emoji.All().ToDictionary(e => e.Text); all = recent.Where(known.ContainsKey).Select(r => known[r]).Concat(all.Where(e => !recent.Contains(e.Text))).ToList(); } }
                for (int i = 0; i < groups.Children.Count; i++) if (i == group && text.Length == 0) ((Button)groups.Children[i]).SetResourceReference(Control.BackgroundProperty, "Tile"); else ((Button)groups.Children[i]).Background = Brushes.Transparent; list.ItemsSource = all; none.Text = all.Count == 0 ? $"No emoji is called “{text}”." : "";
            }
            else { off.Visibility = clips.On ? Visibility.Collapsed : Visibility.Visible; var all = clips.All.Where(c => text.Length == 0 || (c.Text ?? string.Join(" ", c.Files ?? Array.Empty<string>())).Contains(text, StringComparison.CurrentCultureIgnoreCase)).Select(c => new Row(c)).ToList(); list.ItemsSource = all; none.Text = clips.On && all.Count == 0 ? text.Length > 0 ? "Nothing like that was copied." : "What you copy from now on appears here." : ""; }
            if (list.Items.Count > 0) { list.SelectedIndex = 0; FilesWindow.Find<ScrollViewer>(list)?.ScrollToTop(); }
        }
        // How a copied thing looks in the list.
        public sealed class Row
        {
            public Clips.One Of { get; } public Row(Clips.One o) => Of = o; public ImageSource Small => Of.Small; public string Glyph => Of.Text != null ? "\uE8E9" : Of.Files != null ? "\uE8B7" : "\uE91B";
            public string Text => Of.Text != null ? System.Text.RegularExpressions.Regex.Replace(Of.Text.Length > 400 ? Of.Text[..400] : Of.Text, @"\s+", " ").Trim() : Of.Files != null ? Of.Files.Length == 1 ? Path.GetFileName(Of.Files[0]) : $"{Path.GetFileName(Of.Files[0])} and {Of.Files.Length - 1} more" : "Picture"; public string When => Of.At.ToShortTimeString(); public override string ToString() => Text;
        }

        void Keys(object s, KeyEventArgs e)
        {
            if (list.Items.Count == 0) return; int across = Kind == "emoji" ? FilesWindow.Find<TilePanel>(list)?.Across ?? 1 : 1, at = Math.Max(0, list.SelectedIndex), to = e.Key switch { Key.Down => at + across, Key.Up => at - across, Key.Right when across > 1 && search.CaretIndex == search.Text.Length => at + 1, Key.Left when across > 1 && search.Text.Length == 0 => at - 1, _ => at };
            if (e.Key == Key.Enter) { Choose(list.SelectedItem ?? list.Items[0]); e.Handled = true; } else if (e.Key == Key.Delete && Kind == "clips" && search.Text.Length == 0 && list.SelectedItem is Row r) { clips.Remove(r.Of); e.Handled = true; } else if (to != at || e.Key is Key.Up or Key.Down) { list.SelectedIndex = Math.Clamp(to, 0, list.Items.Count - 1); list.ScrollIntoView(list.SelectedItem); e.Handled = true; }
        }
        void Choose(object o) { if (o is Emoji.One e) { recent.Remove(e.Text); recent.Insert(0, e.Text); if (recent.Count > 16) recent.RemoveAt(16); chosen(e.Text); } else if (o is Row r) chosen(r.Of); }
    }
}
