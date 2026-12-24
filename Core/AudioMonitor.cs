using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PillDock
{
    // Reports the default output device's volume whenever it, or the device itself, changes.
    sealed class AudioMonitor : AudioMonitor.IAudioEndpointVolumeCallback, AudioMonitor.IMMNotificationClient
    {
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class DeviceEnumerator { }

        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            void EnumAudioEndpoints(int flow, int mask, out IntPtr devices);
            [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
            void GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            void RegisterEndpointNotificationCallback(IMMNotificationClient client);
        }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice { void Activate(ref Guid iid, int ctx, IntPtr p, [MarshalAs(UnmanagedType.IUnknown)] out object o); }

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
        [StructLayout(LayoutKind.Sequential)] public struct PropertyKey { public Guid Id; public int Pid; }

        readonly Action<int?, bool> changed;
        readonly object gate = new object();
        IMMDeviceEnumerator devices; IAudioEndpointVolume volume;

        public AudioMonitor(Action<int?, bool> changed)
        {
            this.changed = changed;
            Later(() => { devices = (IMMDeviceEnumerator)new DeviceEnumerator(); devices.RegisterEndpointNotificationCallback(this); Attach(); });
        }
        public void Refresh() => Later(Read);
        // Turning the volume up also unmutes, as in Windows.
        public void SetVolume(int percent) => Now(() => { if (volume == null) return; volume.SetMasterVolumeLevelScalar(percent / 100f, IntPtr.Zero); if (percent > 0) volume.SetMute(false, IntPtr.Zero); });
        public void SetMuted(bool on) => Later(() => volume?.SetMute(on, IntPtr.Zero));

        // Audio calls stay off the UI thread, and off Core Audio's own callback thread, which must not call back in.
        void Later(Action work) => Task.Run(() => Now(work));
        void Now(Action work) { lock (gate) { try { work(); } catch (Exception ex) when (ex is COMException || ex is InvalidCastException) { Log.Error("audio", ex); changed(null, false); } } }

        void Attach()
        {
            if (volume != null)
            {
                try { volume.UnregisterControlChangeNotify(this); } catch (COMException) { } // the old device may be unplugged
                volume = null;
            }
            if (devices.GetDefaultAudioEndpoint(0, 1, out var device) == 0)
            {
                var iid = typeof(IAudioEndpointVolume).GUID; device.Activate(ref iid, 23, IntPtr.Zero, out var o);
                volume = (IAudioEndpointVolume)o; volume.RegisterControlChangeNotify(this);
            }
            Read();
        }
        void Read()
        {
            if (volume == null) { changed(null, false); return; }
            volume.GetMute(out bool m); volume.GetMasterVolumeLevelScalar(out float l); changed((int)Math.Round(l * 100), m);
        }

        void IAudioEndpointVolumeCallback.OnNotify(IntPtr data) => Later(Read);
        void IMMNotificationClient.OnDefaultDeviceChanged(int flow, int role, string id) { if (flow == 0 && role == 1) Later(Attach); }
        void IMMNotificationClient.OnDeviceStateChanged(string id, int state) { }
        void IMMNotificationClient.OnDeviceAdded(string id) { }
        void IMMNotificationClient.OnDeviceRemoved(string id) { }
        void IMMNotificationClient.OnPropertyValueChanged(string id, PropertyKey key) { }
    }
}
