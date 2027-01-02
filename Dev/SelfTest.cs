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
    static partial class SelfTest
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
            Native.MayComeForward(); // as a real click would let it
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
            var pins = app.Settings.Pins; app.Settings.Pins = Settings.DefaultPins(); await Task.Delay(700); // the icons of a new dock, whatever is pinned here
            bool alreadyOpen = Calc() != null; var c = dock.TestCenters(); var calc = c[6];
            to(cx, edge); await Task.Delay(700); to(calc.X, calc.Y); await Task.Delay(250);
            if (Icons.DisplayName(@"shell:AppsFolder\Microsoft.WindowsCalculator_8wekyb3d8bbwe!App") == null) report.AppendLine("skip clicks on Calculator: this PC doesn't have it");
            else if (!alreadyOpen)
            {
                var clicked = System.Diagnostics.Stopwatch.StartNew(); ClickAt(dock, calc, L, 0x202); double given = clicked.Elapsed.TotalMilliseconds; bool there = await Until(() => Calc()?.Active == true, 12000); report.AppendLine($"info: the click took {given:0} ms, Calculator was there after {clicked.ElapsedMilliseconds} ms"); await Task.Delay(800); Check("click launches a pinned app", there); Check("its indicator turns active", Calc()?.Active == true);
                to(calc.X, calc.Y); ClickAt(dock, calc, L, 0x202); await Task.Delay(700); Check("click again minimizes it", Calc() != null && Native.IsIconic(Calc().Windows[0]));
                ClickAt(dock, calc, L, 0x202); await Task.Delay(700); Check("click again restores it", Calc()?.Active == true && !Native.IsIconic(Calc().Windows[0]));
                ClickAt(dock, calc, R, 0x205); await Task.Delay(500); Shot("menu", new RECT(low.Left + 400, low.Top - 200, low.Right - 400, low.Bottom)); Check("right-click opens the menu", MenuHost.Current?.IsOpen == true);
                Check("and it offers the Task Manager", MenuHost.Current.Items.OfType<System.Windows.Controls.MenuItem>().Any(i => (string)i.Header == "Task Manager"));
                Check("a program is found without opening it", string.Equals(Native.PathUnasked((uint)Environment.ProcessId), Environment.ProcessPath, StringComparison.OrdinalIgnoreCase));
                MenuHost.Current.IsOpen = false; await Task.Delay(250); Check("closing the menu gives focus back", Front().Contains("Calc"));
                Calc()?.Windows.ForEach(AppTracker.Close); await Task.Delay(900); Check("closing the app clears its indicator", Calc() == null);
            }
            else report.AppendLine("skip Calculator is already open, so it was left alone"); app.Settings.Pins = pins; await Task.Delay(700); c = dock.TestCenters();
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
            Check("the settings window is in front", Native.GetForegroundWindow() == w.Handle); if (failed > 0) return;
            for (int i = 0; i < 7; i++)
            {
                w.Nav.SelectedIndex = i; await Task.Delay(350);
                Native.GetWindowRect(w.Handle, out var r); Shot("settings-" + i, new RECT(r.Left + 8, r.Top, r.Right - 8, r.Bottom - 8));
            }
            foreach (var (name, lo, hi) in new[] { ("DockHeight", 44.0, 104.0), ("IconSize", 20, 72), ("DockWidth", 0, 1800), ("DockMargin", 0, 60), ("StatusHeight", 28, 60), ("StatusTop", 0, 80), ("StatusRight", 0, 400), ("Transparency", 0, 100), ("Blur", 0, 100), ("Shadow", 0, 100), ("AnimationSpeed", 40, 250) })
            {
                var p = typeof(Settings).GetProperty(name); object was = p.GetValue(s);
                foreach (double v in new[] { lo, hi }) { p.SetValue(s, v); await Task.Delay(260); if (v == hi && (name == "DockHeight" || name == "DockWidth" || name == "StatusHeight")) { Shot("max-" + name, name[0] == 'D' ? low : high); } }
                p.SetValue(s, was); await Task.Delay(120);
            }
            foreach (var name in new[] { "Border", "Magnify", "ShowSearch", "AllDisplays", "StatusEnabled" }) { var p = typeof(Settings).GetProperty(name); bool was = (bool)p.GetValue(s); p.SetValue(s, !was); await Task.Delay(250); p.SetValue(s, was); await Task.Delay(150); }
            Check("every setting takes both extremes", app.Docks.Count == 1 && app.Statuses.Count == 1);

            var wide = new Window { WindowState = WindowState.Maximized, ShowInTaskbar = false, Background = Brushes.DimGray, Title = "PillDock test" }; wide.Show(); await Task.Delay(500); var wh = new System.Windows.Interop.WindowInteropHelper(wide).Handle; Native.GetWindowRect(wh, out var free); int full = WorkBottom();
            s.DockRoom = false; s.DockAutoHide = false; await Task.Delay(1200); Native.GetWindowRect(wh, out var kept); Check($"a dock that stays on screen leaves windows their full size ({free.Bottom} and {kept.Bottom}, work area {full} and {WorkBottom()})", kept.Bottom == free.Bottom && WorkBottom() == full && full == d.Bounds.Bottom);
            wide.Activate(); await Task.Delay(400); Check("and floats over them", app.Docks[0].OnScreen && app.Docks[0].Hide.Shown); Shot("fixed-dock", low); s.DockRoom = true; Check("or keeps them above it", await Until(() => WorkBottom() < full, 6000)); wide.Close(); s.DockAutoHide = true; Check("until it hides again", await Until(() => WorkBottom() == full, 6000)); await Task.Delay(300); w.Activate(); await Task.Delay(300);
            s.DockEnabled = false; Check("switching the dock off returns the Windows taskbar", await Until(() => !NativeTaskbar.TakenOver) && app.Docks.Count == 0);
            s.DockEnabled = true; await Task.Delay(300); Check("switching it on again takes over", await Until(() => NativeTaskbar.TakenOver) && app.Docks.Count == 1);

            foreach (var (what, msg, wp) in new[] { ("display change", 0x7Eu, 0), ("wake from sleep", 0x218u, 0x12), ("theme change", 0x31Au, 0), ("Explorer restart", Native.RegisterWindowMessage("TaskbarCreated"), 0) }) Native.PostMessage(app.Hub.Handle, msg, (IntPtr)wp, IntPtr.Zero);
            await Task.Delay(2000); GlassEngine.ResetDevice(); await Task.Delay(1100);
            Check("survives display change, wake, theme change, Explorer restart and GPU reset", app.Docks[0].OnScreen && app.Statuses[0].OnScreen && NativeTaskbar.TakenOver);
            Shot("after-disruptions", low); w.Close(); await Task.Delay(1500);
            Check("pills hide again once settings close", !app.Docks[0].Hide.Shown && !app.Statuses[0].Hide.Shown);
        }

        // The row of pills with all that opens from it, and the settings on glass.
        static async Task Rows(App app, Display d, Action<int, int> to)
        {
            var s = app.Settings; s.DockAutoHide = false; s.DockRoom = false; s.DockRow = true; await Task.Delay(1500); Check("the pill at the top goes when the row says the same", app.Statuses.Count == 0); await RowTest.Row(app.Docks[0], s, app.Info, d, p => to(p.X, p.Y), p => ClickAt(app.Docks[0], p, 0x201, 0x202), Check);
            if (Store.Beside) await RowTest.Day(app.Info, app.Clips, s, d, new GlassLook { Dark = true }, Check); await RowTest.Window(s, d, true, Check); PcTest.Values(Check); PcTest.Key(Check); await PcTest.Pages(s, app.Info, d, true, Check); await PcTest.Backgrounds(s, app.Info, d, Check); s.DockRow = false; await Task.Delay(400); Check("and comes back with the single pill", app.Statuses.Count == 1);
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
            s.DockWidth = 460; await Calm(); // the check looks at the middle 300 pixels, however few icons there are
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

            if (Pc.GlassTaskbar) await Glassy(); else { s.Taskbar = TaskbarKind.Glass; await Task.Delay(800); Check("glass for the Windows taskbar isn't used where it can't work", s.Taskbar == TaskbarKind.Windows && !File.Exists(TaskbarGlass.LogFile)); s.Taskbar = TaskbarKind.Dock; await Task.Delay(800); }
            async Task Glassy() {
            var bar = Native.FindWindow("Shell_TrayWnd", null); string Said() { try { using var r = new StreamReader(new FileStream(TaskbarGlass.LogFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite)); return r.ReadToEnd(); } catch (IOException) { return ""; } }
            async Task<bool> Tells(string what, int after) { for (int i = 0; i < 100; i++) { if (Said() is var t && t.IndexOf(what, Math.Min(after, t.Length)) >= 0) return true; await Task.Delay(100); } return false; }
            try { File.Delete(TaskbarGlass.LogFile); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
            int heard = Said().Length; s.Taskbar = TaskbarKind.Glass; Check("the Windows taskbar takes our glass", await Tells("glass is on", heard)); const int NOTHING = 1; int late = 0; while (GetWindowRgnBox(bar, out _) == NOTHING && late < 30) { late++; await Task.Delay(100); } Check($"and is in sight again (after another {late * 100} ms, docks {app.Docks.Count})", app.Docks.Count == 0 && late < 30);
            await Task.Delay(400); GetWindowRgnBox(bar, out RECT middle); Check($"only the middle of it is there ({middle.Left} to {middle.Right} of {d.Bounds.Width})", middle.Left > 0 && middle.Right < d.Bounds.Width);
            // Every size on the Dock page has to reach the Windows taskbar too.
            RECT Bar() { Native.GetWindowRect(bar, out var r); return r; } async Task<bool> Until(Func<bool> ok) { for (int i = 0; i < 40; i++) { if (ok()) return true; await Task.Delay(100); } return false; }
            s.Magnify = false; await Task.Delay(700); int tall = Bar().Height; Check($"it is as tall as our dock and the space around it ({tall})", tall == (int)Math.Round(70 * d.Scale) + (int)Math.Ceiling(16 * d.Scale)); s.DockHeight = 96; Check("a new height makes it taller", await Until(() => Bar().Height == tall + (int)Math.Round(36 * d.Scale)));
            int under = Bar().Height; s.DockMargin = 50; Check("space below lifts it", await Until(() => Bar().Height == under + (int)Math.Round(40 * d.Scale))); GetWindowRgnBox(bar, out RECT slim);
            s.DockWidth = 900; Check("a minimum width widens it", await Until(() => { GetWindowRgnBox(bar, out RECT wide); return wide.Width >= slim.Width + (int)(150 * d.Scale); }));
            s.IconSize = 60; await Task.Delay(500); s.DockHeight = 60; s.DockMargin = 10; s.DockWidth = 0; s.IconSize = 36; Check("and it goes back", await Until(() => Bar().Height == tall));
            void AskStart() => Native.PostMessage(app.Hub.Handle, Native.RegisterWindowMessage("PillDock.Start"), IntPtr.Zero, IntPtr.Zero);
            AskStart(); await Task.Delay(900); Check("its Start button opens our Start", app.Stands.Count > 0 && app.Stands[0].Panel?.IsOpen == true && app.Stands[0].Panel.Showing == "start"); AskStart(); await Task.Delay(600); Check("and closes it again", app.Stands[0].Panel?.IsOpen != true);
            heard = Said().Length; s.Taskbar = TaskbarKind.Windows; Check("choosing the plain taskbar takes the glass off", await Tells("glass is off", heard));
            heard = Said().Length; s.Taskbar = TaskbarKind.Glass; Check("the glass comes back", await Tells("glass is on", heard)); heard = Said().Length; s.Taskbar = TaskbarKind.Dock; Check("and leaves again for our dock", await Tells("glass is off", heard) && app.Docks.Count > 0 && app.Stands.Count == 0); await Task.Delay(1500); Check("which takes its place for good", GetWindowRgnBox(bar, out _) == NOTHING); Check($"with its own height again ({Bar().Height})", Bar().Height == (int)Math.Round(48 * d.Scale));
            // Explorer still has the library open here, which is what the uninstaller meets as well.
            TaskbarGlass.LeaveNothing(); Check("and nothing of it stays behind for the uninstaller", !Directory.Exists(Path.GetDirectoryName(TaskbarGlass.LogFile)));
            }

            s.DockWidth = 460; await Calm(); // the check looks at the middle 300 pixels, however few icons there are
            s.IconSize = 41; s.Theme = GlassTheme.Dark; await Task.Delay(800); var again = Settings.Load(); Check($"settings are saved and read back (icon {again.IconSize}, theme {again.Theme}, pins {again.Pins.Count} of {s.Pins.Count}, start pins {again.StartPins?.Count} of {s.StartPins?.Count})", again.IconSize == 41 && again.Theme == GlassTheme.Dark && again.Pins.Count == s.Pins.Count);
            s.Reset(); await Task.Delay(800); again = Settings.Load(); Check("reset restores the defaults and keeps pins", again.IconSize == 36 && again.Theme == GlassTheme.Adaptive && again.Pins.Count == s.Pins.Count);
            using (var run = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) if (run?.GetValue("PillDock") != null) { report.AppendLine("skip start with Windows: a copy on this PC uses it"); return; } // never touches an entry that is really in use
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
                if (info.Media.Playing) report.AppendLine("skip mute: somebody is listening to music"); else {
                Press(quick.Mute); await Task.Delay(450); bool flipped = info.Muted != quiet; Press(quick.Mute); await Task.Delay(450); if (info.Muted != quiet) info.SetMuted(quiet); Check("mute switches and switches back", flipped && info.Muted == quiet); }
            }
            if (info.HasBluetooth && info.BluetoothOn) report.AppendLine("skip switching Bluetooth: it is on, and something may be using it");
            else if (info.HasBluetooth)
            {
                bool was = info.BluetoothOn; Press(quick.Bluetooth.Flip); for (int i = 0; i < 100 && info.BluetoothOn == was; i++) await Task.Delay(150); /* some radios need ten seconds */ bool flipped = info.BluetoothOn != was; await Task.Delay(300); Shot("bluetooth", area);
                if (flipped) { Press(quick.Bluetooth.Flip); for (int i = 0; i < 100 && info.BluetoothOn != was; i++) await Task.Delay(150); }
                else { report.AppendLine("     the radio did not follow, asking for the old state once more"); await info.SetBluetooth(was); await Task.Delay(8000); } // however it went, the user's setting comes back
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
        static readonly bool bareMachine = Environment.GetEnvironmentVariable("PILLDOCK_TEST_BARE") == "1"; // fresh, with nobody's files or habits on it
        static async Task Launchers(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var dock = app.Docks[0]; var s = app.Settings; const uint L = 0x201, LU = 0x202; double tone = double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0; bool looks = Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null;
            var area = new RECT(Math.Max(b.Left, cx - (int)(400 * d.Scale)), Math.Max(b.Top, b.Bottom - (int)(820 * d.Scale)), Math.Min(b.Right, cx + (int)(400 * d.Scale)), b.Bottom); var sheet = Sheet(area, d.Scale, tone);
            var t = System.Diagnostics.Stopwatch.StartNew(); await Catalog.Refresh(); long apps = t.ElapsedMilliseconds; LauncherPanel.Warm(s); for (int i = 0; i < 60 && s.StartPins == null; i++) await Task.Delay(150);
            if (!looks)
            {
                t.Restart(); int recent = (await Catalog.RecentFiles(6)).Count; long r1 = t.ElapsedMilliseconds; t.Restart(); int files = (await Catalog.FindFiles("a", 8)).Count; long f1 = t.ElapsedMilliseconds; t.Restart(); await Catalog.FindFiles("doc", 8);
                report.AppendLine($"data: {Catalog.Apps.Count} apps in {apps} ms, {s.StartPins?.Count} Start pins, {recent} recent files in {r1} ms, {files} indexed files in {f1} ms, next search {t.ElapsedMilliseconds} ms, picture {Account.Picture != null}, named {Account.Name != Environment.UserName}");
                if (!bareMachine) Check("real apps, pins and files are found", Catalog.Apps.Count > 50 && s.StartPins?.Count > 10 && recent > 0 && files > 0);
            }
            Catalog.Samples = new[] { ("Trip plan", ".docx"), ("Budget 2027", ".xlsx"), ("Garden photo", ".png"), ("Calculus notes", ".pdf"), ("Reading list", ".txt"), ("Slides", ".pptx") }.Select((f, i) => new Entry { Kind = EntryKind.File, Id = @"C:\Samples\" + f.Item1 + f.Item2, Name = f.Item1, Detail = Catalog.When(DateTime.Now.AddHours(-7 * i)), LastUsed = DateTime.Now.AddHours(-7 * i) }).ToList();

            to(cx, b.Bottom - 1); await Task.Delay(800); var c = dock.TestCenters(); void Tap(int i) { to(c[i].X, c[i].Y); ClickAt(dock, c[i], L, LU); }
            Tap(0); await Task.Delay(70); Shot("start-opening", area); await Task.Delay(1300); var p = dock.Panel; Shot("start", area); LauncherPanel It() => (LauncherPanel)p.Content;
            Check("Start opens in glass above the dock", p?.IsOpen == true && p.Showing == "start" && p.Area.Bottom <= c[0].Y - 20 && p.Area.Top >= b.Top); bool keyboard = Native.GetForegroundWindow() == p.Handle && It().Box.IsKeyboardFocused; Check("you can type at once", keyboard);
            Check($"it lists the pins and every app ({It().Pins} and {It().Listed})", It().Pins > (bareMachine ? 0 : 10) && It().Listed == Catalog.Apps.Count);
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
            if (!calc.Id.Contains('!')) report.AppendLine("skip opening Calculator: here it is an ordinary program");
            else if (!app.Apps.Apps.Any(a => a.Aumid == calc.Id))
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
            Parts.Open(calc.Open); await Task.Delay(2200); Native.GetCursorPos(out mine); home = mine; c = dock.TestCenters(); // a new icon moves the others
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
            // Everything the taskbar does in the seconds after a change, as "when: shown or gone, auto-hide on or off".
            async Task<string> Diary(Action change, int ms)
            {
                var notes = new List<string>(); bool run = true; var eye = new System.Threading.Thread(() => { var t = System.Diagnostics.Stopwatch.StartNew(); string was = null; while (run) { string now = (GetWindowRgnBox(bar, out _) == 1 ? "gone" : "shown") + ((State() & 1) == 1 ? "+hide" : ""); if (now != was) { notes.Add($"{t.ElapsedMilliseconds}: {now}"); was = now; } System.Threading.Thread.Sleep(5); } }); eye.Start(); change(); await Task.Delay(ms); run = false; eye.Join(); return string.Join(", ", notes);
            }
            Stall(); app.Settings.DockEnabled = false; Check("switching the dock off still gives the taskbar back", await Until(() => GetWindowRgnBox(bar, out _) != 1)); await Task.Delay(1500); double off = Stall(); Check($"and leaves it alone (longest pause {off:0} ms)", GetWindowRgnBox(bar, out _) != 1);
            var since = System.Diagnostics.Stopwatch.StartNew(); app.Settings.DockEnabled = true; bool unseen = await Until(() => GetWindowRgnBox(bar, out _) == 1); long quick = since.ElapsedMilliseconds; bool gone = await Until(Away, 10000); long all = since.ElapsedMilliseconds; string later = await Diary(() => { }, 6000); double on = Stall(); Check($"switching it on hides it again (out of sight after {quick} ms, its space free after {all} ms, longest pause {on:0} ms; then {later})", unseen && gone && Away());
            foreach (int rest in new[] { 1500, 200, 4000 }) { string off2 = await Diary(() => app.Settings.DockEnabled = false, rest), on2 = await Diary(() => app.Settings.DockEnabled = true, 6000); report.AppendLine($"note off for {rest} ms: {off2} | on again: {on2}"); Mark("diary"); Check($"off for {rest} ms and on again leaves it hidden", Away()); }
        }

        static async Task<bool> Until(Func<bool> done, int most = 4000) { for (int i = 0; ; i++) { if (done()) return true; if (i >= most / 25) return false; await Task.Delay(25); } } // asked once each time: the taskbar blinks for a few ms
        static bool pattern;

        // The middle of the status pill, where resting on the top edge must bring it up.
        static int SpotX(App app) { var p = app.Statuses[0].PillArea; return (p.Left + p.Right) / 2; }

        // Where the pill sits, what brings it up, and where its panels open, in both positions.
        static async Task Place(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var s = app.Settings; PillOverlay St() => app.Statuses[0]; int flips = 0; double wait = s.RevealDelay + 100;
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

        static Color At(int x, int y) { using var b = new System.Drawing.Bitmap(1, 1); using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(x, y, 0, 0, b.Size); var c = b.GetPixel(0, 0); return Color.FromRgb(c.R, c.G, c.B); }
        static bool Near(Color a, Color b, int most = 26) => Math.Abs(a.R - b.R) <= most && Math.Abs(a.G - b.G) <= most && Math.Abs(a.B - b.B) <= most;

        // The pictures of open windows, on windows the test opened itself. The pointer never rests on the user's own apps.
        static async Task Peeks(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var dock = app.Docks[0]; var s = app.Settings; var area = new RECT(b.Left, b.Bottom - (int)(420 * d.Scale), b.Right, b.Bottom); int edge = b.Bottom - 1; var red = Color.FromRgb(196, 62, 58); var green = Color.FromRgb(46, 140, 92); var blue = Color.FromRgb(52, 96, 190);
            Window Win(string title, Color c, double w, double h, double x) { var t = new System.Windows.Controls.TextBlock { Text = title, FontSize = 30, Foreground = Brushes.White, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 20, 0, 0) }; var win = new Window { Title = title, Width = w, Height = h, Left = x, Top = 120, Background = new SolidColorBrush(c), Content = t }; win.Show(); return win; }
            var one = Win("Garden plan", red, 620, 400, 80); var two = Win("Shopping list with a name that is far too long", green, 360, 460, 760); var other = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", "-NoProfile -Command \"Add-Type -AssemblyName System.Windows.Forms; $f=New-Object Windows.Forms.Form; $f.Text='Other test app'; $f.BackColor=[Drawing.Color]::FromArgb(52,96,190); $f.Width=700; $f.Height=420; $f.StartPosition='Manual'; $f.Left=1180; $f.Top=140; $f.ShowDialog()\"") { UseShellExecute = false, CreateNoWindow = true });
            var low = Sheet(area, d.Scale, Tone); OpenApp Mine() => app.Apps.Apps.FirstOrDefault(a => a.Windows.Contains(new System.Windows.Interop.WindowInteropHelper(one).Handle)); OpenApp Theirs() => app.Apps.Apps.FirstOrDefault(a => a.Windows.Any(h => Native.Text(h) == "Other test app"));
            try
            {
                one.Activate(); await Until(() => { app.Apps.Refresh(); return Mine()?.Windows.Count == 2 && Theirs() != null; }, 9000); Check($"both test apps are in the dock ({Mine()?.Windows.Count} windows, and {Theirs()?.Windows.Count})", Mine()?.Windows.Count == 2 && Theirs() != null);
                to(cx, edge); await Task.Delay(1000); POINT Icon(OpenApp a) => dock.TestSpot(a.Key); var at = Icon(Mine()); int fits = 0; void Go(POINT p) => to(p.X, p.Y); var front = Native.GetForegroundWindow();
                Go(at); await Task.Delay(120); Check("just passing over an icon shows nothing", dock.Peek?.IsOpen != true); await Task.Delay(900); var peek = dock.Peek; Shot("peek", area); Check($"resting on it shows its windows ({peek?.Count})", peek?.IsOpen == true && peek.Count == 2); if (peek?.IsOpen != true) return;
                Color Mid(int i) { var r = peek.Shot(i); return At((r.Left + r.Right) / 2, r.Bottom - r.Height / 4); } int Find(string t) { for (int i = 0; i < peek.Count; i++) if (peek.Title(i).StartsWith(t)) return i; return -1; }
                Check($"the pictures are the real windows ({Mid(Find("Garden"))}, {Mid(Find("Shopping"))})", Near(Mid(Find("Garden")), red) && Near(Mid(Find("Shopping")), green)); one.Background = new SolidColorBrush(blue); await Task.Delay(500); Check("and they are live", Near(Mid(Find("Garden")), blue)); one.Background = new SolidColorBrush(red);
                Check("nothing took the focus", Native.GetForegroundWindow() == front); Check($"it sits above the dock and on the screen", peek.Area.Bottom < dock.PillArea.Top && peek.Area.Left > b.Left && peek.Area.Right < b.Right && Math.Abs((peek.Area.Left + peek.Area.Right) / 2 - at.X) <= 2);
                for (int y = at.Y; y > (peek.Area.Top + peek.Area.Bottom) / 2; y -= 8) { to(at.X, y); await Task.Delay(12); } await Task.Delay(700); Check("the pointer can move up onto it", peek.IsOpen && dock.Hide.Shown); var g = peek.Shot(Find("Garden")); to((g.Left + g.Right) / 2, (g.Top + g.Bottom) / 2); await Task.Delay(350); Shot("peek-hover", area);
                two.WindowState = WindowState.Minimized; await Task.Delay(900); Shot("peek-minimised", area); var mini = Mid(Find("Shopping")); Check($"a minimised window is still there ({mini})", peek.Count == 2); report.AppendLine($"note: a minimised window keeps its picture: {Near(mini, green)}"); two.WindowState = WindowState.Normal; await Task.Delay(500);
                Go(at); await Task.Delay(200); Go(Icon(Theirs())); await Task.Delay(900); Shot("peek-other", area); Check($"moving to another app glides over to its window ({peek.Title(0)})", peek.IsOpen && peek.Count == 1 && peek.Title(0) == "Other test app" && Near(Mid(0), blue)); Go(at); await Task.Delay(900); fits = peek.Count; Check("and back", peek.IsOpen && fits == 2);
                void PressAt(RECT r, uint down, uint up) { int x = (r.Left + r.Right) / 2, y = (r.Top + r.Bottom) / 2; to(x, y); var l = (IntPtr)(((y - peek.Top) << 16) | ((x - peek.Left) & 0xFFFF)); SendMessage(peek.Handle, down, IntPtr.Zero, l); SendMessage(peek.Handle, up, IntPtr.Zero, l); }
                PressAt(peek.Shot(Find("Shopping")), 0x201, 0x202); bool came = await Until(() => Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(two).Handle, 1500); Check("clicking a picture brings that window forward and closes the pictures", came && !peek.IsOpen);
                to(cx, cy); await Task.Delay(500); to(cx, edge); await Task.Delay(900); Go(at = Icon(Mine())); await Task.Delay(900); PressAt(peek.Cross(Find("Shopping")), 0x201, 0x202); await Task.Delay(1300); Shot("peek-closed-one", area); Check("the cross closes that window and leaves the other", peek.IsOpen && peek.Count == 1 && !two.IsVisible && one.IsVisible);
                to(cx, cy); await Task.Delay(700); Check("leaving puts the pictures away", !peek.IsOpen); await Task.Delay((int)s.HideDelay + 500); Check("and the dock hides", !dock.OnScreen);
                s.Previews = false; await Task.Delay(400); to(cx, edge); await Task.Delay(900); Go(Icon(Mine())); await Task.Delay(900); Check("it can be switched off", dock.Peek?.IsOpen != true); s.Previews = true; await Task.Delay(400);
                var many = Enumerable.Range(1, 12).Select(i => Win("Window " + i, Color.FromRgb((byte)(40 + i * 15), 90, (byte)(210 - i * 12)), 420 + i * 22, 300, 60 + i * 60)).ToList(); await Until(() => { app.Apps.Refresh(); return Mine()?.Windows.Count == 13; }); to(cx, cy); await Task.Delay(300); to(cx, edge); await Task.Delay(900); Go(Icon(Mine())); await Task.Delay(1000); Shot("peek-many", area); Check($"many windows still fit ({peek.Count} of 13, {peek.Area.Left} to {peek.Area.Right})", peek.IsOpen && peek.Count == 13 && peek.Area.Left >= b.Left && peek.Area.Right <= b.Right && peek.Area.Top >= b.Top); foreach (var w in many) w.Close(); await Task.Delay(900); Check("closing them updates the pictures", peek.Count == 1);
                var me = System.Diagnostics.Process.GetCurrentProcess(); me.Refresh(); int before = me.HandleCount; for (int i = 0; i < 25; i++) { Go(Icon(Mine())); await Task.Delay(60); typeof(DockOverlay).GetMethod("OpenPeek", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(dock, null); await Task.Delay(40); peek.Close(); } await Task.Delay(500); GC.Collect(); GC.WaitForPendingFinalizers(); me.Refresh(); Check($"opening it 25 times leaves nothing behind ({before} to {me.HandleCount} handles)", me.HandleCount - before < 60);
            }
            finally { try { other.Kill(); } catch (InvalidOperationException) { } one.Close(); two.Close(); low.Close(); to(cx, cy); }
            await Task.Delay((int)s.HideDelay + 700); Check("the dock hides again afterwards", !dock.OnScreen);
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct COUNTERS { public int Size, Faults; public nuint PeakSet, Set, A, B, C, D, Commit, PeakCommit, Private, PrivateSet; public ulong Shared; }
        [System.Runtime.InteropServices.DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr p, ref COUNTERS c, int size);
        // What Task Manager shows as memory, and everything the process has reserved for itself, in MB.
        static (double shown, double reserved) Used() { var c = new COUNTERS { Size = System.Runtime.InteropServices.Marshal.SizeOf<COUNTERS>() }; GetProcessMemoryInfo(System.Diagnostics.Process.GetCurrentProcess().Handle, ref c, c.Size); return (c.PrivateSet / 1048576.0, c.Private / 1048576.0); }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, int id); [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h); [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern int GetThreadDescription(IntPtr h, out IntPtr name);
        static List<(int id, string name, double ms)> Threads()
        {
            var list = new List<(int, string, double)>(); int first = System.Diagnostics.Process.GetCurrentProcess().Threads.Cast<System.Diagnostics.ProcessThread>().OrderBy(t => t.StartTime).First().Id;
            foreach (System.Diagnostics.ProcessThread t in System.Diagnostics.Process.GetCurrentProcess().Threads) try { string name = ""; var h = OpenThread(0x800, false, t.Id); if (h != IntPtr.Zero) { if (GetThreadDescription(h, out var p) >= 0) { name = System.Runtime.InteropServices.Marshal.PtrToStringUni(p); System.Runtime.InteropServices.Marshal.FreeCoTaskMem(p); } CloseHandle(h); } list.Add((t.Id, t.Id == first ? "main" : name == "" ? "unnamed" : name, t.TotalProcessorTime.TotalMilliseconds)); } catch (InvalidOperationException) { }
            return list;
        }

        // Memory at rest, after everything was used once, and after it has been left alone; and the work done while nothing happens.
        static async Task Memory(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            void Note(string when) { var (s, r) = Used(); report.AppendLine($"note: {when,-22} shown {s,6:0.0} MB, reserved {r,6:0.0} MB, managed {GC.GetTotalMemory(false) / 1048576.0:0.0} MB, threads {System.Diagnostics.Process.GetCurrentProcess().Threads.Count}"); }
            var me = System.Diagnostics.Process.GetCurrentProcess(); double total = 0;
            async Task Idle(string when) { me.Refresh(); var was = me.TotalProcessorTime; var each = Threads(); var span = System.Diagnostics.Stopwatch.StartNew(); await Task.Delay(8000); me.Refresh(); total = (me.TotalProcessorTime - was).TotalMilliseconds / span.Elapsed.TotalSeconds; report.AppendLine($"note: work {when}: {total:0.00} ms per second; " + string.Join(", ", Threads().Select(t => (t.name, ms: t.ms - each.FirstOrDefault(e => e.id == t.id).ms)).Where(t => t.ms > 0).OrderByDescending(t => t.ms).Take(4).Select(t => $"{t.name} {t.ms / span.Elapsed.TotalSeconds:0.0}"))); }
            await Task.Delay(1500); Note("just started"); await Task.Delay(5000); Note("at rest"); await Idle("at rest"); SystemInfo.Samples = new List<Notice>(); var dock = app.Docks[0]; var status = app.Statuses[0]; const uint L = 0x201, LU = 0x202;
            for (int round = 0; round < 2; round++)
            {
                to(cx, d.Bounds.Bottom - 1); await Task.Delay(700); var c = dock.TestCenters(); foreach (int i in new[] { 0, 1, 1 }) { to(c[i].X, c[i].Y); ClickAt(dock, c[i], L, LU); await Task.Delay(900); }
                to(SpotX(app), d.Bounds.Top); await Task.Delay(800); foreach (int i in new[] { 1, 0, 3, 4, 4 }) { var p = status.TestCenters(); to(p[i].X, p[i].Y); ClickAt(status, p[i], L, LU); await Task.Delay(700); }
                to(cx, cy); await Task.Delay(1400); Note($"used once, round {round + 1}");
            }
            await Task.Delay(24000); Note("20 seconds later"); await Idle("left alone"); Note("left alone"); var (shown, reserved) = Used(); Check($"it rests small ({shown:0.0} MB shown, {reserved:0.0} MB reserved)", shown < 45 && reserved < 90); Check($"and does next to nothing ({total:0.0} ms per second)", total < 6);
            to(cx, d.Bounds.Bottom - 1); var quick = System.Diagnostics.Stopwatch.StartNew(); await Until(() => dock.OnScreen); double up = quick.Elapsed.TotalMilliseconds; await Task.Delay(500); var c2 = dock.TestCenters(); to(c2[0].X, c2[0].Y); quick.Restart(); ClickAt(dock, c2[0], L, LU); double opened = quick.Elapsed.TotalMilliseconds; Check($"it wakes quickly (dock after {up:0} ms, Start in {opened:0} ms)", up < 500 && opened < 400 && dock.Panel?.IsOpen == true); dock.Panel?.Close(true); to(cx, cy); await Task.Delay(1500);
        }

        // The welcome window, the updates page, and an update looked for on a small server inside this test. Nothing goes to the internet.
        static async Task Pages(App app, Display d)
        {
            RECT Of(IntPtr h) { Native.GetWindowRect(h, out var r); return new RECT(r.Left + 8, r.Top, r.Right - 8, r.Bottom - 8); } RECT Around(Window w) => Of(new System.Windows.Interop.WindowInteropHelper(w).Handle);
            foreach (bool installs in new[] { true, false }) { var w = new WelcomeWindow(installs) { Topmost = true }; w.Show(); await Task.Delay(1300); Shot(installs ? "welcome" : "welcome-again", Around(w)); if (installs) { Check($"the terms are there to read ({w.Reading.ActualHeight:0} high, {w.Reading.ExtentHeight:0} in all)", w.Reading.ActualHeight > 200 && w.Reading.ExtentHeight > 1200 && Terms.Text.Contains("MIT License") && Terms.Text.Contains("GitHub")); w.Reading.ScrollToEnd(); await Task.Delay(300); Shot("welcome-end", Around(w)); Check("both choices can be changed", w.WithWindows && w.Updates); Check("no key accepts by accident", !w.Accept.IsDefault && w.Reading.IsKeyboardFocusWithin); } Check(installs ? "the button says it installs" : "somebody who has it already only accepts", (string)w.Accept.Content == (installs ? "Accept and install" : "Accept")); w.Close(); }

            int port = 41873; var feed = new System.Net.HttpListener(); feed.Prefixes.Add($"http://127.0.0.1:{port}/"); feed.Start(); string answer = ""; _ = Task.Run(async () => { while (feed.IsListening) try { var c = await feed.GetContextAsync(); var bytes = Encoding.UTF8.GetBytes(answer); c.Response.OutputStream.Write(bytes); c.Response.Close(); } catch (Exception ex) when (ex is System.Net.HttpListenerException || ex is ObjectDisposedException) { return; } });
            Environment.SetEnvironmentVariable("PILLDOCK_TEST_FEED", $"http://127.0.0.1:{port}/latest"); string Release(string v) => System.Text.Json.JsonSerializer.Serialize(new { tag_name = "v" + v, body = "**New**\n\n- A made-up change to look at.\n- Another one with `code` in it.", assets = new[] { "PillDock.exe", "PillDock-arm64.exe" }.Select(n => new { name = n, size = 10, digest = "sha256:00", browser_download_url = $"http://127.0.0.1:{port}/{n}" }) });
            answer = Release(Setup.Version); await Updater.Check(false); Check(Pc.WrongKind ? "the version made for ARM counts as new" : $"the same version is no update ({Updater.State.Latest})", Updater.Newer == Pc.WrongKind && Updater.State.Arm == Pc.Arm && Updater.State.Error == null); app.ShowSettings(SettingsWindow.UpdatesPage); await Task.Delay(800); Shot("updates-current", Of(app.settingsWindow.Handle)); Check("the page says so: " + app.settingsWindow.News, app.settingsWindow.News.StartsWith(Pc.WrongKind ? "Version " + Setup.Version : "You have the newest version"));
            answer = Release("99.1.0"); app.settingsWindow.CheckButton.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(100); Check("it shows that it is looking", Updater.Busy); await Until(() => !Updater.Busy, 15000); await Task.Delay(500); Shot("updates-new", Of(app.settingsWindow.Handle)); Check($"a newer version is noticed ({Updater.State.Latest}): {app.settingsWindow.News}", Updater.Newer && (Updater.CanInstall ? app.settingsWindow.News.StartsWith("The download arrived damaged") && !Updater.Ready : app.settingsWindow.News.Contains("99.1.0"))); // the installed kind also tries to fetch it, and must refuse the made-up file
            answer = "not what was expected"; await Updater.Check(false); Check($"a strange answer does no harm ({Updater.State.Error?.Length > 0})", Updater.State.Error != null); feed.Stop(); await Updater.Check(false); await Task.Delay(300); Shot("updates-offline", Of(app.settingsWindow.Handle)); Check("without a connection it says so: " + app.settingsWindow.News, app.settingsWindow.News.StartsWith("GitHub couldn't be reached"));
            app.settingsWindow.Close(); File.Delete(Store.File("update.json")); await Task.Delay(400);
        }

        static string realPhone;
        static bool WindowsStart() { var h = Native.FindWindow("Windows.UI.Core.CoreWindow", "Start"); return h != IntPtr.Zero && !Native.Cloaked(h); }

        // A made-up phone in the same form Phone Link uses.
        static void FakePhone(string file, int battery, string first)
        {
            string Png(Color c, int w, int h, bool dot = false) { var v = new DrawingVisual(); using (var dc = v.RenderOpen()) { if (w > 20) dc.DrawRectangle(new LinearGradientBrush(c, Colors.Black, 60), null, new Rect(0, 0, w, h)); else { dc.DrawEllipse(null, new Pen(new SolidColorBrush(c), 1.4), new Point(w / 2.0, h / 2.0), w / 2.0 - 2, h / 2.0 - 2); if (dot) dc.DrawEllipse(Brushes.DodgerBlue, null, new Point(w - 4, 4), 3, 3); } } var t = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32); t.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(t)); using var m = new MemoryStream(); p.Save(m); return "data:image/png;base64," + Convert.ToBase64String(m.ToArray()); }
            object Text(string s, string weight = null, string style = null) => new Dictionary<string, object> { ["type"] = "TextBlock", ["text"] = s, ["weight"] = weight ?? "default", ["style"] = style ?? "default" }; object Pic(string u, string tip = null) => new Dictionary<string, object> { ["type"] = "Image", ["url"] = u, ["tooltip"] = tip ?? "" };
            object Col(params object[] items) => new Dictionary<string, object> { ["type"] = "Column", ["items"] = items }; object Go(string u) => new Dictionary<string, object> { ["type"] = "Action.OpenUrl", ["url"] = u };
            object Row(string title, string detail, string u, string link) => new Dictionary<string, object> { ["type"] = "ColumnSet", ["tooltip"] = title, ["columns"] = new[] { Col(Pic(u)), detail == null ? Col(Text(title)) : Col(Text(title), Text(detail)) }, ["selectAction"] = Go(link) }; object List(params object[] rows) => new Dictionary<string, object> { ["type"] = "Container", ["customStyle"] = "list", ["items"] = rows };
            var card = new Dictionary<string, object> { ["type"] = "AdaptiveCard", ["body"] = new object[] {
                new Dictionary<string, object> { ["type"] = "ColumnSet", ["columns"] = new object[] { new Dictionary<string, object> { ["type"] = "Column", ["selectAction"] = Go("ms-phone:test"), ["items"] = new object[] { new Dictionary<string, object> { ["type"] = "ImageSet", ["images"] = new[] { Pic(Png(Color.FromRgb(90, 150, 230), 36, 60)) } } } } } },
                Text("Sample Phone", "Bolder"), new Dictionary<string, object> { ["type"] = "ColumnSet", ["columns"] = new object[] { Col(Pic(Png(Color.FromRgb(90, 200, 90), 20, 20), "Connected to your PC")), Col(Pic(Png(Colors.White, 16, 16), $"Battery {battery}%")), Col(Text(battery + "%")) } },
                new Dictionary<string, object> { ["type"] = "Container", ["items"] = new object[] { List(Row("Messages", null, Png(Colors.White, 16, 16, true), "ms-phone:test"), Row("Calls", null, Png(Colors.White, 16, 16), "ms-phone:test"), Row("Photos", null, Png(Colors.White, 16, 16), "ms-phone:test"), Row("Send files", null, Png(Colors.White, 16, 16), "ms-phone:test"), Row("Not a phone link", null, Png(Colors.White, 16, 16), "https://example.com")), Text("Recent", "bolder", "heading"), List(Row(first, "Today at 10:58 PM", Png(Colors.OrangeRed, 32, 32), "ms-phone:test"), Row("New photo", "Today at 9:12 AM", Png(Colors.MediumPurple, 32, 32), "ms-phone:test")) } } } };
            File.WriteAllText(file, System.Text.Json.JsonSerializer.Serialize(card));
        }

        // The Windows key, as pressed on the keyboard, and the phone beside Start.
        static async Task Keys(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var dock = app.Docks[0]; var s = app.Settings; var area = new RECT(Math.Max(b.Left, cx - (int)(520 * d.Scale)), Math.Max(b.Top, b.Bottom - (int)(820 * d.Scale)), Math.Min(b.Right, cx + (int)(520 * d.Scale)), b.Bottom); var sheet = Sheet(area, d.Scale, Tone); await Catalog.Refresh(); LauncherPanel.Warm(s); for (int i = 0; i < 60 && s.StartPins == null; i++) await Task.Delay(150);
            Catalog.Samples = new[] { ("Trip plan", ".docx"), ("Budget 2027", ".xlsx"), ("Garden photo", ".png"), ("Calculus notes", ".pdf"), ("Reading list", ".txt"), ("Slides", ".pptx") }.Select((f, i) => new Entry { Kind = EntryKind.File, Id = @"C:\Samples\" + f.Item1 + f.Item2, Name = f.Item1, Detail = Catalog.When(DateTime.Now.AddHours(-7 * i)), LastUsed = DateTime.Now.AddHours(-7 * i) }).ToList();
            LinkedPhone.Source = realPhone; var real = LinkedPhone.Read(); report.AppendLine($"note: linked phone found: {real != null}, battery {real?.Battery != null}, {real?.Marks.Count} marks, {real?.Features.Count} shortcuts, {real?.Recent.Count} recent, pictures {real?.Features.Concat(real.Recent).Count(i => LinkedPhone.Draw(i.Picture) != null)}, screen {LinkedPhone.Draw(real?.Screen) != null}, {(real == null ? 0 : (DateTime.Now - real.Updated).TotalMinutes):0} min old"); if (File.Exists(realPhone)) Check("the user's linked phone is understood", real != null && real.Name.Length > 0 && real.Features.Count >= 3);
            string fake = Path.Combine(folder, "phone.json"); FakePhone(fake, 64, "New photo"); LinkedPhone.Source = fake; bool looks = Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null;
            Check("the Windows key is being watched", app.Key?.Working == true); LauncherPanel It() => dock.Panel?.Content as LauncherPanel;
            Native.WinKey(0, false, true); bool open = await Until(() => dock.Panel?.IsOpen == true && dock.Panel.Showing == "start"); await Task.Delay(1300); Shot("start-phone", area); Check("pressing it opens the glass Start", open); Check("and not the Windows one", !WindowsStart()); if (!open) { sheet.Close(); return; }
            Check("ready to type", Native.GetForegroundWindow() == dock.Panel.Handle && It().Box.IsKeyboardFocused); Check($"the phone stands beside it ({It().Phone?.Card.Name}, {It().Phone?.Card.Battery}, {It().Phone?.Card.Features.Count} shortcuts, {It().Phone?.Card.Recent.Count} recent)", It().Phone?.Card.Name == "Sample Phone" && It().Phone.Card.Battery == "64%" && It().Phone.Card.Recent.Count == 2); Check("its symbols suit the glass", It().Phone.InkIsLight == dock.Panel.Dark); Check("links that don't belong to the phone are left out", It().Phone.Card.Features.Count == 4);
            if (looks) { dock.Panel.Close(true); await Task.Delay(400); sheet.Close(); return; }
            int wide = dock.Panel.Area.Width; FakePhone(fake, 41, "New message"); Check("news from the phone arrives while it is open", await Until(() => It().Phone.Card.Battery == "41%" && It().Phone.Card.Recent[0].Title == "New message"));
            Push(It().PhoneButton); await Task.Delay(120); Shot("start-narrowing", area); await Task.Delay(700); Check($"its button hides the phone ({wide} to {dock.Panel.Area.Width})", dock.Panel.IsOpen && It().Phone == null && dock.Panel.Area.Width == (int)Math.Round(LauncherPanel.Wide * d.Scale) && !s.ShowPhone); Shot("start-narrow", area); Push(It().PhoneButton); await Task.Delay(800); Check("and shows it again", It().Phone != null && dock.Panel.Area.Width == wide); Shot("start-wide", area);
            Native.WinKey(0, false, true); Check("pressing the key again closes it", await Until(() => dock.Panel.Showing == null)); await Task.Delay(300); Native.WinKey(0x7C, false, true); await Task.Delay(700); Check("a shortcut with the key opens nothing", dock.Panel.Showing == null && !WindowsStart());
            for (int i = 0; i < 6; i++) { Native.WinKey(0, false, true); await Task.Delay(140); } await Task.Delay(700); Check("pressing it quickly many times leaves everything in order", !WindowsStart() && Native.GetAsyncKeyState(0x5B) >= 0); dock.Panel?.Close(true); await Task.Delay(500);
            s.WindowsKey = false; await Task.Delay(500); Native.WinKey(0, false, true); bool theirs = await Until(WindowsStart, 2500); Check("switched off, the key opens the Windows Start again", app.Key?.Start != true && theirs && dock.Panel.Showing == null); if (theirs) { await Task.Delay(500); Native.WinKey(0, false, true); await Until(() => !WindowsStart(), 2500); } s.WindowsKey = true; await Task.Delay(400); Check("and switched on it is ours", app.Key?.Working == true);
            LinkedPhone.Source = Path.Combine(folder, "none.json"); await Task.Delay(300); Native.WinKey(0, false, true); await Until(() => dock.Panel.IsOpen); await Task.Delay(600); Check("without a linked phone Start looks as before", It().Phone == null && It().PhoneButton == null && dock.Panel.Area.Width == (int)Math.Round(LauncherPanel.Wide * d.Scale)); dock.Panel.Close(true); to(cx, cy); await Task.Delay((int)s.HideDelay + 700); Check("the dock hides again afterwards", !dock.OnScreen); sheet.Close();
        }

        // Picking days, writing notes, and how tiles look under the real pointer.
        static async Task DayNotes(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            var b = d.Bounds; var status = app.Statuses[0]; const uint L = 0x201, LU = 0x202; var area = new RECT(cx - (int)(260 * d.Scale), b.Top, cx + (int)(260 * d.Scale), Math.Min(b.Bottom, b.Top + (int)(860 * d.Scale))); var sheet = Sheet(area, d.Scale, Tone); string file = Store.File("notes.json"); if (File.Exists(file)) File.Delete(file); Notes.Forget();
            SystemInfo.Samples = new List<Notice> { new Notice { Id = 1, App = "Photos", Title = "Your memories are ready", Body = "Take a look back at last weekend.", Time = DateTimeOffset.Now }, new Notice { Id = 2, App = "Calendar", Title = "Design review", Body = "Starts in 15 minutes.", Time = DateTimeOffset.Now.AddMinutes(-12) } };
            void Tap(int i) { var c = status.TestCenters(); to(c[i].X, c[i].Y); ClickAt(status, c[i], L, LU); } to(SpotX(app), b.Top); await Task.Delay(900); Tap(2); await Task.Delay(900); var panel = status.Panel; NoticePanel P() => (NoticePanel)panel.Content; var day = new DateTime(DateTime.Today.Year, DateTime.Today.Month, DateTime.Today.Day > 14 ? 9 : 21);
            Check("no day is picked at first", P().Picked == null && P().Field == null); Push(P().Days[day]); await Task.Delay(600); Shot("day", area); Check("a day can be picked, ready to type", P().Picked == day && P().Field.IsKeyboardFocused && !P().Put.IsEnabled); Check($"the panel fits ({panel.Area.Bottom} of {b.Bottom})", Fits(panel, d));
            P().Field.Text = "Call the garage about the car"; Push(P().Put); await Task.Delay(300); P().Field.Text = "Dinner at eight, bring the photos from the summer trip and the blue folder"; Push(P().Put); await Task.Delay(500); Shot("day-notes", area); Check("notes are added one after another", Notes.On(day).Count == 2 && P().Written.Count == 2 && P().Field.Text == "" && P().Field.IsKeyboardFocused); Check($"the panel still fits ({panel.Area.Bottom})", Fits(panel, d));
            Notes.Forget(); Check("they are kept in a file", Notes.On(day).Count == 2 && Notes.On(day)[0] == "Call the garage about the car");
            Push(P().Written[0].edit); await Task.Delay(300); bool filled = P().Field.Text == "Call the garage about the car"; P().Field.Text = "Call the garage before noon"; Push(P().Put); await Task.Delay(300); Check("a note can be changed", filled && Notes.On(day)[0] == "Call the garage before noon" && Notes.On(day).Count == 2); Push(P().Written[1].remove); await Task.Delay(300); Check("and deleted", Notes.On(day).Count == 1 && P().Written.Count == 1);
            Notes.Add(DateTime.Today, "Water the plants"); panel.Close(true); await Task.Delay(400); Tap(2); await Task.Delay(800); Shot("today-note", area); Check("today's notes are open by themselves", P().Picked == DateTime.Today && P().Written.Count == 1); Push(P().Days[day]); await Task.Delay(300); Push(P().Days[day]); await Task.Delay(300); Check("picking a day again closes it", P().Picked == null && P().Field == null);
            var other = P().Days.Keys.Last(); Push(P().Days[other]); await Task.Delay(400); Check("a day of the next month turns the page", P().Picked == other && P().Days.ContainsKey(other.AddDays(10))); Shot("next-month", area); panel.Close(true); await Task.Delay(400); File.Delete(file); Notes.Forget();

            // The real pointer visits two tiles for a moment and goes back to where it was.
            Tap(1); await Task.Delay(800); var quick = (QuickPanel)panel.Content; Native.GetCursorPos(out var was); void Over(FrameworkElement e, double at) { var p = e.PointToScreen(new Point(e.ActualWidth * at, e.ActualHeight / 2)); SetCursorPos((int)p.X, (int)p.Y); }
            SetCursorPos(panel.Area.Left + 6, panel.Area.Top + 6); await Task.Delay(300); Shot("hover-none", area); Over(quick.Bluetooth.Main, .5); await Task.Delay(500); Shot("hover-row", area); Over(quick.Bluetooth.Flip, .5); await Task.Delay(500); await Task.Delay(700); Shot("hover-symbol", area); Over(quick.Loudness, .8); await Task.Delay(500); Shot("hover-slider", area); SetCursorPos(was.X, was.Y);
            panel.Close(true); to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 700); Check("the pill hides again afterwards", !status.OnScreen); sheet.Close();
        }

        static void Push(System.Windows.Controls.Primitives.ButtonBase b) => b.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        static double Tone => double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0;

        // A tone far too low and quiet to hear, so the level meter has something real to measure.
        static string Hum()
        {
            string file = Path.Combine(folder, "hum.wav"); const int rate = 8000, seconds = 90; using var w = new BinaryWriter(File.Create(file)); int bytes = rate * seconds * 2;
            w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16); w.Write(Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            for (int i = 0; i < rate * seconds; i++) w.Write((short)(700 * (.6 + .4 * Math.Sin(i * 2 * Math.PI * .7 / rate)) * Math.Sin(i * 2 * Math.PI * 28 / rate))); return file;
        }
        static string Cover(string name, Color a, Color b, string word)
        {
            var v = new DrawingVisual(); using (var dc = v.RenderOpen())
            {
                dc.DrawRectangle(new LinearGradientBrush(a, b, 55), null, new Rect(0, 0, 600, 600)); var r = new Random(name.Length * 7); for (int i = 0; i < 26; i++) dc.DrawEllipse(new SolidColorBrush(Color.FromArgb((byte)r.Next(18, 60), 255, 255, 255)), null, new Point(r.Next(600), r.Next(600)), r.Next(12, 120), r.Next(12, 120));
                dc.DrawText(new FormattedText(word, System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI Black"), 118, new SolidColorBrush(Color.FromArgb(235, 255, 255, 255)), 1), new Point(46, 190));
            }
            var t = new RenderTargetBitmap(600, 600, 96, 96, PixelFormats.Pbgra32); t.Render(v); var p = new PngBitmapEncoder(); p.Frames.Add(BitmapFrame.Create(t)); string file = Path.Combine(folder, name + ".png"); using (var f = File.Create(file)) p.Save(f); return file;
        }

        // Plays real (silent) songs through Windows and follows them through the pill, the card and the full-screen player.
        static async Task Media(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            if (app.Info.Volume == null) { report.AppendLine("skip music: this PC has no sound"); return; }
            var b = d.Bounds; var info = app.Info; var status = app.Statuses[0]; const uint L = 0x201, LU = 0x202; var area = new RECT(cx - (int)(330 * d.Scale), b.Top, cx + (int)(330 * d.Scale), Math.Min(b.Bottom, b.Top + (int)(860 * d.Scale))); var strip = new RECT(area.Left, b.Top, area.Right, b.Top + (int)(90 * d.Scale)); var sheet = Sheet(area, d.Scale, Tone);
            bool looks = Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null; var before = info.Media.All.Select(t => t.AppId).ToHashSet(); NowPlaying.Only = "none"; info.Media.Collect(); Check("nothing is shown while nothing plays", info.Media.Current == null);
            to(SpotX(app), b.Top); await Task.Delay(900); int plain = status.PillArea.Width; to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 600);

            var hum = Windows.Storage.StorageFile.GetFileFromPathAsync(Hum()); var file = await hum; var list = new Windows.Media.Playback.MediaPlaybackList { AutoRepeatEnabled = true };
            async Task Song(string title, string artist, string cover)
            {
                var item = new Windows.Media.Playback.MediaPlaybackItem(Windows.Media.Core.MediaSource.CreateFromStorageFile(file)); var p = item.GetDisplayProperties(); p.Type = Windows.Media.MediaPlaybackType.Music; p.MusicProperties.Title = title; p.MusicProperties.Artist = artist;
                if (cover != null) p.Thumbnail = Windows.Storage.Streams.RandomAccessStreamReference.CreateFromFile(await Windows.Storage.StorageFile.GetFileFromPathAsync(cover)); item.ApplyDisplayProperties(p); list.Items.Add(item);
            }
            await Song("Evening Lights on the Long Way Home", "The Sample Band, Someone Else & Friends", Cover("cover-a", Color.FromRgb(214, 58, 48), Color.FromRgb(70, 16, 40), "LIGHTS")); await Song("Blue Hour", "Test Quartet", Cover("cover-b", Color.FromRgb(30, 96, 190), Color.FromRgb(8, 20, 60), "BLUE")); await Song("No Cover Here", "", null);
            using var player = new Windows.Media.Playback.MediaPlayer { Source = list }; player.CommandManager.IsEnabled = true; player.CommandManager.ShuffleBehavior.EnablingRule = Windows.Media.Playback.MediaCommandEnablingRule.Always; player.CommandManager.AutoRepeatModeBehavior.EnablingRule = Windows.Media.Playback.MediaCommandEnablingRule.Always; bool shuffled = false, looped = false;
            player.CommandManager.ShuffleReceived += (s, e) => { e.Handled = true; shuffled = e.IsShuffleRequested; player.SystemMediaTransportControls.ShuffleEnabled = e.IsShuffleRequested; }; player.CommandManager.AutoRepeatModeReceived += (s, e) => { e.Handled = true; looped = true; player.SystemMediaTransportControls.AutoRepeatMode = e.AutoRepeatMode; }; player.Play();
            var manager = await Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager.RequestAsync(); string mine = null; await Until(() => (mine = manager.GetSessions().Select(s => s.SourceAppUserModelId).FirstOrDefault(i => !before.Contains(i))) != null, 6000);
            Check("Windows lists the test's own player", mine != null); if (mine == null) { sheet.Close(); return; } NowPlaying.Only = mine; info.Media.Collect(); await Until(() => info.Media.Current?.Art != null && info.Media.Current.Length > TimeSpan.Zero, 5000); var t = info.Media.Current;
            Check($"title, artist, length and cover arrive ({t?.Title}; {t?.Artist}; {t?.Length.TotalSeconds:0} s; cover {t?.Art?.PixelWidth})", t?.Title.StartsWith("Evening") == true && t.Artist.StartsWith("The Sample") && t.Length.TotalSeconds is > 85 and < 95 && t.Art != null); Check($"its colour comes from the cover ({t?.Tint})", t != null && t.Tint.R > 180 && t.Tint.G < 140);

            if (looks) { var beat = System.Diagnostics.Stopwatch.StartNew(); AudioMonitor.Pretend = () => (float)(.28 + .22 * Math.Sin(beat.Elapsed.TotalSeconds * 9) + .12 * Math.Sin(beat.Elapsed.TotalSeconds * 23)); }
            to(SpotX(app), b.Top); await Task.Delay(1000); Shot("pill-playing", strip); Check($"the pill grows to show the song ({plain} to {status.PillArea.Width})", status.PillArea.Width > plain + 100 * d.Scale); await Until(() => info.Audio.Level > 0, 3000); Check($"the level meter hears it ({info.Audio.Level:0.0000})", info.Audio.Level > 0);
            var c = status.TestCenters(); void Tap(int i) { c = status.TestCenters(); to(c[i].X, c[i].Y); ClickAt(status, c[i], L, LU); }
            Tap(5); await Task.Delay(900); var panel = status.Panel; Shot("card", area); Check("clicking it opens the card", panel?.IsOpen == true && panel.Showing == "media" && panel.Content is MediaStack); var card = ((MediaStack)panel.Content).Card; var k = card.Controls;
            if (looks) { player.PlaybackSession.Position = TimeSpan.FromSeconds(52); await Task.Delay(1800); Shot("card", area); Tap(0); await Task.Delay(900); Shot("notices", area); panel.Close(true); await Task.Delay(300); app.ShowPlayer(d); await Task.Delay(1500); Shot("player", b); app.Player?.Leave(); await Task.Delay(500); sheet.Close(); return; }
            var first = info.Media.Current.Now; await Task.Delay(1500); var later = info.Media.Current.Now; Check($"the time runs ({first.TotalSeconds:0.0} to {later.TotalSeconds:0.0})", (later - first).TotalSeconds is > 1.2 and < 1.9); Check($"and matches the player ({player.PlaybackSession.Position.TotalSeconds:0.0} against {info.Media.Current.Now.TotalSeconds:0.0})", Math.Abs((player.PlaybackSession.Position - info.Media.Current.Now).TotalSeconds) < .6); Check($"the wave rises with the sound ({k.Seek.Hills:0.00})", k.Seek.Hills > .01);
            var me = System.Diagnostics.Process.GetCurrentProcess(); var used = me.TotalProcessorTime; var span = System.Diagnostics.Stopwatch.StartNew(); await Task.Delay(4000); me.Refresh(); double load = (me.TotalProcessorTime - used).TotalMilliseconds / span.Elapsed.TotalMilliseconds * 100; Check($"the moving card is light ({load:0.0}% of one core)", load < 25);
            Push(k.Play); await Until(() => !info.Media.Playing); await Task.Delay(900); Check("pause pauses the player", player.PlaybackSession.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Paused && !info.Media.Playing); var still = info.Media.Current.Now; await Task.Delay(400); Check("the time stands still", info.Media.Current.Now == still && panel.IsOpen); Shot("card-paused", area); Push(k.Play); Check("play plays again", await Until(() => info.Media.Playing && player.PlaybackSession.PlaybackState == Windows.Media.Playback.MediaPlaybackState.Playing));
            var seek = k.Seek; typeof(WaveSeek).GetMethod("Go", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).Invoke(seek, new object[] { .5 }); await Task.Delay(900); Check($"seeking moves the player ({player.PlaybackSession.Position.TotalSeconds:0.0} s)", player.PlaybackSession.Position.TotalSeconds is > 43 and < 48 && Math.Abs((player.PlaybackSession.Position - info.Media.Current.Now).TotalSeconds) < 1);
            player.PlaybackSession.Position = TimeSpan.FromSeconds(70); await Until(() => Math.Abs((player.PlaybackSession.Position - info.Media.Current.Now).TotalSeconds) < 1.5, 8000); Check($"a jump made in the app itself is followed ({player.PlaybackSession.Position.TotalSeconds:0.0} against {info.Media.Current.Now.TotalSeconds:0.0})", Math.Abs((player.PlaybackSession.Position - info.Media.Current.Now).TotalSeconds) < 1.5); player.PlaybackSession.Position = TimeSpan.FromSeconds(20); await Task.Delay(500);
            Push(k.ShuffleButton); Check("shuffle reaches the app and lights up", await Until(() => shuffled && info.Media.Current.Shuffle)); Push(k.RepeatButton); Check("repeat reaches the app", await Until(() => looped && info.Media.Current.Repeat != Windows.Media.MediaPlaybackAutoRepeatMode.None));
            if (info.Volume is int loud)
            {
                bool quiet = info.Muted; int other = loud > 1 ? loud - 1 : 1; k.Loudness.Value = other; await Task.Delay(700); int? got = info.Volume; k.Loudness.Value = loud; await Task.Delay(700); Check($"the volume follows the card ({loud} to {got} to {info.Volume})", got == other && info.Volume == loud);
                info.SetVolume(other); await Task.Delay(700); bool follows = (int)Math.Round(k.Loudness.Value) == other; info.SetVolume(loud); await Task.Delay(700); Check("and the card follows the volume keys", follows && (int)Math.Round(k.Loudness.Value) == loud);
                bool listening = manager.GetSessions().Any(x => x.SourceAppUserModelId != mine && x.GetPlaybackInfo().PlaybackStatus == Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing); info.SetMuted(quiet); await Task.Delay(400);
                if (listening) report.AppendLine("skip mute: somebody is listening to music");
                else { Push(k.Mute); await Task.Delay(500); bool flipped = info.Muted != quiet; Push(k.Mute); await Task.Delay(500); if (info.Muted != quiet) info.SetMuted(quiet); Check("mute switches and switches back", flipped && info.Muted == quiet); }
            }
            Push(k.Next); Check("next brings the next song and its colour", await Until(() => info.Media.Current?.Title == "Blue Hour" && info.Media.Current.Art != null && info.Media.Current.Tint.B > 180)); await Task.Delay(700); Shot("card-next", area);
            Push(card.Where); await Task.Delay(700); Shot("card-outputs", area); int outs = card.Outputs?.Count ?? 0; var use = info.Output; Check($"the sound outputs are listed ({outs})", outs > 0 && use != null); if (use != null) Check("choosing the one in use keeps it", await info.Audio.Use(use.Id) && (await info.Audio.Outputs()).First(o => o.Default).Id == use.Id); Push(card.Where); await Task.Delay(300);
            Push(k.Next); await Until(() => info.Media.Current?.Title == "No Cover Here"); await Task.Delay(700); Shot("card-plain", area); Check("a song without cover or artist looks fine too", card.Title == "No Cover Here" && info.Media.Current.Art == null); Push(k.Next); await Until(() => info.Media.Current?.Title.StartsWith("Evening") == true && info.Media.Current.Art != null);

            SystemInfo.Samples = new List<Notice> { new Notice { Id = 1, App = "Photos", Title = "Your memories are ready", Body = "Take a look back at last weekend.", Time = DateTimeOffset.Now }, new Notice { Id = 2, App = "Calendar", Title = "Design review", Body = "Starts in 15 minutes.", Time = DateTimeOffset.Now.AddMinutes(-12) } };
            Tap(0); await Task.Delay(900); Shot("notices", area); var notes = panel.Content as NoticePanel; Check($"the card sits above the notifications and everything fits ({panel.Area.Bottom} of {b.Bottom})", notes?.Media?.IsVisible == true && notes.Count == 2 && panel.Area.Bottom < b.Bottom);
            Push(notes.Media.Card.Big); await Task.Delay(1500); var big = app.Player; Check("full screen opens from the card", big != null && big.IsVisible && big.HasCover && Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(big).Handle); Shot("player", b);
            if (big != null)
            {
                me.Refresh(); used = me.TotalProcessorTime; span.Restart(); await Task.Delay(3000); me.Refresh(); load = (me.TotalProcessorTime - used).TotalMilliseconds / span.Elapsed.TotalMilliseconds * 100; Check($"full screen is light too ({load:0.0}% of one core)", load < 35);
                Push(big.Controls.Play); Check("its pause button works", await Until(() => !info.Media.Playing)); Push(big.Controls.Play); await Until(() => info.Media.Playing); Push(big.Controls.Next); Check("and next changes the picture", await Until(() => big.Title2 == "Blue Hour")); await Task.Delay(1300); Shot("player-next", b);
                if (Native.GetForegroundWindow() == new System.Windows.Interop.WindowInteropHelper(big).Handle) { Native.Escape(); Check("Esc closes it", await Until(() => app.Player == null)); } else { big.Leave(); report.AppendLine("skip Esc: another window has the focus"); }
            }
            // An app that makes sound but says nothing about it: PowerShell playing the same silent tone.
            player.Pause(); await Until(() => !info.Media.Playing);
            using (var plain2 = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("powershell.exe", $"-NoProfile -Command \"(New-Object Media.SoundPlayer '{Path.Combine(folder, "hum.wav")}').PlaySync()\"") { UseShellExecute = false, CreateNoWindow = true }))
            {
                SystemInfo.OnlyProcess = (uint)plain2.Id; to(SpotX(app), b.Top); bool heard = await Until(() => info.Sounding.Count == 1, 9000); Check($"an app that only makes sound is noticed ({info.Sounding.FirstOrDefault()?.Name})", heard);
                if (heard) { Tap(5); await Task.Delay(900); Shot("sound-app", area); var stack = panel.Content as MediaStack; Check("and listed with a mute button", stack?.Others == 1); var a = info.Sounding[0]; await info.MuteApp(a, true); await Task.Delay(1500); bool off = (await info.Audio.Sounding()).FirstOrDefault(x => x.Process == a.Process)?.Muted == true; await info.MuteApp(a, false); await Task.Delay(400); bool on = (await info.Audio.Sounding()).FirstOrDefault(x => x.Process == a.Process)?.Muted == false; Check("muting it works and is undone", off && on); panel.Close(true); await Task.Delay(300); }
                plain2.Kill(); await Until(() => info.Sounding.Count == 0, 4000);
            }
            player.Play(); await Until(() => info.Media.Playing);
            await Task.Delay(400); app.Settings.ShowMedia = false; await Task.Delay(400); to(SpotX(app), b.Top); await Task.Delay(900); Check($"it can be switched off ({status.PillArea.Width})", Math.Abs(status.PillArea.Width - plain) < 30 * d.Scale); app.Settings.ShowMedia = true; await Task.Delay(300);
            player.Pause(); await Until(() => !info.Media.Playing); await Task.Delay(500); Check("the pill shrinks again when the music stops", Math.Abs(status.PillArea.Width - plain) < 30 * d.Scale); player.Source = null; await Task.Delay(300); to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 600); sheet.Close();
        }

        // Real scanning is counted, never named. Everything that would change a connection runs on made-up networks and devices.
        static bool Fits(GlassPanel p, Display d) { p.Content.Measure(new Size(GlassPanel.Narrow, double.PositiveInfinity)); return Math.Abs(p.Content.DesiredSize.Height * d.Scale - p.Area.Height) <= 3 && p.Area.Bottom <= d.Bounds.Bottom; }
        static async Task Connections(App app, Display d, Action<int, int> to, int cx, int cy)
        {
            if (!app.Info.HasWifi) { report.AppendLine("skip Wi-Fi and Bluetooth: this PC has none"); return; }
            var b = d.Bounds; var info = app.Info; var status = app.Statuses[0]; const uint L = 0x201, LU = 0x202; var area = new RECT(cx - (int)(260 * d.Scale), b.Top, cx + (int)(260 * d.Scale), b.Top + (int)(600 * d.Scale)); var sheet = Sheet(area, d.Scale, Tone);
            bool looks = Environment.GetEnvironmentVariable("PILLDOCK_TEST_LOOKS") != null;
            if (!looks)
            {
                await Wireless.Scan(); await Task.Delay(4000); var real = await Wireless.Nearby(); Check($"real networks are found ({real.Count}, {real.Count(w => w.Connected)} connected, {real.Count(w => w.Saved)} saved, {real.Count(w => w.Lock == WifiLock.Password)} with a password, access blocked {Wireless.Blocked})", !info.WifiOn || real.Count > 0); if (info.Network == Link.Wireless) Check("the connected one is the one the pill shows", real.FirstOrDefault(w => w.Connected)?.Name == info.NetworkName || real.FirstOrDefault(w => w.Connected)?.Profile == info.NetworkName);
                bool was = info.BluetoothOn; if (!was && info.HasBluetooth) { await info.SetBluetooth(true); await Until(() => info.BluetoothOn); await Task.Delay(1500); }
                using var air = new Nearby(); air.Search(); await Task.Delay(11000); var devices = air.Devices(); Check($"real Bluetooth is searched ({devices.Count(x => x.Paired)} paired, {devices.Count(x => !x.Paired)} in reach, {devices.Count(x => x.Audio)} for sound, {devices.Count(x => x.Connected)} connected)", !info.BluetoothOn || devices.Count > 0);
                foreach (var a in devices.Where(x => x.Paired && x.Audio)) report.AppendLine($"note: a paired sound device can be asked to connect: {await Task.Run(() => Nearby.Ask(a.Container, true, false))}");
                if (!was && info.BluetoothOn) { await info.SetBluetooth(false); Check("Bluetooth is off again, as before", await Until(() => !info.BluetoothOn)); }
                await Wireless.Scan(); await Task.Delay(4000); report.AppendLine($"note: a second look finds {(await Wireless.Nearby()).Count} networks");
            }
            Wireless.Samples = new List<WifiNetwork>
            {
                new WifiNetwork { Name = "Home", Profile = "Home", Quality = 92, Lock = WifiLock.Password, Connected = true }, new WifiNetwork { Name = "Home 5G", Profile = "Home 5G", Quality = 78, Lock = WifiLock.Password }, new WifiNetwork { Name = "Studio Upstairs", Quality = 64, Lock = WifiLock.Password }, new WifiNetwork { Name = "Coffee Corner", Quality = 47, Lock = WifiLock.Open }, new WifiNetwork { Name = "Campus", Quality = 31, Lock = WifiLock.Work }, new WifiNetwork { Name = "Printer Setup", Quality = 12, Lock = WifiLock.Password },
            };
            Nearby.Samples = new List<NearbyDevice> { new NearbyDevice { Id = "1", Name = "Sample Buds", Paired = true, Connected = true, Audio = true, Kind = 4 }, new NearbyDevice { Id = "2", Name = "Travel Mouse", Paired = true, Kind = 5 }, new NearbyDevice { Id = "3", Name = "Kitchen Speaker", CanPair = true, Audio = true, Kind = 4 }, new NearbyDevice { Id = "4", Name = "Sample Phone", CanPair = true, Kind = 2 } };
            void Tap(int i) { var c = status.TestCenters(); to(c[i].X, c[i].Y); ClickAt(status, c[i], L, LU); }
            to(SpotX(app), b.Top); await Task.Delay(1000); Tap(3); await Task.Delay(1100); var panel = status.Panel; WifiPage W() => (panel.Content as QuickPanel)?.Page as WifiPage; BluetoothPage B() => (panel.Content as QuickPanel)?.Page as BluetoothPage; Shot("wifi", area); Check($"clicking the Wi-Fi symbol shows the networks ({W()?.Rows.Count})", panel?.IsOpen == true && W()?.Rows.Count == 6); Check($"the panel has grown to fit them ({panel.Area.Height})", Fits(panel, d) && panel.Area.Height > 380 * d.Scale);
            PanelRow Net(string n) => W().Rows[n];
            Push(Net("Studio Upstairs").Head); await Task.Delay(600); Shot("wifi-password", area); Check("a protected one asks for its password, ready to type", Net("Studio Upstairs").Open && W().Secret?.IsKeyboardFocusWithin == true && !W().Go.IsEnabled);
            if (looks) { Tap(4); await Task.Delay(1000); Shot("bluetooth", area); Push(B().Rows["3"].Head); await Task.Delay(500); Shot("bluetooth-pair", area); Tap(1); await Task.Delay(800); Shot("quick", area); Push(((QuickPanel)panel.Content).Speakers); await Task.Delay(700); Shot("sound", area); panel.Close(true); await Task.Delay(400); sheet.Close(); return; }
            W().Secret.Password = "wrong password"; Push(W().Go); await Task.Delay(1200); Shot("wifi-wrong", area); Check("a wrong password is said plainly and can be corrected", Net("Studio Upstairs").Detail == "That password didn't work" && Net("Studio Upstairs").Open); W().Secret.Password = "correct horse"; Push(W().Go); await Task.Delay(1300); Check("the right one connects", Net("Studio Upstairs").Detail == "Connected" && !Net("Studio Upstairs").Open && Net("Home").Detail == "Saved");
            Push(Net("Home").Head); await Task.Delay(400); Shot("wifi-saved", area); Push(((System.Windows.Controls.StackPanel)Net("Home").Body.Children[0]).Children.OfType<System.Windows.Controls.Button>().Last()); await Task.Delay(1300); Check("a saved one connects without asking", Net("Home").Detail == "Connected");
            Push(Net("Home 5G").Head); await Task.Delay(300); var forget = ((System.Windows.Controls.StackPanel)Net("Home 5G").Body.Children[0]).Children.OfType<System.Windows.Controls.Button>().First(); Push(forget); await Task.Delay(200); bool asks = Net("Home 5G").Detail == "Saved" && (string)forget.Content != "Forget"; Push(forget); await Task.Delay(700); Check("forgetting asks first", asks && Net("Home 5G").Detail == "Protected");
            Push(W().Back); await Task.Delay(700); Check("back returns to quick settings", (panel.Content as QuickPanel)?.Page == null && panel.IsOpen); Shot("quick", area); Check($"and the panel fits it again ({panel.Area.Height})", Fits(panel, d)); Push(((QuickPanel)panel.Content).Wifi.Main); await Task.Delay(600); Check("and its tile opens the page as well", W() != null); Push(W().Back); await Task.Delay(400); Push(((QuickPanel)panel.Content).Speakers); await Task.Delay(700); Shot("sound", area); Check("so does the arrow beside the volume", (panel.Content as QuickPanel)?.Page is SoundPage sp && sp.Outputs.Count > 0);

            Tap(4); await Task.Delay(1000); Shot("bluetooth", area); Check($"clicking the Bluetooth symbol shows devices ({B()?.Rows.Count})", B()?.Rows.Count == 4); PanelRow Dev(string i) => B().Rows[i];
            Push(Dev("3").Head); await Task.Delay(500); Shot("bluetooth-pair", area); Check("a new device asks to compare the code", Dev("3").Open && B().Yes != null); Check($"the panel fits that too ({panel.Area.Height})", Fits(panel, d)); Push(B().Yes); await Task.Delay(1100); Check("and is paired and connected", Dev("3").Detail == "Connected");
            Push(Dev("4").Head); await Task.Delay(400); Push(((System.Windows.Controls.StackPanel)Dev("4").Body.Children[2]).Children.OfType<System.Windows.Controls.Button>().First()); await Task.Delay(700); Check("cancelling is respected", Dev("4").Detail == "Pairing was cancelled" && !Nearby.Samples[3].Paired);
            Push(Dev("1").Head); await Task.Delay(300); Shot("bluetooth-open", area); Push(((System.Windows.Controls.StackPanel)Dev("1").Body.Children[0]).Children.OfType<System.Windows.Controls.Button>().Last()); await Task.Delay(1000); Check("headphones disconnect", Dev("1").Detail == "Not connected"); Push(Dev("1").Head); await Task.Delay(300); Push(((System.Windows.Controls.StackPanel)Dev("1").Body.Children[0]).Children.OfType<System.Windows.Controls.Button>().Last()); await Task.Delay(1000); Check("and connect again", Dev("1").Detail == "Connected");
            Push(Dev("2").Head); await Task.Delay(300); Shot("bluetooth-mouse", area); panel.Close(true); to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 700); Check("the pill hides again afterwards", !status.OnScreen); sheet.Close();
        }

        static async Task Run(App app)
        {
            Directory.CreateDirectory(folder); File.Delete(Path.Combine(folder, "timeline.txt")); Mark("started"); app.Hub.SimulatedOnly = true; string phoneFile = LinkedPhone.Source; LinkedPhone.Source = null; realPhone = phoneFile; // no test picture ever shows the user's own phone
            var d = Display.All().First(x => x.Primary); var b = d.Bounds; double tone = double.TryParse(Environment.GetEnvironmentVariable("PILLDOCK_TEST_TONE"), out double q) ? q : 0;
            var low = new RECT(b.Left, b.Bottom - (int)(230 * d.Scale), b.Right, b.Bottom); int mid = SpotX(app); var high = new RECT(Math.Max(b.Left, Math.Min(mid - (int)(330 * d.Scale), b.Right - (int)(660 * d.Scale))), b.Top, Math.Min(b.Right, Math.Max(mid + (int)(330 * d.Scale), b.Left + (int)(660 * d.Scale))), b.Top + (int)(120 * d.Scale));
            pattern = Environment.GetEnvironmentVariable("PILLDOCK_TEST_MODE") == "extras"; // fine stripes, so anything unblurred stands out
            bool bare = Environment.GetEnvironmentVariable("PILLDOCK_TEST_MODE") == "memory"; // nothing but the app itself, or its own test windows would be measured too
            var sheets = bare ? new Window[0] : new[] { Sheet(low, d.Scale, tone), Sheet(high, d.Scale, tone) };
            var dock = app.Docks[0]; var status = app.Statuses[0]; int dockFlips = 0, statusFlips = 0;
            dock.Hide.Changed += x => dockFlips++; status.Hide.Changed += x => statusFlips++;
            void To(int x, int y) => app.Hub.Simulate(new POINT { X = x, Y = y });
            int cx = b.Left + b.Width / 2, cy = b.Top + b.Height / 2, edge = b.Bottom - 1; double hide = app.Settings.HideDelay, show = app.Settings.RevealDelay;
            Task Wait(double ms) => Task.Delay((int)ms);

            string mode = Environment.GetEnvironmentVariable("PILLDOCK_TEST_MODE");
            if (mode == "phone" || mode == "row" || mode == "care" || mode == "edges" || mode == "slope" || mode == "ceiling" || mode == "popup" || mode == "looks" || mode == "clicks" || mode == "stress" || mode == "extras" || mode == "soak" || mode == "film" || mode == "panels" || mode == "panelsoak" || mode == "launcher" || mode == "launchsoak" || mode == "real" || mode == "taskbar" || mode == "place" || mode == "media" || mode == "connect" || mode == "keys" || mode == "notes" || mode == "peek" || mode == "memory" || mode == "pages" || mode == "news" || mode == "typing" || mode == "late") { await Wait(200); await Until(() => NativeTaskbar.Settled); To(cx, cy); await Wait(600); if (mode == "late") await Late(app); else if (mode == "phone") await PhoneTest.Run(app, Check, (f, ms) => Until(f, ms), Shot, b); else if (mode == "care") await Care(app, d, To, cx, cy); else if (mode == "row") await Rows(app, d, To); else if (mode == "edges") await Edges(app, low, d, To, cx, cy, edge); else if (mode == "news") await News(app, d, To, cx, cy); else if (mode == "typing") await Typing(app, d); else if (mode == "slope") await Slopes(app, low, d, To, cx, cy, edge); else if (mode == "ceiling") await Ceiling(app, high, d, To, cx, cy); else if (mode == "popup") await Popups(app, high, d, To, cx, cy); else if (mode == "pages") await Pages(app, d); else if (mode == "memory") await Memory(app, d, To, cx, cy); else if (mode == "peek") await Peeks(app, d, To, cx, cy); else if (mode == "keys") await Keys(app, d, To, cx, cy); else if (mode == "notes") await DayNotes(app, d, To, cx, cy); else if (mode == "media") await Media(app, d, To, cx, cy); else if (mode == "connect") await Connections(app, d, To, cx, cy); else if (mode == "place") await Place(app, d, To, cx, cy); else if (mode == "taskbar") await Taskbar(app, d); else if (mode == "real") await RealClicks(app, d, To, cx, cy); else if (mode == "launchsoak") await LaunchSoak(app, d, To, cx, cy); else if (mode == "launcher") await Launchers(app, d, To, cx, cy); else if (mode == "panelsoak") await PanelSoak(app, d, To, cx, cy); else if (mode == "panels") await Panels(app, d, To, cx, cy); else if (mode == "film") await Film(app, low, d, To, cx, cy, edge); else if (mode == "soak") await Soak(app, To, cx, cy, edge); else if (mode == "extras") await Extras(app, low, d, To, cx, cy, edge); else if (mode == "stress") await Stress(app, low, high, d); else if (mode == "looks") await Looks(app, low, high, To, cx, edge, b.Right); else await Clicks(app, low, To, cx, edge); foreach (var s in sheets) s.Close(); return; }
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
