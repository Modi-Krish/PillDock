using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace PillDock
{
    // Gives the real Windows taskbar our glass. The taskbar is drawn by Explorer, so a small library of ours (the Taskbar folder)
    // has to run in there; this class brings it in, tells it the look, and tells it to leave. The library also leaves by itself
    // the moment this process has ended, whatever the reason was.
    sealed class TaskbarGlass
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr LoadLibraryEx(string file, IntPtr zero, uint flags);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [UnmanagedFunctionPointer(CallingConvention.Winapi, CharSet = CharSet.Unicode)] delegate int Initialize(string endPoint, uint pid, string diagnostics, string library, Guid clsid, string data);

        static readonly Guid Class = new Guid("5B0E6C51-6F0B-4C0B-9C44-6A2F5B1D7E11");
        static readonly byte[] library = Load();
        // Different for every version, and for every folder PillDock runs from.
        static readonly string id = Convert.ToHexString(SHA256.HashData(library.Concat(System.Text.Encoding.UTF8.GetBytes(Folder)).ToArray()), 0, 4).ToLowerInvariant();
        static byte[] Load() { using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Taskbar"); using var m = new MemoryStream(); s.CopyTo(m); return m.ToArray(); }

        static string Folder => Store.File("taskbar"); static string Dll => Path.Combine(Folder, $"PillDock.Taskbar.{id}.dll"); static string Look => Path.Combine(Folder, "look.ini");

        readonly Settings settings; readonly object order = new object(); Task queue = Task.CompletedTask;
        uint inside; DateTime since; string told; readonly List<DateTime> falls = new List<DateTime>();
        readonly IntPtr hub; public TaskbarGlass(Settings s, IntPtr hub) { settings = s; this.hub = hub; }

        // Explorer went down several times shortly after the glass came on. It may not be our doing, but the taskbar matters more.
        public event Action GaveUp;
        public bool On { get; private set; }
        internal bool Settled => queue.IsCompleted; internal static string LogFile => Path.Combine(Folder, "look.log");

        int waiting; // a slider changes faster than anybody can see, so only the newest look is passed on
        public void Start() { On = true; if (Interlocked.Exchange(ref waiting, 1) == 0) Later(() => { waiting = 0; Apply(); }); }
        public void Stop() { if (!On) return; On = false; Later(Leave); }
        public void Finish() { Stop(); queue.Wait(3000); }
        void Later(Action work) { lock (order) queue = queue.ContinueWith(t => { try { work(); } catch (Exception ex) { Log.Error("taskbar glass", ex); } }, TaskScheduler.Default); }

        static uint Explorer() { var bar = Native.FindWindow("Shell_TrayWnd", null); if (bar == IntPtr.Zero) return 0; Native.GetWindowThreadProcessId(bar, out uint pid); return pid; }

        // The clock and the tray symbols are white or black by the Windows theme, so the glass has to go with that, whatever ours is set to.
        static bool Dark() { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"); return !(k?.GetValue("SystemUsesLightTheme") is int light && light != 0); }

        void Apply()
        {
            uint pid = Explorer(); if (!On || pid == 0) return; // Explorer is starting; it announces itself when the taskbar is there
            if (inside != 0 && inside != pid && Fell()) return;
            string look = string.Join("\r\n", "[look]", "id=" + id, "host=" + Environment.ProcessId, "dark=" + Bit(Dark()), "magnify=" + Bit(settings.Magnify), "border=" + Bit(settings.Border), "solid=" + Bit(Glass.Backdrop.Dead),
                "clear=" + (int)settings.Transparency, "blur=" + (int)settings.Blur, "shadow=" + (int)settings.Shadow, "round=" + (int)settings.Roundness, "high=" + (int)settings.DockHeight, "icon=" + (int)settings.IconSize, "wide=" + (int)settings.DockWidth, "below=" + (int)settings.DockMargin,
                "tray=" + Bit(settings.TaskbarTray || !settings.StatusEnabled), "widgets=" + Bit(settings.TaskbarWidgets), "start=" + Bit(settings.WindowsKey), "hub=" + (long)hub, "");
            bool there = Listening(pid, out var bell);
            using (bell)
            {
                if (there && inside == pid && look == told) { bell.Set(); return; } // a display may have come or gone
                Write(look); told = look; if (there) { bell.Set(); if (inside != pid) { inside = pid; since = DateTime.UtcNow; } return; }
            }
            Unpack(); if (Directory.Exists(Icons)) Directory.Delete(Icons, true); int hr = Bring(pid); // fresh pictures each time, in case an app has a new icon if (hr < 0) { told = null; throw new COMException("Explorer didn't take the taskbar glass", hr); }
            inside = pid; since = DateTime.UtcNow;
        }

        void Leave() { told = null; if (inside == 0) return; Write($"[look]\r\nid={id}\r\nhost=0\r\n"); if (Listening(Explorer(), out var bell)) using (bell) bell.Set(); }

        bool Fell()
        {
            bool soon = DateTime.UtcNow - since < TimeSpan.FromMinutes(2); inside = 0; if (!soon) return false;
            falls.RemoveAll(t => DateTime.UtcNow - t > TimeSpan.FromMinutes(15)); falls.Add(DateTime.UtcNow); if (falls.Count < 2) return false;
            On = false; falls.Clear(); Log.Error("taskbar glass", new InvalidOperationException("Explorer restarted twice soon after the glass came on; it is now off")); GaveUp?.Invoke(); return true;
        }

        static string Bit(bool on) => on ? "1" : "0";
        static bool Listening(uint pid, out EventWaitHandle bell) => EventWaitHandle.TryOpenExisting($@"Local\PillDock.Taskbar.{id}.{pid}", out bell);
        static void Write(string text)
        {
            Directory.CreateDirectory(Folder); File.WriteAllText(Look + ".new", text);
            // Explorer may be reading the last one at this very moment.
            for (int i = 0; ; i++) try { File.Move(Look + ".new", Look, true); return; } catch (Exception ex) when (i < 40 && (ex is IOException || ex is UnauthorizedAccessException)) { Thread.Sleep(15); }
        }

        // Explorer keeps the library open until it ends, so every version gets a name of its own and old ones go when they can.
        static void Unpack()
        {
            Directory.CreateDirectory(Folder); if (!File.Exists(Dll) || !File.ReadAllBytes(Dll).AsSpan().SequenceEqual(library)) File.WriteAllBytes(Dll, library);
            foreach (var old in Directory.GetFiles(Folder, "PillDock.Taskbar.*.dll").Where(f => !f.Equals(Dll, StringComparison.OrdinalIgnoreCase))) try { File.Delete(old); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        // ---- larger pictures of the icons, which the taskbar shows while they swell

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern uint GlobalGetAtomName(ushort atom, System.Text.StringBuilder text, int size);
        [DllImport("kernel32.dll")] static extern ushort GlobalDeleteAtom(ushort atom);
        static string Icons => Path.Combine(Folder, "icons"); static readonly uint ready = Native.RegisterWindowMessage("PillDock.IconReady");

        // Asked for by the taskbar, on the UI thread: which app, and how many pixels.
        public void Picture(ushort atom, int px)
        {
            var name = new System.Text.StringBuilder(300); if (GlobalGetAtomName(atom, name, 300) == 0) return; GlobalDeleteAtom(atom); if (!On || px is < 16 or > 512) return;
            string app = name.ToString(), source = @"shell:AppsFolder\" + app; ulong h = 14695981039346656037; foreach (char c in app) h = unchecked((h ^ c) * 1099511628211); string path = Path.Combine(Icons, $"{h:x16}-{px}.png");
            if (PillDock.Icons.DisplayName(source) == null) { if (!File.Exists(app)) return; source = app; } // a program without an entry in Start goes by its file; for anything else Windows' own picture stays
            PillDock.Icons.Get(source, image =>
            {
                if (image == null || !On) return;
                try
                {
                    var v = new DrawingVisual(); RenderOptions.SetBitmapScalingMode(v, BitmapScalingMode.HighQuality); using (var dc = v.RenderOpen()) dc.DrawImage(image, new Rect(0, 0, px, px));
                    var b = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32); b.Render(v); var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(b));
                    Directory.CreateDirectory(Icons); using (var f = File.Create(path + ".new")) png.Save(f); File.Move(path + ".new", path, true); foreach (var bar in NativeTaskbar.Bars()) Native.PostMessage(bar, ready, IntPtr.Zero, IntPtr.Zero);
                }
                catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("taskbar icon", ex); }
            });
        }

        // For the uninstaller. A file Explorer still has open can't be deleted, only moved out of the way; Windows clears its temporary folder itself.
        public static void LeaveNothing()
        {
            if (!Directory.Exists(Folder)) return;
            try
            {
                foreach (var f in Directory.GetFiles(Folder, "*.dll").Concat(new[] { Look, LogFile }).Where(File.Exists))
                    try { File.Delete(f); } catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { File.Move(f, Path.Combine(Path.GetTempPath(), "PillDock-" + Guid.NewGuid().ToString("N") + ".old")); }
                if (Directory.Exists(Icons)) Directory.Delete(Icons, true); Directory.Delete(Folder);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }

        // The way Visual Studio looks into a running app: Windows itself loads the library into Explorer.
        static int Bring(uint pid)
        {
            var xaml = LoadLibraryEx("Windows.UI.Xaml.dll", IntPtr.Zero, 0x800); var at = xaml == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(xaml, "InitializeXamlDiagnosticsEx"); if (at == IntPtr.Zero) return unchecked((int)0x80004001);
            var go = Marshal.GetDelegateForFunctionPointer<Initialize>(at); int hr = 0;
            // A thread can only do this once, so each try gets a fresh one.
            var t = new Thread(() => { const int NOTFOUND = unchecked((int)0x80070490); for (int i = 1; i < 200; i++) if ((hr = go("VisualDiagConnection" + i, pid, null, Dll, Class, Look)) != NOTFOUND) break; }) { IsBackground = true }; t.Start();
            return t.Join(20000) ? hr : unchecked((int)0x800705B4);
        }
    }
}
