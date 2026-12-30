using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PillDock.Overlays
{
    // The notifications waiting in Windows, newest first. They are read afresh while the list is on the screen, and never kept.
    sealed class NoticeList : StackPanel
    {
        readonly SystemInfo info; string shown; public int Count { get; private set; } public Button FirstDismiss { get; private set; } public Button FirstCode { get; private set; } public event Action Filled;

        public NoticeList(SystemInfo info)
        {
            this.info = info; Fill(new List<Notice>());
            // The count changes whenever Windows adds or removes one, on builds that report it; opening always reads afresh.
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => Read(); look.Start(); // only while its panel is open
            info.Changed += CountChanged; Unloaded += (s, e) => { info.Changed -= CountChanged; look.Stop(); }; Read();
        }
        public async void Clear() { try { await info.DismissAll(); } catch (Exception ex) { Log.Error("notifications", ex); } Read(); }

        void CountChanged() { if (SystemInfo.Samples == null && info.Notifications != Count) Read(); }
        async void Read()
        {
            try { Fill(await info.ReadNotices()); } catch (Exception ex) { Log.Error("notifications", ex); }
        }

        void Fill(List<Notice> all)
        {
            string key = string.Join(",", all.Select(n => n.Id)) + "|" + info.CanReadNotices; if (key == shown) return;
            shown = key; Count = all.Count; Children.Clear(); FirstDismiss = null; foreach (var n in all) Children.Add(Card(n)); if (Count == 0) Children.Add(Empty()); Filled?.Invoke();
        }
        FrameworkElement Empty()
        {
            var empty = new StackPanel { Margin = new Thickness(0, 14, 0, 16) }; empty.Children.Add(Parts.Symbol("\uEA8F", 22, "Quiet"));
            var words = Parts.Text(info.CanReadNotices ? "You're all caught up" : "Windows hasn't given PillDock access to notifications", 12.5, false, "Quiet"); words.HorizontalAlignment = HorizontalAlignment.Center; words.Margin = new Thickness(0, 8, 0, 0); empty.Children.Add(words);
            if (!info.CanReadNotices) { var ask = Parts.Button("Text", "Open privacy settings", "Open privacy settings", () => Parts.Open("ms-settings:privacy-notifications")); ask.HorizontalAlignment = HorizontalAlignment.Center; ask.Margin = new Thickness(0, 10, 0, 0); empty.Children.Add(ask); }
            return empty;
        }

        FrameworkElement Card(Notice n)
        {
            var text = new StackPanel { Margin = new Thickness(11, 0, 0, 0) };
            var top = new DockPanel(); var when = Parts.Text(Ago(n.Time), 11.5, false, "Quiet"); when.Margin = new Thickness(6, 0, 26, 0); DockPanel.SetDock(when, Dock.Right); top.Children.Add(when); top.Children.Add(Parts.Text(n.App ?? "App", 11.5, false, "Quiet")); text.Children.Add(top);
            var title = Parts.Text(n.Title ?? "New notification", 13, true); title.Margin = new Thickness(0, 1, 0, 0); text.Children.Add(title);
            if (!string.IsNullOrEmpty(n.Body)) { var body = Parts.Text(n.Body, 12.5); body.TextWrapping = TextWrapping.Wrap; body.MaxHeight = 52; text.Children.Add(body); }
            if (Codes.In(n.Title, n.Body) is string code) { var copy = Parts.Button("Text", "Copy " + Codes.Nice(code), "Copy the code", null); copy.Click += (s, e) => { e.Handled = true; Codes.Copy(code); copy.Content = "Copied"; }; copy.Padding = new Thickness(11, 5, 11, 6); copy.Margin = new Thickness(0, 6, 0, 0); copy.HorizontalAlignment = HorizontalAlignment.Left; FirstCode ??= copy; text.Children.Add(copy); }
            FrameworkElement logo = n.Logo != null ? new Image { Source = n.Logo, Width = 30, Height = 30 } : new Border { Width = 30, Height = 30, CornerRadius = new CornerRadius(9), Child = Parts.Text((n.App ?? "?").Substring(0, 1).ToUpper(), 14, true) }.Colour(Border.BackgroundProperty, "Track");
            if (logo is Border b) ((TextBlock)b.Child).HorizontalAlignment = HorizontalAlignment.Center;
            logo.VerticalAlignment = VerticalAlignment.Top; logo.Margin = new Thickness(0, 2, 0, 0);
            var row = new DockPanel(); DockPanel.SetDock(logo, Dock.Left); row.Children.Add(logo); row.Children.Add(text);
            // Windows lets only the app itself open the exact item, so this opens the app.
            var open = Parts.Button("Row", row, $"{n.App}: {n.Title}", () => Parts.OpenSender(n.AppId)); open.Padding = new Thickness(12, 10, 12, 11); open.SetResourceReference(Control.BackgroundProperty, "Tile");
            var x = Parts.Button("Round", "\uE711", "Dismiss", () => { info.Dismiss(n.Id); Read(); }); x.Width = x.Height = 24; x.FontSize = 10; x.HorizontalAlignment = HorizontalAlignment.Right; x.VerticalAlignment = VerticalAlignment.Top; x.Margin = new Thickness(0, 6, 7, 0); FirstDismiss ??= x;
            var card = new Grid { Margin = new Thickness(4, 0, 4, 6) }; card.Children.Add(open); card.Children.Add(x); return card;
        }

        static string Ago(DateTimeOffset t)
        {
            var d = DateTimeOffset.Now - t; var c = CultureInfo.CurrentCulture;
            return d.TotalMinutes < 1 ? "now" : d.TotalHours < 1 ? $"{(int)d.TotalMinutes} min" : t.LocalDateTime.Date == DateTime.Today ? t.LocalDateTime.ToString("t", c) : t.LocalDateTime.Date == DateTime.Today.AddDays(-1) ? "Yesterday" : t.LocalDateTime.ToString("d MMM", c);
        }
    }
}
