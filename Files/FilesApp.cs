using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;

namespace PillDock.Files
{
    // PillDock Files runs in a process of its own: the dock stays small, and a file that brings a window down never takes the dock with it. All its
    // windows share that one process; starting it again only tells the running one what to open.
    static class FilesApp
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int process);
        public const string Argument = "--files"; const string Line = "Files"; static Settings settings; static Memory memory; static Mutex single;

        // How long the start took, step by step; for the tests.
        internal static readonly List<string> Marks = new List<string>(); static readonly bool timed = Environment.GetEnvironmentVariable("PILLDOCK_FILES") == "start";
        internal static void Mark(string what) { if (timed && Marks.Count < 12) Marks.Add($"{what} {(DateTime.Now - System.Diagnostics.Process.GetCurrentProcess().StartTime).TotalMilliseconds:0}"); }

        // From the command line to a place and, maybe, something to select in it. Understands what Windows and other programs hand over, also "/select,C:\a.txt".
        internal static (string place, string select) Read(string arg)
        {
            var a = (arg ?? "").Trim().Trim('"'); if (a.StartsWith("/select,", StringComparison.OrdinalIgnoreCase)) { var f = a[8..].Trim('"'); return (Path.GetDirectoryName(f), f); } if (a == Bin.Place || a.Equals("shell:RecycleBinFolder", StringComparison.OrdinalIgnoreCase)) return (Bin.Place, null); if (a.Length == 0) return (null, null);
            if (a.StartsWith("file:", StringComparison.OrdinalIgnoreCase) && Uri.TryCreate(a, UriKind.Absolute, out var u)) a = u.LocalPath; if (a.Contains("{20D04FE0-3AEA-1069-A2D8-08002B30309D}", StringComparison.OrdinalIgnoreCase) && a.StartsWith("::")) return (null, null); // This PC: the drives are in the sidebar
            if (a.StartsWith("::") || a.StartsWith("shell:", StringComparison.OrdinalIgnoreCase)) return (ShellHelp.Resolve(a) ?? "?" + a, null); if (a.Length == 2 && a[1] == ':') a += "\\"; if (a.Length > 3) a = a.TrimEnd('\\'); return File.Exists(a) && !Archives.Is(a) ? (Path.GetDirectoryName(a), a) : (a, null);
        }

        public static void Run(string[] args)
        {
            var (place, select) = Read(args.FirstOrDefault()); if (place?.StartsWith('?') == true) { AllowSetForegroundWindow(-1); ShellHelp.InExplorer(place[1..]); return; } // Control Panel and the like are not folders; Explorer shows those
            if (args.FirstOrDefault() == "--closing") { Wire.Ask(Line, "close", 1500); return; }
            single = new Mutex(true, "PillDock.Files" + (Environment.GetEnvironmentVariable("PILLDOCK_LINE") ?? ""), out bool first); if (!first) { AllowSetForegroundWindow(-1); for (int i = 0; i < 10; i++) if (Wire.Ask(Line, JsonSerializer.Serialize(new[] { "open", place, select }), 500) != null) return; return; }
            Mark("program"); RenderOptions.ProcessRenderMode = RenderMode.SoftwareOnly;
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            app.DispatcherUnhandledException += (s, e) => { Log.Error("files crash", e.Exception); foreach (var w in FilesWindow.All) { memory.Tabs = w.Places_(); memory.Reopen = DateTime.UtcNow; memory.Save(); } };
            app.Startup += (o, a) =>
            {
                Mark("wpf"); GlassEngine.Initialize(true); Mark("glass engine"); settings = Settings.Load(); memory = Memory.Load(); Motion.Speed = settings.AnimationSpeed / 100; Teller.Start(); Jobs.Changed += Leave;
                // Left alone for a while, it hands its memory back, as the dock does.
                bool rested = false; int quiet = 0; var rest = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(10) }; rest.Tick += (x, y) => { Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out uint who); if (who == Environment.ProcessId || Jobs.Busy) { quiet = 0; rested = false; } else if (++quiet >= 3 && !rested) { rested = true; Thumbs.Clear(); _ = Thrift.Rest(); } }; rest.Start();
                // After an update or a crash the windows come back as they were.
                bool again = memory.Reopen > DateTime.UtcNow.AddMinutes(-3) && memory.Tabs.Count > 0; memory.Reopen = default; var w = Make(again ? memory.Tabs.Concat(place == null ? Array.Empty<string>() : new[] { place }) : new[] { place }); if (select != null) w.View.Go(place, select); else Expect(place); Mark("window made"); w.Arrived += Once; void Once() { w.Arrived -= Once; Mark("folder shown"); GlassEngine.PrepareToDraw(); }
                Dev.FilesTest.RunIfAsked(w); var ui = Dispatcher.CurrentDispatcher; Wire.Listen(Line, line => Told(ui, line)); System.Threading.Tasks.Task.Run(() => { FastCopy.ClearUp(); Archives.TidyTemp(); });
            };
            app.Run(); GC.KeepAlive(single);
        }

        static string Told(Dispatcher ui, string line)
        {
            if (line == "busy") return Jobs.Busy ? "yes" : "no";
            if (line == "close") { if (Jobs.Busy) return "busy"; ui.BeginInvoke(new Action(() => { var all = FilesWindow.All.ToList(); if (all.Count > 0) { memory.Reopen = DateTime.UtcNow; } foreach (var w in all) w.Window.Close(); Application.Current.Shutdown(); })); return "closing"; }
            try { var a = JsonSerializer.Deserialize<string[]>(line); ui.BeginInvoke(new Action(() => { if (a[2] == null) Expect(a[1]); Open(new[] { a[1] }, false, a[2]); })); return "ok"; } catch (JsonException) { return "?"; }
        }

        static FilesWindow Make(IEnumerable<string> places) { var w = new FilesWindow(settings, memory, places); w.Closed += Leave; return w; }
        // A folder that is already open comes to the front. Otherwise it gets a tab in the window used last, or a window of its own.
        public static void Open(string[] places, bool window, string select = null)
        {
            var w = FilesWindow.All.LastOrDefault(); if (window || w == null) { w = Make(places); if (select != null) w.View.Go(places[0], select); w.Show(); GlassEngine.PrepareToDraw(); return; }
            foreach (var p in places) if (select != null && Names.Same(w.Folder, p)) w.View.Go(p, select); else if (p == null || !Names.Same(w.Folder, p)) w.NewTab(p ?? Places.Home, true, select); w.Focus();
        }
        // Opened by another program: it may want to have a file selected there in a moment.
        static void Expect(string place) { if (place == null || place == Bin.Place || !Default.On) return; var ui = Application.Current.Dispatcher; Reveal.Await(place, 10000, file => ui.BeginInvoke(new Action(() => Open(new[] { Path.GetDirectoryName(file) }, false, file)))); }
        // The process ends with its last window, but never in the middle of copying.
        static void Leave() { if (FilesWindow.All.Count == 0 && !Jobs.Busy) Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (FilesWindow.All.Count == 0 && !Jobs.Busy) Application.Current.Shutdown(); })); }

        // For the dock: starts it, or opens a tab in it.
        public static void Launch(string place = null, string select = null)
        {
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath, Argument + (select != null ? $" \"/select,{select}\"" : place != null ? $" \"{place}\"" : "")) { UseShellExecute = false })?.Dispose(); } catch (System.ComponentModel.Win32Exception ex) { Log.Error("files", ex); }
        }
        static bool Running { get { if (!Mutex.TryOpenExisting("PillDock.Files", out var m)) return false; m.Dispose(); return true; } }
        // Before an update or when PillDock is removed. False while something is being copied. Waits for the disk, so not for a window's own thread.
        public static bool MakeWay() { if (!Running) return true; var answer = Wire.Ask(Line, "close", 1500); if (answer == "busy") return false; for (int i = 0; i < 60 && Running; i++) Thread.Sleep(100); return !Running; }
        public static void ComeBack() { if (Memory.Load().Reopen > DateTime.UtcNow.AddMinutes(-3)) Launch(); }
    }
}
