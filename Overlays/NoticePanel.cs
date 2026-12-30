using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace PillDock.Overlays
{
    // What is playing, notifications waiting in Windows, and a month to look at below them.
    sealed class NoticePanel : StackPanel
    {
        readonly SystemInfo info; readonly StackPanel list = new StackPanel(); readonly Button clear; readonly Border calendar = new Border { CornerRadius = new CornerRadius(22), Margin = new Thickness(4, 10, 4, 2), Padding = new Thickness(12, 8, 12, 10) };
        DateTime month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); string shown;
        public int Count { get; private set; } public Button Clear => clear;
        public Button FirstDismiss { get; private set; } public MediaStack Media { get; } public TimerCard Timer { get; } public Button FirstCode { get; private set; }

        public NoticePanel(SystemInfo info, Action expand, double room, bool dates = false)
        {
            this.info = info; Margin = new Thickness(14);
            if (expand != null) { Media = new MediaStack(info, expand, false) { Margin = new Thickness(0, 0, 0, 10) }; Children.Add(new Border { Child = Media }); }
            if (dates || Countdown.On) Children.Add(Timer = new TimerCard());
            var head = new DockPanel { Margin = new Thickness(10, 2, 4, 8), Height = 32 }; clear = Parts.Button("Text", "Clear all", "Clear all notifications", async () => { try { await info.DismissAll(); } catch (Exception ex) { Log.Error("notifications", ex); } Read(); }); clear.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(clear, Dock.Right); head.Children.Add(clear); head.Children.Add(Parts.Text("Notifications", 15, true)); Children.Add(head);
            // A moon beside them: do not disturb, and for how long.
            Moon = Parts.Button("Round", "\uE708", "Do not disturb", () => { if (Quiet.On) { asking = false; _ = Quiet.Stop(); } else asking = !asking; Hush(); }); Moon.VerticalAlignment = VerticalAlignment.Center; Moon.Margin = new Thickness(0, 0, 4, 0); DockPanel.SetDock(Moon, Dock.Right); head.Children.Insert(1, Moon); Children.Add(hush); Hush(); Quiet.Look(); Quiet.Changed += Hush; Unloaded += (s, e) => Quiet.Changed -= Hush;
            var scroll = new ScrollViewer { Content = list, MaxHeight = 300, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }; Children.Add(scroll);
            Children.Add(calendar.Colour(Border.BackgroundProperty, "Tile")); if (Notes.On(DateTime.Today).Count > 0) picked = DateTime.Today; DrawMonth(); ShowDay(false); Fill(new List<Notice>());
            // On a small screen the list gives way first. After that it depends on what the panel was opened for: the calendar goes, or the music card.
            double card = 0;
            void Share()
            {
                var holder = (Border)Media?.Parent; if (Media?.ActualHeight > 0) card = Media.ActualHeight + 10; if (Media?.Visibility != Visibility.Visible) card = 0;
                double left = room - 28 - 24 - 42 - (Timer != null ? TimerCard.Tall : 0), month = 312 + (day.Visibility == Visibility.Visible ? day.ActualHeight : 0); bool both = left - card - month >= 90, keep = dates || picked != null;
                if (holder != null) holder.Visibility = both || !keep ? Visibility.Visible : Visibility.Collapsed; calendar.Visibility = both || keep ? Visibility.Visible : Visibility.Collapsed;
                scroll.MaxHeight = Math.Clamp(left - (both || !keep ? card : 0) - (both || keep ? month : 0), 70, 300);
            }
            SizeChanged += (s, e) => Share(); day.SizeChanged += (s, e) => Share(); if (Media != null) Media.SizeChanged += (s, e) => Share(); Share();
            // The count changes whenever Windows adds or removes one, on builds that report it; opening always reads afresh.
            var look = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => Read(); look.Start(); // only while this panel is open
            info.Changed += CountChanged; Unloaded += (s, e) => { info.Changed -= CountChanged; look.Stop(); }; Read();
        }

        bool asking; readonly StackPanel hush = new StackPanel { Margin = new Thickness(10, 0, 4, 8) }; public Button Moon { get; } public List<Button> Lengths { get; } = new List<Button>(); public string Hushed => (hush.Children.Count > 0 ? hush.Children[0] as TextBlock : null)?.Text;
        void Hush()
        {
            hush.Children.Clear(); Lengths.Clear(); if (Moon == null) return; Moon.SetResourceReference(Control.BackgroundProperty, Quiet.On ? "Accent" : "Tile"); Moon.SetResourceReference(Control.ForegroundProperty, Quiet.On ? "OnAccent" : "Ink"); Moon.ToolTip = Quiet.On ? "Turn off do not disturb" : "Do not disturb"; hush.Visibility = Quiet.On || asking ? Visibility.Visible : Visibility.Collapsed;
            if (Quiet.On) { asking = false; hush.Children.Add(Parts.Text("Do not disturb is on" + (Quiet.Until == null ? "" : ", " + char.ToLower(Quiet.Words[0]) + Quiet.Words.Substring(1)), 12.5, false, "Quiet")); return; }
            if (!asking) return; var row = new WrapPanel(); foreach (var (name, brief, end) in Quiet.Choices) { var b = Parts.Button("Text", brief, "Do not disturb: " + name, () => _ = Quiet.Begin(end())); b.Padding = new Thickness(11, 5, 11, 6); b.Margin = new Thickness(0, 0, 5, 4); Lengths.Add(b); row.Children.Add(b); } hush.Children.Add(row);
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

        // ---- the calendar, and the notes of the day that is picked

        readonly StackPanel day = new StackPanel { Visibility = Visibility.Collapsed }; DateTime? picked; int editing = -1;
        // For the self-test.
        public Dictionary<DateTime, Button> Days { get; } = new Dictionary<DateTime, Button>(); public DateTime? Picked => picked; public TextBox Field { get; private set; } public Button Put { get; private set; } public List<(Button edit, Button remove)> Written { get; } = new List<(Button, Button)>();

        void DrawMonth()
        {
            var c = CultureInfo.CurrentCulture; (day.Parent as Panel)?.Children.Remove(day); var page = new StackPanel(); calendar.Child = page; Days.Clear();
            var head = new DockPanel { Margin = new Thickness(6, 0, 0, 4) };
            void Turn(string glyph, string name, int by) { var b = Parts.Button("Round", glyph, name, () => { month = month.AddMonths(by); DrawMonth(); }); b.FontSize = 11; b.Width = b.Height = 30; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); }
            Turn("\uE76C", "Next month", 1); Turn("\uE76B", "Previous month", -1);
            if (month.Year != DateTime.Today.Year || month.Month != DateTime.Today.Month) { var now = Parts.Button("Text", "Today", "Back to today", () => { month = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1); DrawMonth(); }); now.Padding = new Thickness(11, 3, 11, 4); now.FontSize = 11.5; now.VerticalAlignment = VerticalAlignment.Center; now.Margin = new Thickness(0, 0, 4, 0); DockPanel.SetDock(now, Dock.Right); head.Children.Add(now); }
            head.Children.Add(Parts.Text(month.ToString("MMMM yyyy", c), 13.5, true)); page.Children.Add(head);
            var days = new UniformGrid { Columns = 7 }; int first = (int)c.DateTimeFormat.FirstDayOfWeek, lead = ((int)month.DayOfWeek - first + 7) % 7;
            for (int i = 0; i < 7; i++) { var t = Parts.Text(c.DateTimeFormat.ShortestDayNames[(first + i) % 7], 11, false, "Quiet"); t.HorizontalAlignment = HorizontalAlignment.Center; days.Children.Add(new Border { Height = 26, Child = t }); }
            for (int i = 0; i < 42; i++) days.Children.Add(Cell(month.AddDays(i - lead)));
            page.Children.Add(days); page.Children.Add(day);
        }

        Button Cell(DateTime d)
        {
            var c = CultureInfo.CurrentCulture; bool today = d == DateTime.Today, inside = d.Month == month.Month, on = d == picked; int notes = Notes.On(d).Count;
            var number = Parts.Text(d.Day.ToString(c), 12.5, today || on, today ? "OnAccent" : inside ? "Ink" : "Quiet"); number.HorizontalAlignment = HorizontalAlignment.Center; var face = new Grid { Width = 30, Height = 30 }; face.Children.Add(number); if (!inside) face.Opacity = .55;
            if (notes > 0) face.Children.Add(new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 3) }.Colour(System.Windows.Shapes.Shape.FillProperty, today ? "OnAccent" : "Accent"));
            if (on) face.Children.Add(new System.Windows.Shapes.Ellipse { StrokeThickness = 1.6, Margin = new Thickness(today ? 2 : 0) }.Colour(System.Windows.Shapes.Shape.StrokeProperty, today ? "OnAccent" : "Accent"));
            var b = Parts.Button("Row", face, d.ToString("D", c) + (notes == 0 ? "" : notes == 1 ? ", 1 note" : $", {notes} notes"), () => Pick(d)); b.Width = b.Height = 30; b.Padding = new Thickness(0); b.HorizontalAlignment = HorizontalAlignment.Center; Shape.SetCorner(b, new CornerRadius(15)); b.Margin = new Thickness(0, 0, 0, 1); if (today) b.SetResourceReference(Control.BackgroundProperty, "Accent"); if (notes > 0) b.ToolTip = string.Join("\n", Notes.On(d)); Days[d] = b; return b;
        }

        void Pick(DateTime d)
        {
            bool again = picked == d; picked = again ? null : d; if (d.Month != month.Month || d.Year != month.Year) month = new DateTime(d.Year, d.Month, 1);
            editing = -1; DrawMonth(); ShowDay(true);
        }

        void ShowDay(bool type)
        {
            day.Children.Clear(); Written.Clear(); Field = null; if (picked is not DateTime d) { day.Visibility = Visibility.Collapsed; return; }
            day.Visibility = Visibility.Visible; day.Children.Add(new Border { Height = 1, Margin = new Thickness(6, 9, 6, 9) }.Colour(Border.BackgroundProperty, "Line"));
            var name = Parts.Text(d == DateTime.Today ? "Today" : d.ToString("dddd, d MMMM", CultureInfo.CurrentCulture), 13, true); name.Margin = new Thickness(6, 0, 0, 6); day.Children.Add(name);
            var notes = Notes.On(d); var rows = new StackPanel(); for (int i = 0; i < notes.Count; i++) rows.Children.Add(Written1(d, i, notes[i])); if (notes.Count > 0) day.Children.Add(new ScrollViewer { Content = rows, MaxHeight = 118, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, 0, 4) });

            var field = Field = new TextBox { MaxLength = 300, Text = editing >= 0 ? notes[editing] : "" }; field.SetResourceReference(StyleProperty, "Field"); field.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); System.Windows.Automation.AutomationProperties.SetName(field, "Note for " + d.ToString("D", CultureInfo.CurrentCulture));
            var hint = Parts.Text("Add a note", 13, false, "Quiet"); hint.Margin = new Thickness(16, 0, 0, 1); hint.IsHitTestVisible = false; var put = Put = Parts.Button("Round", editing >= 0 ? "\uE73E" : "\uE710", editing >= 0 ? "Save note" : "Add note", Keep); put.Width = put.Height = 28; put.FontSize = 12; Shape.SetCorner(put, new CornerRadius(14)); put.HorizontalAlignment = HorizontalAlignment.Right; put.Margin = new Thickness(0, 0, 4, 0);
            void Look() { hint.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; put.IsEnabled = field.Text.Trim().Length > 0; } field.TextChanged += (s, e) => Look(); Look();
            field.KeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Keep(); } }; var box = new Grid { Margin = new Thickness(0, 2, 0, 2) }; box.Children.Add(field); box.Children.Add(hint); box.Children.Add(put); day.Children.Add(box);
            if (type) Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() => { field.Focus(); field.CaretIndex = field.Text.Length; }));

            void Keep()
            {
                string text = field.Text.Trim(); if (text.Length == 0) return;
                if (editing >= 0) Notes.Change(d, editing, text); else Notes.Add(d, text); editing = -1; DrawMonth(); ShowDay(true);
            }
        }

        FrameworkElement Written1(DateTime d, int i, string text)
        {
            var words = Parts.Text(text, 12.5); words.TextWrapping = TextWrapping.Wrap; words.TextTrimming = TextTrimming.None; var edit = Parts.Button("Row", words, "Change note: " + text, () => { editing = i; ShowDay(true); }); edit.Padding = new Thickness(10, 6, 34, 7); edit.ToolTip = "Click to change it"; Shape.SetCorner(edit, new CornerRadius(13)); edit.SetResourceReference(Control.BackgroundProperty, "Tile");
            var x = Parts.Button("Round", "\uE711", "Delete note", () => { Notes.Remove(d, i); editing = -1; DrawMonth(); ShowDay(true); }); x.Width = x.Height = 24; x.FontSize = 10; x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 0, 6, 0); Written.Add((edit, x));
            var row = new Grid { Margin = new Thickness(0, 0, 0, 4) }; row.Children.Add(edit); row.Children.Add(x); return row;
        }
    }
}
