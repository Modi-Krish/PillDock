using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using PillDock.Files;

namespace PillDock.Dev
{
    // The list must never stay empty while there are files, however slow a folder is and however quickly somebody clicks.
    static partial class FilesTest
    {
        static readonly Dictionary<string, int> many = new Dictionary<string, int> { ["a"] = 25, ["b"] = 400, ["c"] = 3, ["d"] = 0 }; static string top;

        static Dictionary<string, string> Ground(FilesWindow w)
        {
            top = Path.Combine(w.Folder, "never-" + mode); if (Directory.Exists(top)) Directory.Delete(top, true); var at = many.Keys.ToDictionary(k => k, k => Path.Combine(top, k));
            foreach (var (k, n) in many) { Directory.CreateDirectory(at[k]); for (int i = 1; i <= n; i++) File.WriteAllText(Path.Combine(at[k], $"{k} {i}.txt"), new string('x', i * 7 % 13)); }
            return at;
        }
        static async Task Tidied(FilesWindow w) { Listing.Brake = 0; w.View.Narrow(""); w.View.Shapes(Files.Shape.List); w.View.Go(Path.GetDirectoryName(top)); await Until(() => !w.Folder.StartsWith(top) && w.Count > 0, 2000); await Task.Delay(400); Directory.Delete(top, true); }

        // What is wrong with the list, or null. Counts the rows that really stand on the screen, not only what the list says it has.
        static string Wrong(FilesWindow w)
        {
            var v = w.View; var l = v.List; int n = l.Items.Count;
            if (v.Query == null && l.Items.Cast<FileItem>().Any(x => x.Folder != v.Place)) return "files of another folder";
            if (v.Filter.Length == 0 && n != v.Count) return $"{n} in the list, but {v.Count} are there ({v.Status})";
            if (v.Query == null && Path.GetDirectoryName(v.Place) == top && v.Count != many[Path.GetFileName(v.Place)]) return $"{v.Count} files instead of {many[Path.GetFileName(v.Place)]}";
            if (v.Query == null) { var now = l.Items.Cast<FileItem>().ToArray(); if (!Listing.Sort(now, v.By, v.Down, default).SequenceEqual(now)) return $"not sorted by {v.By}{(v.Down ? ", downwards" : "")}"; }
            if (n == 0) return v.Note.Length > 0 && !v.Note.EndsWith("…") ? null : $"empty, and the note says “{v.Note}”";
            if (v.Note.Length > 0) return "files, and the note says " + v.Note;
            l.UpdateLayout(); var room = FilesWindow.Find<ScrollContentPresenter>(l); int seen = 0;
            for (int i = 0; i < n; i++) if (l.ItemContainerGenerator.ContainerFromIndex(i) is ListBoxItem { IsVisible: true } c && c.ActualHeight > 10) { var y = c.TranslatePoint(new Point(0, 0), room).Y; if (y + c.ActualHeight > 0 && y < room.ActualHeight) seen++; }
            int fits = v.View == Files.Shape.Pictures ? Math.Min(n, 3) : Math.Min(n, (int)(room.ActualHeight / 34)); return seen >= fits ? null : $"only {seen} rows on the screen, {fits} would fit";
        }

        static async Task Never(FilesWindow w)
        {
            var at = Ground(w); async Task Settled(string what) { await Until(() => Wrong(w) == null, 2500); var no = Wrong(w); Check(no == null, what + (no == null ? "" : ": " + no)); if (no != null) Save(w, "wrong-" + mode); }
            async Task To(string k) { Listing.Brake = 0; w.View.Go(at[k]); await Until(() => w.Folder == at[k] && Wrong(w) == null, 3000); }

            foreach (var other in new[] { "b", "c", "d" }) { await To("a"); Listing.Brake = 700; w.View.Go(at[other]); await Task.Delay(450); w.View.Go(at["a"]); await Task.Delay(120); w.View.Go(at["a"]); await Task.Delay(900); await Settled($"back from a slow folder ({other}) with a double click"); }
            await To("a"); Listing.Brake = 700; w.View.Go(at["b"]); await Task.Delay(450); w.View.Back(); w.View.Refresh(); await Task.Delay(900); await Settled("back from a slow folder, and the window comes to the front");
            await To("a"); w.View.Narrow("nothing like this"); Listing.Brake = 200; w.View.Go(at["b"]); w.View.Go(at["a"]); await Task.Delay(20); w.View.Go(at["a"]); await Task.Delay(500); await Settled("away and back while the list was narrowed");
            await To("a"); Listing.Brake = 700; w.View.Go(at["b"]); await Task.Delay(100); w.View.SortBy(Column.Size); await Task.Delay(100); w.View.SortBy(Column.Name); await Task.Delay(1000); await Settled("sorted while a folder is being read");
            await To("a"); Listing.Brake = 700; w.View.Go(at["b"]); await Task.Delay(100); w.View.Shapes(Files.Shape.Pictures); await Task.Delay(400); w.View.Go(at["a"]); w.View.Shapes(Files.Shape.List); w.View.Refresh(); await Task.Delay(1000); await Settled("the view changed while a folder is being read");
            await To("b"); FilesWindow.Find<ScrollViewer>(w.List).ScrollToEnd(); await Task.Delay(100); await To("a"); await Settled("from the end of a long folder to a short one");
            w.View.Narrow("nothing like this"); w.View.Refresh(); await Task.Delay(200); await Settled("looked at again while narrowed"); w.View.Narrow("");

            // What a folder was opened for is still marked when the window comes to the front in the middle of it.
            await To("b"); Listing.Brake = 250; w.View.Go(at["a"], Path.Combine(at["a"], "a 7.txt")); await Task.Delay(60); w.View.Refresh(); await Task.Delay(600); Check((w.List.SelectedItem as FileItem)?.Name == "a 7.txt", "a file to mark is marked, although the window came to the front meanwhile");

            // Sorting while a search runs, and going to the same folder from there.
            await To("b"); w.View.Search("1"); w.View.SortBy(Column.Size); await Until(() => w.View.Count > 0); await Settled("sorted while searching"); int hits = w.View.Count; Check(hits > 100 && w.List.Items.Count == hits, $"everything found is there ({hits})");
            w.View.Go(at["b"]); await Task.Delay(300); await Settled("from the search to the same folder"); w.View.SortBy(Column.Name); await Task.Delay(200); if (w.View.Down) w.View.SortBy(Column.Name); await Settled("sorted by name again");

            // What takes the space: in an empty folder, in the right order after another look, and not left behind in the next folder.
            await To("d"); w.View.Shapes(Files.Shape.Space); await Task.Delay(300); await Settled("what takes the space in an empty folder");
            foreach (var (n, size) in new[] { ("1 small", 10), ("2 large", 90000), ("3 middle", 5000) }) { Directory.CreateDirectory(Path.Combine(at["c"], n)); File.WriteAllText(Path.Combine(at["c"], n, "x"), new string('x', size)); } many["c"] = 6;
            string Order() => string.Join(", ", w.List.Items.Cast<FileItem>().Where(x => x.IsFolder).Select(x => x.Name)); await To("c"); w.View.Shapes(Files.Shape.Space); await Until(() => Order().StartsWith("2 large"), 2500);
            File.WriteAllText(Path.Combine(at["c"], "2 large", "one more"), ""); w.View.Refresh(); await Task.Delay(300); Check(Order() == "2 large, 3 middle, 1 small", "the largest stays first after another look: " + Order());
            Directory.Delete(Path.Combine(at["c"], "2 large"), true); many["c"] = 5; await Until(() => Order() == "3 middle, 1 small", 3000); Check(Item(w, "3 middle").Share == 1, "with the largest gone, the next one is the largest"); await Settled("the rest of what takes the space"); await To("a"); Check(w.View.By == Column.Name && !w.View.Down, "the next folder is sorted by name again");

            // A name being typed survives another look at the folder, and counts when one goes on without pressing Enter.
            TextBox Box() => w.List.ItemContainerGenerator.ContainerFromItem(Item(w, "a 3.txt")) is DependencyObject c ? FilesWindow.Find<TextBox>(c) : null;
            w.List.SelectedItem = Item(w, "a 3.txt"); w.View.Rename(); await Task.Delay(80); Box().Text = "typed.txt"; w.View.Refresh(); await Task.Delay(400); Check(w.View.Renaming && Box()?.Text == "typed.txt", "a name being typed survives another look");
            w.View.Go(at["b"]); await Until(() => File.Exists(Path.Combine(at["a"], "typed.txt")), 2000); Check(File.Exists(Path.Combine(at["a"], "typed.txt")) && !File.Exists(Path.Combine(at["a"], "a 3.txt")), "and counts when one goes to another folder"); await Settled("in the other folder"); Check(w.Folder == at["b"], "which stays open");
            await Tidied(w);
        }

        // The window is closed while a film plays in the look at a file.
        static async Task FilmLeft(FilesWindow w)
        {
            string dir = Path.Combine(w.Folder, "film"), file = Path.Combine(dir, "film.mp4"); Directory.CreateDirectory(dir); if (!File.Exists(file)) { var film = new Windows.Media.Editing.MediaComposition(); film.Clips.Add(Windows.Media.Editing.MediaClip.CreateFromColor(Windows.UI.Color.FromArgb(255, 230, 40, 40), TimeSpan.FromSeconds(20))); await film.RenderToFileAsync(await (await Windows.Storage.StorageFolder.GetFolderFromPathAsync(dir)).CreateFileAsync("film.mp4")); }
            w.View.Go(dir, file); await Until(() => (w.List.SelectedItem as FileItem)?.Name == "film.mp4"); w.Look(w.View); await Until(() => w.Peek?.Player != null && w.Peek.Player.PlaybackSession.Position.TotalMilliseconds > 500, 9000); Check(w.Peek?.Player?.PlaybackSession.Position.TotalMilliseconds > 500, "the film plays when the window closes");
        }

        static ButtonBase Named(DependencyObject o, string name) { if (o is ButtonBase b && AutomationProperties.GetName(b) == name) return b; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) if (Named(VisualTreeHelper.GetChild(o, i), name) is { } f) return f; return null; }

        // Closing a tab with its own cross, as a hand does it. The cross lies inside the button that shows the tab.
        static async Task TabsByHand(FilesWindow w)
        {
            var at = Ground(w);
            void Click(DependencyObject o) => ((UIElement)o).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent, o)); var root = (DependencyObject)w.Window.Source.RootVisual;
            async Task Opens(string k, string what) { w.View.Go(at[k]); await Until(() => w.Folder == at[k] && w.List.Items.Count == many[k], 1500); var no = Wrong(w) ?? (w.List.Items.Count == many[k] ? null : "the wrong folder"); Check(no == null, what + (no == null ? "" : ": " + no)); if (no != null) Save(w, "wrong-tabs"); }
            foreach (bool shown in new[] { true, false })
            {
                w.View.Go(at["b"]); await Until(() => Wrong(w) == null); w.NewTab(at["c"], true); await Until(() => w.Folder == at["c"] && Wrong(w) == null); await Task.Delay(200); var head = Named(root, shown ? "c" : "b"); var cross = Named(head, "Close tab"); Click(cross); await Task.Delay(300);
                Check(w.TabCount == 1, "the cross closes the tab" + (shown ? " that is shown" : " behind it")); Check(w.Folder == at[shown ? "b" : "c"], "the other tab is on the screen: " + Path.GetFileName(w.Folder)); await Opens("a", "and opens folders");
            }
            // The same for a button within the row of a drive or a place: its click is its own.
            int inner = 0, outer = 0; var small = Overlays.Parts.Button("Round", "x", "small", () => inner++); var large = Overlays.Parts.Button("Row", small, "large", () => outer++); Click(small); Check(inner == 1 && outer == 0, $"a button inside a button keeps its click ({inner}, {outer})"); Click(large); Check(outer == 1, "and the outer one still works");
            await Tidied(w);
        }

        // Anything, in any order. The same order for the same seed, so that a mistake can be found again.
        static async Task Dice(FilesWindow w, int seed)
        {
            var at = Ground(w); var dice = new Random(seed); var clock = Stopwatch.StartNew(); int steps = 0, looks = 0; var last = new Queue<string>(); bool wrong = false;
            void One(string what, Action run) { last.Enqueue($"{what} ({Listing.Brake})"); while (last.Count > 9) last.Dequeue(); run(); steps++; }
            while (clock.Elapsed.TotalSeconds < 32 && !wrong)
            {
                for (int i = dice.Next(2, 7); i > 0; i--)
                {
                    Listing.Brake = new[] { 0, 0, 20, 90, 330, 420 }[dice.Next(6)]; string k = at.Keys.ElementAt(dice.Next(4)); var v = w.View;
                    switch (dice.Next(17))
                    {
                        case < 6: One("go " + k, () => v.Go(at[k])); break;
                        case 6: One("twice " + k, () => { v.Go(at[k]); v.Go(at[k]); }); break;
                        case 7: One("back", v.Back); break;
                        case 8: One("refresh", () => v.Refresh()); break;
                        case 9: One("forward", v.Forward); break;
                        case 10: One("sort", () => v.SortBy((Column)dice.Next(4))); break;
                        case 11: One("narrow", () => v.Narrow(dice.Next(2) == 0 ? "1" : "zz")); break;
                        case 12: One("narrow off", () => v.Narrow("")); break;
                        case 13: One("view", () => v.Shapes(v.View == Files.Shape.List ? Files.Shape.Pictures : Files.Shape.List)); break;
                        case 14: One("end", () => FilesWindow.Find<ScrollViewer>(v.List)?.ScrollToEnd()); break;
                        case 15: One("search", () => v.Search(dice.Next(2) == 0 ? "2" : "zz")); break;
                        case 16: One("space", () => v.Shapes(Files.Shape.Space)); break;
                    }
                    await Task.Delay(new[] { 0, 5, 40, 340, 450 }[dice.Next(5)]);
                }
                await Until(() => Wrong(w) == null, 2500); looks++; if (Wrong(w) is string no) { wrong = true; Check(false, $"after {steps} steps: {no}; {string.Join(", ", last)}"); Save(w, "wrong-" + mode); }
            }
            if (!wrong) Check(true, $"{steps} steps in any order (seed {seed}), looked at {looks} times"); await Tidied(w);
        }
    }
}
