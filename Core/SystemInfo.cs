using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;
using Windows.Devices.Power;
using Windows.Devices.Radios;
using Windows.Networking.Connectivity;
using Windows.UI.Notifications;
using Windows.UI.Notifications.Management;

namespace PillDock
{
    enum Link { Offline, Wired, Wireless }

    // One notification, as shown in the panel.
    sealed class Notice { public uint Id; public string App, AppId, Title, Body; public DateTimeOffset Time; public System.Windows.Media.ImageSource Logo; }

    // Live system state for the status pill. Windows tells us about each change; nothing is polled.
    sealed class SystemInfo
    {
        [StructLayout(LayoutKind.Sequential)] struct POWER { public byte Ac, Flag, Percent, Saver; public int Life, Full; }
        [DllImport("kernel32.dll")] static extern bool GetSystemPowerStatus(out POWER p);

        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        readonly AudioMonitor audio; readonly DispatcherTimer ear = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1100) }; int listeners;
        Radio bluetooth, wifi; UserNotificationListener notifications; readonly Latest volume;

        public Link Network { get; private set; }
        public int WifiBars { get; private set; }
        public string NetworkName { get; private set; }
        public bool HasWifi { get; private set; }
        public bool WifiOn { get; private set; }
        public bool HasBluetooth { get; private set; }
        public bool BluetoothOn { get; private set; }
        public bool HasBattery { get; private set; }
        public int BatteryPercent { get; private set; }
        public bool Charging { get; private set; }
        public int? MinutesLeft { get; private set; }
        public bool EnergySaver { get; private set; }
        public int? Volume { get; private set; }   // null without an output device
        public bool Muted { get; private set; }
        public int Notifications { get; private set; }
        public List<AudioOutput> Outputs { get; private set; } = new List<AudioOutput>();
        public AudioOutput Output => Outputs.FirstOrDefault(o => o.Default);
        public List<SoundApp> Sounding { get; private set; } = new List<SoundApp>(); // apps heard right now that don't say what they play
        public NowPlaying Media { get; } = new NowPlaying(); public AudioMonitor Audio => audio;
        public event Action Changed;

        public SystemInfo()
        {
            audio = new AudioMonitor((v, m) => Post(() => { Volume = v; Muted = m; }), ReadOutputs); ear.Tick += (s, e) => Start("sound", Hear); Start("media", Media.Start);
            volume = new Latest(audio.SetVolume); audio.VoicesChanged += () => ui.BeginInvoke(new Action(Heed)); Heed();
            NetworkInformation.NetworkStatusChanged += s => ReadNetwork();
            Battery.AggregateBattery.ReportUpdated += (s, e) => ReadBattery();
            Windows.System.Power.PowerManager.EnergySaverStatusChanged += (s, e) => ReadBattery();
            ReadBattery(); ReadNetwork(); Start("radios", StartRadios); Start("notifications", StartNotifications);
        }

        // Catches up on things Windows doesn't always announce; called when the pill is shown or the PC wakes.
        public void Refresh() { ReadBattery(); ReadNetwork(); Start("notifications", ReadNotifications); audio.Refresh(); }

        void Post(Action set) => ui.BeginInvoke(new Action(() => { set(); Changed?.Invoke(); }));
        static async void Start(string what, Func<Task> run) { try { await run(); } catch (Exception ex) { Log.Error(what, ex); } }

        public void ReadOutputs() => Start("outputs", async () => { var l = await audio.Outputs(); Post(() => Outputs = l); });

        // Windows announces songs, and which apps have their sound on, but not whether anything is heard. That is looked up once a second, and only while some app
        // could be heard and somebody can see it.
        public void Listen(bool on) { listeners += on ? 1 : -1; Heed(); }
        void Heed()
        {
            bool want = listeners > 0 && audio.Voiced; if (want == ear.IsEnabled) return;
            if (want) ear.Start(); else ear.Stop(); if (listeners > 0) Start("sound", Hear);
        }
        public static uint OnlyProcess;
        public Task MuteApp(SoundApp a, bool on) { a.Muted = on; Changed?.Invoke(); return audio.MuteApp(a.Process, on); }
        async Task Hear()
        {
            var all = await audio.Sounding(); if (NowPlaying.Only != null) all = all.Where(a => a.Process == OnlyProcess).ToList(); // the self-test leaves the user's own sound alone
            var players = Media.All.Where(t => t.Playing).ToList();
            // An app that already has a card isn't listed a second time.
            bool Named(SoundApp a) { string exe = Path.GetFileNameWithoutExtension(a.Path); return players.Any(t => t.App.Equals(a.Name, StringComparison.OrdinalIgnoreCase) || t.AppId.Contains(exe, StringComparison.OrdinalIgnoreCase) || a.Name.Contains(t.App, StringComparison.OrdinalIgnoreCase)); }
            var rest = players.Count > 0 && all.Count == 1 ? new List<SoundApp>() : all.Where(a => !Named(a)).ToList();
            if (string.Join("|", rest.Select(a => a.Path + a.Muted)) != string.Join("|", Sounding.Select(a => a.Path + a.Muted))) { Sounding = rest; Changed?.Invoke(); }
        }

        void ReadBattery()
        {
            if (!GetSystemPowerStatus(out var p)) return;
            Post(() => { HasBattery = (p.Flag & 128) == 0 && p.Percent <= 100; BatteryPercent = p.Percent; Charging = p.Ac == 1; MinutesLeft = p.Life > 0 && p.Ac != 1 ? p.Life / 60 : (int?)null; EnergySaver = p.Saver == 1; });
        }

        void ReadNetwork() => Task.Run(() =>
        {
            Link link = Link.Offline; int bars = 0; string name = null;
            try
            {
                var p = NetworkInformation.GetInternetConnectionProfile();
                if (p != null && p.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None)
                {
                    link = p.IsWlanConnectionProfile ? Link.Wireless : Link.Wired; bars = p.GetSignalBars() ?? 4; name = p.ProfileName;
                }
            }
            catch (Exception ex) { Log.Error("network", ex); }
            Post(() => { Network = link; WifiBars = bars; NetworkName = name; });
        });

        async Task StartRadios()
        {
            foreach (var r in await Radio.GetRadiosAsync()) { if (r.Kind == RadioKind.Bluetooth) bluetooth = r; else if (r.Kind == RadioKind.WiFi) wifi = r; }
            void Read() => Post(() =>
            {
                HasBluetooth = bluetooth != null; BluetoothOn = bluetooth?.State == RadioState.On; HasWifi = wifi != null; WifiOn = wifi?.State == RadioState.On;
            });
            foreach (var r in new[] { bluetooth, wifi }) if (r != null) r.StateChanged += (s, e) => { Read(); ReadNetwork(); };
            Read();
        }

        // ---- controls

        public void SetVolume(int percent) => volume.Set(percent);
        public void SetMuted(bool on) => audio.SetMuted(on);
        public Task<bool> SetWifi(bool on) => Switch(wifi, on);
        public Task<bool> SetBluetooth(bool on) => Switch(bluetooth, on);
        static async Task<bool> Switch(Radio r, bool on)
        {
            try { return r != null && await Radio.RequestAccessAsync() == RadioAccessStatus.Allowed && await r.SetStateAsync(on ? RadioState.On : RadioState.Off) == RadioAccessStatus.Allowed; }
            catch (Exception ex) { Log.Error("radio", ex); return false; }
        }


        async Task StartNotifications()
        {
            var l = UserNotificationListener.Current;
            if (l.GetAccessStatus() != UserNotificationListenerAccessStatus.Allowed) return;
            notifications = l;
            await ReadNotifications();
            // Only offered to installed (packaged) apps on some builds; the count is still read on every reveal.
            try { l.NotificationChanged += (s, e) => Start("notifications", ReadNotifications); } catch (Exception ex) when (ex is COMException || ex is InvalidOperationException || ex is UnauthorizedAccessException) { }
        }
        // The pill only needs the number; the text is read when the panel opens, shown, and never stored.
        async Task ReadNotifications()
        {
            if (notifications == null) return;
            int n = (await notifications.GetNotificationsAsync(NotificationKinds.Toast)).Count;
            Post(() => Notifications = n);
        }

        public void CountNotices() => Start("notifications", ReadNotifications);

        // The notification behind a popup, for its picture and the program it came from. The newest few are enough to look at.
        public async Task<Notice> FindNotice(string title, string body)
        {
            if (Samples != null) return Samples.FirstOrDefault(n => n.Title == title); if (notifications == null) return null;
            foreach (var n in (await notifications.GetNotificationsAsync(NotificationKinds.Toast)).OrderByDescending(n => n.CreationTime).Take(4))
                try
                {
                    var text = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text?.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList(); if (text == null || text.Count == 0 || text[0] != title) continue;
                    var found = new Notice { Id = n.Id, Time = n.CreationTime, Title = title, Body = body }; try { found.App = n.AppInfo.DisplayInfo.DisplayName; found.AppId = n.AppInfo.AppUserModelId; found.Logo = await Logo(n.AppInfo); } catch (Exception ex) when (ex is COMException || ex is NullReferenceException || ex is IOException || ex is NotSupportedException) { } return found;
                }
                catch (COMException) { } // dismissed while being read
            return null;
        }

        public static List<Notice> Samples; // the self-test shows these instead of the user's own notifications
        public bool CanReadNotices => notifications != null || Samples != null;

        public async Task<List<Notice>> ReadNotices()
        {
            if (Samples != null) return Samples.ToList();
            var list = new List<Notice>(); if (notifications == null) return list;
            foreach (var n in await notifications.GetNotificationsAsync(NotificationKinds.Toast))
            {
                try
                {
                    var text = n.Notification.Visual.GetBinding(KnownNotificationBindings.ToastGeneric)?.GetTextElements().Select(t => t.Text?.Trim()).Where(t => !string.IsNullOrEmpty(t)).ToList() ?? new List<string>();
                    var item = new Notice { Id = n.Id, Time = n.CreationTime, Title = text.FirstOrDefault(), Body = string.Join("\n", text.Skip(1)) };
                    // Some desktop apps have no app details; their notifications still count.
                    try { item.App = n.AppInfo.DisplayInfo.DisplayName; item.AppId = n.AppInfo.AppUserModelId; item.Logo = await Logo(n.AppInfo); } catch (Exception ex) when (ex is COMException || ex is NullReferenceException || ex is IOException || ex is NotSupportedException) { }
                    list.Add(item);
                }
                catch (COMException) { } // dismissed while being read
            }
            return list.OrderByDescending(n => n.Time).ToList();
        }
        static async Task<System.Windows.Media.ImageSource> Logo(Windows.ApplicationModel.AppInfo app)
        {
            using var from = await app.DisplayInfo.GetLogo(new Windows.Foundation.Size(64, 64)).OpenReadAsync(); using var copy = new MemoryStream(); await from.AsStreamForRead().CopyToAsync(copy); copy.Position = 0;
            var b = new System.Windows.Media.Imaging.BitmapImage(); b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.StreamSource = copy; b.EndInit(); b.Freeze(); return b;
        }
        public void Dismiss(uint id)
        {
            if (Samples != null) { Samples.RemoveAll(n => n.Id == id); return; }
            try { notifications?.RemoveNotification(id); } catch (COMException ex) { Log.Error("notifications", ex); }
            Start("notifications", ReadNotifications);
        }
        // Windows only lets installed (packaged) apps clear everything in one go, so they are removed one by one.
        public async Task DismissAll()
        {
            if (Samples != null) { Samples.Clear(); return; }
            if (notifications == null) return;
            foreach (var n in await notifications.GetNotificationsAsync(NotificationKinds.Toast))
                try { notifications.RemoveNotification(n.Id); } catch (COMException ex) { Log.Error("notification " + n.Id, ex); }
            await ReadNotifications();
        }
    }
}
