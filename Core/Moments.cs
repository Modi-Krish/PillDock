using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows.Threading;
using PillDock.Files;
using PillDock.Overlays;

namespace PillDock
{
    // Decides what is worth a word at the top of the screen: only what has just changed, and nothing that was done in PillDock itself, where one sees it anyway.
    sealed class Moments : IDisposable
    {
        readonly SystemInfo info; readonly Moment show; readonly Func<bool> busy; readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly DateTime start = DateTime.UtcNow; FileSystemWatcher downloads; int? volume; bool muted, charging, low, known; readonly Action openWork;
        static readonly string[] arriving = { ".crdownload", ".part", ".partial", ".download", ".opdownload", ".tmp" };

        public Moments(SystemInfo info, MessageHub hub, Moment show, Func<bool> busy, Action openWork)
        {
            this.info = info; this.show = show; this.busy = busy; this.openWork = openWork; info.Changed += Look; hub.DriveCame += Came; hub.DriveWent += d => show.Show("drive", "\uE88E", "Drive disconnected", d, null); Works.Begun += Begun; Works.Ended += Ended;
            string at = Places.Own().FirstOrDefault(p => p.name == "Downloads").path; if (at == null) return;
            System.Threading.Tasks.Task.Run(() => { try { if (!Directory.Exists(at)) return; downloads = new FileSystemWatcher(at) { NotifyFilter = NotifyFilters.FileName }; downloads.Renamed += (s, e) => { if (Arriving(e.OldName) && !Arriving(e.Name) && File.Exists(e.FullPath)) ui.BeginInvoke(new Action(() => Downloaded(e.FullPath))); }; downloads.EnableRaisingEvents = true; } catch (Exception ex) when (ex is IOException || ex is ArgumentException || ex is UnauthorizedAccessException) { Log.Error("downloads", ex); } });
        }
        static bool Arriving(string name) => name != null && arriving.Any(e => name.EndsWith(e, StringComparison.OrdinalIgnoreCase));

        void Look()
        {
            // The first reports only say how things are.
            bool fresh = !known || (DateTime.UtcNow - start).TotalSeconds < 6; known = true;
            if (info.Volume != volume || info.Muted != muted) { bool first = volume == null; volume = info.Volume; muted = info.Muted; if (!fresh && !first && !busy() && volume is int v) show.Show("volume", Parts.Speaker(info), muted ? "Muted" : v.ToString(), null, muted ? 0 : v / 100.0, null, false, 1500); }
            if (info.HasBattery)
            {
                if (info.Charging != charging) { charging = info.Charging; if (!fresh) show.Show("power", charging ? "\uE945" : "\uE83F", charging ? info.BatteryPercent >= 100 ? "Fully charged" : "Charging" : "On battery", $"{info.BatteryPercent}%" + (!charging && info.MinutesLeft is int m ? $", about {(m >= 60 ? m / 60 + " h " : "")}{m % 60} min left" : ""), null, null, charging, 2400); }
                bool now = !charging && info.BatteryPercent is > 0 and <= 15; if (now && !low) show.Show("low", "\uE850", "The battery is low", $"{info.BatteryPercent}% left", null, null, false, 5000); low = now;
            }
        }
        async void Came(string drive)
        {
            string name = null; for (int i = 0; i < 12 && name == null; i++) { await System.Threading.Tasks.Task.Delay(250); name = await System.Threading.Tasks.Task.Run(() => { try { var d = new DriveInfo(drive); return !d.IsReady ? null : string.IsNullOrEmpty(d.VolumeLabel) ? "USB drive" : d.VolumeLabel; } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { return null; } }); }
            if (name != null) show.Show("drive", "\uE88E", $"{name} ({drive.TrimEnd('\\')})", "Click to open it", null, () => FilesApp.Launch(drive), false, 6000);
        }
        internal void Downloaded(string path) => show.Show("download", "\uE896", Path.GetFileName(path), "Downloaded. Click to see it", null, () => FilesApp.Launch(null, path), true, 5500);
        void Begun(Report r) { if (!busy()) show.Show("work", "\uE8C8", r.Title, r.Now, null, openWork, false, 2600); }
        void Ended(Report r) { if (!busy()) show.Show("work", r.Trouble > 0 ? "\uE7BA" : "\uE73E", r.Title.Replace("Copying", "Copied").Replace("Moving", "Moved").Replace("Packing", "Packed").Replace("Taking out", "Took out"), r.Trouble > 0 ? "Some things need a look" : null, null, r.Trouble > 0 ? () => FilesApp.Launch() : null, r.Trouble == 0, 3200); }
        public void Dispose() { info.Changed -= Look; Works.Begun -= Begun; Works.Ended -= Ended; downloads?.Dispose(); show.Dispose(); }
    }
}
