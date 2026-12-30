using System;
using System.Windows.Threading;

namespace PillDock
{
    // One timer, or a stretch of time to concentrate in. While one concentrates, Windows keeps still as well, and speaks again afterwards.
    static class Countdown
    {
        static readonly DispatcherTimer end = new DispatcherTimer(); static DateTime until; static TimeSpan left; static bool hushed;
        public static bool On { get; private set; } public static bool Paused { get; private set; } public static bool Focus { get; private set; } public static TimeSpan All { get; private set; }
        public static TimeSpan Left => !On ? TimeSpan.Zero : Paused ? left : until > DateTime.UtcNow ? until - DateTime.UtcNow : TimeSpan.Zero;
        public static double Part => All > TimeSpan.Zero ? Math.Clamp(1 - Left / All, 0, 1) : 0;
        public static string Words { get { var l = Left + TimeSpan.FromMilliseconds(999); return l.TotalHours >= 1 ? $"{(int)l.TotalHours}:{l.Minutes:00}:{l.Seconds:00}" : $"{l.Minutes}:{l.Seconds:00}"; } }
        public static event Action Changed; public static event Action<bool> Ended; // true after concentrating

        static Countdown() { end.Tick += (s, e) => { if (Left > TimeSpan.Zero) { Wind(); return; } bool focus = Focus; Stop(); Ended?.Invoke(focus); }; }
        static void Wind() { end.Stop(); if (!On || Paused) return; end.Interval = Left + TimeSpan.FromMilliseconds(15); end.Start(); }

        public static void Start(TimeSpan time, bool focus)
        {
            Speak(); On = true; Paused = false; Focus = focus; All = time; until = DateTime.UtcNow + time; Wind(); if (focus && !Quiet.On) { hushed = true; _ = Quiet.Begin(DateTime.Now + time + TimeSpan.FromMinutes(1)); } Changed?.Invoke(); // a minute more, so that the end of it is said by us
        }
        public static void Pause() { if (!On) return; if (Paused) { until = DateTime.UtcNow + left; Paused = false; } else { left = Left; Paused = true; } Wind(); Changed?.Invoke(); }
        public static void Stop() { if (!On) return; On = Paused = false; end.Stop(); Speak(); Changed?.Invoke(); }
        // Only takes back what was switched here. Somebody who wanted peace anyway keeps it.
        static void Speak() { if (hushed && Quiet.On) _ = Quiet.Stop(); hushed = false; }
        public static void Woke() { if (On && !Paused) Wind(); }
    }
}
