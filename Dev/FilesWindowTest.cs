using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Glass;
using Bitmap = System.Drawing.Bitmap;

namespace PillDock.Dev
{
    static partial class FilesTest
    {
        // A green line belongs to the glass and a magenta one to the controls. While the window moves and changes its size, the screen is filmed and the distance between the two is measured.
        static async Task Sync(FilesWindow w)
        {
            var c = GlassEngine.Compositor; var root = (Border)((Grid)w.Window.Source.RootVisual).Children[0]; root.CornerRadius = new CornerRadius(0); root.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 0, 255)); root.BorderThickness = new Thickness(3, 0, 3, 0);
            foreach (int side in new[] { 0, 1 })
            {
                var line = c.CreateSpriteVisual(); line.Brush = c.CreateColorBrush(Windows.UI.Color.FromArgb(255, 0, 255, 0)); line.RelativeSizeAdjustment = new Vector2(0, 1); line.Size = new Vector2(3, 0); line.RelativeOffsetAdjustment = new Vector3(side, 0, 0); line.Offset = new Vector3(side == 0 ? 3 : -6, 0, 0); w.Window.Sheet.Visual.Children.InsertAtTop(line);
            }
            Check(GlassWindow.CanWait, "drawing can be finished before a move"); int x0 = 260, y0 = 170; w.Window.Place(x0, y0, 900, 600); await Task.Delay(600);
            async Task Film(string what, Action<double> step, double allowed) // the part of all pictures in which the two may be apart
            {
                bool run = true; var strip = new RECT(x0 - 60, y0 + 330, x0 + 1360, y0 + 331); var film = new List<(int gl, int cl, int gr, int cr)>(); int seen = 0, blank = 0;
                using var reel = new Bitmap(strip.Width, 600); using var roll = System.Drawing.Graphics.FromImage(reel); // every picture becomes one line of this one
                var camera = Task.Run(() => { while (run) { using var b = Grab(strip); if (seen < reel.Height) roll.DrawImageUnscaled(b, 0, seen); seen++; int gl = -1, cl = -1, gr = -1, cr = -1; for (int x = 0; x < b.Width; x++) { var p = b.GetPixel(x, 0); if (p.G > 250 && p.R < 6 && p.B < 6) { if (gl < 0) gl = x; gr = x; } else if (p.R > 250 && p.B > 250 && p.G < 6) { if (cl < 0) cl = x; cr = x; } } if (gl < 0 || cl < 0) blank++; else film.Add((gl, cl, gr, cr)); } });
                var clock = Stopwatch.StartNew(); int steps = 0; var spent = new List<double>(); while (clock.Elapsed.TotalSeconds < 3) { var one = Stopwatch.StartNew(); step(clock.Elapsed.TotalSeconds); spent.Add(one.Elapsed.TotalMilliseconds); steps++; await Dispatcher.Yield(DispatcherPriority.Background); await Task.Run(DwmFlush); }
                run = false; await camera; reel.Save(Out("reel-" + what.Replace(' ', '-') + ".png")); int stillL = 3, stillR = -5; // where the lines are when nothing moves: content edge, then glass line
                var left = film.Select(f => Math.Abs(f.gl - f.cl - stillL)).ToList(); int cut = film.RemoveAll(f => f.cr < f.cl + 100); var right = film.Select(f => Math.Abs(f.gr - f.cr + 3)).ToList(); lines.Add($"{what}: the right edge of the content was cut off for a moment in {cut} pictures"); int places = film.Select(f => f.cl * 10000 + f.cr).Distinct().Count(); _ = stillR;
                lines.Add($"{what}: {steps} steps, {seen} pictures at {places} different places, {blank} without lines; left edge apart in {left.Count(d => d > 0)} (most {left.DefaultIfEmpty().Max()} px), right edge apart in {right.Count(d => d > 0)} (most {right.DefaultIfEmpty().Max()} px, on average {right.DefaultIfEmpty().Average():0.0}); each step took {spent.Average():0.0} ms, the slowest {spent.Max():0.0}; repaired {w.Window.Repaired}");
                Check(places > 15 && left.Count(d => d > 0) <= allowed * seen && right.Count(d => d > 0) <= allowed * seen && cut <= 3 * allowed * seen, what + ": glass and content stay together");
            }
            await Film("dragging", t => w.Window.Place(x0 + (int)(200 + 200 * Math.Sin(t * 4)), y0 + (int)(20 * Math.Sin(t * 7)), 900, 600), 0);
            var busy = new System.Windows.Media.Animation.DoubleAnimation(.4, 1, TimeSpan.FromMilliseconds(180)) { AutoReverse = true, RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever }; ((UIElement)root.Child).BeginAnimation(UIElement.OpacityProperty, busy);
            await Film("dragging while the content is busy", t => w.Window.Place(x0 + (int)(200 + 200 * Math.Sin(t * 4)), y0 + (int)(20 * Math.Sin(t * 7)), 900, 600), 0); ((UIElement)root.Child).BeginAnimation(UIElement.OpacityProperty, null);
            w.Window.Sizing = true; await Film("resizing", t => w.Window.Place(x0, y0, 900 + (int)(300 * (1 - Math.Cos(t * 4)) / 2), 600), .05);
            await Film("resizing from the left", t => { int more = (int)(200 * (1 - Math.Cos(t * 4)) / 2); w.Window.Place(x0 + 200 - more, y0, 900 + more, 600); }, .05); w.Window.Sizing = false;
        }

        // A picture over something colourful.
        static async Task Look(FilesWindow w)
        {
            var scene = new Canvas { ClipToBounds = true, Background = new LinearGradientBrush(Color.FromRgb(24, 26, 74), Color.FromRgb(196, 72, 120), 35) };
            foreach (var (x, y, d, c) in new[] { (60, 40, 520, "#FF8A3D"), (820, -80, 560, "#5B5BFF"), (420, 420, 560, "#FF4F8B"), (980, 470, 460, "#28C7B7"), (-120, 480, 380, "#FFD166") }) { var e = new System.Windows.Shapes.Ellipse { Width = d, Height = d, Fill = new RadialGradientBrush((Color)ColorConverter.ConvertFromString(c), Colors.Transparent) }; Canvas.SetLeft(e, x); Canvas.SetTop(e, y); scene.Children.Add(e); }
            var back = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, Content = scene, ShowActivated = false, ShowInTaskbar = false, Topmost = true, Left = 260, Top = 60, Width = 1400, Height = 860 }; back.Show(); SetWindowPos(w.Window.Handle, (IntPtr)(-1), 0, 0, 0, 0, 0x13);
            w.Window.Place(440, 150, 1040, 680); w.List.SelectedIndex = 1; await Task.Delay(1500); using (var b = Grab(new RECT(260, 60, 1660, 920))) b.Save(Out("show.png")); back.Close();
        }

        // Win+Left and Win+Up, pressed for real.
        [DllImport("user32.dll")] static extern void keybd_event(byte key, byte scan, uint flags, IntPtr extra);
        static async Task Snap(FilesWindow w)
        {
            async Task Keys(params byte[] keys) { foreach (var k in keys) keybd_event(k, 0, 1, IntPtr.Zero); await Task.Delay(60); foreach (var k in keys.Reverse()) keybd_event(k, 0, 3, IntPtr.Zero); await Task.Delay(1100); }
            var d = Display.All().First(x => x.Primary).Bounds; SetWindowPos(w.Window.Handle, (IntPtr)(-2), 0, 0, 0, 0, 0x13); Native.SetForegroundWindow(w.Window.Handle); await Task.Delay(400); if (Native.GetForegroundWindow() != w.Window.Handle) { Check(false, "the window couldn't get the keyboard, so nothing was tried"); return; }
            await Keys(0x5B, 0x25); await Keys(0x1B); var a = w.Window.Area; lines.Add($"      after Win+Left: {a.Left},{a.Top} to {a.Right},{a.Bottom} on a screen of {d.Width} x {d.Height}"); using (var b = Grab(d)) b.Save(Out("shot-snap.png")); Check(Math.Abs(a.Left) <= 8 && Math.Abs(a.Width - d.Width / 2) <= 16 && a.Height > d.Height * .8, "Win+Left fills the left half");
            Native.SetForegroundWindow(w.Window.Handle); await Task.Delay(300); await Keys(0x5B, 0x26); await Keys(0x1B); a = w.Window.Area; lines.Add($"      after Win+Up: {a.Left},{a.Top} to {a.Right},{a.Bottom}, maximised {w.Window.Full}");
        }

        static async Task Speed(FilesWindow w, double cold)
        {
            lines.Add($"window and first folder ({w.Count:N0} items) on the screen {cold:0} ms after the start"); string folder = w.Folder, other = Path.GetDirectoryName(folder); var times = new List<double>();
            for (int i = 0; i < 4; i++) { var a = Wait(w); w.View.Go(other); await a; await Task.Delay(150); var clock = Stopwatch.StartNew(); a = Wait(w); w.View.Go(folder); await a; times.Add(clock.Elapsed.TotalMilliseconds); await Task.Delay(150); }
            lines.Add($"opening {w.Count:N0} items in an open window: {string.Join(", ", times.Select(t => t.ToString("0")))} ms"); Check(times.Skip(1).Max() < 400, "100,000 files in under 0.4 s");
            var view = FilesWindow.Find<ScrollViewer>(w.List); var gaps = new List<double>(); var c = Stopwatch.StartNew(); double was = 0, y = 0; EventHandler h = (_, _) => { double n = c.Elapsed.TotalMilliseconds; gaps.Add(n - was); was = n; view.ScrollToVerticalOffset(y += 23); }; CompositionTarget.Rendering += h; await Task.Delay(4000); CompositionTarget.Rendering -= h;
            gaps.RemoveRange(0, Math.Min(5, gaps.Count)); gaps.Sort(); double mid = gaps[gaps.Count / 2], late = gaps[(int)(gaps.Count * .99)]; lines.Add($"scrolling: {gaps.Count / 4.0:0} pictures a second, middle {mid:0.0} ms, slowest in a hundred {late:0.0} ms, slowest {gaps[^1]:0.0} ms"); Check(late < 34, "scrolling stays smooth");
            var p = Process.GetCurrentProcess(); p.Refresh(); lines.Add($"memory with the big folder: {p.PrivateMemorySize64 >> 20} MB");
            var b = Wait(w); w.View.Go(other); await b; await Task.Delay(300); await Thrift.Rest(); await Task.Delay(500); p.Refresh(); lines.Add($"memory after leaving it and resting: {p.PrivateMemorySize64 >> 20} MB private, {p.WorkingSet64 >> 20} MB in use"); var cpu = p.TotalProcessorTime; await Task.Delay(3000); p.Refresh(); lines.Add($"processor time in 3 idle seconds: {(p.TotalProcessorTime - cpu).TotalMilliseconds:0} ms"); Check((p.TotalProcessorTime - cpu).TotalMilliseconds < 60, "does nothing while nothing happens");
        }


        // Dragging from one side to the other, drawing a frame, and Windows' own menu, with the real pointer. In a folder of its own.
        [DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y); [DllImport("user32.dll")] static extern void mouse_event(uint what, int x, int y, uint data, IntPtr extra); [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        static async Task Hand(FilesWindow w)
        {
            string top = Path.Combine(w.Folder, "hand"), a = Path.Combine(top, "a"), c = Path.Combine(top, "b"); if (Directory.Exists(top)) Directory.Delete(top, true); foreach (var x in new[] { a, c, Path.Combine(c, "inner") }) Directory.CreateDirectory(x); foreach (var n in new[] { "one.txt", "two.txt", "three.txt" }) File.WriteAllText(Path.Combine(a, n), n); Native.GetCursorPos(out var home); Native.MayComeForward(); Native.SetForegroundWindow(w.Window.Handle); await Task.Delay(300);
            var go = Wait(w); w.View.Go(a); await go; var left = w.View; w.Split(); await Task.Delay(500); w.View.Go(c); await Until(() => w.View.Place == c && w.View.Count == 1); var right = w.View; await Task.Delay(300);
            // Off the window's own thread, as a hand is: while something is dragged, Windows keeps that thread to itself.
            Task Drag(int x0, int y0, int x1, int y1) => Task.Run(async () => { SetCursorPos(x0, y0); await Task.Delay(120); mouse_event(2, 0, 0, 0, IntPtr.Zero); await Task.Delay(80); for (int i = 1; i <= 14; i++) { SetCursorPos(x0 + (x1 - x0) * i / 14, y0 + (y1 - y0) * i / 14); mouse_event(1, 1, 0, 0, IntPtr.Zero); await Task.Delay(22); } await Task.Delay(150); mouse_event(4, 0, 0, 0, IntPtr.Zero); await Task.Delay(300); });
            RECT Row(FolderView v, string name) { var i = v.List.Items.Cast<FileItem>().First(f => f.Name == name); return v.Where(i).Value; } var r1 = Row(left, "one.txt"); var into = right.List.PointToScreen(new Point(right.List.ActualWidth / 2, right.List.ActualHeight - 60)); await Drag(r1.Left + 80, (r1.Top + r1.Bottom) / 2, (int)into.X, (int)into.Y); await Until(() => File.Exists(Path.Combine(c, "one.txt")), 2500); Check(File.Exists(Path.Combine(c, "one.txt")) && !File.Exists(Path.Combine(a, "one.txt")), "a file dragged to the other side moves there"); Check(Directory.GetFiles(a).Length == 2 && Directory.GetFiles(c).Length == 1, "that one and no other");
            left.List.UnselectAll(); await Task.Delay(700); foreach (var n in new[] { "three.txt", "two.txt" }) { var q = Row(left, n); SetCursorPos(q.Left + 80, (q.Top + q.Bottom) / 2); await Task.Delay(120); if (n == "two.txt") Native.ByHand((0x11, 0u)); mouse_event(2, 0, 0, 0, IntPtr.Zero); mouse_event(4, 0, 0, 0, IntPtr.Zero); await Task.Delay(150); if (n == "two.txt") Native.ByHand((0x11, 2u)); } Check(left.List.SelectedItems.Count == 2, "Ctrl+click adds a second one"); var q2 = Row(left, "three.txt"); await Task.Delay(700); await Drag(q2.Left + 80, (q2.Top + q2.Bottom) / 2, (int)into.X, (int)into.Y); await Until(() => Directory.GetFiles(c).Length == 3, 3000); Check(Directory.GetFiles(c).Length == 3 && Directory.GetFiles(a).Length == 0, "two chosen files are dragged together"); await Undo.Take(); await Until(() => Directory.GetFiles(a).Length == 2); await Task.Delay(700); await Task.Delay(500);
            var r2 = Row(left, "two.txt"); var ri = Row(right, "inner"); await Drag(r2.Left + 80, (r2.Top + r2.Bottom) / 2, ri.Left + 90, (ri.Top + ri.Bottom) / 2); await Until(() => File.Exists(Path.Combine(c, "inner", "two.txt"))); Check(File.Exists(Path.Combine(c, "inner", "two.txt")), "dropped on a folder, it goes into it"); await Undo.Take(); await Until(() => File.Exists(Path.Combine(a, "two.txt"))); Check(File.Exists(Path.Combine(a, "two.txt")), "Undo brings it back"); await Task.Delay(500);
            var p0 = left.List.PointToScreen(new Point(left.List.ActualWidth / 2, left.List.ActualHeight - 30)); var p1 = left.List.PointToScreen(new Point(60, 20)); await Drag((int)p0.X, (int)p0.Y, (int)p1.X, (int)p1.Y); Check(left.List.SelectedItems.Count == 2, $"a frame drawn around them chooses both ({left.List.SelectedItems.Count})");
            bool gone = false; ShellMenu.Show(w.Window.Handle, a, new[] { Path.Combine(a, "two.txt") }, r1.Left + 120, r1.Bottom, () => gone = true); IntPtr menu = IntPtr.Zero; await Until(() => (menu = FindWindow("#32768", null)) != IntPtr.Zero, 8000); await Task.Delay(500); Save(w, "windows-menu", 0); Check(menu != IntPtr.Zero && Native.IsWindowVisible(menu), "Windows' own menu opens"); Native.ByHand((0x1B, 0u), (0x1B, 2u)); await Until(() => gone, 4000); Check(gone, "and closes with Esc"); SetCursorPos(home.X, home.Y);
            // Closing a tab with its cross: the one behind it comes back, and it still opens folders.
            w.Split(); await Task.Delay(300); w.View.Go(a); await Until(() => w.Folder == a); w.NewTab(c, true); await Until(() => w.Folder == c); await Task.Delay(400); var cross = Named(Named((DependencyObject)w.Window.Source.RootVisual, "b"), "Close tab"); var pc = cross.PointToScreen(new Point(cross.ActualWidth / 2, cross.ActualHeight / 2)); SetCursorPos((int)pc.X, (int)pc.Y); await Task.Delay(200); mouse_event(2, 0, 0, 0, IntPtr.Zero); await Task.Delay(60); mouse_event(4, 0, 0, 0, IntPtr.Zero); await Task.Delay(400);
            Check(w.TabCount == 1 && w.Folder == a, "the cross closes the tab, and the other one is there: " + Path.GetFileName(w.Folder)); w.View.Go(c); await Until(() => w.List.Items.Count == Directory.GetFileSystemEntries(c).Length, 1500); Check(w.Folder == c && w.List.Items.Count > 0 && w.List.Items.Count == w.Count, $"and it opens folders ({w.List.Items.Count} of {w.Count})"); SetCursorPos(home.X, home.Y);
            go = Wait(w); w.View.Go(Path.GetDirectoryName(top)); await go; await Task.Delay(300); Directory.Delete(top, true);
        }

        // The picture for the README: sample files over the wallpaper, nothing of the user's own.
        static async Task ForReadme(FilesWindow w)
        {
            var d = Display.All().First(x => x.Primary); var sheet = SelfTest.Sheet(d.Bounds, d.Scale, w.Dark ? 0 : .25); OnTop(w.Window); w.Window.Place(400, 180, 1120, 700); w.List.SelectedItem = Item(w, "Lake at dawn.jpg"); await Task.Delay(1500); string tone = w.Dark ? "dark" : "light"; using (var b = Grab(new RECT(340, 130, 1580, 940))) b.Save(Out($"readme-files-{tone}.png")); w.View.Shapes(Files.Shape.Pictures); await Task.Delay(1200); using (var b = Grab(new RECT(340, 130, 1580, 940))) b.Save(Out($"readme-tiles-{tone}.png")); w.View.Shapes(Files.Shape.List); await Task.Delay(300); sheet.Close();
        }

        // Goes through a folder the way a person does.
        static async Task Ways(FilesWindow w)
        {
            string at = w.Folder; var items = w.List.Items.Cast<FileItem>().ToList(); int files = items.FindIndex(e => !e.IsFolder); Check(files > 0 && items.Skip(files).All(e => !e.IsFolder), "folders come first"); Check(items.FindIndex(e => e.Name == "file 2.txt") < items.FindIndex(e => e.Name == "file 10.txt"), "file 2 comes before file 10"); Check(items.All(e => !e.Name.Contains("hidden")), "hidden files stay hidden");
            w.FlipHidden(); await Until(() => Item(w, "hidden.txt") != null); Check(Item(w, "hidden.txt") != null, "and are shown on request"); w.FlipHidden(); await Until(() => Item(w, "hidden.txt") == null);
            w.List.SelectedItem = items[0]; var a = Wait(w); Press(w, Key.Enter); await a; Check(w.Folder == items[0].Path, "Enter opens a folder"); a = Wait(w); Press(w, Key.Back); await a; Check(w.Folder == at && (w.List.SelectedItem as FileItem)?.Name == items[0].Name, "Backspace goes back and marks where you were");
            w.View.Go(Path.Combine(at, "not there")); await Until(() => w.Note.Length > 0); Check(w.Count == 0 && w.Note.Contains("isn't there"), "a missing folder is explained: " + w.Note); a = Wait(w); w.View.Go(at); await a; a = Wait(w); w.View.Go(@"C:\System Volume Information"); await Until(() => w.Note.Contains("Windows")); Check(w.Count == 0 && w.Note.Contains("doesn't let you"), "a locked folder is explained: " + w.Note.Split('\n')[0]); a = Wait(w); w.View.Go(at); await a;
            for (int i = 0; i < 40; i++) w.View.Go(i % 2 == 0 ? items[0].Path : at); a = Wait(w); w.View.Go(at); await a; await Task.Delay(300); Check(w.Folder == at && w.Count == items.Count, "forty quick changes end in the right folder");
            bool free = false; try { using var s = new FileStream(Path.Combine(at, "file 1.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None); free = true; } catch (IOException) { } Check(free, "no file is kept open");
            // Somebody else changes the folder.
            await Task.Delay(500); w.List.SelectedItem = Item(w, "file 3.txt"); var kept = Item(w, "file 3.txt"); string fresh = Path.Combine(at, "brand new.txt"); File.WriteAllText(fresh, "x"); await Until(() => Item(w, "brand new.txt") != null, 3000); Check(Item(w, "brand new.txt") != null, "a new file appears by itself"); Check(w.List.SelectedItem == kept, "the selection stays"); File.Delete(fresh); await Until(() => Item(w, "brand new.txt") == null, 3000); Check(Item(w, "brand new.txt") == null, "and a deleted one goes");
            w.View.Narrow("file 1"); Check(w.List.Items.Count == 3, $"typing in the search field narrows the list ({w.List.Items.Count})"); w.View.Narrow(""); w.View.SortBy(Column.Size); await Until(() => w.List.Items.Cast<FileItem>().First(x => !x.IsFolder).Name == "Launch trailer.mp4"); Check(w.List.Items.Cast<FileItem>().First(x => !x.IsFolder).Name == "Launch trailer.mp4", "sorting by size puts the largest first"); w.View.SortBy(Column.Name); await Task.Delay(300);
            // Tabs and two sides.
            w.NewTab(items[1].Path, true); await Until(() => w.Folder == items[1].Path); Check(w.TabCount == 2 && w.Folder == items[1].Path, "a second tab"); w.Split(); await Task.Delay(500); var right = w.View; w.View.Go(items[2].Path); await Task.Delay(400); Check(w.Other(right)?.Place == items[1].Path && w.Folder == items[2].Path, "two sides go their own ways"); Press(w, Key.F6); Check(w.View != right, "F6 changes sides"); w.Split(); Check(w.Other(w.View) == null, "and back to one"); FilesApp.Open(new[] { at }, false, Path.Combine(at, "file 2.txt")); await Until(() => (w.List.SelectedItem as FileItem)?.Name == "file 2.txt"); Check(w.TabCount == 3 && (w.List.SelectedItem as FileItem)?.Name == "file 2.txt", "“show in folder” opens a tab and marks the file"); FilesApp.Open(new[] { at }, true); await Task.Delay(600); Check(FilesWindow.All.Count == 2, "a second window"); FilesWindow.All[1].Window.Close(); await Task.Delay(200);
            Check(FilesApp.Read("/select,\"C:\\Windows\\win.ini\"") == (@"C:\Windows", @"C:\Windows\win.ini") && FilesApp.Read("D:").place == "D:\\" && FilesApp.Read("::{x}").place == "?::{x}" && FilesApp.Read("shell:Windows").place.Equals(@"C:\Windows", StringComparison.OrdinalIgnoreCase) && FilesApp.Read("::{20D04FE0-3AEA-1069-A2D8-08002B30309D}").place == null && FilesApp.Read(@"C:\Windows\win.ini").select != null, "understands how Windows and other programs name a place");
            foreach (var (bytes, text) in new[] { (0L, "0 bytes"), (1L, "1 byte"), (1536L, "1.5 KB"), (1023L * 1024, "1.0 MB"), (5L << 30, "5.0 GB") }) Check(Files.Say.Size(bytes) == text, $"{bytes} is written “{Files.Say.Size(bytes)}”");
        }

        // What concerns the rest of Windows. The registry part uses a place of its own.
        static async Task Around(FilesWindow w)
        {
            Default.Root = @"Software\PillDockTest\Classes"; using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(Default.Root + @"\Folder\shell\explore\command")) k.SetValue("", "somebody else");
            Check(!Default.On, "folders don't open here at first"); Default.Set(true, @"C:\x\PillDock.exe"); string Of(string key) { using var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(Default.Root + "\\" + key); return k?.GetValue("") as string; } Check(Default.On && Of(@"Folder\shell\open\command") == "\"C:\\x\\PillDock.exe\" --files \"%1\"", "switched on: " + Of(@"Folder\shell\open\command")); Default.Set(false); Check(!Default.On && Of(@"Folder\shell\open\command") == null && Of(@"Folder\shell\explore\command") == "somebody else", "switched off, and somebody else's entry is back"); Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\PillDockTest"); Default.Root = @"Software\Classes";
            // Another program shows a file in its folder.
            string at = w.Folder; string told = null; foreach (bool other in new[] { false, true }) { told = null; string file = Path.Combine(at, "Roadmap.md"); bool asked = false; Reveal.Await(at, 6000, f => told = f, () => { var t = new System.Threading.Thread(() => { try { asked = Reveal.Play(file, other); } catch (Exception ex) { lines.Add("      " + ex.Message); } }); t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start(); }); await Until(() => (told ??= Default.On && w.List.SelectedItem is FileItem s && Names.Same(s.Path, file) ? s.Path : null) != null, 6000); w.List.UnselectAll(); Check(told != null && Names.Same(told, file), $"“show in folder” reaches us, {(other ? "the browsers' way" : "the usual way")}: {Path.GetFileName(told)} ({asked})"); await Task.Delay(700); }
            var a = Wait(w); w.View.Go(Bin.Place); await a; await Task.Delay(300); Check(w.View.InBin && w.Count == Bin.Read().Count, $"the Recycle Bin shows its {w.Count} things"); a = Wait(w); w.View.Go(at); await a;
            w.View.Shapes(Files.Shape.Space); await Until(() => w.List.Items.Cast<FileItem>().Where(x => x.IsFolder).All(x => x.Weighed >= 0)); await Task.Delay(400); var first = (FileItem)w.List.Items[0]; Check(w.List.Items.Cast<FileItem>().Any(x => x.Share == 1) && w.List.Items.Cast<FileItem>().First(x => !x.IsFolder).Name == "Launch trailer.mp4", "what takes the space, the largest first"); Save(w, "shot-space"); w.View.Shapes(Files.Shape.List); await Task.Delay(400); Check(w.View.By == Column.Name, "and back to the order before");
            foreach (var d in Places.Drives()) lines.Add($"      drive {d.path} {(d.loose ? "can be pulled out" : "is built in")}"); lines.Add($"      Windows says: {(Default.On ? "folders open in PillDock" : "folders open in File Explorer")}");
        }

        // The picture view: only what can be seen is made, and the arrow keys go by rows.
        static async Task Views(FilesWindow w)
        {
            w.View.Shapes(Files.Shape.Pictures); await Task.Delay(900); var panel = FilesWindow.Find<TilePanel>(w.List); int all = w.List.Items.Count; Check(panel != null && panel.Children.Count > 0, "pictures are laid out"); int made() => VisualTreeHelper.GetChildrenCount(panel); lines.Add($"      {all} things, {made()} made, {panel.Across} in a row"); w.List.SelectedIndex = 0; w.View.FocusItem((FileItem)w.List.Items[0]); w.View.Press(Key.Down, ModifierKeys.None); Check(w.List.SelectedIndex == Math.Min(all - 1, panel.Across), "Down goes one row down"); w.View.Press(Key.Right, ModifierKeys.None); Check(w.List.SelectedIndex == Math.Min(all - 1, panel.Across + 1), "Right goes one further");
            if (all > 1000) { var v = FilesWindow.Find<ScrollViewer>(w.List); w.List.ScrollIntoView(w.List.Items[all - 1]); await Task.Delay(500); Check(made() < 120, $"of {all:N0} only {made()} exist at the end of the list"); Check(v.VerticalOffset > v.ScrollableHeight - 5, "the end can be reached"); v.ScrollToTop(); await Task.Delay(300); } Save(w, "shot-pictures"); w.View.Shapes(Files.Shape.List); await Task.Delay(300);
        }

        // A look at one file of every kind. The files are made here.
        static async Task Looks(FilesWindow w)
        {
            string dir = Path.Combine(w.Folder, "look"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { dc.DrawRectangle(new LinearGradientBrush(Colors.Orange, Colors.Purple, 45), null, new Rect(0, 0, 1600, 1000)); dc.DrawEllipse(Brushes.White, null, new Point(800, 500), 200, 200); } var pic = new RenderTargetBitmap(1600, 1000, 96, 96, PixelFormats.Pbgra32); pic.Render(v); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(pic)); using (var f = File.Create(Path.Combine(dir, "1 picture.png"))) png.Save(f);
            File.WriteAllText(Path.Combine(dir, "2 text.md"), string.Join("\n", Enumerable.Range(1, 60).Select(i => $"Line {i}: grün, 日本, plain"))); File.WriteAllText(Path.Combine(dir, "3 code.cs"), "class A\n{\n    int b = 1;\n}\n"); var body = new StringBuilder("%PDF-1.4\n"); var at = new List<int>(); void Obj(string o) { at.Add(body.Length); body.Append($"{at.Count} 0 obj\n{o}\nendobj\n"); } string draw = "BT /F1 48 Tf 72 700 Td (PillDock reads PDF) Tj ET"; Obj("<</Type/Catalog/Pages 2 0 R>>"); Obj("<</Type/Pages/Kids[3 0 R 3 0 R 3 0 R]/Count 3>>"); Obj("<</Type/Page/Parent 2 0 R/MediaBox[0 0 612 792]/Contents 4 0 R/Resources<</Font<</F1 5 0 R>>>>>>"); Obj($"<</Length {draw.Length}>>stream\n{draw}\nendstream"); Obj("<</Type/Font/Subtype/Type1/BaseFont/Helvetica>>"); int x = body.Length; body.Append($"xref\n0 {at.Count + 1}\n0000000000 65535 f \n" + string.Concat(at.Select(a => a.ToString("0000000000") + " 00000 n \n")) + $"trailer<</Size {at.Count + 1}/Root 1 0 R>>\nstartxref\n{x}\n%%EOF"); File.WriteAllText(Path.Combine(dir, "4 paper.pdf"), body.ToString(), Encoding.ASCII);
            using (var o = new BinaryWriter(File.Create(Path.Combine(dir, "5 sound.wav")))) { int n = 44100 * 2; o.Write("RIFF"u8); o.Write(36 + n * 2); o.Write("WAVEfmt "u8); o.Write(16); o.Write((short)1); o.Write((short)1); o.Write(44100); o.Write(88200); o.Write((short)2); o.Write((short)16); o.Write("data"u8); o.Write(n * 2); for (int i = 0; i < n; i++) o.Write((short)(Math.Sin(i * .06) * 3000)); }
            var film = new Windows.Media.Editing.MediaComposition(); film.Clips.Add(Windows.Media.Editing.MediaClip.CreateFromColor(Windows.UI.Color.FromArgb(255, 230, 40, 40), TimeSpan.FromSeconds(4))); var folder = await Windows.Storage.StorageFolder.GetFolderFromPathAsync(dir); await film.RenderToFileAsync(await folder.CreateFileAsync("6 film.mp4")); System.IO.Compression.ZipFile.CreateFromDirectory(Path.Combine(w.Folder, "Website"), Path.Combine(dir, "7 pack.zip")); File.WriteAllBytes(Path.Combine(dir, "8 unknown.xyz"), new byte[] { 0, 1, 2, 0 }); Directory.CreateDirectory(Path.Combine(dir, "a folder"));
            var arrived = Wait(w); w.View.Go(dir); await arrived; var want = new Dictionary<string, string> { ["a folder"] = "card", ["1 picture.png"] = "picture", ["2 text.md"] = "text", ["3 code.cs"] = "text", ["4 paper.pdf"] = "pdf", ["5 sound.wav"] = "sound", ["6 film.mp4"] = "film", ["7 pack.zip"] = "archive", ["8 unknown.xyz"] = "card" };
            w.List.SelectedItem = Item(w, "a folder"); var clock = Stopwatch.StartNew(); w.Look(w.View); await Until(() => w.Peek?.Inside != null); lines.Add($"      the first look opens in {clock.ElapsedMilliseconds} ms"); OnTop(w.Peek.Window); await Task.Delay(500);
            foreach (var (name, kind) in want) { if (name != "a folder") { var done = new TaskCompletionSource(); void Done() => done.TrySetResult(); w.Peek.Loaded += Done; clock.Restart(); Press(((Grid)w.Peek.Window.Source.RootVisual).Children[0], Key.Down); await Task.WhenAny(done.Task, Task.Delay(9000)); w.Peek.Loaded -= Done; } long ms = clock.ElapsedMilliseconds; await Task.Delay(kind is "film" or "pdf" ? 1100 : 450); Check(w.Peek.Item?.Name == name && w.Peek.Kind == kind, $"{name} is shown as {w.Peek.Kind} ({ms} ms)"); Save(w.Peek.Window, "look-" + name.Split(' ')[^1].Replace('.', '-'), 12);
                if (kind == "film") { using var b = Grab(w.Peek.Window.Area); var c = b.GetPixel(b.Width / 2, b.Height / 2); Check(c.R > 170 && c.G < 90, $"the film can be seen ({c.R} {c.G} {c.B})"); var t = w.Peek.Player.PlaybackSession.Position; await Task.Delay(500); Check(w.Peek.Player.PlaybackSession.Position > t, "and plays"); } }
            Press(((Grid)w.Peek.Window.Source.RootVisual).Children[0], Key.Space); await Task.Delay(700); Check(!w.Peek.Open, "Space closes it"); bool freed = true; foreach (var f in Directory.GetFiles(dir)) try { using var s = new FileStream(f, FileMode.Open, FileAccess.ReadWrite, FileShare.None); } catch (IOException) { freed = false; lines.Add("      still open: " + Path.GetFileName(f)); } Check(freed, "every file is let go again"); arrived = Wait(w); w.View.Go(Path.GetDirectoryName(dir)); await arrived; await Task.Delay(300); Directory.Delete(dir, true);
        }
    }
}
