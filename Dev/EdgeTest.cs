using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using PillDock.Glass;
using PillDock.Overlays;

namespace PillDock.Dev
{
    // How quickly and how reliably the pills come and go: the rules on their own, then the dock itself, then with a real mouse where nobody else uses one.
    static partial class SelfTest
    {
        [StructLayout(LayoutKind.Sequential)] struct HAND { public int Type, Pad; public int X, Y, Data; public uint Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll")] static extern uint SendInput(uint n, [In] HAND[] all, int size);
        static void Slide(int x, int y) => SendInput(1, new[] { new HAND { X = x, Y = y, Flags = 1 } }, Marshal.SizeOf<HAND>());

        static async Task Edges(App app, RECT low, Display d, Action<int, int> to, int cx, int cy, int edge)
        {
            var strip = new RECT(100, 1078, 900, 1081); var room = new RECT(80, 1000, 920, 1081); var at = new POINT { X = 500, Y = 1079 }; var off = new POINT { X = 500, Y = 600 }; int flips = 0; bool full = false;
            AutoHide New(double rest, double leave, double push) { var h = new AutoHide(() => strip, () => room, () => full); h.Configure(true, rest, leave, push); flips = 0; h.Changed += on => flips++; h.PointerMoved(off); return h; }
            async Task<double> Time(Func<bool> until, int most) { var w = Stopwatch.StartNew(); while (!until() && w.ElapsedMilliseconds < most) await Task.Delay(1); return w.Elapsed.TotalMilliseconds; }

            var a = New(80, 200, 32); a.PointerMoved(at); Check("coming to the edge alone isn't enough", !a.Shown); a.PointerMoved(at, 40); Check("pushing on against it shows the pill at once", a.Shown);
            a.PointerMoved(off); Check("leaving doesn't hide it at once", a.Shown); double gone = await Time(() => !a.Shown, 600); Check($"but after the wait ({gone:0} of 200 ms)", !a.Shown && gone > 185 && gone < 260);
            a = New(80, 200, 32); a.PointerMoved(at); double came = await Time(() => a.Shown, 600); Check($"resting there does it as well ({came:0} of 80 ms)", a.Shown && came < 140);
            a = New(80, 200, 32); for (int i = 0; i < 12; i++) { a.PointerMoved(at); a.PointerMoved(at, 5); a.PointerMoved(off); } await Task.Delay(150); Check("brushing it again and again doesn't", flips == 0);
            a = New(400, 200, 160); a.PointerMoved(at); a.PointerMoved(at, 90); await Task.Delay(230); a.PointerMoved(at, 90); Check("small pushes with pauses don't add up", !a.Shown); a.Stop();
            a = New(150, 200, 0); a.PointerMoved(at); a.PointerMoved(at, 5000); Check("where another display begins, a push doesn't count", !a.Shown); a.PointerMoved(off); await Task.Delay(220); Check("and passing through does nothing", flips == 0);
            a = New(0, 200, 0); a.PointerMoved(at); Check("without any wait it is there with the first movement", a.Shown);
            var line = new POINT { X = 500, Y = 1000 }; var above = new POINT { X = 500, Y = 999 }; flips = 0; for (int i = 0; i < 400; i++) { a.PointerMoved(i % 2 == 0 ? above : line); if (i % 20 == 0) await Task.Delay(10); } Check("to and fro across the boundary never flickers", flips == 0 && a.Shown);
            a.PointerMoved(at); full = true; a.Reconsider(); Check("a full-screen app puts it away", !a.Shown); for (int i = 0; i < 5; i++) a.PointerMoved(at, 50); await Task.Delay(60); Check("and keeps it away", !a.Shown); full = false; a.PointerMoved(at, 50); Check("until it ends", a.Shown);
            a.Dismiss(); a.PointerMoved(at, 500); await Task.Delay(60); Check("sent away it stays away while the pointer is still there", !a.Shown); a.PointerMoved(off); a.PointerMoved(at); Check("and comes when the pointer returns", a.Shown); a.Stop();
            Display Screen(int l, int t, int r, int b) => new Display { Handle = (IntPtr)(l * 7 + t + 1), Bounds = new RECT(l, t, r, b), Scale = 1 };
            Display one = Screen(0, 0, 1920, 1080), below = Screen(300, 1080, 2200, 2160), beside = Screen(1920, 0, 3840, 1080), corner = Screen(1920, 1080, 3840, 2160); Check("a display below is noticed, one beside or across the corner isn't in the way", below.Touches(one, true) && one.Touches(below, false) && !beside.Touches(one, true) && !corner.Touches(one, true));

            var dock = app.Docks[0]; var status = app.Statuses[0]; var spent = new List<double>(); int shows = 0; dock.Hide.Changed += on => shows++;
            for (int i = 0; i < 10; i++)
            {
                to(cx, cy); if (!await Until(() => !dock.OnScreen, 3000)) break; to(cx, edge); var w = Stopwatch.StartNew(); app.Hub.Simulate(new POINT { X = cx, Y = edge }, 300); spent.Add(w.Elapsed.TotalMilliseconds); if (!dock.Hide.Shown) break; await Task.Delay(120);
            }
            spent.Sort(); report.AppendLine($"info: pushing against the edge until the dock is on its way: {string.Join(" ", spent.Select(x => x.ToString("0.0")))} ms"); Check($"the dock is on its way within a frame, ten times out of {spent.Count}", spent.Count == 10 && spent[5] < 7 && spent[8] < 17);
            Check("the pill at the top stays out of it", !status.Hide.Shown); var icons = dock.TestCenters(); to(icons[2].X, icons[2].Y); await Task.Delay(500); Check("where it wants to know of every movement: the whole dock", dock.Watched.Contains(icons[0]) && dock.Watched.Contains(icons[^1]));
            for (int i = 0; i < 60; i++) { var p = icons[i % icons.Count]; to(p.X, i % 7 == 6 ? p.Y - 25 : p.Y); await Task.Delay(12); } Check("rushing over the icons keeps it open", dock.Hide.Shown); int was = shows; to(cx, cy); await Task.Delay((int)app.Settings.HideDelay + 120); to(cx, edge); app.Hub.Simulate(new POINT { X = cx, Y = edge }, 300); await Task.Delay(600);
            Check($"coming back in the middle of leaving turns it round ({shows - was} changes)", dock.Hide.Shown && dock.OnScreen && shows - was == 2); Shot("turned", low); to(cx, cy); Check("and it leaves in the end", await Until(() => !dock.OnScreen, 3000));
            to(SpotX(app), d.Bounds.Top); app.Hub.Simulate(new POINT { X = SpotX(app), Y = d.Bounds.Top }, -5000); Check("throwing the pointer at a browser tab doesn't bring the pill at the top", !status.Hide.Shown); to(cx, cy);

            if (Environment.GetEnvironmentVariable("PILLDOCK_TEST_MOUSE") == null) { report.AppendLine("skip: the real mouse"); return; }
            app.Hub.SimulatedOnly = false; var real = new List<double>(); app.Hub.Watch(); int heard = 0; app.Hub.PointerMoved += (p, push) => heard++;
            for (int i = 0; i < 6; i++)
            {
                SetCursorPos(cx, cy); if (!await Until(() => !dock.OnScreen, 3000)) break; await Task.Delay(300); heard = 0; Native.GetCursorPos(out var p); var w = new Stopwatch(); for (int k = 0; k < 400 && !dock.Hide.Shown; k++) { Slide(0, 60); await Task.Delay(1); Native.GetCursorPos(out p); if (p.Y >= edge && !w.IsRunning) w.Start(); } real.Add(w.Elapsed.TotalMilliseconds);
            }
            real.Sort(); report.AppendLine($"info: a real mouse at the edge until the dock is on its way: {string.Join(" ", real.Select(x => x.ToString("0")))} ms"); Check($"a real mouse calls the dock too ({real.Count} of 6)", real.Count == 6 && dock.Hide.Shown && real[3] < 60);
            SetCursorPos(cx, cy); await Until(() => !dock.OnScreen, 3000); await Task.Delay(300); heard = 0; var cost = Process.GetCurrentProcess().TotalProcessorTime; for (int i = 0; i < 1000; i++) { Slide(i % 40 < 20 ? 3 : -3, 0); if (i % 4 == 3) await Task.Delay(1); }
            Check($"movements elsewhere stay out of it ({heard} of 1000 heard)", heard < 30); icons = dock.TestCenters(); SetCursorPos(cx, cy); app.Hub.SimulatedOnly = true; to(cx, cy);
        }
    }
}
