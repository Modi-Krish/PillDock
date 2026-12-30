using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PillDock
{
    sealed class AudioOutput { public string Id, Name, Detail; public bool Default; }
    sealed class SoundApp { public uint Process; public string Name, Path; public bool Muted; public float Level; }

    // Reports the default output device's volume whenever it, or the device itself, changes. Also lists and switches outputs,
    // measures how loud the sound is right now, and knows which apps are making it.
    sealed class AudioMonitor : AudioMonitor.IAudioEndpointVolumeCallback, AudioMonitor.IMMNotificationClient, AudioMonitor.IAudioSessionNotification
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] internal class DeviceEnumerator { }
        [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] class PolicyConfig { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int mask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            void RegisterEndpointNotificationCallback(IMMNotificationClient client);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMDeviceCollection { void GetCount(out int n); void Item(int i, out IMMDevice device); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMDevice
        {
            void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); void OpenPropertyStore(int access, out IPropertyStore store);
            void GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); void GetState(out int state);
        }
        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IPropertyStore { void GetCount(out int n); void GetAt(int i, out PropertyKey k); [PreserveSig] int GetValue(ref PropertyKey k, out Variant v); }
        [StructLayout(LayoutKind.Sequential)] internal struct Variant { public ushort Type, A, B, C; public IntPtr Value, More; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref Variant v);

        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            void RegisterControlChangeNotify(IAudioEndpointVolumeCallback n);
            void UnregisterControlChangeNotify(IAudioEndpointVolumeCallback n);
            void GetChannelCount(out uint c);
            void SetMasterVolumeLevel(float l, IntPtr ctx);
            void SetMasterVolumeLevelScalar(float l, IntPtr ctx);
            void GetMasterVolumeLevel(out float l);
            void GetMasterVolumeLevelScalar(out float l);
            void SetChannelVolumeLevel(uint c, float l, IntPtr ctx);
            void SetChannelVolumeLevelScalar(uint c, float l, IntPtr ctx);
            void GetChannelVolumeLevel(uint c, out float l);
            void GetChannelVolumeLevelScalar(uint c, out float l);
            void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr ctx);
            void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m);
        }
        [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioEndpointVolumeCallback { void OnNotify(IntPtr data); }

        [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IMMNotificationClient
        {
            void OnDeviceStateChanged([MarshalAs(UnmanagedType.LPWStr)] string id, int state);
            void OnDeviceAdded([MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnDeviceRemoved([MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnDefaultDeviceChanged(int flow, int role, [MarshalAs(UnmanagedType.LPWStr)] string id);
            void OnPropertyValueChanged([MarshalAs(UnmanagedType.LPWStr)] string id, PropertyKey key);
        }
        [StructLayout(LayoutKind.Sequential)] public struct PropertyKey { public Guid Id; public int Pid; public PropertyKey(string id, int pid) { Id = new Guid(id); Pid = pid; } }

        [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioMeterInformation { [PreserveSig] int GetPeakValue(out float peak); }
        [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionManager2
        {
            void GetAudioSessionControl(IntPtr g, int f, out IntPtr c); void GetSimpleAudioVolume(IntPtr g, int f, out IntPtr v); void GetSessionEnumerator(out IAudioSessionEnumerator e);
            void RegisterSessionNotification(IAudioSessionNotification n); [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification n);
        }
        [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionNotification { void OnSessionCreated(IntPtr session); }
        [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IAudioSessionEvents
        {
            void OnDisplayNameChanged(IntPtr name, IntPtr by); void OnIconPathChanged(IntPtr path, IntPtr by); void OnSimpleVolumeChanged(float v, int muted, IntPtr by); void OnChannelVolumeChanged(uint n, IntPtr all, uint which, IntPtr by);
            void OnGroupingParamChanged(IntPtr group, IntPtr by); void OnStateChanged(int state); void OnSessionDisconnected(int why);
        }
        [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionEnumerator { void GetCount(out int n); void GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object s); }
        [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioSessionControl2
        {
            void GetState(out int state); void GetDisplayName(out IntPtr n); void SetDisplayName(IntPtr n, IntPtr c); void GetIconPath(out IntPtr p); void SetIconPath(IntPtr p, IntPtr c); void GetGroupingParam(out Guid g); void SetGroupingParam(ref Guid g, IntPtr c); void Register(IAudioSessionEvents e); [PreserveSig] int Unregister(IAudioSessionEvents e);
            void GetSessionIdentifier(out IntPtr i); void GetSessionInstanceIdentifier(out IntPtr i); [PreserveSig] int GetProcessId(out uint pid); [PreserveSig] int IsSystemSoundsSession();
        }
        [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface ISimpleAudioVolume { void SetMasterVolume(float v, IntPtr c); void GetMasterVolume(out float v); void SetMute([MarshalAs(UnmanagedType.Bool)] bool m, IntPtr c); void GetMute([MarshalAs(UnmanagedType.Bool)] out bool m); }
        // How Windows' own sound settings switch the output; there is no public call for it.
        [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig { void A(); void B(); void C(); void D(); void E(); void F(); void G(); void H(); void I(); void J(); [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, int role); }

        readonly Action<int?, bool> changed; readonly Action outputs;
        readonly object gate = new object();
        IMMDeviceEnumerator devices; IAudioEndpointVolume volume; IMMDevice output; volatile IAudioMeterInformation meter;

        public AudioMonitor(Action<int?, bool> changed, Action outputs)
        {
            this.changed = changed; this.outputs = outputs;
            Later(() => { devices = (IMMDeviceEnumerator)new DeviceEnumerator(); devices.RegisterEndpointNotificationCallback(this); Attach(); });
        }
        public void Refresh() => Later(Read);
        // Turning the volume up also unmutes, as in Windows.
        public void SetVolume(int percent) => Now(() => { if (volume == null) return; volume.SetMasterVolumeLevelScalar(percent / 100f, IntPtr.Zero); if (percent > 0) volume.SetMute(false, IntPtr.Zero); });
        public void SetMuted(bool on) => Later(() => volume?.SetMute(on, IntPtr.Zero));

        // Audio calls stay off the UI thread, and off Core Audio's own callback thread, which must not call back in.
        void Later(Action work) => Task.Run(() => Now(work));
        void Now(Action work) { lock (gate) { try { work(); } catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { Log.Error("audio", ex); changed(null, false); } } }
        Task<T> Ask<T>(Func<T> work, T otherwise) => Task.Run(() => { lock (gate) { try { return work(); } catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { Log.Error("audio", ex); return otherwise; } } });

        void Attach()
        {
            if (volume != null)
            {
                try { volume.UnregisterControlChangeNotify(this); } catch (COMException) { } // the old device may be unplugged
                volume = null;
            }
            output = null; meter = null; Leave();
            if (devices.GetDefaultAudioEndpoint(0, 1, out var device) == 0) { output = device; volume = Open<IAudioEndpointVolume>(device); volume.RegisterControlChangeNotify(this); meter = Open<IAudioMeterInformation>(device); Follow(); }
            Read(); outputs(); VoicesChanged?.Invoke();
        }
        static T Open<T>(IMMDevice d) { var iid = typeof(T).GUID; d.Activate(ref iid, 23, IntPtr.Zero, out var o); return (T)o; }
        void Read()
        {
            if (volume == null) { changed(null, false); return; }
            volume.GetMute(out bool m); volume.GetMasterVolumeLevelScalar(out float l); changed((int)Math.Round(l * 100), m);
        }

        // The loudest moment since the last look, 0..1, before the volume control. Cheap enough to ask thirty times a second.
        public static Func<float> Pretend; // the self-test draws a louder song than it plays
        public float Level { get { if (Pretend != null) return Pretend(); var m = meter; return m != null && m.GetPeakValue(out float p) == 0 ? p : 0; } }

        // ---- outputs

        internal static string Text(IPropertyStore s, string id, int pid)
        {
            var k = new PropertyKey(id, pid); if (s.GetValue(ref k, out var v) != 0) return null;
            try { return v.Type == 31 ? Marshal.PtrToStringUni(v.Value) : v.Type == 72 ? Marshal.PtrToStructure<Guid>(v.Value).ToString() : null; } finally { PropVariantClear(ref v); }
        }
        public Task<List<AudioOutput>> Outputs() => Ask(() =>
        {
            var list = new List<AudioOutput>(); if (devices == null) return list;
            string now = null; if (devices.GetDefaultAudioEndpoint(0, 1, out var d) == 0) d.GetId(out now);
            devices.EnumAudioEndpoints(0, 1, out var all); all.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                all.Item(i, out var x); x.GetId(out var id); x.OpenPropertyStore(0, out var s);
                list.Add(new AudioOutput { Id = id, Name = Text(s, "A45C254E-DF1C-4EFD-8020-67D146A850E0", 2) ?? "Output", Detail = Text(s, "B3F8FA53-0004-438E-9003-51A46E139BFC", 6), Default = id == now });
            }
            return list.OrderBy(o => o.Name).ToList();
        }, new List<AudioOutput>());
        // Every kind of sound moves over: calls, alerts and media.
        public Task<bool> Use(string id) => Ask(() => { var p = (IPolicyConfig)new PolicyConfig(); bool ok = true; for (int role = 0; role < 3; role++) ok &= p.SetDefaultEndpoint(id, role) == 0; return ok; }, false);

        // ---- apps making sound

        // Everything that can make a sound on the default output. Windows tells when one is added, begins or ends, so nobody has to keep asking.
        sealed class Voice : IAudioSessionEvents
        {
            public AudioMonitor Owner; public IAudioSessionControl2 Session; public uint Process; public bool Windows; public string Path, Name; public volatile int State; // 1 is active, 2 is gone for good
            void IAudioSessionEvents.OnStateChanged(int state) { State = state; Owner.Heard(this); }
            void IAudioSessionEvents.OnSessionDisconnected(int why) { State = 2; Owner.Heard(this); }
            void IAudioSessionEvents.OnSimpleVolumeChanged(float v, int muted, IntPtr by) => Owner.VoicesChanged?.Invoke();
            void IAudioSessionEvents.OnDisplayNameChanged(IntPtr name, IntPtr by) { } void IAudioSessionEvents.OnIconPathChanged(IntPtr path, IntPtr by) { }
            void IAudioSessionEvents.OnChannelVolumeChanged(uint n, IntPtr all, uint which, IntPtr by) { } void IAudioSessionEvents.OnGroupingParamChanged(IntPtr group, IntPtr by) { }

            // Which program it is doesn't change, so it is looked up once.
            public bool Known()
            {
                if (Path != null) return Path.Length > 0;
                Path = Native.PathOf(Process) ?? ""; if (Path.Length == 0) return false; // ended, or not ours to look at
                try { Name = FileVersionInfo.GetVersionInfo(Path).FileDescription?.Trim(); } catch (IOException) { } if (string.IsNullOrEmpty(Name)) Name = System.IO.Path.GetFileNameWithoutExtension(Path); return true;
            }
        }
        IAudioSessionManager2 manager; readonly List<Voice> voices = new List<Voice>();
        // Whether any app has its sound on, heard or not. The event comes on a thread of Windows.
        public bool Voiced { get { lock (voices) return voices.Any(v => v.State == 1 && !v.Windows && v.Process != Environment.ProcessId); } }
        public event Action VoicesChanged;

        void Follow()
        {
            manager = Open<IAudioSessionManager2>(output); manager.RegisterSessionNotification(this);
            manager.GetSessionEnumerator(out var e); e.GetCount(out int n); for (int i = 0; i < n; i++) { e.GetSession(i, out var o); Join(o); }
        }
        void Join(object session)
        {
            var s = (IAudioSessionControl2)session; s.GetState(out int state); if (state == 2) return; s.GetProcessId(out uint pid);
            var v = new Voice { Owner = this, Session = s, Process = pid, State = state, Windows = s.IsSystemSoundsSession() == 0 }; s.Register(v); lock (voices) voices.Add(v);
        }
        void Leave()
        {
            manager?.UnregisterSessionNotification(this); manager = null; List<Voice> all; lock (voices) { all = voices.ToList(); voices.Clear(); }
            foreach (var v in all) v.Session.Unregister(v);
        }
        void Heard(Voice v) { VoicesChanged?.Invoke(); if (v.State == 2) Later(() => { bool had; lock (voices) had = voices.Remove(v); if (had) v.Session.Unregister(v); }); }
        void IAudioSessionNotification.OnSessionCreated(IntPtr session) { var s = Marshal.GetObjectForIUnknown(session); Later(() => { Join(s); VoicesChanged?.Invoke(); }); }
        List<Voice> Active() { lock (voices) return voices.Where(v => v.State == 1 && !v.Windows && v.Process != 0).ToList(); }
        // Whether Windows itself is making a sound at this moment, such as the one for a notification.
        public Task<bool> WindowsHeard() => Ask(() =>
        {
            lock (voices) foreach (var v in voices) if (v.Windows && ((IAudioMeterInformation)v.Session).GetPeakValue(out float p) == 0 && p > .0005) return true; return false;
        }, false);
        public Task<List<SoundApp>> Sounding() => Ask(() =>
        {
            var list = new List<SoundApp>();
            foreach (var v in Active())
            {
                if (v.Process == Environment.ProcessId) continue; // our own chime
                ((IAudioMeterInformation)v.Session).GetPeakValue(out float level); ((ISimpleAudioVolume)v.Session).GetMute(out bool muted); if (level < .0005 && !muted) continue;
                if (v.Known() && !list.Any(a => a.Path == v.Path)) list.Add(new SoundApp { Process = v.Process, Name = v.Name, Path = v.Path, Muted = muted, Level = level });
            }
            return list;
        }, new List<SoundApp>());
        public Task MuteApp(uint process, bool on) => Ask(() => { foreach (var v in Active()) if (v.Process == process) ((ISimpleAudioVolume)v.Session).SetMute(on, IntPtr.Zero); return true; }, false);

        void IAudioEndpointVolumeCallback.OnNotify(IntPtr data) => Later(Read);
        void IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string id) { if (flow == 0 && role == 1) Later(Attach); }
        void IMMNotificationClient.OnDeviceStateChanged(string id, int state) => outputs();
        void IMMNotificationClient.OnDeviceAdded(string id) { }
        void IMMNotificationClient.OnDeviceRemoved(string id) { }
        void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { }
    }
}
