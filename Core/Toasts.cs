using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Automation;
using System.Windows.Threading;

namespace PillDock
{
    // One popup, as Windows shows it. What is done to it here happens to the real one, so a click opens exactly the message it is about.
    sealed class Toast
    {
        public string Key, App, Title, Body; public List<(string name, Action press)> Buttons = new List<(string, Action)>(); public Action Open, Away;
        public bool OnlyWindows; // it has something to type into or a list to choose from, or shows progress
    }

    // Hears when Windows shows a popup, because it tells nobody else that a notification has come. The popup is read like a screen reader would, and kept
    // out of sight while ours is there in its place. It goes on living meanwhile: its sound, its time and what its buttons do all stay with Windows.
    // Between popups nothing of Windows is changed. It puts that part of itself to sleep then, and what is done to a sleeping window can't be undone in time.
    sealed class Toasts : IDisposable
    {
        delegate void WinEvent(IntPtr hook, uint what, IntPtr window, int obj, int child, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr module, WinEvent proc, uint pid, uint thread, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        const uint MOVED = 0x800B, CLOAKED = 0x8017, UNCLOAKED = 0x8018; const string Core = "Windows.UI.Core.CoreWindow";

        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly WinEvent heard; readonly IntPtr hook; IntPtr sizes; uint sized; volatile IntPtr popup; volatile bool open; bool gone;
        readonly object one = new object(); int wanted; readonly HashSet<string> there = new HashSet<string>(); static readonly Dictionary<uint, bool> hosts = new Dictionary<uint, bool>();
        readonly Func<Toast, bool> show; readonly Action<string> went; readonly Action came; readonly DispatcherTimer still = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };

        // "show" says whether we show it; if not, Windows does. "went" names one that Windows has let go, and "came" is for every new one, whoever shows it.
        public Toasts(Func<Toast, bool> show, Action<string> went, Action came)
        {
            this.show = show; this.went = went; this.came = came; heard = Heard; hook = SetWinEventHook(CLOAKED, UNCLOAKED, IntPtr.Zero, heard, 0, 0, 0);
            still.Tick += (s, e) => { if (open && (popup == IntPtr.Zero || !Native.IsWindow(popup) || Native.Cloaked(popup))) Closed(); }; // in case an announcement was missed
            Task.Run(() => { var h = Hosted().FirstOrDefault(Waiting); if (h != IntPtr.Zero && !gone) { popup = h; ui.BeginInvoke(new Action(Follow)); } });
        }

        // The windows of the part of Windows that shows popups. At rest the one for popups is as wide as they are, but has no height.
        static IEnumerable<IntPtr> Hosted() { for (var h = IntPtr.Zero; (h = Native.FindWindowEx(IntPtr.Zero, h, Core, null)) != IntPtr.Zero;) if (IsHost(h)) yield return h; }
        static bool IsHost(IntPtr h)
        {
            Native.GetWindowThreadProcessId(h, out uint pid); lock (hosts) if (hosts.TryGetValue(pid, out bool yes)) return yes; bool it = false;
            try { using var p = Process.GetProcessById((int)pid); it = p.ProcessName == "ShellExperienceHost"; } catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException) { }
            lock (hosts) { if (hosts.Count > 60) hosts.Clear(); hosts[pid] = it; } return it;
        }
        static bool Waiting(IntPtr h) => Native.GetWindowRect(h, out var r) && r.Height == 0 && r.Width > 200;
        static bool Alike(IntPtr h) => Waiting(h) || Native.GetWindowRect(h, out var r) && Display.All().Any(d => Math.Abs(r.Width - 396 * d.Scale) <= 4 && r.Right == d.Bounds.Right && r.Height < d.Bounds.Height * .6);
        static void Sight(IntPtr h, bool on) { bool has = GetWindowRgnBox(h, out _) != 0; if (has == on) SetWindowRgn(h, on ? IntPtr.Zero : CreateRectRgn(0, 0, 0, 0), true); }
        // Whatever becomes of PillDock, Windows shows its popups itself again.
        public static void GiveBack() { foreach (var h in Hosted().ToList()) Sight(h, true); }

        void Follow() { if (gone || popup == IntPtr.Zero) return; uint thread = Native.GetWindowThreadProcessId(popup, out uint pid); if (sized == thread) return; if (sizes != IntPtr.Zero) UnhookWinEvent(sizes); sizes = SetWinEventHook(MOVED, MOVED, IntPtr.Zero, heard, pid, thread, 0); sized = thread; }

        void Heard(IntPtr k, uint what, IntPtr h, int obj, int child, uint thread, uint time)
        {
            if (obj != 0 || gone) return; if (h != popup && (what != UNCLOAKED || Native.ClassOf(h) != Core || !IsHost(h))) return;
            if (what == CLOAKED) { Closed(); return; } if (what == MOVED && !open) return;
            // A window we don't know yet may be something else of Windows. Unless it looks just like popups, it stays in sight until it turns out to hold some.
            if (h != popup && Alike(h)) { popup = h; Follow(); } if (h == popup) { if (!open) Sight(h, false); open = true; still.Start(); } Read(h);
        }

        void Closed() { open = false; still.Stop(); var h = popup; if (h != IntPtr.Zero) Task.Run(() => Sight(h, true)); Task.Run(() => { lock (one) { foreach (var k in there.ToList()) ui.BeginInvoke(new Action(() => went(k))); there.Clear(); } }); }

        void Read(IntPtr h)
        {
            if (Interlocked.Increment(ref wanted) > 2) { Interlocked.Decrement(ref wanted); return; } // one at work and one waiting see everything
            Task.Run(() =>
            {
                lock (one)
                {
                    Interlocked.Decrement(ref wanted); if (gone) return;
                    try
                    {
                        // What it holds may come a moment after the window.
                        List<Toast> all = null; for (int i = 0; i < 6 && !(all = Inside(h)).Any(); i++) { Thread.Sleep(50); if (Native.Cloaked(h)) return; } if (all.Count == 0) { Sight(h, true); return; }
                        if (h != popup) { popup = h; open = true; Sight(h, false); ui.BeginInvoke(new Action(() => { Follow(); still.Start(); })); }
                        foreach (var k in there.Where(k => !all.Any(t => t.Key == k)).ToList()) { there.Remove(k); ui.BeginInvoke(new Action(() => went(k))); }
                        if (all.Any(t => !there.Contains(t.Key))) ui.BeginInvoke(came); foreach (var t in all) if (there.Add(t.Key) && (t.OnlyWindows || !(bool)ui.Invoke(new Func<bool>(() => !gone && show(t))))) Sight(h, true); if (!open) Sight(h, true); // it went while we were looking
                    }
                    catch (Exception ex) when (ex is ElementNotAvailableException || ex is COMException || ex is InvalidOperationException || ex is TimeoutException) { Sight(h, true); Log.Error("popup", ex); } // better Windows' own than none
                }
            });
        }

        static List<Toast> Inside(IntPtr h)
        {
            var list = new List<Toast>(); var root = AutomationElement.FromHandle(h);
            foreach (AutomationElement e in root.FindAll(TreeScope.Descendants, new OrCondition(new PropertyCondition(AutomationElement.ClassNameProperty, "FlexibleToastView"), new PropertyCondition(AutomationElement.AutomationIdProperty, "NormalToastView"), new PropertyCondition(AutomationElement.AutomationIdProperty, "PriorityToastView"))))
            {
                var t = new Toast { Key = string.Join(".", e.GetRuntimeId()) }; var text = new List<string>(); var view = e;
                foreach (AutomationElement x in e.FindAll(TreeScope.Descendants, Condition.TrueCondition))
                {
                    var c = x.Current; var kind = c.ControlType; string id = c.AutomationId, name = c.Name?.Trim();
                    if (kind == ControlType.Edit || kind == ControlType.ComboBox || kind == ControlType.ProgressBar) t.OnlyWindows = true;
                    else if (kind == ControlType.Button) { var b = x; if (id == "DismissButton") t.Away = () => Press(b); else if (id == "VerbButton" && !string.IsNullOrEmpty(name)) t.Buttons.Add((name, () => Press(b))); }
                    else if (kind == ControlType.Text && !string.IsNullOrEmpty(name)) { if (id == "SenderName") t.App = name; else if (id is "Title" or "TitleText") t.Title ??= name; else if (id != "VerbText") text.Add(name); }
                }
                if (t.Title == null && text.Count > 0) { t.Title = text[0]; text.RemoveAt(0); } t.Body = string.Join("\n", text); t.Open = () => Press(view); list.Add(t);
            }
            return list;
        }
        // The program behind it may come to the front for this, as it could if one had clicked there.
        static void Press(AutomationElement e) => Task.Run(() => { try { Native.MayComeForward(); AllowSetForegroundWindow(-1); ((InvokePattern)e.GetCurrentPattern(InvokePattern.Pattern)).Invoke(); } catch (Exception ex) when (ex is ElementNotAvailableException || ex is ElementNotEnabledException || ex is COMException || ex is InvalidOperationException) { Log.Error("popup", ex); } });

        public void Dispose() { if (gone) return; gone = true; still.Stop(); UnhookWinEvent(hook); if (sizes != IntPtr.Zero) UnhookWinEvent(sizes); Task.Run(GiveBack).Wait(1500); }
    }
}
