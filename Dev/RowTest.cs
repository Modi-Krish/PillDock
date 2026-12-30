using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // Checks the row of pills, the panel of the day and the settings on glass. They may lie beside the real screen, so nobody is disturbed. Nothing is pressed
    // that changes Windows, plays, or puts something on the clipboard.
    static class RowTest
    {
        static void Press(ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, b));
        static async Task<bool> Until(Func<bool> ok, int ms = 3000) { for (int i = 0; i < ms / 20; i++) { if (ok()) return true; await Task.Delay(20); } return ok(); }

        // "tap" clicks the dock at a point of the screen.
        public static async Task Row(DockOverlay d, Settings s, SystemInfo info, Display on, Action<POINT> to, Action<POINT> tap, Action<string, bool> check)
        {
            var b = on.Bounds; POINT away = new POINT { X = b.Left + 40, Y = b.Top + 40 }; int gap = (int)Math.Round(8 * on.Scale);
            List<(string key, RECT at)> Pills() { var l = d.Row.Places(d.PillArea.Left, d.PillArea.Right).Select(p => (p.island.Key, new RECT((int)p.from, d.PillArea.Top, (int)p.to, d.PillArea.Bottom))).ToList(); l.Add(("apps", d.PillArea)); return l.OrderBy(x => x.Item2.Left).ToList(); }
            string Keys() => string.Join(" ", Pills().Select(p => p.key)); POINT Of(string key, int part = 0) { var i = d.Row.Shown.First(x => x.Key == key); var at = Pills().First(p => p.key == key).at; var p = i.Parts[part < 0 ? i.Parts.Count + part : part]; return new POINT { X = at.Left + (int)((p.From + p.To) / 2 * on.Scale), Y = (at.Top + at.Bottom) / 2 }; }
            void Even(string when)
            {
                var all = Pills(); bool spaced = all.Zip(all.Skip(1), (x, y) => y.at.Left - x.at.Right).All(g => Math.Abs(g - gap) <= 1); int middle = (all[0].at.Left + all[^1].at.Right) / 2, screen = (b.Left + b.Right) / 2;
                check($"{when}: even gaps, in the middle, on the screen ({Keys()}; {middle - screen} off)", spaced && Math.Abs(middle - screen) <= 2 && all[0].at.Left >= b.Left && all[^1].at.Right <= b.Right);
            }

            await Until(() => d.Row != null && Pills().Any(p => p.key == "processor")); await Task.Delay(500); Even("all of them"); check($"they stand on one line and are as tall as chosen ({d.PillArea.Height})", d.PillArea.Height == (int)Math.Round(s.RowHeight * on.Scale) && b.Bottom - d.PillArea.Bottom == (int)Math.Round(s.DockMargin * on.Scale));
            foreach (var (key, name) in new[] { ("drive", nameof(Settings.RowDrive)), ("memory", nameof(Settings.RowMemory)), ("processor", nameof(Settings.RowProcessor)), ("status", nameof(Settings.RowStatus)) })
            {
                var set = typeof(Settings).GetProperty(name); set.SetValue(s, false); bool gone = await Until(() => d.Row != null && Pills().All(p => p.key != key)); await Task.Delay(60); if (key == "status") { check("without the time in the row the pill at the top comes back", s.TopPill == s.StatusEnabled); } if (gone) Even("without " + key); set.SetValue(s, true); check($"{key} can be switched off and on", gone && await Until(() => Pills().Any(p => p.key == key)));
            }
            check("with the time in the row the pill at the top stays away, unless it is wanted", !s.TopPill); s.StatusToo = true; check("and it can be had as well", s.TopPill); s.StatusToo = false; await Task.Delay(200);

            // What is where: the pills take the pointer, down to the edge of the screen, and the gaps between them leave it to what lies behind.
            var spot = Of("memory"); to(spot); await Task.Delay(120); check($"pointing at one says more about it ({d.Row.Hot?.Name})", d.Row.Hot?.Of.Key == "memory" && !d.IsClickThrough); to(new POINT { X = spot.X, Y = b.Bottom - 1 }); check("also at the very edge below it", d.Row.Hot?.Of.Key == "memory"); var two = Pills(); int hole = (two[0].at.Right + two[1].at.Left) / 2; to(new POINT { X = hole, Y = spot.Y }); check("the gap between two is free", d.Row.Hot == null && d.IsClickThrough && d.Hide.Shown);
            to(d.TestCenters()[0]); check("the apps take over from them", d.Row.Hot == null && !d.IsClickThrough); to(away); await Task.Delay(60); check("and nothing stays lit", d.Row.Hot == null);

            // Every part opens what it stands for, over itself, and closes it again.
            foreach (var (key, part, panel, kind) in new[] { ("status", -1, "day", typeof(DayPanel)), ("status", -2, "quick", typeof(QuickPanel)), ("status", -4, null, typeof(QuickPanel)) })
            {
                if (part < 0 && d.Row.Shown.First(i => i.Key == "status").Parts.Count < -part) continue; var p = Of(key, part); to(p); await Task.Delay(40); tap(p); bool open = await Until(() => d.Panel?.IsOpen == true && kind.IsInstanceOfType(d.Panel.Content)); string showing = d.Panel?.Showing; await Task.Delay(420); var a = d.Panel?.Area ?? default; int over = (a.Left + a.Right) / 2;
                check($"{key} {part} opens {showing} over itself ({over - p.X} off, {d.PillArea.Top - a.Bottom} above)", open && (panel == null || showing == panel) && (Math.Abs(over - p.X) <= 3 || a.Left <= b.Left + 12 || a.Right >= b.Right - 12) && d.PillArea.Top - a.Bottom == (int)Math.Round(12 * on.Scale) && a.Top >= b.Top); tap(p); check("and closes it with the next click", await Until(() => d.Panel?.IsOpen != true)); await Task.Delay(260);
            }
            { var p = Of("status", -2); to(p); tap(p); await Until(() => d.Panel?.IsOpen == true); await Task.Delay(200); var q = Of("status", -1); to(q); tap(q); await Task.Delay(500); var a = d.Panel.Area; check($"from one straight to the other ({d.Panel.Showing}, {(a.Left + a.Right) / 2 - q.X} off)", d.Panel.IsOpen && d.Panel.Showing == "day" && Math.Abs((a.Left + a.Right) / 2 - q.X) <= 3); d.Panel.Close(false); await Task.Delay(300); }

            // A code out of a message, and a timer.
            Codes.Heard("Bank", "Your one-time code is 604118"); check("a code from a message gets a pill", await Until(() => Pills().Any(p => p.key == "code"))); await Task.Delay(400); Even("with a code"); Codes.Heard("News", "The year 2024 in numbers"); check("a message without one changes nothing", Codes.Last == "604118"); Codes.Forget(); check("and goes when it is no longer needed", await Until(() => Pills().All(p => p.key != "code")));
            Countdown.Start(TimeSpan.FromMinutes(12), false); check("a timer stands on the right of the apps", await Until(() => Pills()[^1].key == "timer")); await Task.Delay(400); Even("with a timer"); string was = d.Row.Shown.First(i => i.Key == "timer").Drawn; check("and counts", await Until(() => d.Row.Shown.First(i => i.Key == "timer").Drawn != was, 1500)); int wide = Pills()[^1].at.Width; Countdown.Pause(); await Task.Delay(100); check("its width stays the same while it does", Pills()[^1].at.Width == wide); Countdown.Stop(); check("and goes with it", await Until(() => Pills().All(p => p.key != "timer")));

            // Too many for the screen: the least important ones give way, the time never.
            double icon = s.RowIcon, high = s.RowHeight; s.RowHeight = 72; s.RowIcon = 52; await Until(() => d.PillArea.Height == (int)Math.Round(72 * on.Scale)); await Task.Delay(300); Even("as large as they get"); check($"the time is still there ({Keys()})", Pills().Any(p => p.key == "status")); s.RowHeight = 36; s.RowIcon = 18; await Until(() => d.PillArea.Height == (int)Math.Round(36 * on.Scale)); await Task.Delay(300); Even("as small as they get"); s.RowHeight = high; s.RowIcon = icon; await Task.Delay(300);

            foreach (DockShape shape in new[] { DockShape.Medium, DockShape.Pill, DockShape.Row }) { s.Shape = shape; await Task.Delay(260); check($"{shape}: {(shape == DockShape.Row ? "the others are back" : "the dock stands alone")}", s.Shape == shape && d.Row != null == (shape == DockShape.Row) && Math.Abs((d.PillArea.Left + d.PillArea.Right) / 2 - (b.Left + b.Right) / 2) <= 2 == (shape != DockShape.Row)); }
            await Until(() => Pills().Count > 3); Even("after all that");
        }

        // The numbers are only read while somebody can see them.
        public static async Task Rest(DockOverlay d, Action<bool> show, Action<string, bool> check)
        {
            int heard = 0; void Count() => heard++; Vitals.Changed += Count; show(true); await Task.Delay(2700); int seen = heard; check($"in sight the numbers are read ({seen} times in 2.7 s)", seen is >= 2 and <= 4); show(false); await Task.Delay(500); heard = 0; await Task.Delay(2600); check($"out of sight they aren't ({heard})", heard == 0); show(true); check("and again when it comes back", await Until(() => heard > 0, 1500)); Vitals.Changed -= Count;
        }

        public static async Task Day(SystemInfo info, Clips clips, Settings s, Display on, GlassLook look, Action<string, bool> check)
        {
            foreach (var (note, time, words) in new[] { ("Lunch 13:00", "13:00", "Lunch"), ("16:30 Design review", "16:30", "Design review"), ("Call at 9:05", "09:05", "Call"), ("Dinner 7 pm with Ola", "19:00", "Dinner with Ola"), ("7:15 am run", "07:15", "run"), ("12 am", "00:00", "12 am"), ("Pay 3.50", null, "Pay 3.50"), ("Score 3:2", null, "Score 3:2"), ("Buy milk", null, "Buy milk"), ("Ratio 25:70", null, "Ratio 25:70"), ("Room 10:30:15", null, "Room 10:30:15") })
            { var (t, w) = Notes.Timed(note); string got = t?.ToString(@"hh\:mm"); check($"“{note}” is {got ?? "no time"}, “{w}”", got == time && w == words); }

            var p = new GlassPanel(true) { Dark = look.Dark }; DayPanel New(double room, string tab = null) { var c = new DayPanel(info, clips, s, room, () => { }, () => { }, tab, () => look.Dark, () => { }); p.Show("day", c, look, on, (on.Bounds.Left + on.Bounds.Right) / 2, on.Bounds.Bottom - 80, true, true, DayPanel.Wide); return c; }
            var day = New(940, "copied"); await Task.Delay(500); check($"it opens on what was asked for ({day.Tab})", day.Tab == "copied"); foreach (var tab in new[] { "todo", "notices", "copied", "todo" }) { Press(day.Tabbed(tab)); await Task.Delay(60); check($"{tab}: there is something to see", day.Tab == tab && ((Panel)day.Page).Children.Count > 0); }
            void Type(TextBox f, string text) { f.Text = text; var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(f), 0, Key.Enter) { RoutedEvent = Keyboard.KeyDownEvent }; f.RaiseEvent(e); }
            int had = Todo.All.Count; Type(day.DoField, "Water the plants"); await Task.Delay(60); Type(day.DoField, "  "); Type(day.DoField, "Post the letter"); await Task.Delay(60); check($"things to do are added, the newest first ({string.Join(", ", Todo.All.Select(i => i.Text))})", Todo.All.Count == had + 2 && Todo.All[0].Text == "Post the letter"); int open = Todo.Open; Todo.Tick(Todo.All[0]); await Task.Delay(60); check("and ticked off", Todo.Open == open - 1); Todo.Forget(); check("they are still there after a restart", Todo.All.Count == had + 2 && Todo.All[0].Done); while (Todo.All.Count > had) Todo.Remove(Todo.All[0]); check("and can be taken out", Todo.All.Count == had);

            var today = DateTime.Today; int notes = Notes.On(today).Count; foreach (var n in new[] { "Dinner 19:00", "Bring the keys", "Standup 9:15" }) { Type(day.Field, n); await Task.Delay(60); } check($"notes stand in the order of the day ({string.Join(" | ", day.Written.Select(w => w.words))})", Notes.On(today).Count == notes + 3 && day.Written.Select(w => w.time ?? TimeSpan.MinValue).SequenceEqual(day.Written.Select(w => w.time ?? TimeSpan.MinValue).OrderBy(t => t)));
            var one = day.Written.First(w => w.words == "Standup"); Press(one.edit); await Task.Delay(60); check($"a click takes one back to change it ({day.Field.Text})", day.Field.Text == "Standup 9:15"); Type(day.Field, "Standup 10:15"); await Task.Delay(60); check("and saves it in its place", day.Written.Any(w => w.words == "Standup" && w.time == new TimeSpan(10, 15, 0)) && Notes.On(today).Count == notes + 3); foreach (var w in new[] { "Standup", "Dinner", "Bring the keys" }) { Press(day.Written.First(x => x.words == w).remove); await Task.Delay(40); } check("and they can be deleted", Notes.On(today).Count == notes);
            check($"a week is there, with today in it ({day.Days.Count})", day.Days.Count == 7 && day.Days.ContainsKey(today)); var other = day.Days.Keys.First(k => k != today); Press(day.Days[other]); await Task.Delay(60); check("another day can be picked", day.Day == other && day.Days.Count == 7);

            // With many things in it, on a small screen as well.
            for (int i = 0; i < 14; i++) { Todo.Add("Thing " + i); Notes.Add(today, $"Note {i} at {8 + i % 12}:00"); }
            foreach (double room in new[] { 940.0, 640 }) { var full = New(room, "todo"); await Task.Delay(700); double tall = full.ActualHeight + 28; check($"full of things it fits into {room:0} ({tall:0} high, the list {full.Scroll.ActualHeight:0})", tall <= room + 1 && full.Scroll.ActualHeight >= 74); }
            for (int i = 0; i < 14; i++) { Todo.Remove(Todo.All[0]); Notes.Remove(today, Notes.On(today).Count - 1); } check("nothing of the test is left", Todo.All.Count == had && Notes.On(today).Count == notes); p.Close(false); await Task.Delay(300); p.Dispose();
        }

        public static async Task Window(Settings s, Display on, bool front, Action<string, bool> check)
        {
            var w = new SettingsWindow(s); bool closed = false; w.Closed += () => closed = true; w.Window.Place(on.Bounds.Left + 100, on.Bounds.Top + 60, (int)(860 * on.Scale), (int)(690 * on.Scale)); if (front) w.Show(); else w.Window.Show(false); await Task.Delay(300);
            for (int i = 0; i < w.Nav.Items.Count; i++) { w.Nav.SelectedIndex = i; await Task.Delay(60); w.UpdateLayout(); check($"page {i} is there and fits in width ({w.Page.ActualWidth:0} of {w.Scroller.ActualWidth:0})", w.Page.Children.Count > 1 && w.Page.ActualWidth > 300 && w.Page.ActualWidth <= w.Scroller.ActualWidth); }
            var was = s.OwnTheme; double Ink() { var c = ((System.Windows.Media.SolidColorBrush)w.Resources["Ink"]).Color; return c.R; } s.OwnTheme = GlassTheme.Light; await Task.Delay(120); double light = Ink(); s.OwnTheme = GlassTheme.Dark; await Task.Delay(120); check($"light and dark glass, with fitting text ({light}, {Ink()})", light < 60 && Ink() > 200); s.OwnTheme = was; await Task.Delay(120);
            w.Nav.SelectedIndex = 0; await Task.Delay(100); s.DockRow = false; await Task.Delay(120); var shapes = FindAll<RadioButton>(w.Page).Where(r => r.GroupName == "Shape").ToList(); check($"five shapes to choose from ({shapes.Count})", shapes.Count == 5); shapes[^1].IsChecked = true; await Task.Delay(100); check("the last of them is the row of pills", s.DockRow && s.Shape == DockShape.Row); shapes[0].IsChecked = true; await Task.Delay(100); check("the first one a single pill again", !s.DockRow && s.Shape == DockShape.Pill); s.DockRow = true;
            foreach (var (size, name) in new[] { (new Size(700, 460), "smallest"), (new Size(1300, 800), "large") }) { w.Window.Place(on.Bounds.Left + 60, on.Bounds.Top + 40, (int)(size.Width * on.Scale), (int)(size.Height * on.Scale)); await Task.Delay(200); w.UpdateLayout(); check($"{name}: the page keeps inside ({w.ActualWidth:0} x {w.ActualHeight:0})", Math.Abs(w.ActualWidth - size.Width) < 3 && w.Page.ActualWidth <= w.Scroller.ActualWidth); }
            w.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), 0, Key.Escape) { RoutedEvent = Keyboard.PreviewKeyDownEvent }); await Task.Delay(100); check("Esc closes it", closed); s.OwnTheme = GlassTheme.Dark; s.OwnTheme = was; check("a closed one no longer listens", true); await Task.Delay(50);
        }
        static IEnumerable<T> FindAll<T>(DependencyObject o) where T : DependencyObject { for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) { var c = System.Windows.Media.VisualTreeHelper.GetChild(o, i); if (c is T t) yield return t; foreach (var x in FindAll<T>(c)) yield return x; } }
    }
}
