using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace PillDock.Overlays
{
    // Everything about today, over the clock of the row of pills: what plays, a timer, what was copied, what is to do, notifications, and this week with its notes.
    sealed class DayPanel : StackPanel
    {
        public const double Wide = 440; readonly SystemInfo info; readonly Clips clips; readonly Settings settings; readonly TextBlock clock, greeting, date; readonly SmallPlayer player; readonly ScrollViewer scroll; readonly Border week = new Border { CornerRadius = new CornerRadius(22), Margin = new Thickness(4, 10, 4, 0), Padding = new Thickness(12, 8, 12, 12) };
        readonly DispatcherTimer minute = new DispatcherTimer(); readonly Dictionary<string, (Button button, TextBlock text)> tabs = new Dictionary<string, (Button, TextBlock)>(); static string last = "copied"; string tab; readonly double room;
        // For the self-test.
        public string Tab => tab; public TimerCard Timer { get; } public SmallPlayer Player => player; public FrameworkElement Page => (FrameworkElement)scroll.Content; public ScrollViewer Scroll => scroll; public Dictionary<DateTime, Button> Days { get; } = new Dictionary<DateTime, Button>(); public DateTime Day => day; public TextBox Field { get; private set; } public Button Put { get; private set; } public TextBox DoField { get; private set; } public List<(TimeSpan? time, string words, Button edit, Button remove)> Written { get; } = new List<(TimeSpan?, string, Button, Button)>(); public Button Tabbed(string name) => tabs[name].button;

        public DayPanel(SystemInfo info, Clips clips, Settings settings, double room, Action fullScreen, Action openSettings, string first, Func<bool> dark, Action done)
        {
            this.info = info; this.clips = clips; this.settings = settings; this.room = room; Margin = new Thickness(14);
            greeting = Parts.Text("", 17, true); date = Parts.Text("", 12.5, false, "Quiet"); date.Margin = new Thickness(0, 1, 0, 0); clock = Parts.Text("", 31, true); clock.Margin = new Thickness(12, 0, 4, 3); var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(greeting); words.Children.Add(date);
            var gear = Parts.Button("Round", "\uE713", "PillDock settings", () => { done(); openSettings(); }); gear.ToolTip = "PillDock settings"; gear.VerticalAlignment = VerticalAlignment.Center; var head = new DockPanel { Margin = new Thickness(10, 0, 0, 10) }; foreach (var e in new FrameworkElement[] { gear, clock }) { DockPanel.SetDock(e, Dock.Right); head.Children.Add(e); } head.Children.Add(words); Children.Add(head);
            if (settings.ShowMedia) Children.Add(player = new SmallPlayer(info, () => { done(); fullScreen?.Invoke(); })); Children.Add(Timer = new TimerCard());

            var bar = new UniformGrid { Columns = 3 }; foreach (var (key, name) in new[] { ("copied", "Copied"), ("todo", "To do"), ("notices", "Notifications") }) { var t = Parts.Text(name, 12.5); t.HorizontalAlignment = HorizontalAlignment.Center; var b = Parts.Button("Row", t, name, () => Turn(key)); b.Height = 32; Shape.SetCorner(b, new CornerRadius(16)); tabs[key] = (b, t); bar.Children.Add(b); }
            Children.Add(new Border { CornerRadius = new CornerRadius(19), Padding = new Thickness(3), Margin = new Thickness(4, 0, 4, 8), Child = bar }.Colour(Border.BackgroundProperty, "Tile")); scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, MaxHeight = 220 }; Children.Add(scroll);
            Children.Add(week.Colour(Border.BackgroundProperty, "Tile")); DrawWeek(); Turn(first ?? last); Minute();

            // On a small screen the lists give way.
            void Share() { if (ActualHeight < 1) return; double rest = ActualHeight - scroll.ActualHeight + 28; scroll.MaxHeight = Math.Clamp(room - rest, 74, 232); } SizeChanged += (s, e) => Share();
            minute.Tick += (s, e) => Minute(); void News() { Count(); } void Copied() { Count(); if (tab == "copied") Fill(); } void Done() { Count(); if (tab == "todo") Fill(); }
            info.Changed += News; Todo.Changed += Done; Codes.Changed += Copied; if (clips != null) clips.Changed += Copied; Unloaded += (s, e) => { minute.Stop(); info.Changed -= News; Todo.Changed -= Done; Codes.Changed -= Copied; if (clips != null) clips.Changed -= Copied; };
        }

        void Minute()
        {
            var now = DateTime.Now; var c = CultureInfo.CurrentCulture; minute.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond); minute.Start(); clock.Text = now.ToShortTimeString(); date.Text = now.ToString("dddd, d MMMM", c); string who = Account.Name.Split(' ')[0];
            greeting.Text = (now.Hour < 5 ? "Good night" : now.Hour < 12 ? "Good morning" : now.Hour < 17 ? "Good afternoon" : "Good evening") + (who.Length > 0 ? ", " + who : "");
        }

        // ---- the three lists

        public void Turn(string to)
        {
            bool slide = tab != null && tab != to; tab = last = to; foreach (var (key, (b, t)) in tabs) { if (key == to) b.SetResourceReference(Control.BackgroundProperty, "TileOver"); else b.Background = Brushes.Transparent; t.FontWeight = key == to ? FontWeights.SemiBold : FontWeights.Normal; } Count(); Fill(); scroll.ScrollToTop();
            if (slide) scroll.BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(170 / Glass.Motion.Speed)));
        }
        void Count()
        {
            int notices = SystemInfo.Samples?.Count ?? info.Notifications; foreach (var (key, name, n) in new[] { ("copied", "Copied", 0), ("todo", "To do", Todo.Open), ("notices", "Notifications", notices) }) { string text = n > 0 ? $"{name}  {n}" : name; if (tabs[key].text.Text != text) { tabs[key].text.Text = text; AutomationProperties.SetName(tabs[key].button, n > 0 ? $"{name}, {n}" : name); } }
        }
        void Fill() => scroll.Content = tab switch { "todo" => ToDo(), "notices" => Notices(), _ => CopiedThings() };

        FrameworkElement Notices()
        {
            var list = new NoticeList(info); var clear = Parts.Button("Text", "Clear all", "Clear all notifications", list.Clear); clear.HorizontalAlignment = HorizontalAlignment.Right; clear.Margin = new Thickness(0, 0, 4, 6); clear.Padding = new Thickness(11, 4, 11, 5); void Look() => clear.Visibility = list.Count > 1 ? Visibility.Visible : Visibility.Collapsed; list.Filled += Look; Look();
            var all = new StackPanel(); all.Children.Add(list); all.Children.Add(clear); return all;
        }

        FrameworkElement CopiedThings()
        {
            var all = new StackPanel(); if (Codes.Last is string code) all.Children.Add(Line("\uE8D7", null, Codes.Nice(code), Codes.Taken ? "Copied" : "Code from a message", null, () => Codes.Copy(code), Codes.Forget, "Copy the code"));
            if (clips?.On != true)
            {
                var say = Parts.Text($"PillDock can keep the last {Clips.Most} things you copied. They stay in memory on this PC, and what password managers mark as private is never kept.", 12.5, false, "Quiet"); say.TextWrapping = TextWrapping.Wrap; say.TextAlignment = TextAlignment.Center; say.Margin = new Thickness(24, 10, 24, 10); all.Children.Add(say);
                var go = Parts.Button("Main", "Switch it on", "Remember what I copy", () => { settings.ClipHistory = true; Fill(); }); go.HorizontalAlignment = HorizontalAlignment.Center; go.Margin = new Thickness(0, 0, 0, 10); all.Children.Add(go); return all;
            }
            foreach (var one in clips.All.Take(12)) { var o = one; var r = new PickPanel.Row(o); all.Children.Add(Line(r.Glyph, o.Small, r.Text, null, r.When, () => { if (clips.Put(o)) Fill(); }, () => clips.Remove(o), "Copy it again")); }
            if (all.Children.Count == 0) all.Children.Add(Nothing("\uE8C8", "What you copy from now on appears here")); return all;
        }

        static FrameworkElement Nothing(string glyph, string words) { var p = new StackPanel { Margin = new Thickness(0, 14, 0, 16) }; p.Children.Add(Parts.Symbol(glyph, 21, "Quiet")); var t = Parts.Text(words, 12.5, false, "Quiet"); t.HorizontalAlignment = HorizontalAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(t); return p; }
        static Button Cross(string name, Action click) { var x = Parts.Button("Round", "\uE711", name, click); x.Width = x.Height = 24; x.FontSize = 10; x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 0, 7, 0); return x; }

        // One thing in a list, which can be clicked and taken out.
        static FrameworkElement Line(string glyph, ImageSource picture, string words, string below, string when, Action click, Action remove, string tip)
        {
            FrameworkElement sign = picture != null ? new Image { Source = picture, MaxWidth = 28, MaxHeight = 28 } : Parts.Symbol(glyph, 14, "Quiet"); var box = new Border { Width = 30, Child = sign }; DockPanel.SetDock(box, Dock.Left); var row = new DockPanel(); row.Children.Add(box); if (when != null) { var w = Parts.Text(when, 11.5, false, "Quiet"); w.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(w, Dock.Right); row.Children.Add(w); }
            var text = new StackPanel { Margin = new Thickness(8, 0, 0, 1), VerticalAlignment = VerticalAlignment.Center }; text.Children.Add(Parts.Text(words, 13, below != null)); if (below != null) text.Children.Add(Parts.Text(below, 11.5, false, "Quiet")); row.Children.Add(text);
            var b = Parts.Button("Row", row, tip + ": " + words, click); b.ToolTip = tip; b.MinHeight = below != null ? 48 : 40; b.Padding = new Thickness(8, 4, 38, 4); b.SetResourceReference(Control.BackgroundProperty, "Tile"); var both = new Grid { Margin = new Thickness(4, 0, 4, 5) }; both.Children.Add(b); both.Children.Add(Cross("Remove", remove)); return both;
        }

        // A field with a hint and a button of its own. "keep" gets what was written.
        static (Grid box, TextBox field, Button put) Asks(string hint, string name, string text, bool change, Action<string> keep)
        {
            var field = new TextBox { MaxLength = 300, Text = text ?? "" }; field.SetResourceReference(StyleProperty, "Field"); field.SetResourceReference(TextBoxBase.CaretBrushProperty, "Ink"); AutomationProperties.SetName(field, name); var say = Parts.Text(hint, 13, false, "Quiet"); say.Margin = new Thickness(16, 0, 40, 1); say.IsHitTestVisible = false;
            void Keep() { string t = field.Text.Trim(); if (t.Length > 0) keep(t); } var put = Parts.Button("Round", change ? "\uE73E" : "\uE710", change ? "Save" : "Add", Keep); put.Width = put.Height = 28; put.FontSize = 12; Shape.SetCorner(put, new CornerRadius(14)); put.HorizontalAlignment = HorizontalAlignment.Right; put.Margin = new Thickness(0, 0, 4, 0);
            void Look() { say.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; put.IsEnabled = field.Text.Trim().Length > 0; } field.TextChanged += (s, e) => Look(); Look(); field.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; Keep(); } }; var box = new Grid(); box.Children.Add(field); box.Children.Add(say); box.Children.Add(put); return (box, field, put);
        }
        void Write(TextBox field) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => { field.Focus(); field.CaretIndex = field.Text.Length; }));

        FrameworkElement ToDo()
        {
            var all = new StackPanel(); bool typing = DoField?.IsKeyboardFocused == true; var (box, field, _) = Asks("Add something to do", "Something to do", null, false, t => { Todo.Add(t); }); DoField = field; box.Margin = new Thickness(4, 0, 4, 8); all.Children.Add(box); if (typing) Write(field);
            foreach (var item in Todo.All.OrderBy(i => i.Done))
            {
                var i = item; var words = Parts.Text(i.Text, 13, false, i.Done ? "Quiet" : "Ink"); words.TextWrapping = TextWrapping.Wrap; if (i.Done) words.TextDecorations = TextDecorations.Strikethrough; words.Margin = new Thickness(10, 0, 0, 1);
                var dot = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(i.Done ? 0 : 1.6), VerticalAlignment = VerticalAlignment.Center, Child = i.Done ? Parts.Symbol("\uE73E", 11, "OnAccent") : null }; dot.Colour(Border.BorderBrushProperty, "Quiet"); if (i.Done) dot.Colour(Border.BackgroundProperty, "Accent");
                var row = new DockPanel(); DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot); row.Children.Add(words); var b = Parts.Button("Row", row, (i.Done ? "Done: " : "To do: ") + i.Text, () => Todo.Tick(i)); b.ToolTip = i.Done ? "Not done after all" : "Done"; b.MinHeight = 40; b.Padding = new Thickness(13, 7, 38, 8); b.SetResourceReference(Control.BackgroundProperty, "Tile");
                var both = new Grid { Margin = new Thickness(4, 0, 4, 5) }; both.Children.Add(b); both.Children.Add(Cross("Remove", () => Todo.Remove(i))); all.Children.Add(both);
            }
            if (Todo.All.Count == 0) all.Children.Add(Nothing("\uE73E", "Nothing to do")); return all;
        }

        // ---- this week, and the notes of one day

        DateTime day = DateTime.Today; int editing = -1;
        static DateTime Monday(DateTime d) { int first = (int)CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek; return d.AddDays(-(((int)d.DayOfWeek - first + 7) % 7)); } // the day a week begins with here

        void Go(DateTime to, bool type) { day = to; editing = -1; DrawWeek(); if (type) Write(Field); }
        void DrawWeek()
        {
            var c = CultureInfo.CurrentCulture; var page = new StackPanel(); Days.Clear(); Written.Clear(); var from = Monday(day); var head = new DockPanel { Margin = new Thickness(6, 0, 0, 4) };
            void Way(string glyph, string name, int by) { var b = Parts.Button("Round", glyph, name, () => Go(day.AddDays(by), false)); b.FontSize = 11; b.Width = b.Height = 30; DockPanel.SetDock(b, Dock.Right); head.Children.Add(b); } Way("\uE76C", "Next week", 7); Way("\uE76B", "Previous week", -7);
            if (day != DateTime.Today) { var now = Parts.Button("Text", "Today", "Back to today", () => Go(DateTime.Today, false)); now.Padding = new Thickness(11, 3, 11, 4); now.FontSize = 11.5; now.VerticalAlignment = VerticalAlignment.Center; now.Margin = new Thickness(0, 0, 4, 0); DockPanel.SetDock(now, Dock.Right); head.Children.Add(now); } head.Children.Add(Parts.Text(day.ToString("MMMM yyyy", c), 13.5, true)); page.Children.Add(head);
            var row = new UniformGrid { Columns = 7, Margin = new Thickness(0, 0, 0, 8) }; for (int i = 0; i < 7; i++) { var d = from.AddDays(i); row.Children.Add(Days[d] = Cell(d)); } page.Children.Add(row);

            var all = Notes.On(day); var list = new StackPanel(); foreach (var (note, i) in all.Select((n, i) => (n, i)).OrderBy(x => Notes.Timed(x.n).time ?? TimeSpan.MinValue).ToList()) list.Children.Add(Written1(note, i));
            if (all.Count > 0) page.Children.Add(new ScrollViewer { Content = list, MaxHeight = room < 700 ? 74 : 112, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Margin = new Thickness(0, 0, 0, 4) }); string when = day == DateTime.Today ? "today" : day == DateTime.Today.AddDays(1) ? "tomorrow" : day.ToString("dddd", c);
            var (box, field, put) = Asks($"Add to {when}, for example Lunch 13:00", "Note for " + day.ToString("D", c), editing >= 0 ? all[editing] : null, editing >= 0, t => { if (editing >= 0) Notes.Change(day, editing, t); else Notes.Add(day, t); Go(day, true); }); Field = field; Put = put; page.Children.Add(box); week.Child = page;
        }
        Button Cell(DateTime d)
        {
            var c = CultureInfo.CurrentCulture; bool on = d == day, today = d == DateTime.Today; int notes = Notes.On(d).Count; string ink = on ? "OnAccent" : "Ink"; var name = Parts.Text(d.ToString("ddd", c), 11, false, on ? "OnAccent" : "Quiet"); name.HorizontalAlignment = HorizontalAlignment.Center; var number = Parts.Text(d.Day.ToString(c), 15, today || on, today && !on ? "Accent" : ink); number.HorizontalAlignment = HorizontalAlignment.Center;
            var dot = new System.Windows.Shapes.Ellipse { Width = 4, Height = 4, Margin = new Thickness(0, 2, 0, 0), Opacity = notes > 0 ? 1 : 0 }.Colour(System.Windows.Shapes.Shape.FillProperty, on ? "OnAccent" : "Accent"); var p = new StackPanel(); p.Children.Add(name); p.Children.Add(number); p.Children.Add(dot);
            var b = Parts.Button("Row", p, d.ToString("D", c) + (notes == 0 ? "" : notes == 1 ? ", 1 note" : $", {notes} notes"), () => Go(d, false)); b.Height = 54; b.Margin = new Thickness(2, 0, 2, 0); Shape.SetCorner(b, new CornerRadius(16)); if (on) b.SetResourceReference(Control.BackgroundProperty, "Accent"); if (notes > 0) b.ToolTip = string.Join("\n", Notes.On(d)); return b;
        }
        FrameworkElement Written1(string note, int i)
        {
            var (time, words) = Notes.Timed(note); bool past = day < DateTime.Today || day == DateTime.Today && time < DateTime.Now.TimeOfDay; string ink = past ? "Quiet" : "Ink"; var row = new DockPanel(); var bar = new Border { Width = 3, CornerRadius = new CornerRadius(1.5), Margin = new Thickness(0, 2, 10, 2) }.Colour(Border.BackgroundProperty, past ? "Track" : "Accent"); DockPanel.SetDock(bar, Dock.Left); row.Children.Add(bar);
            if (time is TimeSpan t) { var at = Parts.Text(DateTime.Today.Add(t).ToShortTimeString(), 12.5, true, ink); at.MinWidth = 46; at.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(at, Dock.Left); row.Children.Add(at); } row.Children.Add(Parts.Text(words, 13, false, ink));
            var edit = Parts.Button("Row", row, "Change note: " + note, () => { editing = i; DrawWeek(); Write(Field); }); edit.ToolTip = "Click to change it"; edit.Height = 34; edit.Padding = new Thickness(9, 5, 36, 5); Shape.SetCorner(edit, new CornerRadius(13)); edit.SetResourceReference(Control.BackgroundProperty, "Tile"); var x = Cross("Delete note", () => { Notes.Remove(day, i); Go(day, false); }); Written.Add((time, words, edit, x));
            var both = new Grid { Margin = new Thickness(0, 0, 0, 4) }; both.Children.Add(edit); both.Children.Add(x); return both;
        }
    }

    // The song in a few lines: its cover, its name, where it is, and three buttons.
    sealed class SmallPlayer : Border
    {
        readonly SystemInfo info; readonly Border cover = new Border { Width = 62, Height = 62, CornerRadius = new CornerRadius(14), VerticalAlignment = VerticalAlignment.Center }; readonly TextBlock none = Parts.Symbol("\uE8D6", 22), title = Parts.Text("", 13.5, true), artist = Parts.Text("", 12, false, "Quiet"), at = Parts.Text("", 11.5, false, "Quiet"), end = Parts.Text("", 11.5, false, "Quiet"); readonly Fill line = new Fill { Height = 4, VerticalAlignment = VerticalAlignment.Center }; readonly Button previous, play, next; readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; Track track; Color? painted;
        public Button Play => play; public string Title => title.Text;

        public SmallPlayer(SystemInfo info, Action expand)
        {
            this.info = info; CornerRadius = new CornerRadius(22); Margin = new Thickness(4, 0, 4, 8); Padding = new Thickness(12, 10, 10, 10); cover.Child = none; cover.Colour(BackgroundProperty, "Track");
            Button Make(string glyph, string name, Action<Track> act, double side, double size) { var b = Parts.Button("Round", glyph, name, () => { if (track != null) act(track); }); b.Width = b.Height = side; b.FontSize = size; Shape.SetCorner(b, new CornerRadius(side / 2)); b.Margin = new Thickness(3, 0, 3, 0); b.ToolTip = name; return b; }
            previous = Make("\uF8AC", "Previous", info.Media.Previous, 30, 12); play = Make("\uF8AE", "Pause", info.Media.Toggle, 34, 14); next = Make("\uF8AD", "Next", info.Media.Next, 30, 12); play.SetResourceReference(Control.BackgroundProperty, "Ink"); var big = Parts.Button("Round", "\uE740", "Full screen", expand); big.Width = big.Height = 28; big.FontSize = 11; big.ToolTip = "Full screen"; big.VerticalAlignment = VerticalAlignment.Top;
            var words = new StackPanel(); words.Children.Add(title); words.Children.Add(artist); var top = new DockPanel(); DockPanel.SetDock(big, Dock.Right); top.Children.Add(big); top.Children.Add(words); var hit = new Border { Background = Brushes.Transparent, Height = 14, Child = line, Margin = new Thickness(0, 2, 4, 0) }; hit.MouseLeftButtonDown += (s, e) => { if (track is { CanSeek: true } t && t.Length > TimeSpan.Zero) { info.Media.Seek(t, t.Length * Math.Clamp(e.GetPosition(line).X / Math.Max(1, line.ActualWidth), 0, 1)); Beat(); } };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center }; foreach (var b in new[] { previous, play, next }) buttons.Children.Add(b); at.HorizontalAlignment = HorizontalAlignment.Left; end.HorizontalAlignment = HorizontalAlignment.Right; var foot = new Grid { Margin = new Thickness(0, 0, 4, 0) }; foot.Children.Add(at); foot.Children.Add(buttons); foot.Children.Add(end);
            var right = new StackPanel { Margin = new Thickness(13, 0, 0, 0) }; right.Children.Add(top); right.Children.Add(hit); right.Children.Add(foot); var all = new DockPanel(); DockPanel.SetDock(cover, Dock.Left); all.Children.Add(cover); all.Children.Add(right); Child = all;
            tick.Tick += (s, e) => Beat(); info.Media.Changed += Update; Unloaded += (s, e) => { info.Media.Changed -= Update; tick.Stop(); }; Update();
        }

        void Update()
        {
            track = info.Media.Current; Visibility = track == null ? Visibility.Collapsed : Visibility.Visible; tick.IsEnabled = track?.Playing == true; if (track is not Track t) return; title.Text = t.Title; artist.Text = string.IsNullOrWhiteSpace(t.Artist) ? t.App : t.Artist;
            if (t.Art != null) { cover.Background = new ImageBrush(t.Art) { Stretch = Stretch.UniformToFill }; none.Visibility = Visibility.Collapsed; } else { cover.Colour(BackgroundProperty, "Track"); none.Visibility = Visibility.Visible; }
            // The colour of the cover lies over the glass, stronger where the cover is.
            if (painted != t.Tint) { painted = t.Tint; var c = t.Tint; Background = new LinearGradientBrush(Color.FromArgb(92, c.R, c.G, c.B), Color.FromArgb(34, c.R, c.G, c.B), 0); line.Resources["Accent"] = new SolidColorBrush(c); }
            play.Content = t.Playing ? "\uF8AE" : "\uF5B0"; play.ToolTip = t.Playing ? "Pause" : "Play"; AutomationProperties.SetName(play, t.Playing ? "Pause" : "Play"); play.IsEnabled = t.CanToggle; previous.IsEnabled = t.CanPrevious; next.IsEnabled = t.CanNext; Beat();
        }
        void Beat() { if (track == null) return; var now = track.Now; bool known = track.Length > TimeSpan.Zero; line.Report(known ? now / track.Length : 0); at.Text = known ? MediaControls.Clock(now) : ""; end.Text = known ? MediaControls.Clock(track.Length) : ""; }
        // Its button is the colour of the text, with the symbol in the colour behind it.
        protected override void OnVisualParentChanged(DependencyObject was) { base.OnVisualParentChanged(was); Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() => { if (TryFindResource("Ink") is SolidColorBrush ink) play.Foreground = ink.Color.R > 128 ? Brushes.Black : Brushes.White; })); }
    }
}
