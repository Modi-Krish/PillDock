using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using Windows.Devices.Enumeration;
using static PillDock.AudioMonitor;

namespace PillDock
{
    sealed class NearbyDevice
    {
        public string Id, Name; public bool Paired, Connected, CanPair, Audio, Here = true; public Guid Container; public int Kind, Signal; internal DeviceInformation Info;
        public string Glyph => Audio || Kind == 4 ? Name.Contains("speaker", StringComparison.OrdinalIgnoreCase) || Name.Contains("bar", StringComparison.OrdinalIgnoreCase) ? "\uE7F5" : "\uE7F6" : Kind switch { 1 => "\uE7F8", 2 => "\uE8EA", 5 => "\uE962", 6 => "\uE722", 7 => "\uE916", _ => "\uE702" };
        public string What => Audio || Kind == 4 ? "Audio" : Kind switch { 1 => "Computer", 2 => "Phone", 5 => "Mouse, keyboard or controller", 6 => "Camera or printer", 7 => "Wearable", _ => "Device" };
    }
    enum PairStep { Confirm, ShowPin, EnterPin }

    // Bluetooth devices: the ones paired with this PC and the ones in reach. Searching happens only while the page is open.
    sealed class Nearby : IDisposable
    {
        const string Aep = "System.Devices.Aep.", Classic = "{e0cbf06c-cd8b-4647-bb8a-263b43f0f974}", LowEnergy = "{bb7bb05e-5972-42b5-94fc-76eaa7084d49}";
        static readonly string[] wanted = { Aep + "IsConnected", Aep + "IsPaired", Aep + "CanPair", Aep + "IsPresent", Aep + "ContainerId", Aep + "SignalStrength", Aep + "Bluetooth.Cod.Major", Aep + "Category" };

        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology { void GetConnectorCount(out int n); void GetConnector(int i, out IConnector c); }
        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector { void GetKind(out int t); void GetDataFlow(out int f); void ConnectTo(IntPtr c); void Disconnect(); void IsConnected(out int on); void GetConnectedTo(out IntPtr c); void GetConnectorIdConnectedTo(out IntPtr id); [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id); }
        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl { [PreserveSig] int KsProperty(ref KSPROPERTY p, int size, IntPtr data, int dataSize, out int got); }
        [StructLayout(LayoutKind.Sequential)] struct KSPROPERTY { public Guid Set; public uint Id, Flags; }

        public static List<NearbyDevice> Samples; // the self-test shows these instead of what is really around
        readonly Dictionary<string, DeviceInformation> found = new Dictionary<string, DeviceInformation>(); readonly object gate = new object(); DeviceWatcher watcher; HashSet<Guid> speakers = new HashSet<Guid>();
        public bool Searching { get; private set; }
        public event Action Changed; // on any thread

        public void Search()
        {
            if (Samples != null) { Searching = true; Changed?.Invoke(); return; }
            Stop(); Searching = true; Task.Run(() => { try { var s = AudioContainers(); lock (gate) speakers = s; Changed?.Invoke(); } catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { Log.Error("bluetooth audio", ex); } });
            var w = watcher = DeviceInformation.CreateWatcher($"({Aep}ProtocolId:=\"{Classic}\" OR {Aep}ProtocolId:=\"{LowEnergy}\")", wanted, DeviceInformationKind.AssociationEndpoint);
            w.Added += (s, i) => { if (s != watcher) return; lock (gate) found[i.Id] = i; Changed?.Invoke(); };
            w.Updated += (s, u) => { if (s != watcher) return; lock (gate) if (found.TryGetValue(u.Id, out var i)) i.Update(u); Changed?.Invoke(); };
            w.Removed += (s, u) => { if (s != watcher) return; lock (gate) found.Remove(u.Id); Changed?.Invoke(); };
            w.EnumerationCompleted += (s, e) => { if (s == watcher) { Searching = false; Changed?.Invoke(); } }; w.Start();
        }
        public void Stop() { var w = watcher; watcher = null; Searching = false; if (w != null) try { if (w.Status is DeviceWatcherStatus.Started or DeviceWatcherStatus.EnumerationCompleted) w.Stop(); } catch (COMException) { } lock (gate) found.Clear(); }
        public void Dispose() => Stop();

        // Devices that speak both kinds of Bluetooth show up twice, so they are brought together.
        public List<NearbyDevice> Devices()
        {
            if (Samples != null) return Samples.ToList();
            List<NearbyDevice> all; HashSet<Guid> sound; lock (gate) { all = found.Values.Select(Read).ToList(); sound = speakers; }
            var list = new List<NearbyDevice>();
            foreach (var d in all.Where(d => !string.IsNullOrWhiteSpace(d.Name)).OrderByDescending(d => d.Paired).ThenByDescending(d => d.Connected).ThenByDescending(d => d.Kind))
            {
                d.Audio = sound.Contains(d.Container) || d.Kind == 4; var same = list.FirstOrDefault(o => o.Container != Guid.Empty && o.Container == d.Container || o.Name == d.Name);
                if (same == null) list.Add(d); else { same.Connected |= d.Connected; same.Here |= d.Here; same.Audio |= d.Audio; if (same.Kind == 0) same.Kind = d.Kind; }
            }
            return list.Where(d => d.Paired || d.CanPair && d.Here).OrderByDescending(d => d.Paired).ThenByDescending(d => d.Connected).ThenBy(d => d.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        static NearbyDevice Read(DeviceInformation i)
        {
            T Get<T>(string name, T otherwise) => i.Properties.TryGetValue(Aep + name, out var v) && v is T t ? t : otherwise;
            return new NearbyDevice { Id = i.Id, Info = i, Name = i.Name, Paired = Get("IsPaired", i.Pairing.IsPaired), CanPair = Get("CanPair", i.Pairing.CanPair), Connected = Get("IsConnected", false), Here = Get("IsPresent", true), Container = Get("ContainerId", Guid.Empty), Signal = Get("SignalStrength", -100), Kind = Get("Bluetooth.Cod.Major", (ushort)0) };
        }

        // ---- pairing. Whatever the two devices want to agree on is asked in the panel.

        public async Task<string> Pair(NearbyDevice d, Func<PairStep, string, Task<string>> ask)
        {
            if (Samples != null) { if (await ask(PairStep.Confirm, "482 913") == null) return "Pairing was cancelled"; await Task.Delay(300); d.Paired = d.Connected = true; Changed?.Invoke(); return null; }
            var c = d.Info.Pairing.Custom; bool refused = false;
            async void Asked(DeviceInformationCustomPairing s, DevicePairingRequestedEventArgs e)
            {
                var wait = e.GetDeferral();
                try
                {
                    switch (e.PairingKind)
                    {
                        case DevicePairingKinds.ConfirmOnly: e.Accept(); break;
                        case DevicePairingKinds.DisplayPin: _ = ask(PairStep.ShowPin, e.Pin); e.Accept(); break;
                        case DevicePairingKinds.ConfirmPinMatch: if (await ask(PairStep.Confirm, e.Pin) != null) e.Accept(); else refused = true; break;
                        case DevicePairingKinds.ProvidePin: var pin = await ask(PairStep.EnterPin, null); if (!string.IsNullOrEmpty(pin)) e.Accept(pin); else refused = true; break;
                    }
                }
                catch (Exception ex) when (ex is COMException || ex is InvalidOperationException) { Log.Error("pairing", ex); }
                finally { wait.Complete(); }
            }
            c.PairingRequested += Asked;
            try
            {
                var r = await c.PairAsync(DevicePairingKinds.ConfirmOnly | DevicePairingKinds.DisplayPin | DevicePairingKinds.ConfirmPinMatch | DevicePairingKinds.ProvidePin, DevicePairingProtectionLevel.Default);
                return r.Status switch
                {
                    DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired => null,
                    _ when refused => "Pairing was cancelled",
                    DevicePairingResultStatus.ConnectionRejected or DevicePairingResultStatus.RejectedByHandler or DevicePairingResultStatus.PairingCanceled => "The other device said no",
                    DevicePairingResultStatus.AuthenticationTimeout or DevicePairingResultStatus.AuthenticationFailure or DevicePairingResultStatus.AuthenticationNotAllowed => "The codes didn't match in time",
                    DevicePairingResultStatus.TooManyConnections => "It is connected to too many devices",
                    _ => "Couldn't reach it. Put it in pairing mode and try again",
                };
            }
            catch (COMException ex) { Log.Error("pairing", ex); return "Pairing didn't work. Try again"; }
            finally { c.PairingRequested -= Asked; }
        }
        public async Task<bool> Remove(NearbyDevice d)
        {
            if (Samples != null) { d.Paired = d.Connected = false; Changed?.Invoke(); return true; }
            var r = await d.Info.Pairing.UnpairAsync(); return r.Status is DeviceUnpairingResultStatus.Unpaired or DeviceUnpairingResultStatus.AlreadyUnpaired;
        }

        // ---- connecting. Windows only offers this for sound; other devices connect by themselves when they are switched on.

        public async Task<bool> Connect(NearbyDevice d, bool on)
        {
            if (Samples != null) { await Task.Delay(300); d.Connected = on; Changed?.Invoke(); return true; }
            bool asked = await Task.Run(() => { try { return Ask(d.Container, on); } catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { Log.Error("bluetooth connect", ex); return false; } });
            for (int i = 0; asked && i < 40; i++) { await Task.Delay(250); if (Devices().FirstOrDefault(x => x.Id == d.Id)?.Connected == on) return true; }
            return false;
        }

        static IEnumerable<(Guid container, IMMDevice device, IMMDeviceEnumerator all)> Endpoints()
        {
            var e = (IMMDeviceEnumerator)new DeviceEnumerator(); e.EnumAudioEndpoints(2, 1 | 8, out var list); list.GetCount(out int n); // in use or unplugged
            for (int i = 0; i < n; i++) { list.Item(i, out var d); d.OpenPropertyStore(0, out var s); if (Guid.TryParse(Text(s, "8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C", 2), out var g)) yield return (g, d, e); }
        }
        static HashSet<Guid> AudioContainers() => Endpoints().Select(x => x.container).ToHashSet();

        // The request goes to the Bluetooth audio driver behind each of the device's speakers and microphones.
        internal static bool Ask(Guid container, bool on, bool send = true)
        {
            int reached = 0; var set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
            foreach (var (g, d, all) in Endpoints())
            {
                if (g != container) continue;
                Guid topology = typeof(IDeviceTopology).GUID, control = typeof(IKsControl).GUID; d.Activate(ref topology, 23, IntPtr.Zero, out var t); ((IDeviceTopology)t).GetConnector(0, out var c); if (c.GetDeviceIdConnectedTo(out var id) != 0) continue;
                all.GetDevice(id, out var filter); filter.Activate(ref control, 23, IntPtr.Zero, out var k); if (!send) { reached++; continue; }
                var p = new KSPROPERTY { Set = set, Id = on ? 0u : 1u, Flags = 1 }; if (((IKsControl)k).KsProperty(ref p, Marshal.SizeOf<KSPROPERTY>(), IntPtr.Zero, 0, out _) == 0) reached++;
            }
            return reached > 0;
        }
    }
}
