using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace PillDock.Overlays
{
    // Notifications waiting in Windows, and a month to look at below them.
    sealed class NoticePanel : StackPanel
    {
        readonly SystemInfo info; readonly StackPanel list = new StackPanel(); readonly Button clear; readonly Border calendar = new Border { CornerRadius = new CornerRadius(22), Margin = new Thickness(4, 10, 4, 2), Padding = new Thickness(12, 8, 12, 10) };
        DateTime month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); string shown;
        public int Count { get; private set; } public Button Clear => clear;
        public Button FirstDismiss { get; private set; }

        public NoticePanel(SystemInfo info)
        {
            this.info = info; Margin = new Thickness(14);
            var head = new DockPanel { Margin = new Thickness(10, 2, 4, 8), Height = 32 }; clear = Parts.Button("Text", "Clear all", "Clear all notifications", async () => { try { await info.DismissAll(); } catch (Exception ex) { Log.Error("notifications", ex); } Read(); }); clear.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear); head.Children.Add(Parts.Text("Notifications", 15, true)); Children.Add(head);
            Children.Add(new ScrollViewer { Content = list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
            Children.Add(calendar.Colour(Border.BackgroundProperty, "Tile")); DrawMonth(); Fill(new List<Notice>());
            // The count changes whenever Windows adds or removes one, on builds that report it; opening always reads afresh.
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => Read(); look.Start(); // only while this panel is open
            info.Changed += CountChanged; Unloaded += (s, e) => { info.Changed -= CountChanged; look.Stop(); }; Read();
        }

        void CountChanged() { if (SystemInfo.Samples == null && info.Notifications != Count) Read(); }
        async void Read()
        {
            try { Fill(await info.ReadNotices()); } catch (Exception ex) { Log.Error("notifications", ex); }
        }

        void Fill(List<Notice> all)
        {
            string key = string.Join(",", all.Select(n => n.Id)) + "|" + info.CanReadNotices; if (key == shown) return;
            shown = key; Count = all.Count; list.Children.Clear(); FirstDismiss = null; clear.Visibility = Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var n in all) list.Children.Add(Card(n));
            if (Count > 0) return;
            var empty = new StackPanel { Margin = new Thickness(0, 14, 0, 16) }; empty.Children.Add(Parts.Symbol("\uEA8F", 22, "Quiet"));
            var words = Parts.Text(info.CanReadNotices ? "You're all caught up" : "Windows hasn't given PillDock access to notifications", 12.5, false, "Quiet"); words.HorizontalAlignment = HorizontalAlignment.Center; words.Margin = new Thickness(0, 8, 0, 0); empty.Children.Add(words);
            if (!info.CanReadNotices) { var ask = Parts.Button("Text", "Open privacy settings", "Open privacy settings", () => Parts.Open("ms-settings:privacy-notifications")); ask.HorizontalAlignment = HorizontalAlignment.Center; ask.Margin = new Thickness(0, 10, 0, 0); empty.Children.Add(ask); }
            list.Children.Add(empty);
        }

        FrameworkElement Card(Notice n)
        {
            var text = new StackPanel { Margin = new Thickness(11, 0, 0, 0) };
            var top = new DockPanel(); var when = Parts.Text(Ago(n.Time), 11.5, false, "Quiet"); when.Margin = new Thickness(6, 0, 26, 0); DockPanel.SetDock(when, Dock.Right); top.Children.Add(when); top.Children.Add(Parts.Text(n.App ?? "App", 11.5, false, "Quiet")); text.Children.Add(top);
            var title = Parts.Text(n.Title ?? "New notification", 13, true); title.Margin = new Thickness(0, 1, 0, 0); text.Children.Add(title);
            if (!string.IsNullOrEmpty(n.Body)) { var body = Parts.Text(n.Body, 12.5); body.TextWrapping = TextWrapping.Wrap; body.MaxHeight = 52; text.Children.Add(body); }
            FrameworkElement logo = n.Logo != null ? new Image { Source = n.Logo, Width = 30, Height = 30 } : new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Child = Parts.Text((n.App ?? "?").Substring(0, 1).ToUpper(), 14, true) }.Colour(Border.BackgroundProperty, "Track");
            if (logo is Border b) ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
            logo.VerticalAlignment = VerticalAlignment.Top; logo.Margin = new Thickness(0, 2, 0, 0);
            var row = new DockPanel(); DockPanel.SetDock(logo, Dock.Left); row.Children.Add(logo); row.Children.Add(text);
            // Windows lets only the app itself open the exact item, so this opens the app.
            var open = Parts.Button("Row", row, $"{n.App}: {n.Title}", () => { if (n.AppId != null) Parts.Open(@"shell:AppsFolder\" + n.AppId); }); open.Padding = new Thickness(12, 10, 12, 11); open.SetResourceReference(Control.BackgroundProperty, "Tile");
            var x = Parts.Button("Round", "\uE711", "Dismiss", () => { info.Dismiss(n.Id); Read(); }); x.Width = x.Height = 24; x.FontSize = 10; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 6, 7, 0); FirstDismiss ??= x;
            var card = new Grid { Margin = new Thickness(4, 0, 4, 6) }; card.Children.Add(open); card.Children.Add(x); return card;
        }

        static string Ago(DateTimeOffset t)
        {
            var d = DateTimeOffset.Now - t; var c = CultureInfo.CurrentCulture;
            return d.TotalMinutes < 1 ? "now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min" : t.LocalDateTime.Date == DateTime.Today ? t.LocalDateTime.ToString("t", c) : t.LocalDateTime.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : t.LocalDateTime.ToString("d MMM", c);
        }

        void DrawMonth()
        {
            var c = CultureInfo.CurrentCulture; var page = new StackPanel(); calendar.Child = page;
            var head = new DockPanel { Margin = new Thickness(6, 0, 0, 4) };
            void Turn(string glyph, string name, int by) { var b = Parts.Button("Round", glyph, name, () => { month = month.AddMonths(by); DrawMonth(); }); b.FontSize = 11; b.Width = b.Height = 30; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); }
            Turn("\uE76C", "Next month", 1); Turn("\uE76B", "Previous month", -1); head.Children.Add(Parts.Text(month.ToString("MMMM yyyy", c), 13.5, true)); page.Children.Add(head);
            var days = new UniformGrid { Columns = 7 }; int first = (int)c.DateTimeFormat.FirstDayOfWeek, lead = ((int)month.DayOfWeek - first + 7) % 7;
            for (int i = 0; i < 7; i++) days.Children.Add(Cell(c.DateTimeFormat.ShortestDayNames[(first + i) % 7], "Quiet", 11));
            for (int i = 0; i < 42; i++)
            {
                var day = month.AddDays(i - lead); bool today = day == DateTime.Today, inside = day.Month == month.Month;
                var cell = Cell(day.Day.ToString(c), today ? "OnAccent" : inside ? "Ink" : "Quiet", 12.5); if (!inside) cell.Opacity = .55;
                if (today) { cell.Colour(Border.BackgroundProperty, "Accent"); ((TextBlock)cell.Child).FontWeight = FontWeights.SemiBold; }
                days.Children.Add(cell);
            }
            page.Children.Add(days);
            static Border Cell(string s, string ink, double size) { var t = Parts.Text(s, size, false, ink); t.HorizontalAlignment = HorizontalAlignment.Center; return new Border { Width = 28, Height = 28, CornerRadius = new CornerRadius(14), Child = t }; }
        }
    }
}
