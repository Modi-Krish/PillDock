using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Glass;

namespace PillDock.Overlays
{
    // How the PC is doing, what can go, and what starts with Windows. It only reads and measures while it is open and in sight.
    sealed class CareWindow : IDisposable
    {
        static CareWindow open; public static CareWindow Open => open; public static int? Score { get; private set; }
        public static void Show(Settings s, string page = "home") { if (open == null) { open = new CareWindow(s); open.window.Show(); } else { if (Native.IsIconic(open.window.Handle)) Native.ShowWindowAsync(open.window.Handle, 9); Native.SetForegroundWindow(open.window.Handle); } open.Go(page); }

        readonly GlassWindow window; readonly Border root; readonly Grid stage = new Grid(); readonly Dictionary<string, (Button button, FrameworkElement page)> pages = new Dictionary<string, (Button, FrameworkElement)>(); readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        readonly Meter meter = new Meter(); readonly Facts facts = new Facts(); readonly CancellationTokenSource gone = new CancellationTokenSource(); bool reading, shut; int seen; double tight; string at;
        // For the self-test.
        public GlassWindow Window => window; public string At => at; public IReadOnlyList<Finding> Findings { get; private set; } = Array.Empty<Finding>(); public List<Heap> Heaps { get; private set; } = new List<Heap>(); public Dictionary<string, ToggleButton> Picks { get; } = new Dictionary<string, ToggleButton>(); public Button CleanNow => clean; public Dictionary<string, ToggleButton> Starts { get; } = new Dictionary<string, ToggleButton>(); public List<(Box box, Button back, Button drop)> Boxes { get; } = new List<(Box, Button, Button)>(); public string Total => total.Text; public string Said => said.Text; public Reading Last { get; private set; }

        CareWindow(Settings settings)
        {
            bool dark = settings.Theme == GlassTheme.Adaptive ? !FilesWindow.LightApps() : settings.Theme == GlassTheme.Dark; var look = new GlassLook { Transparency = settings.Transparency * .6, Blur = Math.Max(settings.Blur, 60), Shadow = settings.Shadow, Border = settings.Border, Dark = dark };
            root = new Border { Background = Barely(), CornerRadius = new CornerRadius(22), UseLayoutRounding = true }; FilesWindow.Dress(root, dark); window = new GlassWindow("PC care", root, look) { Smallest = new Size(760, 480) };
            Button Round(string glyph, string name, Action click) { var b = Parts.Button("Round", glyph, name, click); b.FontSize = 13; b.ToolTip = name; b.Focusable = false; b.Margin = new Thickness(1, 0, 1, 0); return b; }
            var full = Round("\uE922", "Maximise", () => window.ToggleFull()); window.StateChanged += () => { full.Content = window.Full ? "\uE923" : "\uE922"; full.ToolTip = window.Full ? "Restore" : "Maximise"; };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 10, 0) }; buttons.Children.Add(Round("\uE921", "Minimise", () => window.Minimise())); buttons.Children.Add(full); buttons.Children.Add(Round("\uE8BB", "Close", () => window.Close()));
            var name = Parts.Text("PC care", 15, true); name.Margin = new Thickness(24, 0, 0, 0); var bar = GlassWindow.Drags(new DockPanel { Height = 54, Background = Barely() }); DockPanel.SetDock(buttons, Dock.Right); bar.Children.Add(buttons); bar.Children.Add(name);

            var side = new StackPanel { Margin = new Thickness(10, 2, 8, 10), Width = 178 };
            foreach (var (key, glyph, title, make) in new (string, string, string, Func<FrameworkElement>)[] { ("home", "\uE9D9", "Overview", Home), ("clean", "\uE74D", "Clean up", CleanUp), ("start", "\uE768", "Starts with Windows", Starting) })
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(new Border { Width = 26, Child = Parts.Symbol(glyph, 15) }); var t = Parts.Text(title, 13); t.Margin = new Thickness(8, 0, 0, 1); row.Children.Add(t);
                var b = Parts.Button("Row", row, title, () => Go(key)); b.Height = 38; b.Padding = new Thickness(8, 0, 8, 0); b.Margin = new Thickness(0, 0, 0, 2); side.Children.Add(b); var page = make(); page.Visibility = Visibility.Collapsed; stage.Children.Add(page); pages[key] = (b, page);
            }
            var body = new DockPanel(); DockPanel.SetDock(side, Dock.Left); body.Children.Add(side); body.Children.Add(stage); var whole = new DockPanel(); DockPanel.SetDock(bar, Dock.Top); whole.Children.Add(bar); whole.Children.Add(body); root.Child = whole; stage.Margin = new Thickness(4, 0, 0, 0);
            root.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; window.Close(); } };

            var d = Display.All().First(x => x.Primary); int w = (int)Math.Min(1010 * window.Scale, d.Bounds.Width * .9), h = (int)Math.Min(680 * window.Scale, d.Bounds.Height * .8); window.Place(d.Bounds.Left + (d.Bounds.Width - w) / 2, d.Bounds.Top + (d.Bounds.Height - h) / 2 - (int)(10 * window.Scale), w, h);
            window.Closed += Dispose; tick.Tick += (s, e) => Look(); tick.Start(); Look(); Learn(); FillStarts();
        }
        static Brush Barely() => new SolidColorBrush(Color.FromArgb(1, 128, 128, 128));

        public void Go(string page)
        {
            if (at == page || !pages.ContainsKey(page)) return; at = page; foreach (var (key, (b, p)) in pages) { p.Visibility = key == page ? Visibility.Visible : Visibility.Collapsed; b.SetResourceReference(Control.BackgroundProperty, key == page ? "Tile" : "Clear"); if (key != page) b.Background = Brushes.Transparent; }
            var e = pages[page].page; var slide = new TranslateTransform(); e.RenderTransform = slide; var time = TimeSpan.FromMilliseconds(240 / Motion.Speed); slide.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(12, 0, time) { EasingFunction = new CubicEase() }); e.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, time)); if (page == "clean") FillBoxes();
        }

        // ---- building blocks

        static Border Tile(UIElement child, double pad = 18) => new Border { CornerRadius = new CornerRadius(22), Padding = new Thickness(pad), Margin = new Thickness(5), Child = child }.Colour(Border.BackgroundProperty, "Tile");
        static ScrollViewer Scroll(UIElement child) => new ScrollViewer { Content = child, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false, Padding = new Thickness(0, 0, 8, 10) };
        static TextBlock Quiet(string s, double size = 12) { var t = Parts.Text(s, size, false, "Quiet"); t.TextWrapping = TextWrapping.Wrap; return t; }
        static Button Do(string text, Action click, bool main = false) { var b = Parts.Button(main ? "Main" : "Text", text, text, click); b.Padding = new Thickness(14, 7, 14, 8); b.VerticalAlignment = VerticalAlignment.Center; return b; }
        static DockPanel Ends(UIElement left, UIElement right) { var d = new DockPanel(); DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); d.Children.Add(left); return d; }

        // ---- overview

        Ring ring; TextBlock score, word; StackPanel notes, drives; TextBlock cpu, mem, memOf, gpu, gpuName, net, disk, health; Curve cpuLine, memLine, gpuLine, netLine;
        FrameworkElement Home()
        {
            ring = new Ring { Width = 138, Height = 138, Thick = 12 }; score = Parts.Text("", 40, true); score.HorizontalAlignment = HorizontalAlignment.Center; score.Margin = new Thickness(0, 0, 0, 4); var middle = new Grid { Margin = new Thickness(6, 4, 24, 4) }; middle.Children.Add(ring); middle.Children.Add(score);
            word = Parts.Text("Having a look…", 21, true); notes = new StackPanel { Margin = new Thickness(0, 8, 0, 0) }; var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; words.Children.Add(word); words.Children.Add(notes); var top = new DockPanel(); DockPanel.SetDock(middle, Dock.Left); top.Children.Add(middle); top.Children.Add(words);
            (Border, TextBlock, TextBlock, Curve) Live(string glyph, string title, string below) { var big = Parts.Text("0%", 27, true); var name = Quiet(below); name.TextWrapping = TextWrapping.NoWrap; var line = new Curve { Height = 46, Margin = new Thickness(0, 10, 0, 0) }; var p = new StackPanel(); p.Children.Add(Ends(Parts.Text(title, 12.5, true), Parts.Symbol(glyph, 15, "Quiet"))); p.Children.Add(big); p.Children.Add(name); p.Children.Add(line); return (Tile(p), big, name, line); }
            var row = new UniformGrid { Columns = 3 }; Border a, b, c; TextBlock cpuName; (a, cpu, cpuName, cpuLine) = Live("\uE950", "Processor", Meter.Processor); (b, mem, memOf, memLine) = Live("\uE964", "Memory", " "); (c, gpu, gpuName, gpuLine) = Live("\uE7F4", "Graphics", " "); foreach (var x in new[] { a, b, c }) row.Children.Add(x);
            drives = new StackPanel(); var space = new StackPanel(); space.Children.Add(Ends(Parts.Text("Drives", 12.5, true), Parts.Symbol("\uEDA2", 15, "Quiet"))); space.Children.Add(drives); disk = Quiet(" "); disk.Margin = new Thickness(0, 10, 0, 0); space.Children.Add(disk);
            Border n; TextBlock netName; (n, net, netName, netLine) = Live("\uE774", "Network", "Down, and up in grey"); net.FontSize = 19; net.Margin = new Thickness(0, 5, 0, 3); netLine.Top = 0; health = Quiet(" ", 12.5); health.LineHeight = 21; var about = new StackPanel(); about.Children.Add(Ends(Parts.Text("This PC", 12.5, true), Parts.Symbol("\uE977", 15, "Quiet"))); about.Children.Add(health); health.Margin = new Thickness(0, 8, 0, 0);
            var second = new UniformGrid { Columns = 3 }; foreach (var x in new[] { Tile(space), n, Tile(about) }) second.Children.Add(x); var all = new StackPanel(); all.Children.Add(Tile(top)); all.Children.Add(row); all.Children.Add(second); return Scroll(all);
        }

        // Once a second, and only while somebody can see it.
        async void Look()
        {
            if (reading || shut || Native.IsIconic(window.Handle) || at is not (null or "home")) return; reading = true; Reading r; try { r = await Task.Run(meter.Read); } catch (Exception ex) { Log.Error("meter", ex); reading = false; return; } reading = false; if (shut) return; Last = r; seen++;
            cpu.Text = $"{r.Cpu:P0}"; cpuLine.Add(r.Cpu); mem.Text = $"{r.Memory:P0}"; memOf.Text = $"{Meter.Size(r.MemoryUsed)} of {Meter.Size(r.MemoryAll)}"; memLine.Add(r.Memory); var g = r.Cards.OrderByDescending(c => c.Busy).ThenByDescending(c => c.Memory).FirstOrDefault(); gpu.Text = g == null ? "–" : $"{g.Busy:P0}"; gpuName.Text = g?.Name ?? "No counter for it here"; gpuLine.Add(g?.Busy ?? 0);
            net.Text = r.Network == null ? "Offline" : $"{Meter.Size(r.Down)}/s"; netLine.Add(r.Down, r.Up); disk.Text = r.DiskBusy >= 0 ? $"Busy {r.DiskBusy:P0} of the time" : ""; tight = seen == 1 ? r.Memory : tight * .8 + r.Memory * .2; if (seen == 5) { facts.Memory = tight; Judge(); }
        }

        // What takes longer to find out: how full the drives are, what the disks say, and how much could be cleaned up.
        async void Learn()
        {
            try
            {
                var stop = gone.Token; facts.Drives = await Task.Run(Meter.Drives); facts.Up = TimeSpan.FromMilliseconds(Environment.TickCount64); facts.Restart = await Task.Run(Doctor.WaitsForRestart); facts.Wear = await Task.Run(Meter.Wear); if (shut) return; Judge(); FillDrives(); FillAbout();
                facts.Disks = await Task.Run(Meter.Disks); if (shut) return; Judge(); FillAbout(); await Weigh(); if (!shut) Judge();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("care", ex); }
        }

        void Judge()
        {
            var (n, how, all) = Doctor.Judge(facts); Score = n; Findings = all; score.Text = n.ToString(); ring.Tint = n >= 75 ? null : n >= 55 ? Color.FromRgb(255, 176, 74) : Color.FromRgb(255, 105, 92); ring.Value = n / 100.0; ring.InvalidateVisual(); word.Text = how; notes.Children.Clear();
            if (all.Count == 0) notes.Children.Add(Quiet(facts.Junk == null ? "Nothing to complain about so far. Still looking for things to clean up." : "There is nothing to do.", 13));
            foreach (var f in all.Take(4))
            {
                var text = new StackPanel(); text.Children.Add(Parts.Text(f.Title, 13)); text.Children.Add(Quiet(f.Detail)); string fix = f.Fix switch { Remedy.CleanUp => "Clean up", Remedy.Launches => "Choose", Remedy.Space => "What takes the space", Remedy.Restart => "Windows Update", Remedy.Disk => "Disks", Remedy.Memory => "Task Manager", _ => null };
                var row = fix == null ? new DockPanel() : Ends(text, Do(fix, () => Fix(f.Fix))); if (fix == null) row.Children.Add(text); row.Margin = new Thickness(0, 3, 0, 5); notes.Children.Add(row);
            }
        }
        void Fix(Remedy r) { switch (r) { case Remedy.CleanUp: Go("clean"); break; case Remedy.Launches: Go("start"); break; case Remedy.Space: Files.FilesApp.Launch(facts.Drives.OrderByDescending(d => d.Full).First().Root); break; case Remedy.Restart: Parts.Open("ms-settings:windowsupdate"); break; case Remedy.Disk: Parts.Open("ms-settings:disksandvolumes"); break; case Remedy.Memory: Parts.Open("taskmgr"); break; } }
        void FillDrives()
        {
            drives.Children.Clear(); foreach (var d in facts.Drives.Take(4)) { var f = new Fill { Margin = new Thickness(0, 5, 0, 0) }; f.Report(d.Full, d.Full > .88); var p = new StackPanel { Margin = new Thickness(0, 10, 0, 0) }; p.Children.Add(Ends(Parts.Text($"{d.Name} ({d.Root.TrimEnd('\\')})", 12.5), Quiet($"{Meter.Size(d.Free)} free"))); p.Children.Add(f); drives.Children.Add(p); }
        }
        void FillAbout()
        {
            var up = facts.Up ?? default; var l = new List<string> { $"On for {(up.TotalDays >= 1 ? $"{(int)up.TotalDays} d " : "")}{up.Hours} h {up.Minutes} min" }; if (facts.Wear is double w) l.Add($"Battery holds {w:P0} of its first charge"); foreach (var (n, h) in facts.Disks ?? new List<(string, string)>()) l.Add($"{(n.Length > 22 ? n[..21] + "…" : n)}: {h.ToLowerInvariant()}"); if (facts.Restart == true) l.Add("Waits for a restart"); health.Text = string.Join("\n", l);
        }

        // ---- clean up

        TextBlock total, said; Button clean; StackPanel heaps, boxes; Fill going; bool working, sure;
        FrameworkElement CleanUp()
        {
            total = Parts.Text("Looking…", 27, true); said = Quiet("Caches go at once, because programs build them again. Everything else is kept for 30 days, and you can put it back.", 12.5); said.Margin = new Thickness(0, 3, 16, 0); going = new Fill { Margin = new Thickness(0, 12, 0, 0), Visibility = Visibility.Collapsed };
            clean = Do("Clean up", CleanIt, true); clean.IsEnabled = false; var text = new StackPanel(); text.Children.Add(total); text.Children.Add(said); var top = new StackPanel(); top.Children.Add(Ends(text, clean)); top.Children.Add(going); heaps = new StackPanel(); boxes = new StackPanel(); var all = new StackPanel(); all.Children.Add(Tile(top)); all.Children.Add(Tile(heaps, 10)); all.Children.Add(boxes); return Scroll(all);
        }
        async Task Weigh()
        {
            var all = Cleaner.All(); await Task.Run(() => { foreach (var h in all) Cleaner.Measure(h, gone.Token); }, gone.Token); if (shut) return; Heaps = all.Where(h => h.Size > 0).OrderByDescending(h => !h.Bin).ThenByDescending(h => h.Size).ToList(); facts.Junk = Heaps.Where(h => !h.Bin).Sum(h => h.Size);
            var chosen = Picks.Where(p => p.Value.IsChecked == true).Select(p => p.Key).ToHashSet(); bool first = Picks.Count == 0; Picks.Clear(); heaps.Children.Clear();
            foreach (var h in Heaps)
            {
                var pick = new ToggleButton { IsChecked = h.Busy ? false : first ? !h.Bin : chosen.Contains(h.Key), IsEnabled = !h.Busy, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 4, 0) }; pick.SetResourceReference(FrameworkElement.StyleProperty, "Switch"); AutomationProperties.SetName(pick, h.Name); pick.Click += (s, e) => Sum(); Picks[h.Key] = pick;
                var size = Parts.Text(Meter.Size(h.Size), 13, true); var right = new StackPanel { Orientation = Orientation.Horizontal }; right.Children.Add(size); right.Children.Add(pick); var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0) }; words.Children.Add(Parts.Text(h.Name, 13)); words.Children.Add(Quiet(h.Busy ? $"Close {h.Name} first, then this can go" : h.Detail));
                var left = new DockPanel(); var sign = new Border { Width = 36, Height = 36, CornerRadius = new CornerRadius(12), Child = Parts.Symbol(h.Glyph, 16) }.Colour(Border.BackgroundProperty, "Track"); DockPanel.SetDock(sign, Dock.Left); left.Children.Add(sign); left.Children.Add(words); var row = Ends(left, right); row.Margin = new Thickness(8, 7, 8, 7); heaps.Children.Add(row);
            }
            if (Heaps.Count == 0) { var none = Quiet("Nothing worth cleaning was found.", 13); none.Margin = new Thickness(8); heaps.Children.Add(none); } Sum();
        }
        List<Heap> Chosen() => Heaps.Where(h => Picks.TryGetValue(h.Key, out var p) && p.IsChecked == true && !h.Busy).ToList();
        void Sum() { if (working) return; sure = false; long all = Chosen().Sum(h => h.Size); total.Text = all > 0 ? $"{Meter.Size(all)} can go" : "Nothing chosen"; clean.Content = "Clean up"; clean.IsEnabled = all > 0; }
        async void CleanIt()
        {
            var now = Chosen(); if (now.Count == 0 || working) return; if (now.Any(h => h.Bin) && !sure) { sure = true; clean.Content = "Empty the bin too?"; return; } // the only thing here that can't be undone
            working = true; clean.IsEnabled = false; clean.Content = "Cleaning…"; long all = Math.Max(1, now.Sum(h => h.Size)), last = 0; going.Report(0); going.Visibility = Visibility.Visible;
            try
            {
                var (freed, kept, busy) = await Task.Run(() => Cleaner.Clean(now, n => { long t = Environment.TickCount64; if (t - Interlocked.Read(ref last) < 60) return; Interlocked.Exchange(ref last, t); root.Dispatcher.BeginInvoke(new Action(() => going.Report((double)n / all))); }, gone.Token)); if (shut) return;
                said.Text = $"{Meter.Size(freed)} are free again" + (kept > 0 ? $", and {Meter.Size(kept)} are kept until {DateTime.Now.AddDays(Cleaner.Days):d MMMM}" : "") + (busy > 0 ? $". {busy} file{(busy == 1 ? " was" : "s were")} in use and stayed" : "") + ".";
            }
            catch (Exception ex) { Log.Error("clean", ex); said.Text = "Something went wrong, and the rest was left as it is."; }
            working = false; going.Visibility = Visibility.Collapsed; if (shut) return; await Weigh(); FillBoxes(); facts.Drives = await Task.Run(Meter.Drives); if (shut) return; FillDrives(); Judge();
        }
        async void FillBoxes()
        {
            var all = await Task.Run(Cleaner.Boxes); if (shut) return; boxes.Children.Clear(); Boxes.Clear(); if (all.Count == 0) return; var list = new StackPanel(); var head = Parts.Text("Kept for you", 12.5, true); head.Margin = new Thickness(8, 4, 0, 4); list.Children.Add(head);
            foreach (var b in all)
            {
                var words = new StackPanel(); words.Children.Add(Parts.Text($"Cleaned on {b.Day:d MMMM, HH:mm}", 13)); words.Children.Add(Quiet($"{Meter.Size(b.Size)}, {b.Count} file{(b.Count == 1 ? "" : "s")}, until {b.Until:d MMMM}"));
                Button back = null, drop = null; back = Do("Put back", async () => { back.IsEnabled = drop.IsEnabled = false; var (n, left) = await Task.Run(() => Cleaner.Restore(b)); if (shut) return; said.Text = $"{n} file{(n == 1 ? " is" : "s are")} back where {(n == 1 ? "it was" : "they were")}" + (left > 0 ? $". {left} stayed here, because there is something newer in {(left == 1 ? "its" : "their")} place" : "") + "."; FillBoxes(); await Weigh(); });
                drop = Do("Delete now", async () => { if ((string)drop.Content != "Really delete?") { drop.Content = "Really delete?"; return; } back.IsEnabled = drop.IsEnabled = false; await Task.Run(() => Cleaner.Drop(b)); if (!shut) FillBoxes(); }); drop.Margin = new Thickness(6, 0, 0, 0);
                var two = new StackPanel { Orientation = Orientation.Horizontal }; two.Children.Add(back); two.Children.Add(drop); var row = Ends(words, two); row.Margin = new Thickness(8, 6, 8, 6); list.Children.Add(row); Boxes.Add((b, back, drop));
            }
            boxes.Children.Add(Tile(list, 10));
        }

        // ---- what starts with Windows

        StackPanel starts; TextBlock startsWord;
        FrameworkElement Starting()
        {
            startsWord = Parts.Text(" ", 19, true); var text = new StackPanel(); text.Children.Add(startsWord); var more = Quiet("Switched off, a program still works as before. It only waits until you open it.", 12.5); more.Margin = new Thickness(0, 3, 16, 0); text.Children.Add(more); starts = new StackPanel(); var all = new StackPanel(); all.Children.Add(Tile(Ends(text, Do("Store apps", () => Parts.Open("ms-settings:startupapps"))))); all.Children.Add(Tile(starts, 10)); return Scroll(all);
        }
        async void FillStarts()
        {
            List<Launch> all; try { all = await Task.Run(Launches.All); } catch (Exception ex) { Log.Error("launches", ex); return; } if (shut) return; starts.Children.Clear(); Starts.Clear(); void Count() { int n = all.Count(l => l.On); facts.Launches = n; startsWord.Text = n == 0 ? "Nothing starts with Windows" : n == 1 ? "One program starts with Windows" : $"{n} programs start with Windows"; Judge(); }
            foreach (var l in all)
            {
                var picture = new Image { Width = 30, Height = 30 }; RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality); if (l.Exe != null) Icons.Get(l.Exe, i => { if (i != null) picture.Source = i; }, 64); var words = new StackPanel { Margin = new Thickness(12, 0, 0, 0) }; words.Children.Add(Parts.Text(l.Name, 13)); words.Children.Add(Quiet(l.Mine ? l.Maker ?? "Only for you" : $"{(l.Maker == null ? "" : l.Maker.TrimEnd((char)46) + ". ")}For everybody on this PC: only an administrator can switch it"));
                var sw = new ToggleButton { IsChecked = l.On, IsEnabled = l.Mine, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(14, 0, 4, 0) }; sw.SetResourceReference(FrameworkElement.StyleProperty, "Switch"); AutomationProperties.SetName(sw, l.Name); sw.Click += (s, e) => { try { Launches.Set(l, sw.IsChecked == true); } catch (Exception ex) when (ex is UnauthorizedAccessException || ex is System.Security.SecurityException || ex is System.IO.IOException) { Log.Error("launch switch", ex); } sw.IsChecked = l.On; Count(); }; Starts[l.Entry] = sw;
                var left = new DockPanel(); var sign = new Border { Width = 36, Height = 36, Child = picture }; DockPanel.SetDock(sign, Dock.Left); left.Children.Add(sign); left.Children.Add(words); var row = Ends(left, sw); row.Margin = new Thickness(8, 6, 8, 6); starts.Children.Add(row);
            }
            if (all.Count == 0) { var none = Quiet("Nothing here.", 13); none.Margin = new Thickness(8); starts.Children.Add(none); } Count();
        }

        public void Dispose() { if (shut) return; shut = true; if (open == this) open = null; tick.Stop(); gone.Cancel(); Task.Run(() => { for (int i = 0; reading && i < 50; i++) Thread.Sleep(50); meter.Dispose(); }); window.Dispose(); }
    }
}
