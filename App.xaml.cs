using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock
{
    // Wires the services to the pills and keeps them in step with settings, displays and Explorer.
    public partial class App : Application
    {
        Mutex single; EventWaitHandle openSettings;
        TaskbarStyler styler; MenuHost menus;
        internal SettingsWindow settingsWindow;
        System.Windows.Forms.NotifyIcon tray;
        readonly DispatcherTimer save = Once(500), displays = Once(400), explorer = Once(1500), adapt = Once(250), idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        bool applyQueued, ending; internal WinKey Key { get; private set; }

        internal Settings Settings; internal MessageHub Hub; internal AppTracker Apps; internal SystemInfo Info;
        internal readonly List<DockOverlay> Docks = new List<DockOverlay>();
        internal readonly List<StatusOverlay> Statuses = new List<StatusOverlay>();
        IEnumerable<PillOverlay> Pills => Docks.Cast<PillOverlay>().Concat(Statuses);

        static DispatcherTimer Once(double ms) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (s, e) => t.Stop(); return t; }
        static void Again(DispatcherTimer t) { t.Stop(); t.Start(); }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            openSettings = new EventWaitHandle(false, EventResetMode.AutoReset, "PillDock.OpenSettings");
            single = new Mutex(true, "PillDock.SingleInstance", out bool first);
            // Starting PillDock again opens the settings of the copy that is already running.
            if (!first) { openSettings.Set(); Shutdown(); return; }
            ThreadPool.RegisterWaitForSingleObject(openSettings, (s, t) => Dispatcher.BeginInvoke(new Action(ShowSettings)), null, -1, false);

            // Put the taskbar back at once, then let the process end; the watchdog restarts it.
            DispatcherUnhandledException += (s, a) => { Log.Error("crash", a.Exception); RestoreTaskbar(); };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => { Log.Error("crash", a.ExceptionObject as Exception); RestoreTaskbar(); };

            GlassEngine.Initialize();
            bool firstRun = !Settings.Exists;
            Settings = Settings.Load(); styler = new TaskbarStyler(Settings); menus = new MenuHost();
            Hub = new MessageHub(); Apps = new AppTracker(Hub); Info = new SystemInfo();

            Hub.PointerMoved += p => { foreach (var o in Pills) o.PointerMoved(p); };
            Hub.DisplaysChanged += () => Again(displays); Hub.WokeUp += () => { Again(displays); Info.Refresh(); };
            Hub.WallpaperOrThemeChanged += () => { Again(adapt); NativeTaskbar.Disturbed(); }; Hub.ExplorerRestarted += () => Again(explorer); Hub.SessionEnding += RestoreTaskbar;
            Apps.ForegroundChanged += () => { foreach (var o in Pills) o.Hide.Reconsider(); foreach (var o in Pills) o.Panel?.FrontChanged(); Again(adapt); };
            GlassEngine.DeviceReset += () => Again(displays);
            displays.Tick += (s, a) => Rebuild();
            explorer.Tick += (s, a) => ApplyTaskbar();
            adapt.Tick += (s, a) => { foreach (var o in Pills) if (o.Hide.Shown) o.Adapt(); };
            idle.Tick += (s, a) => Rested();
            save.Tick += (s, a) => Settings.Save();
            Settings.PropertyChanged += (s, a) => { Again(save); if (a.PropertyName == nameof(Settings.Pins)) Docks.ForEach(d => d.PinsChanged()); else if (a.PropertyName != nameof(Settings.StartPins) && a.PropertyName != nameof(Settings.ShowPhone)) QueueApply(); };

            Watchdog.Launch(); Rebuild();
            if (firstRun) { Settings.Save(); if (!e.Args.Contains("--quiet")) ShowSettings(); }
            // Have apps and pins ready before Start is first opened, without slowing down sign-in.
            var warm = Once(4000); warm.Tick += (s, a) => LauncherPanel.Warm(Settings); warm.Start();
            Dev.SelfTest.RunIfAsked(this);
        }

        // Dragging a slider fires many changes; one redraw per frame is plenty.
        void QueueApply()
        {
            if (applyQueued) return;
            applyQueued = true; Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { applyQueued = false; Rebuild(); }));
        }

        // Creates, updates or removes pills so they match the settings and the connected displays.
        void Rebuild()
        {
            Motion.Speed = Settings.AnimationSpeed / 100;
            var all = Display.All(); var use = Settings.AllDisplays ? all : all.Where(d => d.Primary).ToList();
            Match(Docks, Settings.DockEnabled, d => new DockOverlay(Settings, d, menus, Apps, ShowSettings));
            Match(Statuses, Settings.StatusEnabled, d => new StatusOverlay(Settings, d, menus, Info, ShowSettings, () => ShowPlayer(d)));
            foreach (var o in Pills) o.HoldForSettings(settingsWindow?.Preview == true);
            // The key opens our Start only while there is a dock to open it from.
            bool take = Settings.WindowsKey && Docks.Count > 0; if (take && Key == null) Key = new WinKey(() => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(StartKey))); else if (!take && Key != null) { Key.Dispose(); Key = null; }
            idle.IsEnabled = Settings.PlayerAfter != PlayerWait.Never; ApplyTaskbar();

            void Match<T>(List<T> have, bool enabled, Func<Display, T> make) where T : PillOverlay
            {
                var wanted = enabled ? use : new List<Display>();
                foreach (var o in have.Where(o => !wanted.Any(d => d.Handle == o.Display.Handle)).ToList()) { o.Dispose(); have.Remove(o); }
                foreach (var d in wanted)
                {
                    var o = have.FirstOrDefault(x => x.Display.Handle == d.Handle);
                    if (o == null) have.Add(make(d)); else o.Apply(d);
                }
            }
        }

        // Opens or closes Start on the display the pointer is on.
        void StartKey()
        {
            Native.GetCursorPos(out var p); var dock = Docks.FirstOrDefault(d => d.Display.Bounds.Contains(p)) ?? Docks.FirstOrDefault(); if (dock == null || ending) return;
            Player?.Leave(); foreach (var s in Statuses) s.Panel?.Close(false); Native.MayComeForward(); dock.OpenStart();
        }

        // ---- the full-screen player

        internal PlayerScreen Player { get; private set; }
        internal void ShowPlayer(Display d)
        {
            if (Player != null || Info.Media.Current == null) return;
            Player = new PlayerScreen(Info, d); Player.Closed += (s, a) => Player = null; Player.Show();
        }
        // Music is playing and nobody has touched the PC for a while. Films and full-screen apps are left alone.
        void Rested()
        {
            var t = Info.Media.Current; if (Player != null || t?.Playing != true || t.Video || PlayerScreen.Idle < TimeSpan.FromMinutes(Settings.PlayerAfter == PlayerWait.TwoMinutes ? 2 : 5)) return;
            var d = Display.All().FirstOrDefault(x => x.Primary); if (d != null && !Native.FullScreenOn(d)) ShowPlayer(d);
        }

        void ApplyTaskbar()
        {
            if (Settings.DockEnabled) { styler.Stop(); NativeTaskbar.TakeOver(); }
            else { NativeTaskbar.Restore(); if (Settings.TrimTaskbar) styler.Start(); else styler.Stop(); }

            NativeTaskbar.WhenSettled(ApplyTray); // adding an icon waits for Explorer too
        }

        void ApplyTray()
        {
            // The Windows tray is out of sight behind the dock, so the icon is only useful without it.
            if (ending) return;
            if (!Settings.DockEnabled && tray == null)
            {
                tray = new System.Windows.Forms.NotifyIcon { Icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath), Visible = true, Text = "PillDock" };
                tray.ContextMenuStrip = new System.Windows.Forms.ContextMenuStrip();
                tray.ContextMenuStrip.Items.Add("PillDock settings", null, (s, a) => ShowSettings());
                tray.ContextMenuStrip.Items.Add("Exit PillDock", null, (s, a) => Shutdown());
            }
            else if (Settings.DockEnabled && tray != null) { tray.Dispose(); tray = null; }
        }

        internal void ShowSettings()
        {
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow(Settings);
                settingsWindow.PreviewChanged += Hold; settingsWindow.Closed += (s, a) => { settingsWindow = null; Hold(); };
                settingsWindow.Show(); Hold();
            }
            settingsWindow.Activate();
            void Hold() { foreach (var o in Pills) o.HoldForSettings(settingsWindow?.Preview == true); }
        }

        void RestoreTaskbar()
        {
            try { styler?.Stop(); NativeTaskbar.Restore(true); } catch (Exception ex) { Log.Error("restore", ex); }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ending = true;
            // Settings is null in a second instance, which must not touch the first one's taskbar.
            if (Settings != null)
            {
                Settings.Save(); Key?.Dispose(); idle.Stop(); Player?.Close(); foreach (var o in Pills.ToList()) o.Dispose();
                RestoreTaskbar(); tray?.Dispose(); Hub.Dispose();
            }
            base.OnExit(e);
        }
    }
}
