using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;

namespace PillDock
{
    // Clips the real Windows taskbar into rounded pills and sets its opacity.
    // Runs on its own thread because UI Automation calls wait on Explorer.
    class TaskbarStyler
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int GetWindowRgnBox(IntPtr h, out RECT r);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr h, IntPtr rgn, bool redraw);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        [DllImport("user32.dll")] static extern int GetDpiForWindow(IntPtr h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int w, int h);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int l, int t, int r, int b);
        [DllImport("gdi32.dll")] static extern int CombineRgn(IntPtr dst, IntPtr a, IntPtr b, int mode);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr o);
        [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }

        const int GWL_EXSTYLE = -20, WS_EX_LAYERED = 0x80000, RGN_OR = 2, LWA_ALPHA = 2;

        readonly Settings settings;
        readonly AutoResetEvent wake = new AutoResetEvent(false);
        volatile bool running;
        Thread thread;
        AutomationElement frame; IntPtr frameBar;
        string applied; int appliedAlpha = 255;

        public TaskbarStyler(Settings s) { settings = s; }

        public void Start()
        {
            if (running) { wake.Set(); return; }
            running = true; applied = null; appliedAlpha = 255;
            thread = new Thread(Loop) { IsBackground = true, Name = "TaskbarStyler" };
            thread.SetApartmentState(ApartmentState.MTA); thread.Start();
        }

        public void Stop()
        {
            if (!running) return;
            running = false; wake.Set(); thread.Join(2000);
            Restore();
        }

        // Puts the taskbar back exactly as Windows draws it.
        public static void Restore()
        {
            var bar = FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero) return;
            int ex = GetWindowLong(bar, GWL_EXSTYLE);
            if ((ex & WS_EX_LAYERED) != 0)
            {
                SetLayeredWindowAttributes(bar, 0, 255, LWA_ALPHA);
                SetWindowLong(bar, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
            }
            SetWindowRgn(bar, IntPtr.Zero, true);
        }

        void Loop()
        {
            while (running)
            {
                try { Apply(); }
                // Explorer restarted or is busy: look the taskbar up again next time.
                catch (Exception ex) when (ex is ElementNotAvailableException || ex is COMException || ex is InvalidOperationException || ex is TimeoutException) { frame = null; }
                wake.WaitOne(500);
            }
        }

        void Apply()
        {
            var bar = FindWindow("Shell_TrayWnd", null);
            if (bar == IntPtr.Zero || !GetWindowRect(bar, out var b)) { frame = null; return; }

            var pills = FindPills(bar);
            if (pills.Count == 0 || !running) return;

            double scale = GetDpiForWindow(bar) / 96.0;
            int pad = (int)(settings.Padding * scale), inset = (int)(2 * scale), width = b.R - b.L, height = b.B - b.T;
            int corner = (int)((height - 2 * inset) * settings.Roundness / 100);
            var boxes = pills.Select(p => (
                l: Math.Max(0, (int)p.Left - b.L - pad), r: Math.Min(width, (int)p.Right - b.L + pad))).ToList();

            string key = $"{bar}|{height}|{corner}|{string.Join(";", boxes)}";
            if (key != applied || GetWindowRgnBox(bar, out _) == 0)
            {
                var all = CreateRectRgn(0, 0, 0, 0);
                foreach (var (l, r) in boxes)
                {
                    var one = CreateRoundRectRgn(l, inset, r + 1, height - inset + 1, corner, corner);
                    CombineRgn(all, all, one, RGN_OR); DeleteObject(one);
                }
                // Windows owns the region after a successful call.
                if (SetWindowRgn(bar, all, true) == 0) DeleteObject(all); else applied = key;
            }
            ApplyOpacity(bar, (int)Math.Round(settings.Opacity * 2.55));
        }

        void ApplyOpacity(IntPtr bar, int alpha)
        {
            int ex = GetWindowLong(bar, GWL_EXSTYLE); bool layered = (ex & WS_EX_LAYERED) != 0;
            if (alpha == appliedAlpha && layered == (alpha < 255)) return;
            if (!layered) SetWindowLong(bar, GWL_EXSTYLE, ex | WS_EX_LAYERED);
            SetLayeredWindowAttributes(bar, 0, (byte)alpha, LWA_ALPHA);
            if (alpha >= 255) SetWindowLong(bar, GWL_EXSTYLE, ex & ~WS_EX_LAYERED);
            appliedAlpha = alpha;
        }

        // Screen rectangles of the parts to keep: app buttons, then optionally widgets and tray.
        List<Rect> FindPills(IntPtr bar)
        {
            var cache = new CacheRequest { AutomationElementMode = AutomationElementMode.None };
            cache.Add(AutomationElement.BoundingRectangleProperty);
            cache.Add(AutomationElement.AutomationIdProperty);
            cache.Add(AutomationElement.ClassNameProperty);

            if (frame == null || frameBar != bar)
            {
                frame = AutomationElement.FromHandle(bar).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.AutomationIdProperty, "TaskbarFrame"));
                frameBar = bar;
                if (frame == null) return new List<Rect>();
            }
            AutomationElementCollection found;
            using (cache.Activate()) found = frame.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);

            Rect apps = Rect.Empty, widgets = Rect.Empty;
            foreach (AutomationElement e in found)
            {
                var c = e.Cached; var r = c.BoundingRectangle;
                if (r.IsEmpty || r.Width < 1 || (c.ClassName ?? "").StartsWith("SystemTray.")) continue;
                if (c.AutomationId == "WidgetsButton") widgets = r; else apps.Union(r);
            }
            var pills = new List<Rect>();
            if (apps.IsEmpty) return pills;
            pills.Add(apps);
            if (settings.ShowWidgets && !widgets.IsEmpty) pills.Add(widgets);
            var tray = FindWindowEx(bar, IntPtr.Zero, "TrayNotifyWnd", null);
            if (settings.ShowTray && tray != IntPtr.Zero && GetWindowRect(tray, out var t))
                pills.Add(new Rect(t.L, t.T, Math.Max(0, t.R - t.L), Math.Max(0, t.B - t.T)));
            return pills;
        }
    }
}
