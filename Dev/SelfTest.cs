using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // Drives the real running app with simulated pointer movement and records what happened.
    // Only runs when PILLDOCK_SELFTEST names an output folder.
    static class SelfTest
    {
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        static extern bool SystemParametersInfo(int action, int size, StringBuilder value, int flags);

        static string folder; static readonly StringBuilder report = new StringBuilder(); static int failed;
        static readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew();
        static void Check(string what, bool ok) { if (!ok) failed++; report.AppendLine($"{(ok ? "ok  " : "FAIL")} {what}"); Mark(what); }
        static void Mark(string what) => File.AppendAllText(Path.Combine(folder, "timeline.txt"), $"{(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalSeconds:0.00}s {what}\r\n");

        // Sheets of wallpaper behind the pills, so captures never contain the user's windows.
        public static Window Sheet(RECT r, double scale, double tone = 0)
        {
            var path = new StringBuilder(520); SystemParametersInfo(0x73, 520, path, 0);
            var w = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, Topmost = true, WindowStartupLocation = WindowStartupLocation.Manual, Left = r.Left, Top = r.Top, Width = r.Width, Height = r.Height };
            try { w.Background = new ImageBrush(new BitmapImage(new Uri(path.ToString()))) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Bottom }; } catch (Exception) { w.Background = Brushes.SteelBlue; }
            if (pattern) w.Background = new DrawingBrush(new GeometryDrawing(Brushes.White, null, new RectangleGeometry(new Rect(0, 0, 3, 6)))) { TileMode = TileMode.Tile, Viewport = new Rect(0, 0, 6, 6), ViewportUnits = BrushMappingMode.Absolute, Viewbox = new Rect(0, 0, 6, 6), ViewboxUnits = BrushMappingMode.Absolute };
            if (tone != 0) w.Content = new System.Windows.Controls.Border { Background = new SolidColorBrush(tone > 0 ? Color.FromArgb((byte)(255 * tone), 255, 255, 255) : Color.FromArgb((byte)(-255 * tone), 0, 0, 0)) };
            w.Show(); return w;
        }

        static void OnlyMine()
        {
            foreach (var n in new[] { "Search", "Start" }) { var h = Native.FindWindow("Windows.UI.Core.CoreWindow", n); if (h != IntPtr.Zero && !Native.Cloaked(h)) throw new InvalidOperationException("stopped: " + n + " is open, so nothing was captured"); }
        }
        static void Shot(string name, RECT r)
        {
            OnlyMine(); using var b = new System.Drawing.Bitmap(r.Width, r.Height); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(r.Left, r.Top, 0, 0, b.Size);
            b.Save(Path.Combine(folder, name + ".png")); Mark("shot " + name);
        }

        public static async void RunIfAsked(App app)
        {
            folder = Environment.GetEnvironmentVariable("PILLDOCK_SELFTEST");
            if (string.IsNullOrEmpty(folder)) return;
            try { await Run(app); } catch (Exception ex) { failed++; report.AppendLine("FAIL exception " + ex); }
            report.AppendLine(failed == 0 ? "ALL PASSED" : failed + " FAILED"); File.WriteAllText(Path.Combine(folder, "report.txt"), report.ToString());
            app.Shutdown();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, uint m, IntPtr w, IntPtr l);
        static void ClickAt(PillOverlay o, POINT p, uint down, uint up)
        {
            var at = (IntPtr)(((p.Y - o.Top) << 16) | ((p.X - o.Left) & 0xFFFF)); SendMessage(o.Handle, down, IntPtr.Zero, at); SendMessage(o.Handle, up, IntPtr.Zero, at);
        }

        static async Task Looks(App app, RECT low, RECT high, Action<int, int> to, int cx, int edge, int right)
        {
            var dock = app.Docks[0]; var status = app.Statuses[0];
            to(SpotX(app), 0); await Task.Delay(900); Shot("status", high); to(cx, edge); await Task.Delay(1000);
            var c = dock.TestCenters(); to(c[4].X, c[4].Y); await Task.Delay(500); Shot("dock", low);
            Check("fits the display", c[0].X > 0 && c[c.Count - 1].X < right); Check("centred", Math.Abs((c[0].X + c[c.Count - 1].X) / 2 - cx) <= 2);
        }

        static async Task Clicks(App app, RECT low, Action<int, int> to, int cx, int edge)
        {
            var dock = app.Docks[0]; var status = app.Statuses[0]; const uint L = 0x201, R = 0x204;
            OpenApp Calc() => app.Apps.Apps.FirstOrDefault(a => a.Aumid?.StartsWith("Microsoft.WindowsCalculator") == true);
            string Front() => Native.Text(Native.GetForegroundWindow());
            bool alreadyOpen = Calc() != null; var c = dock.TestCenters(); var calc = c[6];
            to(cx, edge); await Task.Delay(700); to(calc.X, calc.Y); await Task.Delay(250);
            if (!alreadyOpen)
            {
                ClickAt(dock, calc, L, 0x202); await Task.Delay(2500); Check("click launches a pinned app", Calc() != null); Check("its indicator turns active", Calc()?.Active == true);
                to(calc.X, calc.Y); ClickAt(dock, calc, L, 0x202); await Task.Delay(700); Check("click again minimizes it", Calc() != null && Native.IsIconic(Calc().Windows[0]));
                ClickAt(dock, calc, L, 0x202); await Task.Delay(700); Check("click again restores it", Calc()?.Active == true && !Native.IsIconic(Calc().Windows[0]));
                ClickAt(dock, calc, R, 0x205); await Task.Delay(500); Shot("menu", new RECT(low.Left + 400, low.Top - 200, low.Right - 400, low.Bottom)); Check("right-click opens the menu", MenuHost.Current?.IsOpen == true);
                MenuHost.Current.IsOpen = false; await Task.Delay(250); Check("closing the menu gives focus back", Front().Contains("Calc"));
                Calc()?.Windows.ForEach(AppTracker.Close); await Task.Delay(900); Check("closing the app clears its indicator", Calc() == null);
            }
            else report.AppendLine("skip Calculator is already open, so it was left alone");
            foreach (var (what, o, p, name) in new[] { ("Start", (PillOverlay)dock, c[0], "Start"), ("Search", dock, c[1], "Search") })
            {
                to(p.X, p.Y); ClickAt(o, p, L, 0x202); await Task.Delay(700); Check($"{what} opens", dock.Panel?.IsOpen == true && dock.Panel.Showing == name.ToLowerInvariant()); ClickAt(o, p, L, 0x202); await Task.Delay(500); Check($"{what} is closed again", !dock.Panel.IsOpen);
            }
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SystemParametersInfo(int action, int size, out RECT value, int flags);
        static int WorkBottom() { SystemParametersInfo(0x30, 0, out RECT r, 0); return r.Bottom; }

        // Every setting at both ends, every settings page, and every disruption Windows can cause.
        static async Task Stress(App app, RECT low, RECT high, Display d)
        {
            var s = app.Settings; app.ShowSettings(); await Task.Delay(900);
            Check("settings keep both pills visible", app.Docks[0].Hide.Shown && app.Statuses[0].Hide.Shown);
            var w = app.settingsWindow;
            Check("the settings window is in front", Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(w).Handle); if (failed > 0) return;
            for (int i = 0; i < 5; i++)
            {
                w.Nav.SelectedIndex = i; await Task.Delay(350);
                Native.GetWindowRect(new System.Windows.Interop.WindowInteropHelper(w).Handle, out var r); Shot("settings-" + i, new RECT(r.Left + 8, r.Top, r.Right - 8, r.Bottom - 8));
            }
            foreach (var (name, lo, hi) in new[] { ("DockHeight", 44.0, 104.0), ("IconSize", 20, 72), ("DockWidth", 0, 1800), ("DockMargin", 0, 60), ("StatusHeight", 28, 60), ("StatusTop", 0, 80), ("StatusRight", 0, 400), ("Transparency", 0, 100), ("Blur", 0, 100), ("Shadow", 0, 100), ("AnimationSpeed", 40, 250) })
            {
                var p = typeof(Settings).GetProperty(name); object was = p.GetValue(s);
                foreach (double v in new[] { lo, hi }) { p.SetValue(s, v); await Task.Delay(260); if (v == hi && (name == "DockHeight" || name == "DockWidth" || name == "StatusHeight")) { Shot("max-" + name, name[0] == 'D' ? low : high); } }
                p.SetValue(s, was); await Task.Delay(120);
            }
            foreach (var name in new[] { "Border", "Magnify", "ShowSearch", "AllDisplays", "StatusEnabled" }) { var p = typeof(Settings).GetProperty(name); bool was = (bool)p.GetValue(s); p.SetValue(s, !was); await Task.Delay(250); p.SetValue(s, was); await Task.Delay(150); }
            Check("every setting takes both extremes", app.Docks.Count == 1 && app.Statuses.Count == 1);

            int full = WorkBottom(); s.DockAutoHide = false; await Task.Delay(1200); int kept = WorkBottom(); Check($"an always-visible dock reserves its space ({full} to {kept})", kept < full - 40);
            s.DockAutoHide = true; Check("and gives it back", await Until(() => WorkBottom() == full));
            s.DockEnabled = false; Check("switching the dock off returns the Windows taskbar", await Until(() => !NativeTaskbar.TakenOver) && app.Docks.Count == 0);
            s.DockEnabled = true; await Task.Delay(300); Check("switching it on again takes over", await Until(() => NativeTaskbar.TakenOver) && app.Docks.Count == 1);

            foreach (var (what, msg, wp) in new[] { ("display change", 0x7Eu, 0), ("wake from sleep", 0x218u, 0x12), ("theme change", 0x31Au, 0), ("Explorer restart", Native.RegisterWindowMessage("TaskbarCreated"), 0) }) Native.PostMessage(app.Hub.Handle, msg, (IntPtr)wp, IntPtr.Zero);
            await Task.Delay(2000); GlassEngine.ResetDevice(); await Task.Delay(1100);
            Check("survives display change, wake, theme change, Explorer restart and GPU reset", app.Docks[0].OnScreen && app.Statuses[0].OnScreen && NativeTaskbar.TakenOver);
            Shot("after-disruptions", low); w.Close(); await Task.Delay(1500);
            Check("pills hide again once settings close", !app.Docks[0].Hide.Shown && !app.Statuses[0].Hide.Shown);
        }

        // How much fine detail shows through the upper rim. Blurred glass gives nearly none.
        static double RimDetail(App app, RECT low, Display d)
        {
            int cx = low.Left + low.Width / 2, y = low.Bottom - (int)Math.Round((app.Settings.DockMargin + app.Settings.DockHeight) * d.Scale) + (int)(4 * d.Scale);
            using var b = new System.Drawing.Bitmap(300, 2); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(cx - 150, y, 0, 0, b.Size);
            double sum = 0; for (int row = 0; row < 2; row++) for (int x = 1; x < 300; x++) sum += Math.Abs(b.GetPixel(x, row).G - b.GetPixel(x - 1, row).G);
            return sum / 598;
        }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out RECT r);

        // Rim refraction in every situation, then full screen, second launch, trimmed taskbar, saving and startup.
        static async Task Extras(App app, RECT low, Display d, Action<int, int> to, int cx, int cy, int edge)
        {
            var s = app.Settings; var rims = new List<string>(); bool clean = true;
            void Rim(string when) { double v = RimDetail(app, low, d); rims.Add($"{when} {v:0.00}{(app.Docks[0].OnScreen ? "" : " not shown")}{(Native.FullScreenOn(d) ? " full-screen app: " + Native.ClassOf(Native.GetForegroundWindow()) : "")}"); clean &= app.Docks[0].OnScreen && v < .6; }
            async Task Calm() { await Task.Delay(260); await Until(() => NativeTaskbar.Settled); await Task.Delay(200); }
            async Task Recreate() { to(cx, cy); s.DockEnabled = false; await Calm(); s.DockEnabled = true; await Calm(); }
            await Calm();
            to(cx, edge); await Task.Delay(780); Rim("first show");
            for (int i = 0; i < 2; i++) { await Recreate(); to(cx, edge); await Task.Delay(780); Rim("recreated"); }
            s.Shadow = 50; await Task.Delay(300); s.Shadow = 60; await Task.Delay(500); Rim("restyled");
            GlassEngine.ResetDevice(); await Task.Delay(1000); Rim("GPU reset");
            Check("the rim is filled every time: " + string.Join(", ", rims), clean);

            var at = app.Docks[0].TestCenters()[3]; bool alive = true;
            for (int i = 0; i < 4; i++) { to(at.X, at.Y); s.IconSize = 36 + i % 2; await Task.Delay(60); try { to(at.X + 60, at.Y); } catch (Exception) { alive = false; } }
            Check("changing settings while pointing at an icon is safe", alive);

            var full = new Window { WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Background = Brushes.Black, Left = d.Bounds.Left / d.Scale, Top = d.Bounds.Top / d.Scale, Width = d.Bounds.Width / d.Scale, Height = d.Bounds.Height / d.Scale };
            full.Show(); full.Activate(); await Task.Delay(500);
            if (!Native.FullScreenOn(d)) report.AppendLine("skip full-screen check: the test window did not come to the front");
            else
            {
                Check("an open dock leaves when an app goes full screen", !app.Docks[0].Hide.Shown);
                to(cx, cy); to(cx, edge); await Task.Delay(500); to(SpotX(app), d.Bounds.Top); await Task.Delay(500); Check("the edges stay quiet in full screen", !app.Docks[0].Hide.Shown && !app.Statuses[0].Hide.Shown);
            }
            full.Close(); to(cx, cy); await Task.Delay(300);

            using (var second = System.Diagnostics.Process.Start(Environment.ProcessPath, "--quiet")) { await Task.Delay(1500); Check("starting it twice opens settings and leaves one copy", app.settingsWindow != null && second.HasExited); }
            app.settingsWindow?.Close();

            var bar = Native.FindWindow("Shell_TrayWnd", null); s.DockEnabled = false; s.TrimTaskbar = true; await Task.Delay(1300); int trimmed = GetWindowRgnBox(bar, out _);
            s.TrimTaskbar = false; await Task.Delay(400); int plain = GetWindowRgnBox(bar, out _); s.DockEnabled = true; await Task.Delay(300);
            Native.GetWindowRect(bar, out var br);
            if (br.Top >= d.Bounds.Bottom - 4) report.AppendLine("skip trimming: the Windows taskbar is auto-hidden, so there is nothing to trim yet"); // it reports its buttons only while on screen
            else Check($"the Windows taskbar can be trimmed and put back (region {trimmed}, then {plain})", trimmed == 3 && plain == 0);

            await Calm();
            s.IconSize = 41; s.Theme = GlassTheme.Dark; await Task.Delay(800); var again = Settings.Load(); Check($"settings are saved and read back (icon {again.IconSize}, theme {again.Theme}, pins {again.Pins.Count} of {s.Pins.Count}, start pins {again.StartPins?.Count} of {s.StartPins?.Count})", again.IconSize == 41 && again.Theme == GlassTheme.Dark && again.Pins.Count == s.Pins.Count);
            s.Reset(); await Task.Delay(800); again = Settings.Load(); Check("reset restores the defaults and keeps pins", again.IconSize == 36 && again.Theme == GlassTheme.Adaptive && again.Pins.Count == s.Pins.Count);
            if (Startup.Enabled) report.AppendLine("skip start with Windows is already on");
            else { Startup.Enabled = true; bool on = Startup.Enabled; Startup.Enabled = false; Check("start with Windows switches on and off", on && !Startup.Enabled); }
        }

        // Hours of use in seconds: opens, hovers, labels and restyles, watching for anything that piles up.
        static async Task Soak(App app, Action<int, int> to, int cx, int cy, int edge)
        {
            var s = app.Settings; var me = System.Diagnostics.Process.GetCurrentProcess(); s.HideDelay = 100; s.RevealDelay = 1; s.AnimationSpeed = 250;
            for (int round = 0; round < 4; round++)
            {
                for (int i = 0; i < 12; i++)
                {
                    to(cx, edge); await Task.Delay(60); foreach (var p in app.Docks[0].TestCenters()) { to(p.X, p.Y); await Task.Delay(8); }
                    s.Shadow = 50 + i % 2; await Task.Delay(30); to(cx, cy); await Task.Delay(150);
                    if (i % 3 == 0)
                    {
                        var st = app.Statuses[0]; SystemInfo.Samples ??= new List<Notice> { new Notice { Id = 1, App = "Sample", Title = "Title", Body = "Body", Time = DateTimeOffset.Now } };
                        to(SpotX(app), 0); await Task.Delay(60); var c = st.TestCenters(); foreach (int part in new[] { 1, 0, 0 }) { to(c[part].X, c[part].Y); ClickAt(st, c[part], 0x201, 0x202); await Task.Delay(90); }
                        to(cx, cy); await Task.Delay(120);
                    }
                }
                GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Task.Delay(200); me.Refresh();
                report.AppendLine($"round {round + 1}: handles {me.HandleCount}, private {me.PrivateMemorySize64 / 1048576} MB, managed {GC.GetTotalMemory(false) / 1048576} MB");
            }
            s.Reset();
        }

        // Stills of the hover along the dock, then what the first moments and a quick sweep look like.
        static async Task Film(App app, RECT low, Display d, Action<int, int> to, int cx, int cy, int edge)
        {
            to(cx, edge); await Task.Delay(900); var c = app.Docks[0].TestCenters(); int n = c.Count, y = c[0].Y, k = (int)(130 * d.Scale);
            var area = new RECT(c[0].X - k, low.Bottom - (int)(190 * d.Scale), c[n - 1].X + k, low.Bottom);
            int i = 0; foreach (int x in new[] { c[0].X, c[n / 2].X, (c[n / 2].X + c[n / 2 + 1].X) / 2, c[n - 1].X, c[n - 1].X + (int)(app.Settings.IconSize * d.Scale * .45) }) { to(x, y); await Task.Delay(500); Shot($"still-{i++}", area); }
            to(cx, cy); await Task.Delay(400);
            var frames = new List<(string, System.Drawing.Bitmap)>(); var t = System.Diagnostics.Stopwatch.StartNew();
            void Grab(string kind) { OnlyMine(); var b = new System.Drawing.Bitmap(area.Width, area.Height); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(area.Left, area.Top, 0, 0, b.Size); frames.Add(($"{kind}-{frames.Count:00}-{t.ElapsedMilliseconds:0000}ms", b)); }
            to(c[2].X, y); t.Restart(); while (t.ElapsedMilliseconds < 330) { Grab("enter"); await Task.Delay(1); }
            t.Restart(); while (t.ElapsedMilliseconds < 480) { double f = Math.Min(1, t.ElapsedMilliseconds / 420.0); to((int)(c[2].X + (c[n - 1].X - c[2].X) * f), y); Grab("sweep"); await Task.Delay(1); }
            to(cx, cy); t.Restart(); while (t.ElapsedMilliseconds < 330) { Grab("leave"); await Task.Delay(1); }
            to(c[n - 2].X, y); t.Restart(); while (t.ElapsedMilliseconds < 200) { Grab("zreturn"); await Task.Delay(1); }
            foreach (var (name, b) in frames) { b.Save(Path.Combine(folder, name + ".png")); b.Dispose(); }
            Check("hover filmed", frames.Count > 20);
        }

        // Opens both panels from the pill and works every control, putting each one back afterwards.
        static async Task Panels(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var status = app.Statuses[0]; var info = app.Info; const uint L = 0x201, LU = 0x202; double tone = double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0;
            int mid = SpotX(app); var area = new RECT(mid - (int)(250 * d.Scale), b.Top, Math.Min(b.Right, mid + (int)(250 * d.Scale)), Math.Min(b.Bottom, b.Top + (int)(720 * d.Scale))); var sheet = Sheet(area, d.Scale, tone);
            if (Environment.GetEnvironmentVariable("PILLDOCK_TEST_TOAST") != null)
            {
                // Only the entry the test itself sent is looked at.
                async Task<Notice> Mine() => (await info.ReadNotices()).FirstOrDefault(n => n.Title == "PillDock test"); var mine = await Mine();
                Check($"a real notification is read ({mine?.App}, text {mine?.Body == "Sent by the self-test"}, logo {mine?.Logo != null})", mine != null && mine.Body == "Sent by the self-test");
                if (mine != null) { int all = (await info.ReadNotices()).Count(n => n.Title == "PillDock test"); info.Dismiss(mine.Id); await Task.Delay(700); Check("and dismissed in Windows", (await info.ReadNotices()).Count(n => n.Title == "PillDock test") == all - 1); }
                var left = await info.ReadNotices(); if (left.Count == 0 || left.Any(n => n.Title != "PillDock test")) report.AppendLine($"skip clear all: {left.Count} left, {left.Count(n => n.Title != "PillDock test")} not from this test");
                else
                {
                    to(SpotX(app), b.Top); await Task.Delay(900); var bell = status.TestCenters()[0]; to(bell.X, bell.Y); ClickAt(status, bell, L, LU); await Task.Delay(900); var real = (NoticePanel)status.Panel.Content; int seen = real.Count;
                    real.Clear.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(1200); Check($"Clear all removes {left.Count} real notifications from Windows", seen == left.Count && (await info.ReadNotices()).Count == 0 && real.Count == 0); status.Panel.Close(true); await Task.Delay(400);
                }
            }
            SystemInfo.Samples = new List<Notice>
            {
                new Notice { Id = 1, App = "Photos", Title = "Your memories are ready", Body = "Take a look back at last weekend.", Time = DateTimeOffset.Now.AddSeconds(-20) },
                new Notice { Id = 2, App = "Calendar", Title = "Design review", Body = "Starts in 15 minutes in the large meeting room. Bring the printed drafts and the new samples so everybody can compare them side by side.", Time = DateTimeOffset.Now.AddMinutes(-12) },
                new Notice { Id = 3, App = "Store", Title = "3 apps were updated", Time = DateTimeOffset.Now.AddDays(-1) },
            };
            var front = Native.GetForegroundWindow(); to(SpotX(app), b.Top); await Task.Delay(900); var c = status.TestCenters();
            void Tap(int part) { to(c[part].X, c[part].Y); ClickAt(status, c[part], L, LU); }
            Tap(1); await Task.Delay(60); Shot("opening", area); await Task.Delay(700); var panel = status.Panel; Shot("quick", area);
            Check("clicking Wi-Fi, volume or battery opens the glass quick panel", panel?.IsOpen == true && panel.Showing == "quick"); Check("the panel has the keyboard", Native.GetForegroundWindow() == panel.Handle);
            if (Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null) { Tap(0); await Task.Delay(700); Shot("notices", area); panel.Close(true); await Task.Delay(400); sheet.Close(); return; }
            var quick = (QuickPanel)panel.Content;
            void Press(System.Windows.Controls.Primitives.ButtonBase x) => x.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));

            if (Brightness.Read() is int light)
            {
                int other = light >= 20 ? light - 10 : light + 10; quick.Dimmer.Value = other; await Task.Delay(500); int? got = Brightness.Read(); quick.Dimmer.Value = light; await Task.Delay(500);
                Check($"brightness follows its slider ({light} to {got} to {Brightness.Read()})", got == other && Brightness.Read() == light);
            }
            if (info.Volume is int loud)
            {
                bool quiet = info.Muted; int other = loud > 1 ? loud - 1 : 1;
                quick.Loudness.Value = other; await Task.Delay(500); int? got = info.Volume; info.SetVolume(loud); await Task.Delay(200); info.SetMuted(quiet); await Task.Delay(400); Check($"volume follows its slider ({loud} to {got} to {info.Volume})", got == other && info.Volume == loud);
                Press(quick.Mute); await Task.Delay(450); bool flipped = info.Muted != quiet; Press(quick.Mute); await Task.Delay(450); if (info.Muted != quiet) info.SetMuted(quiet); Check("mute switches and switches back", flipped && info.Muted == quiet);
            }
            if (info.HasBluetooth)
            {
                bool was = info.BluetoothOn; Press(quick.Bluetooth.Main); for (int i = 0; i < 30 && info.BluetoothOn == was; i++) await Task.Delay(150); bool flipped = info.BluetoothOn != was; await Task.Delay(300); Shot("bluetooth", area);
                if (flipped) { Press(quick.Bluetooth.Main); for (int i = 0; i < 30 && info.BluetoothOn != was; i++) await Task.Delay(150); }
                Check($"Bluetooth switches and switches back (now {(info.BluetoothOn ? "on" : "off")})", flipped && info.BluetoothOn == was);
            }
            if (Environment.GetEnvironmentVariable("PILLDOCK_TEST_CAPTIONS") != null)
            {
                bool was = LiveCaptions.Running; Press(quick.Captions.Main); for (int i = 0; i < 30 && LiveCaptions.Running == was; i++) await Task.Delay(150); bool flipped = LiveCaptions.Running != was; await Task.Delay(900);
                if (flipped) { LiveCaptions.Toggle(); for (int i = 0; i < 30 && LiveCaptions.Running != was; i++) await Task.Delay(150); } Check("live captions start and stop", flipped && LiveCaptions.Running == was);
                if (!panel.IsOpen) { Tap(1); await Task.Delay(500); }
            }
            if (Native.GetForegroundWindow() == panel.Handle) { Native.Escape(); await Task.Delay(450); Check("Esc closes it", !panel.IsOpen); Tap(1); await Task.Delay(500); } else report.AppendLine("skip Esc: another window has the focus");
            to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 500); Check("the pill waits while its panel is open", status.Hide.Shown && panel.IsOpen);

            Tap(0); await Task.Delay(700); Shot("notices", area); Check("clicking the bell swaps to notifications", panel.IsOpen && panel.Showing == "notices" && panel.Content is NoticePanel n0 && n0.Count == 3);
            var notes = (NoticePanel)panel.Content; Press(notes.FirstDismiss); await Task.Delay(400); Check("one notification can be dismissed", notes.Count == 2);
            Press(notes.Clear); await Task.Delay(500); Check("all can be cleared", notes.Count == 0); Shot("empty", area);
            Tap(0); await Task.Delay(500); Check("clicking the bell again closes it and gives the focus back", !panel.IsOpen && panel.Showing == null && Native.GetForegroundWindow() != panel.Handle);

            Tap(2); await Task.Delay(500); bool open = panel.IsOpen; var elsewhere = new Window { Width = 200, Height = 80, Left = 40, Top = 40, ShowInTaskbar = false, WindowStyle = WindowStyle.None }; elsewhere.Show(); elsewhere.Activate(); await Task.Delay(450); Check("clicking another window closes it", open && !panel.IsOpen); elsewhere.Close();
            to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 700); Check("the pill hides again afterwards", !status.OnScreen);
            sheet.Close();
        }

        static async Task LaunchSoak(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var me = System.Diagnostics.Process.GetCurrentProcess(); await Catalog.Refresh(); LauncherPanel.Warm(app.Settings); await Task.Delay(2500); to(cx, d.Bounds.Bottom - 1); await Task.Delay(700); var dock = app.Docks[0]; var c = dock.TestCenters();
            for (int round = 0; round < 6; round++)
            {
                for (int i = 0; i < 6; i++) { to(c[0].X, c[0].Y); ClickAt(dock, c[0], 0x201, 0x202); await Task.Delay(260); ((LauncherPanel)dock.Panel.Content).Box.Text = "ca"; await Task.Delay(60); to(c[1].X, c[1].Y); ClickAt(dock, c[1], 0x201, 0x202); await Task.Delay(160); ClickAt(dock, c[1], 0x201, 0x202); await Task.Delay(260); }
                await Task.Delay(300); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Task.Delay(200); me.Refresh(); report.AppendLine($"round {round + 1}: handles {me.HandleCount}, private {me.PrivateMemorySize64 / 1048576} MB, managed {GC.GetTotalMemory(false) / 1048576} MB, open {dock.Panel.IsOpen}");
            }
            to(cx, cy);
        }
        static async Task PanelSoak(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var st = app.Statuses[0]; var me = System.Diagnostics.Process.GetCurrentProcess(); var none = new List<Notice> { new Notice { Id = 1, App = "Sample", Title = "Title", Body = "Body", Time = DateTimeOffset.Now } }; SystemInfo.Samples = none;
            to(SpotX(app), d.Bounds.Top); await Task.Delay(700); var c = st.TestCenters();
            for (int round = 0; round < 6; round++)
            {
                for (int i = 0; i < 8; i++) foreach (int part in new[] { 1, 0, 0 }) { to(c[part].X, c[part].Y); ClickAt(st, c[part], 0x201, 0x202); await Task.Delay(part == 1 ? 90 : 130); }
                await Task.Delay(300); GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); await Task.Delay(200); me.Refresh();
                report.AppendLine($"round {round + 1}: handles {me.HandleCount}, private {me.PrivateMemorySize64 / 1048576} MB, managed {GC.GetTotalMemory(false) / 1048576} MB, open {st.Panel?.IsOpen}");
            }
            to(cx, cy);
        }

        // Uses glass Start and Search the way a person would. Power options are shown but never pressed.
        static async Task Launchers(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var dock = app.Docks[0]; var s = app.Settings; const uint L = 0x201, LU = 0x202; double tone = double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0; bool looks = Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null;
            var area = new RECT(Math.Max(b.Left, cx - (int)(400 * d.Scale)), Math.Max(b.Top, b.Bottom - (int)(820 * d.Scale)), Math.Min(b.Right, cx + (int)(400 * d.Scale)), b.Bottom); var sheet = Sheet(area, d.Scale, tone);
            var t = System.Diagnostics.Stopwatch.StartNew(); await Catalog.Refresh(); long apps = t.ElapsedMilliseconds; LauncherPanel.Warm(s); for (int i = 0; i < 60 && s.StartPins == null; i++) await Task.Delay(150);
            if (!looks)
            {
                t.Restart(); int recent = (await Catalog.RecentFiles(6)).Count; long r1 = t.ElapsedMilliseconds; t.Restart(); int files = (await Catalog.FindFiles("a", 8)).Count; long f1 = t.ElapsedMilliseconds; t.Restart(); await Catalog.FindFiles("doc", 8);
                report.AppendLine($"data: {Catalog.Apps.Count} apps in {apps} ms, {s.StartPins?.Count} Start pins, {recent} recent files in {r1} ms, {files} indexed files in {f1} ms, next search {t.ElapsedMilliseconds} ms, picture {Account.Picture != null}, named {Account.Name != Environment.UserName}");
                Check("real apps, pins and files are found", Catalog.Apps.Count > 50 && s.StartPins?.Count > 10 && recent > 0 && files > 0);
            }
            Catalog.Samples = new[] { ("Trip plan", ".docx"), ("Budget 2027", ".xlsx"), ("Garden photo", ".png"), ("Calculus notes", ".pdf"), ("Reading list", ".txt"), ("Slides", ".pptx") }.Select((f, i) => new Entry { Kind = EntryKind.File, Id = @"C:\Samples\" + f.Item1 + f.Item2, Name = f.Item1, Detail = Catalog.When(DateTime.Now.AddHours(-7 * i)), LastUsed = DateTime.Now.AddHours(-7 * i) }).ToList();

            to(cx, b.Bottom - 1); await Task.Delay(800); var c = dock.TestCenters(); void Tap(int i) { to(c[i].X, c[i].Y); ClickAt(dock, c[i], L, LU); }
            Tap(0); await Task.Delay(70); Shot("start-opening", area); await Task.Delay(1300); var p = dock.Panel; Shot("start", area); LauncherPanel It() => (LauncherPanel)p.Content;
            Check("Start opens in glass above the dock", p?.IsOpen == true && p.Showing == "start" && p.Area.Bottom <= c[0].Y - 20 && p.Area.Top >= b.Top); bool keyboard = Native.GetForegroundWindow() == p.Handle && It().Box.IsKeyboardFocused; Check("you can type at once", keyboard);
            Check($"it lists the pins and every app ({It().Pins} and {It().Listed})", It().Pins > 10 && It().Listed == Catalog.Apps.Count);
            It().Scroll.ScrollToVerticalOffset(520); await Task.Delay(500); Shot("start-all", area);
            It().Box.Text = "calc"; await Task.Delay(500); Shot("results", area); Check("typing finds apps first, then files", It().Found[0].entry.Name == "Calculator" && It().Found.Any(f => f.entry.Kind == EntryKind.File) && It().Found.Any(f => f.entry.Kind == EntryKind.Web));
            if (looks) { It().Box.Clear(); Tap(1); await Task.Delay(1000); Shot("search", area); p.Close(true); await Task.Delay(400); sheet.Close(); return; }

            void Key(System.Windows.Input.Key k) { var src = PresentationSource.FromVisual(It()); It().Box.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, src, 0, k) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent }); }
            Key(System.Windows.Input.Key.Down); int one = It().Chosen; Key(System.Windows.Input.Key.Up); Check("the arrow keys move through results", one == 1 && It().Chosen == 0);
            foreach (var (typed, want) in new[] { ("wallpaper", "Background"), ("bluet", "Bluetooth & devices"), ("ms", null) }) { It().Box.Text = typed; await Task.Delay(60); if (want != null) Check($"\"{typed}\" finds the {want} page", It().Found.Any(f => f.entry.Name == want)); }

            var calc = Catalog.Apps.First(a => a.Name == "Calculator"); void Pick(string item) => It().MenuFor(calc).Items.OfType<System.Windows.Controls.MenuItem>().First(m => (string)m.Header == item).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
            It().Box.Clear(); await Task.Delay(300); int pins = s.Pins.Count, starts = s.StartPins.Count; bool had = s.StartPins.Contains(calc.Id), docked = s.Pins.Any(x => x.Aumid == calc.Id);
            if (docked) { calc = Catalog.Apps.First(a => a.Kind == EntryKind.App && s.Pins.All(x => x.Aumid != a.Id && x.Name != a.Name)); had = s.StartPins.Contains(calc.Id); docked = false; }
            if (!docked) { Pick("Pin to dock"); await Task.Delay(400); bool added = s.Pins.Count == pins + 1; Pick("Unpin from dock"); await Task.Delay(400); Check("apps can be pinned to the dock and unpinned", added && s.Pins.Count == pins && p.IsOpen); }
            Pick(had ? "Unpin from Start" : "Pin to Start"); await Task.Delay(300); int mid = s.StartPins.Count; Pick(had ? "Pin to Start" : "Unpin from Start"); await Task.Delay(300); Check("and to Start", mid == starts + (had ? -1 : 1) && s.StartPins.Count == starts);

            It().Power.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(400); Shot("power", area); Check("the power button lists its options", MenuHost.Current?.Items.OfType<System.Windows.Controls.MenuItem>().Count() == 5 && p.IsOpen); MenuHost.Current.IsOpen = false; await Task.Delay(200);
            Tap(1); await Task.Delay(1000); Shot("search", area); Check("Search swaps in", p.IsOpen && p.Showing == "search");
            if (Native.GetForegroundWindow() == p.Handle) { Native.Escape(); await Task.Delay(450); Check("Esc closes it", !p.IsOpen); } else { report.AppendLine("skip Esc: another window has the focus"); p.Close(false); await Task.Delay(300); }
            calc = Catalog.Apps.First(a => a.Name == "Calculator");
            if (!app.Apps.Apps.Any(a => a.Aumid == calc.Id))
            {
                Tap(1); await Task.Delay(500); It().Box.Text = "calculator"; await Task.Delay(100); It().Found[0].row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(2500); var open = app.Apps.Apps.FirstOrDefault(a => a.Aumid == calc.Id);
                Check("choosing a result opens the app and closes the panel", open != null && !p.IsOpen); open?.Windows.ForEach(AppTracker.Close); await Task.Delay(500);
            }
            to(cx, b.Bottom - 1); await Task.Delay(500); Tap(0); await Task.Delay(500); bool was = p.IsOpen; Tap(0); await Task.Delay(400); Check("clicking Start again closes it", was && !p.IsOpen);
            to(cx, cy); await Task.Delay((int)s.HideDelay + 700); Check("the dock hides again afterwards", !dock.OnScreen); sheet.Close();
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(uint f, int x, int y, uint d, IntPtr e);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte k, byte s, uint f, IntPtr e);

        // Real mouse clicks and key presses, to be sure Windows hands the keyboard over. Puts the pointer back afterwards.
        static async Task RealClicks(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            await Catalog.Refresh(); Native.GetCursorPos(out var home); var dock = app.Docks[0]; int typed = 0, closed = 0, back = 0; const int Times = 6;
            to(cx, d.Bounds.Bottom - 1); await Task.Delay(800); var c = dock.TestCenters();
            var mine = home; bool stop = false;
            async Task Click(POINT at)
            {
                Native.GetCursorPos(out var was); if (stop || Math.Abs(was.X - mine.X) + Math.Abs(was.Y - mine.Y) > 2) { stop = true; return; } // somebody is using the mouse
                to(at.X, at.Y); await Task.Delay(120); SetCursorPos(at.X, at.Y); await Task.Delay(60); Native.GetCursorPos(out mine); if (mine.X != at.X || mine.Y != at.Y) { stop = true; return; }
                mouse_event(2, 0, 0, 0, IntPtr.Zero); await Task.Delay(40); mouse_event(4, 0, 0, 0, IntPtr.Zero); }
            var calc = Catalog.Apps.First(a => a.Name == "Calculator"); bool had = app.Apps.Apps.Any(a => a.Aumid == calc.Id); if (had) { report.AppendLine("skip: Calculator is already open, so it was left alone"); return; }
            Parts.Open(calc.Open); await Task.Delay(2200); Native.GetCursorPos(out mine); home = mine;
            for (int i = 0; i < Times && !stop; i++)
            {
                var before = Native.GetForegroundWindow(); await Click(c[i % 2]); await Task.Delay(420); var p = dock.Panel; if (p?.IsOpen != true || Native.GetForegroundWindow() != p.Handle) { Native.GetCursorPos(out var now); var under = WindowFromPoint(now); report.AppendLine($"round {i + 1}: open {p?.IsOpen}, front {Native.ClassOf(Native.GetForegroundWindow())}, pointer {now.X},{now.Y} wanted {c[i % 2].X},{c[i % 2].Y}, under it {Native.ClassOf(under)} \"{Native.Text(under)}\", dock through {dock.IsClickThrough} shown {dock.Hide.Shown}"); p?.Close(true); await Task.Delay(300); continue; }
                foreach (byte k in new byte[] { 0x43, 0x41 }) { keybd_event(k, 0, 0, IntPtr.Zero); keybd_event(k, 0, 2, IntPtr.Zero); await Task.Delay(40); }
                await Task.Delay(120); if (((LauncherPanel)p.Content).Box.Text.Equals("ca", StringComparison.OrdinalIgnoreCase)) typed++;
                await Click(c[i % 2]); await Task.Delay(420); if (!p.IsOpen) closed++; if (Native.GetForegroundWindow() == before) back++;
            }
            app.Apps.Apps.FirstOrDefault(a => a.Aumid == calc.Id)?.Windows.ForEach(AppTracker.Close); if (stop) { report.AppendLine($"stopped: the mouse was in use (typed {typed}, closed {closed})"); to(cx, cy); return; }
            SetCursorPos(home.X, home.Y); Check($"typing works right after a real click ({typed} of {Times})", typed == Times); Check($"a second click closes it ({closed}) and returns the focus ({back})", closed == Times && back == Times); to(cx, cy);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct ABD { public int Size; public IntPtr Window; public uint Callback, Edge; public RECT Rect; public IntPtr Param; }
        [System.Runtime.InteropServices.DllImport("shell32.dll")] static extern IntPtr SHAppBarMessage(uint msg, ref ABD d);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);

        // Brings the Windows taskbar back in every way Windows does, and times how long it stays.
        // The longest pause of the UI thread since last asked, in ms.
        static double gap; static System.Windows.Threading.DispatcherTimer beat;
        static double Stall()
        {
            if (beat == null) { var t = System.Diagnostics.Stopwatch.StartNew(); beat = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(5) }; beat.Tick += (s, e) => { gap = Math.Max(gap, t.Elapsed.TotalMilliseconds); t.Restart(); }; beat.Start(); }
            double g = gap; gap = 0; return g;
        }

        static async Task Taskbar(App app, Display d)
        {
            var bar = Native.FindWindow("Shell_TrayWnd", null);
            int State(int? set = null) { var a = new ABD { Size = System.Runtime.InteropServices.Marshal.SizeOf<ABD>(), Window = bar, Param = (IntPtr)(set ?? 0) }; return (int)SHAppBarMessage(set == null ? 4u : 10u, ref a); }
            bool Away() => GetWindowRgnBox(bar, out _) == 1 && (State() & 1) == 1;
            Check("hidden to begin with", await Until(Away) && WorkBottom() == d.Bounds.Bottom);
            async Task Try(string what, Action disturb)
            {
                // Watched from its own thread, so the times are not affected by what the app is busy with.
                var spans = new List<string>(); double total = 0; bool run = true; var ready = new System.Threading.ManualResetEventSlim();
                var eye = new System.Threading.Thread(() =>
                {
                    var t = System.Diagnostics.Stopwatch.StartNew(); double from = -1; ready.Set();
                    while (run) { bool shown = GetWindowRgnBox(bar, out _) != 1; double now = t.Elapsed.TotalMilliseconds; if (shown && from < 0) from = now; if (!shown && from >= 0) { spans.Add($"{from:0}-{now:0}"); total += now - from; from = -1; } System.Threading.Thread.Sleep(1); }
                    if (from >= 0) { spans.Add($"{from:0}-end"); total += 9999; }
                }); eye.Start(); ready.Wait(); await Task.Run(disturb); await Task.Delay(2600); run = false; eye.Join();
                double stall = Stall(); Check($"{what}: hidden again, longest pause {stall:0} ms, visible for {total:0} ms{(spans.Count > 0 ? " (" + string.Join(", ", spans) + ")" : "")}", Away() && total < 400 && WorkBottom() == d.Bounds.Bottom);
            }
            Stall(); await Task.Delay(50); Stall();
            await Try("auto-hide switched off", () => State(0)); await Try("switched off again", () => State(0));
            await Try("taskbar redrawn by Explorer", () => SetWindowRgn(bar, IntPtr.Zero, true));
            await Try("both at once", () => { SetWindowRgn(bar, IntPtr.Zero, true); State(0); });
            await Try("Windows Start opened", () => Native.WinKey()); await Try("and closed", () => Native.WinKey());
            Native.PostMessage(app.Hub.Handle, Native.RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero); await Task.Delay(1900); await Try("after Explorer announced a new taskbar", () => State(0));
            Stall(); app.Settings.DockEnabled = false; Check("switching the dock off still gives the taskbar back", await Until(() => GetWindowRgnBox(bar, out _) != 1)); await Task.Delay(1500); double off = Stall(); Check($"and leaves it alone (longest pause {off:0} ms)", GetWindowRgnBox(bar, out _) != 1);
            app.Settings.DockEnabled = true; bool gone = await Until(Away); await Task.Delay(1500); double on = Stall(); Check($"switching it on hides it again (longest pause {on:0} ms)", gone);
        }

        static async Task<bool> Until(Func<bool> done, int most = 4000) { for (int i = 0; i < most / 25 && !done(); i++) await Task.Delay(25); return done(); }
        static bool pattern;

        // The middle of the status pill, where resting on the top edge must bring it up.
        static int SpotX(App app) { var c = app.Statuses[0].TestCenters(); return (c[0].X + c[c.Count - 1].X) / 2; }

        // Where the pill sits, what brings it up, and where its panels open, in both positions.
        static async Task Place(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var s = app.Settings; PillOverlay St() => app.Statuses[0]; int flips = 0; double wait = s.RevealDelay + 150;
            var sheet = Sheet(new RECT(b.Left, b.Top, b.Right, b.Top + (int)(700 * d.Scale)), d.Scale); St().Hide.Changed += x => flips++; await Task.Delay(500);
            to(cx, b.Top); await Task.Delay((int)(wait * .6)); to(cx, b.Top + 14); await Task.Delay(700); Check("brushing the top edge on the way to a browser tab does nothing", flips == 0);
            to(cx, b.Top + 1); await Task.Delay(700); Check("resting just below the edge does nothing", flips == 0);
            to(b.Right - 2, b.Top); await Task.Delay(700); Check("the corner does nothing", flips == 0);
            to(cx, b.Top); await Task.Delay((int)wait + 700); var p = St().PillArea; Check($"resting on the top edge opens it, centred ({p.Left - b.Left} left, {b.Right - p.Right} right)", St().OnScreen && Math.Abs(p.Left - b.Left - (b.Right - p.Right)) <= 1); Shot("centre", new RECT(b.Left, b.Top, b.Right, b.Top + (int)(120 * d.Scale)));
            var c = St().TestCenters(); foreach (int part in new[] { 1, 0 }) { to(c[part].X, c[part].Y); ClickAt(St(), c[part], 0x201, 0x202); await Task.Delay(800); var a = St().Panel.Area; Check($"its {St().Panel.Showing} panel opens centred below it", St().Panel.IsOpen && Math.Abs((a.Left + a.Right) / 2 - (p.Left + p.Right) / 2) <= 1 && a.Top > p.Bottom); Shot("centre-" + part, new RECT(cx - (int)(330 * d.Scale), b.Top, cx + (int)(330 * d.Scale), b.Top + (int)(680 * d.Scale))); }
            St().Panel.Close(true); await Task.Delay(400); to(cx, cy); await Task.Delay((int)s.HideDelay + 700); Check("it hides again", !St().OnScreen);
            s.StatusPlace = PillPlace.Right; await Task.Delay(500); to(b.Right - 2, b.Top); await Task.Delay((int)s.RevealDelay + 700); p = St().PillArea; Check($"the corner position still works ({b.Right - p.Right} from the right)", St().OnScreen && b.Right - p.Right == (int)(s.StatusRight * d.Scale)); c = St().TestCenters(); to(c[1].X, c[1].Y); ClickAt(St(), c[1], 0x201, 0x202); await Task.Delay(700); Check("with its panel in line with the right end", St().Panel.Area.Right == p.Right); St().Panel.Close(true);
            s.StatusPlace = PillPlace.Centre; await Task.Delay(500); p = St().PillArea; Check("and back to the centre", Math.Abs(p.Left - b.Left - (b.Right - p.Right)) <= 1); to(cx, cy); sheet.Close();
        }

        static async Task Run(App app)
        {
            Directory.CreateDirectory(folder); File.Delete(Path.Combine(folder, "timeline.txt")); Mark("started"); app.Hub.SimulatedOnly = true;
            var d = Display.All().First(x => x.Primary); var b = d.Bounds; double tone = double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0;
            var low = new RECT(b.Left, b.Bottom - (int)(230 * d.Scale), b.Right, b.Bottom); int mid = SpotX(app); var high = new RECT(Math.Max(b.Left, Math.Min(mid - (int)(330 * d.Scale), b.Right - (int)(660 * d.Scale))), b.Top, Math.Min(b.Right, Math.Max(mid + (int)(330 * d.Scale), b.Left + (int)(660 * d.Scale))), b.Top + (int)(120 * d.Scale));
            pattern = Environment.GetEnvironmentVariable("PILLDOCK_TEST_MODE") == "extras"; // fine stripes, so anything unblurred stands out
            var sheets = new[] { Sheet(low, d.Scale, tone), Sheet(high, d.Scale, tone) };
            var dock = app.Docks[0]; var status = app.Statuses[0]; int dockFlips = 0, statusFlips = 0;
            dock.Hide.Changed += x => dockFlips++; status.Hide.Changed += x => statusFlips++;
            void To(int x, int y) => app.Hub.Simulate(new POINT { X = x, Y = y });
            int cx = b.Left + b.Width / 2, cy = b.Top + b.Height / 2, edge = b.Bottom - 1; double hide = app.Settings.HideDelay, show = app.Settings.RevealDelay;
            Task Wait(double ms) => Task.Delay((int)ms);

            string mode = Environment.GetEnvironmentVariable("PILLDOCK_TEST_MODE");
            if (mode == "looks" || mode == "clicks" || mode == "stress" || mode == "extras" || mode == "soak" || mode == "film" || mode == "panels" || mode == "panelsoak" || mode == "launcher" || mode == "launchsoak" || mode == "real" || mode == "taskbar" || mode == "place") { await Wait(200); await Until(() => NativeTaskbar.Settled); To(cx, cy); await Wait(600); if (mode == "place") await Place(app, d, To, cx, cy); else if (mode == "taskbar") await Taskbar(app, d); else if (mode == "real") await RealClicks(app, d, To, cx, cy); else if (mode == "launchsoak") await LaunchSoak(app, d, To, cx, cy); else if (mode == "launcher") await Launchers(app, d, To, cx, cy); else if (mode == "panelsoak") await PanelSoak(app, d, To, cx, cy); else if (mode == "panels") await Panels(app, d, To, cx, cy); else if (mode == "film") await Film(app, low, d, To, cx, cy, edge); else if (mode == "soak") await Soak(app, To, cx, cy, edge); else if (mode == "extras") await Extras(app, low, d, To, cx, cy, edge); else if (mode == "stress") await Stress(app, low, high, d); else if (mode == "looks") await Looks(app, low, high, To, cx, edge, b.Right); else await Clicks(app, low, To, cx, edge); foreach (var s in sheets) s.Close(); return; }
            await Until(() => NativeTaskbar.Settled); To(cx, cy); await Wait(900);
            Check("both hidden at rest", !dock.Hide.Shown && !status.Hide.Shown && !dock.OnScreen && !status.OnScreen);
            To(cx, edge); await Wait(show * .4); To(cx, cy); await Wait(show + 150);
            Check("brushing the bottom edge does not open the dock", dockFlips == 0);
            To(cx, edge); await Wait(show + 60); await Wait(70); Shot("reveal-1", low); await Wait(60); Shot("reveal-2", low); await Wait(600);
            Check("resting on the bottom edge opens the dock", dock.Hide.Shown && dock.OnScreen);
            Check("the status pill stays out of it", !status.Hide.Shown && statusFlips == 0);
            Shot("dock", low);
            var spots = dock.TestCenters(); To(spots[Math.Min(3, spots.Count - 1)].X, spots[0].Y); await Wait(500); Shot("dock-hover", low);
            await Wait(hide + 300); Check("stays open while hovering", dock.Hide.Shown); Check("takes clicks while hovering", !dock.IsClickThrough);
            int before = dockFlips;
            for (int i = 0; i < 6; i++) { To(cx, cy); await Wait(hide * .35); To(spots[0].X, spots[0].Y); await Wait(60); }
            Check("leaving and returning quickly never flickers", dockFlips == before);
            To(cx, cy); Check("lets clicks through once the pointer leaves", dock.IsClickThrough);
            await Wait(hide * .5); Check("waits for the delay before hiding", dock.Hide.Shown);
            await Wait(hide * .5 + 130); Shot("hiding", low); await Wait(500); Check("hides afterwards, window and all", !dock.Hide.Shown && !dock.OnScreen);

            int top = b.Top; To(SpotX(app), top); await Wait(show + 900);
            Check("resting on the top edge opens the status pill", status.Hide.Shown && status.OnScreen); Check("the dock stays out of it", !dock.Hide.Shown);
            Shot("status", high); var p = status.TestCenters(); To(p[1].X, p[1].Y); await Wait(400); Shot("status-hover", high);
            await Wait(hide + 200); Check("status pill stays open while hovering", status.Hide.Shown);
            To(cx, edge); await Wait(show + 100); Check("both can be open at once", dock.Hide.Shown && status.Hide.Shown);
            await Wait(hide + 500); Check("each hides on its own", dock.Hide.Shown && !status.Hide.Shown);
            To(cx, cy); await Wait(hide + 700); Check("both hidden at the end", !dock.OnScreen && !status.OnScreen);

            var i2 = app.Info; report.AppendLine($"info: network={i2.Network} bars={i2.WifiBars} bluetooth={(i2.HasBluetooth ? i2.BluetoothOn ? "on" : "off" : "none")} battery={i2.BatteryPercent}% charging={i2.Charging} volume={i2.Volume} muted={i2.Muted} notifications={i2.Notifications}");
            report.AppendLine("apps: " + string.Join(", ", app.Apps.Apps.Select(a => a.Name + (a.Active ? "*" : ""))));
            foreach (var s in sheets) s.Close();
        }
    }
}
