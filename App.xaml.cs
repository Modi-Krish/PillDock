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
        Mutex single; EventWaitHandle openSettings, exit; internal bool HandingOver { get; private set; }
        TaskbarGlass glass; MenuHost menus;
        internal SettingsWindow settingsWindow;
        System.Windows.Forms.NotifyIcon tray;
        readonly DispatcherTimer save = Once(500), displays = Once(400), explorer = Once(1500), adapt = Once(250), idle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) };
        bool applyQueued, ending; internal WinKey Key { get; private set; } internal Clips Clips { get; private set; } internal Moments Moments { get; private set; } internal Moment Moment { get; private set; } internal Switcher Switcher { get; private set; }

        internal Settings Settings; internal MessageHub Hub; internal AppTracker Apps; internal SystemInfo Info;
        internal readonly List<DockOverlay> Docks = new List<DockOverlay>(); internal readonly List<StandOverlay> Stands = new List<StandOverlay>(); // our Start needs one or the other
        IEnumerable<BottomOverlay> Floor => Docks.Cast<BottomOverlay>().Concat(Stands);
        internal readonly List<StatusOverlay> Statuses = new List<StatusOverlay>(); internal NoticePopup Popup { get; private set; } Toasts toasts; bool testing;
        IEnumerable<PillOverlay> Pills => Floor.Cast<PillOverlay>().Concat(Statuses);

        static DispatcherTimer Once(double ms) { var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) }; t.Tick += (s, e) => t.Stop(); return t; }
        static void Again(DispatcherTimer t) { t.Stop(); t.Start(); }

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);
            openSettings = new EventWaitHandle(false, EventResetMode.AutoReset, "PillDock.OpenSettings");
            single = new Mutex(true, "PillDock.SingleInstance", out bool first);
            // Starting PillDock again opens the settings of the copy that is already running.
            if (!first)
            {
                // Somebody opened a newer file they downloaded themselves: offer to put it in place of the one that runs.
                if (Setup.OneFile && Setup.Running(out string there) is Version v && v < Setup.Parse(Setup.Version) && MessageBox.Show($"PillDock {v} is running. Replace it with version {Setup.Version}? Your settings are kept.", "PillDock", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                {
                    if (Setup.AskToEnd()) { if (string.Equals(there, Setup.Home, StringComparison.OrdinalIgnoreCase)) Setup.Install(PillDock.Startup.Is(Setup.Home)); else System.Diagnostics.Process.Start(Environment.ProcessPath)?.Dispose(); }
                    else MessageBox.Show("Please exit PillDock first: right-click an icon in the dock and choose Exit PillDock. Then open this file again.", "PillDock");
                }
                else openSettings.Set();
                Shutdown(); return;
            }
            ThreadPool.RegisterWaitForSingleObject(openSettings, (s, t) => Dispatcher.BeginInvoke(new Action(ShowSettings)), null, -1, false);

            exit = new EventWaitHandle(false, EventResetMode.AutoReset, Setup.ExitEvent); ThreadPool.RegisterWaitForSingleObject(exit, (s, t) => Dispatcher.BeginInvoke(new Action(() => Shutdown())), null, -1, true);

            // Put the taskbar back at once, then let the process end; the watchdog restarts it.
            DispatcherUnhandledException += (s, a) => { Log.Error("crash", a.Exception); RestoreTaskbar(); };
            AppDomain.CurrentDomain.UnhandledException += (s, a) => { Log.Error("crash", a.ExceptionObject as Exception); RestoreTaskbar(); };

            // The few ordinary controls are light enough to draw without the graphics card; the glass itself is drawn by Windows.
            System.Windows.Media.RenderOptions.ProcessRenderMode = System.Windows.Interop.RenderMode.SoftwareOnly;
            bool firstRun = !Settings.Exists; testing = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PILLDOCK_SELFTEST")); Settings = Settings.Load();
            // Nothing on the PC changes before the terms are accepted.
            if (Settings.TermsAccepted < Terms.Version && !testing)
            {
                // Also settles in a copy from before there was an installer.
                if (e.Args.Contains("--updated")) { NativeTaskbar.Restore(true); Updater.SayAlive(); }
                ShutdownMode = ShutdownMode.OnExplicitShutdown; var w = new WelcomeWindow(Setup.OneFile && !Setup.Installed && !Store.Beside, firstRun || PillDock.Startup.Used, Settings.TermsAccepted > 0);
                bool settled = false; Exception trouble = null;
                if (w.Installs) w.Install = async () =>
                {
                    Settings.TermsAccepted = Terms.Version; Settings.AutoUpdate = w.Updates; Settings.Save(); Release(); bool with = w.WithWindows;
                    try { await System.Threading.Tasks.Task.Run(() => Setup.Install(with)); settled = true; } catch (Exception ex) when (ex is System.IO.IOException || ex is UnauthorizedAccessException || ex is System.ComponentModel.Win32Exception) { trouble = ex; }
                };
                // Without a clear yes, PillDock ends here.
                if (w.ShowDialog() != true) { Settings = null; Release(); Store.LeaveNothing(); Shutdown(); return; }
                Settings.TermsAccepted = Terms.Version; Settings.AutoUpdate = w.Updates; Settings.Save();
                if (settled) { Settings = null; Shutdown(); return; }
                if (trouble != null) { Log.Error("install", trouble); MessageBox.Show("PillDock couldn't be copied to your programs folder, so it runs from where it is now.\n\n" + trouble.Message, "PillDock"); single = new Mutex(true, "PillDock.SingleInstance"); }
                else if (firstRun || w.WithWindows != PillDock.Startup.Used) PillDock.Startup.Enabled = w.WithWindows;
            }
            Settings.Introduce(); GlassEngine.Initialize(); menus = new MenuHost();
            Hub = new MessageHub(); Hub.StartAsked += () => StartKey("start"); glass = new TaskbarGlass(Settings, Hub.Handle); Hub.IconAsked += glass.Picture; glass.GaveUp += () => Dispatcher.BeginInvoke(new Action(() => { Settings.TrimTaskbar = false; if (tray != null) tray.ShowBalloonTip(8000, "Taskbar glass is off", "Windows Explorer restarted twice, so PillDock gave you the plain taskbar back. You can turn the glass on again in Settings.", System.Windows.Forms.ToolTipIcon.Info); }));
            Apps = new AppTracker(Hub); Info = new SystemInfo();

            Hub.PointerMoved += (p, push) => { foreach (var o in Pills) o.PointerMoved(p, push); Moment.PointerMoved(p); };
            Hub.Places = () => Pills.Select(o => o.Watched).Append(Moment.IsOpen ? Moment.Area : default).ToArray();
            Works.Start(); Clips = new Clips(Hub.Handle) { On = Settings.ClipHistory }; Hub.ClipboardChanged += () => Clips.Heard(); Switcher = new Switcher(Settings);
            Popup = new NoticePopup(Settings, Info, d => { var o = Statuses.FirstOrDefault(x => x.Display.Handle == d.Handle); bool open = o?.Panel?.IsOpen == true; return (o?.Hide.Shown == true ? o.PillArea : null, open ? o.Panel.Area : null, open && o.Panel.Showing is "notices" or "date" || Docks.Any(x => x.Panel is { IsOpen: true, Content: DayPanel { Tab: "notices" } })); }); Popup.Changed += Used;
            Quiet.Start(Settings); Senses senses = testing ? null : new Senses(); Exit += (s, a) => senses?.Dispose(); Senses.Began += (camera, who) => { if (Settings.ShowSenses) Moment.Show("sense", camera ? "\uE722" : "\uE720", camera ? "Camera in use" : "Microphone in use", who, null, null, false, 3200); };
            Countdown.Ended += focus => { Moment.Show("timer", "\uE916", focus ? "Time for a break" : "Time is up", focus ? "You have concentrated long enough" : null, null, null, true, 7000, true); Chime.Play(Settings.NoticeSound == NoticeSound.Off ? NoticeSound.Chime : Settings.NoticeSound); };
            Quiet.Ended += () => Moment.Show("quiet", "\uEA8F", "Do not disturb has ended", null, null, null, false, 3200);
            Moment = new Moment(Settings, d => { var pill = Statuses.FirstOrDefault(x => x.Display.Handle == d.Handle); return (Popup.On?.Handle == d.Handle ? Popup.Area : pill?.Hide.Shown == true ? pill.PillArea : null, pill?.IsDark ?? true); }); Moment.Opened += Hub.Watch;
            Moments = new Moments(Info, Hub, Moment, () => Pills.Any(o => o.Panel?.IsOpen == true) || Player != null, () => { if (Statuses.FirstOrDefault() is StatusOverlay top) top.OpenWork(); else Docks.FirstOrDefault()?.OpenWork(); });
            Hub.DisplaysChanged += () => Again(displays); Hub.WokeUp += () => { Again(displays); Info.Refresh(); Quiet.Woke(); Countdown.Woke(); };
            Hub.WallpaperOrThemeChanged += () => { Again(adapt); NativeTaskbar.Disturbed(); if (glass.On) Again(explorer); }; Hub.ExplorerRestarted += () => Again(explorer); Hub.SessionEnding += RestoreTaskbar;
            Apps.ForegroundChanged += () => { Feel(); foreach (var o in Pills) o.Hide.Reconsider(); foreach (var o in Pills) o.Panel?.FrontChanged(); Again(adapt); };
            GlassEngine.DeviceReset += () => Again(displays);
            displays.Tick += (s, a) => Rebuild();
            explorer.Tick += (s, a) => { ApplyTaskbar(); foreach (var o in Pills) o.Strip?.Hold(true); };
            adapt.Tick += (s, a) => { Feel(); if (Backdrop.Recheck(Info.EnergySaver)) foreach (var o in Pills) o.ProveAgain(); foreach (var o in Pills) if (o.Hide.Shown) o.Adapt(); Ground.Stirred(); };
            Backdrop.Changed += () => { foreach (var o in Pills) { o.Panel?.Redraw(); o.Redraw(); } if (glass.On) Again(explorer); }; bool saving = false; Info.Changed += () => { if (saving != Info.EnergySaver) { saving = Info.EnergySaver; Again(adapt); } };
            idle.Tick += (s, a) => Rested(); still.Tick += (s, a) => Settle(); Again(still);
            save.Tick += (s, a) => Settings.Save(false);
            Settings.PropertyChanged += (s, a) => { Again(save); if (a.PropertyName == nameof(Settings.ClipHistory)) Clips.On = Settings.ClipHistory; if (a.PropertyName == nameof(Settings.Pins)) Docks.ForEach(d => d.PinsChanged()); else if (a.PropertyName != nameof(Settings.StartPins) && a.PropertyName != nameof(Settings.ShowPhone) && a.PropertyName != nameof(Settings.AutoUpdate) && a.PropertyName != nameof(Settings.TermsAccepted) && a.PropertyName != nameof(Settings.QuietUntil) && a.PropertyName != nameof(Settings.NoticeSound)) QueueApply(); };

            Watchdog.Launch(); Rebuild(); if (e.Args.Contains("--updated")) Files.FilesApp.ComeBack(); if (e.Args.Contains("--installed")) Setup.Register();
            if (firstRun || e.Args.Contains("--installed")) { Settings.Save(); if (!e.Args.Contains("--quiet")) ShowSettings(); }
            if (!testing || Environment.GetEnvironmentVariable("PILLDOCK_TEST_FEED") != null) StartUpdates(e.Args.Contains("--updated"));
            // Have apps and pins ready before Start is first opened, without slowing down sign-in.
            var warm = Once(4000); warm.Tick += (s, a) => { LauncherPanel.Warm(Settings); Rehearse(); }; warm.Start(); Pulse.Start();
            Dev.SelfTest.RunIfAsked(this);
        }

        // In the middle of a change no window is in front at all; it is asked again a moment later.
        bool blind;
        void Feel()
        {
            Log.At = "who is in front"; var f = Native.GetForegroundWindow(); if (testing || f == IntPtr.Zero) return; bool now = Native.Above(f); if (now != blind) Log.Trace($"in front: a program {(now ? "with more rights" : "like us")}"); blind = now; foreach (var o in Pills) o.Blind = now;
        }

        // The first panel after a start is by far the slowest, because everything that draws it is used for the first time. So one opens where nobody sees it.
        async void Rehearse()
        {
            if (ending || Pills.Any(o => o.Panel != null)) return;
            var nowhere = new Display { Bounds = new RECT(-9000, -9000, -7000, -7500), Scale = Display.All().Select(d => d.Scale).FirstOrDefault(1) };
            Log.At = "rehearsal"; var p = new GlassPanel(true) { Dark = true }; await Dispatcher.Yield(DispatcherPriority.Background); if (ending) return;
            p.Show("rehearsal", new NoticePanel(Info, null, 700, true), new GlassLook { Dark = true }, nowhere, -8000, -8900, false, true, GlassPanel.Narrow);
            await System.Threading.Tasks.Task.Delay(300); if (ending) return; p.Close(false); await System.Threading.Tasks.Task.Delay(500); p.Dispose(); Used();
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
            Match(Docks, Settings.DockEnabled, d => Watched(new DockOverlay(Settings, d, menus, Apps, ShowSettings, Info, Clips, () => ShowPlayer(d))));
            Match(Stands, Settings.Taskbar == TaskbarKind.Glass, d => Watched(new StandOverlay(Settings, d, menus)));
            Match(Statuses, Settings.TopPill, d => Watched(new StatusOverlay(Settings, d, menus, Info, Apps, ShowSettings, () => ShowPlayer(d))));
            T Watched<T>(T o) where T : PillOverlay { o.Hide.Changed += on => { Used(); Hub.Watch(); if (o is StatusOverlay) { if (on) { Moment.Close(); Quiet.Look(); } Popup.Place(); } }; o.PanelClosed += () => { Used(); Popup.Place(); }; o.PanelOpened += () => { if (o.Panel.Content is DayPanel { Tab: "notices" }) Popup.Clear(); if (o is StatusOverlay) { if (o.Panel.Showing is "notices" or "date") Popup.Clear(); else Popup.Place(); } }; return o; }
            foreach (var o in Pills) o.HoldForSettings(settingsWindow?.Preview == true);
            // The key opens our Start only while there is a dock to open it from.
            bool dock = Floor.Any(), take = dock && (Settings.WindowsKey || Settings.EmojiKey || Settings.ClipKey) || Settings.SwitchWindows || Settings.GlassSettings; if (take && Key == null) Key = new WinKey(what => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => Pressed(what)))); else if (!take && Key != null) { Key.Dispose(); Key = null; }
            if (Key != null) { Key.Start = dock && Settings.WindowsKey; Key.Emoji = dock && Settings.EmojiKey; Key.Copied = dock && Settings.ClipKey; Key.Switch = Settings.SwitchWindows; Key.Control = Settings.GlassSettings; }
            idle.IsEnabled = Settings.PlayerAfter != PlayerWait.Never; Phone.Phones.Apply(Settings.PhoneRemote, Settings.PhoneBluetooth, Moment, Info); ApplyTaskbar(); HearToasts(Settings.NoticePopups && !testing); Hub.Watch(); Feel();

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

        // The self-test only listens while it sends notifications of its own, so nobody's real ones end up in its pictures.
        internal void HearToasts(bool on) { if (on && toasts == null) toasts = new Toasts(t => { Codes.Heard(t.Title, t.Body); return Quiet.Own || Popup.Show(t); }, k => Popup.Went(k), () => { if (!Quiet.Own) Chime.ForNotice(Info.Audio, Settings.NoticeSound); }); else if (!on && toasts != null) { toasts.Dispose(); toasts = null; } }

        void Pressed(string what) { if (ending) return; if (what is "next" or "back" or "done" or "cancel") { foreach (var o in Pills) if (what == "next") o.Panel?.Close(false); Switcher.Press(what); Used(); } else if (what == "settings") { Player?.Leave(); Native.MayComeForward(); WindowsSettings(); } else StartKey(what); }

        // Opens or closes Start, emoji or what was copied, on the display the pointer is on.
        void StartKey(string what)
        {
            Native.GetCursorPos(out var p); var dock = Floor.FirstOrDefault(d => d.Display.Bounds.Contains(p)) ?? Floor.FirstOrDefault(); if (dock == null || ending) return;
            Player?.Leave(); foreach (var s in Statuses) s.Panel?.Close(false); Native.MayComeForward(); if (what == "start") dock.OpenStart(); else dock.OpenPick(what, Clips);
        }

        // ---- saving memory

        readonly DispatcherTimer still = Once(20000); bool rested;
        // Starts the wait again whenever something of PillDock is used.
        void Used() { rested = false; Again(still); }
        void Settle() { if (rested || Player != null || Popup.IsOpen || settingsWindow != null || CareWindow.Open != null || PcSettings.Open != null || Docks.Any(d => d.Peek?.IsOpen == true) || Pills.Any(o => o.Panel?.IsOpen == true || o.Hide.Shown && o.Hide.Automatic)) { if (!rested) Again(still); return; } rested = true; foreach (var o in Pills) o.Tidy(); Popup.Tidy(); Chime.Tidy(); _ = Thrift.Rest(); }

        // ---- updates

        // Looks for a new version a minute after the start and then every six hours, and changes over when nobody would notice.
        void StartUpdates(bool updated)
        {
            var here = Once(3000); here.Tick += (s, a) => Updater.Arrived(updated); here.Start();
            bool hurry = Environment.GetEnvironmentVariable("PILLDOCK_TEST_FEED") != null; // the update test doesn't wait for a quiet evening
            var look = new DispatcherTimer { Interval = hurry ? TimeSpan.FromSeconds(6) : TimeSpan.FromMinutes(1) }; look.Tick += (s, a) => { look.Interval = TimeSpan.FromHours(6); System.Threading.Tasks.Task.Run(Cleaner.Expire); if (Settings.AutoUpdate) _ = Updater.Check(true); }; look.Start();
            var quiet = new DispatcherTimer { Interval = TimeSpan.FromSeconds(hurry ? 2 : 30) }; quiet.Tick += (s, a) => { if (Settings.AutoUpdate && Updater.Ready && (hurry || Unused())) UpdateNow(); }; quiet.Start();
        }
        bool Unused() => PlayerScreen.Idle > TimeSpan.FromMinutes(3) && Player == null && settingsWindow == null && !Pills.Any(o => o.Panel?.IsOpen == true) && !Display.All().Any(Native.FullScreenOn);
        bool offering;
        internal async void UpdateNow()
        {
            if (!Updater.Ready || HandingOver || offering) return; offering = true;
            // Never in the middle of copying. Open folders are closed and come back right after the update.
            if (!await System.Threading.Tasks.Task.Run(Files.FilesApp.MakeWay)) { offering = false; return; }
            try { if (await Updater.Offer()) { HandingOver = true; Shutdown(); } } finally { offering = false; }
        }
        void Release() { try { single?.ReleaseMutex(); } catch (ApplicationException) { } single?.Dispose(); single = null; }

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
            if (Settings.DockEnabled) { glass.Stop(); NativeTaskbar.GiveBack(); NativeTaskbar.TakeOver(); }
            else { NativeTaskbar.Restore(); if (Settings.Taskbar == TaskbarKind.Glass) { NativeTaskbar.Hide(Settings.DockAutoHide); glass.Start(); } else { glass.Stop(); NativeTaskbar.GiveBack(); } }

            NativeTaskbar.WhenSettled(() => { ApplyTray(); foreach (var o in Pills) o.Strip?.Hold(); }); // adding an icon waits for Explorer too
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

        internal static App Current0 => Current as App; // null in tests that run without the whole app
        // The settings of Windows, on our glass or as they come.
        internal static void WindowsSettings(string page = "home") { if (Current is not App { ending: false } a) return; foreach (var o in a.Pills) o.Panel?.Close(false); if (a.Settings.GlassSettings) PcSettings.Show(a.Settings, a.Info, page); else Parts.Open("ms-settings:"); }
        internal static void Care(string page = "home") { if (Current is App { ending: false } a) { foreach (var o in a.Pills) o.Panel?.Close(false); CareWindow.Show(a.Settings, page); } }
        internal void ShowSettings() => ShowSettings(-1);
        internal void ShowSettings(int page)
        {
            if (settingsWindow == null)
            {
                settingsWindow = new SettingsWindow(Settings);
                settingsWindow.PreviewChanged += Hold; settingsWindow.Closed += () => { settingsWindow = null; Hold(); };
                settingsWindow.Show(); Hold();
            }
            if (page >= 0) settingsWindow.Nav.SelectedIndex = page; settingsWindow.Activate();
            void Hold() { foreach (var o in Pills) o.HoldForSettings(settingsWindow?.Preview == true); }
        }

        internal void CloseSettingsForTest() => settingsWindow?.Close();

        void RestoreTaskbar()
        {
            try { if (toasts != null) System.Threading.Tasks.Task.Run(Toasts.GiveBack).Wait(1500); glass?.Finish(); NativeTaskbar.FreeAll(false); NativeTaskbar.GiveBack(); NativeTaskbar.Restore(true); } catch (Exception ex) { Log.Error("restore", ex); }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            ending = true;
            // Settings is null in a second instance, which must not touch the first one's taskbar.
            if (Settings != null)
            {
                Phone.Phones.Stop(); CareWindow.Open?.Dispose(); PcSettings.Open?.Dispose(); Settings.Save(); Key?.Dispose(); Moments?.Dispose(); Switcher?.Dispose(); Clips?.Dispose(); idle.Stop(); Player?.Close(); toasts?.Dispose(); toasts = null; Popup?.Dispose(); foreach (var o in Pills.ToList()) o.Dispose();
                // A new version takes over at once, so the Windows taskbar doesn't come back in between.
                if (HandingOver) { glass?.Finish(); NativeTaskbar.FreeAll(true); Watchdog.Dismiss(); } else RestoreTaskbar(); tray?.Dispose(); Hub.Dispose();
            }
            if (HandingOver) Release();
            base.OnExit(e);
        }
    }
}
