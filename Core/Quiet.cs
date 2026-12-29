using System;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace PillDock
{
    // Do not disturb: the switch of Windows itself, so other programs, sounds and the priority list all follow it. What Windows lacks is an end to it;
    // that is kept here, and in the settings, so that it also comes after a restart.
    static class Quiet
    {
        // How Windows' own settings page turns it on and off. Not documented, so everything here copes with it being gone.
        [ComImport, Guid("6BFF4732-81EC-4FFB-AE67-B6C1BC29631F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IQuietHours { [PreserveSig] int Get([MarshalAs(UnmanagedType.LPWStr)] out string profile); [PreserveSig] int Set([MarshalAs(UnmanagedType.LPWStr)] string profile); }
        const string Off = "Microsoft.QuietHoursProfile.Unrestricted", Priority = "Microsoft.QuietHoursProfile.PriorityOnly";

        static Settings settings; static Dispatcher ui; static readonly DispatcherTimer clock = new DispatcherTimer(); static bool on, works = true; static int asked;
        internal static Func<string> Reads = Ask; internal static Func<string, bool> Writes = Tell; // the self-test puts its own switch here

        public static bool On => on; public static DateTime? Until => on ? settings?.QuietUntil : null;
        public static event Action Changed, Ended; public static bool Own => on && !works; // Windows didn't take it, so only PillDock keeps still

        public static void Start(Settings s) { settings = s; ui = Dispatcher.CurrentDispatcher; clock.Tick += (a, b) => Tick(); Look(); }

        // Asks Windows how it stands; somebody may have switched it there.
        public static async void Look()
        {
            if (ui == null) return; int turn = ++asked; string now = await Task.Run(() => { try { return Reads(); } catch (Exception ex) { Log.Error("quiet", ex); return null; } }); if (turn != asked) return; // something newer is on its way
            if (now != null) works = true; Take(now != null ? now != Off : !works && on);
        }
        static void Take(bool now)
        {
            bool news = on != now; on = now; if (!on && settings.QuietUntil != null) { settings.QuietUntil = null; news = true; } if (on && settings.QuietUntil is DateTime end && end <= DateTime.Now) { Stop(); return; } Wind(); if (news) Changed?.Invoke();
        }

        // Null means until it is switched off again.
        public static Task Begin(DateTime? until) { settings.QuietUntil = until; return Switch(true); }
        public static Task Stop() { settings.QuietUntil = null; return Switch(false); }
        static async Task Switch(bool to)
        {
            int turn = ++asked; on = to; Wind(); Changed?.Invoke(); bool done = await Task.Run(() => { try { return Writes(to ? Priority : Off); } catch (Exception ex) { Log.Error("quiet", ex); return false; } });
            works = done; if (done && turn == asked) Look(); // without Windows' help at least PillDock itself keeps still
        }

        static void Wind() { clock.Stop(); if (Until is not DateTime end) return; var left = end - DateTime.Now; clock.Interval = left < TimeSpan.FromMinutes(1) ? left > TimeSpan.Zero ? left : TimeSpan.FromMilliseconds(1) : TimeSpan.FromSeconds(Math.Min(60, left.TotalSeconds % 60 + .05)); clock.Start(); }
        static void Tick() { if (Until is DateTime end && end <= DateTime.Now.AddMilliseconds(50)) { _ = Stop(); Ended?.Invoke(); } else { Wind(); Changed?.Invoke(); } }
        public static void Woke() { if (Until is DateTime end && end <= DateTime.Now) _ = Stop(); else Look(); }

        // "42 min left", "1 h 5 min left", "until 08:00" when that is far off, or just "On".
        public static string Words
        {
            get
            {
                if (!on) return "Off"; if (Until is not DateTime end) return "On"; int m = (int)Math.Ceiling((end - DateTime.Now).TotalMinutes - .01); if (m <= 1) return "1 min left";
                return m < 60 ? $"{m} min left" : m <= 180 ? $"{m / 60} h{(m % 60 > 0 ? $" {m % 60} min" : "")} left" : $"Until {end:t}";
            }
        }
        // The choices offered everywhere, with the moment each of them ends.
        public static readonly (string name, string brief, Func<DateTime?> end)[] Choices =
        {
            ("30 minutes", "30 min", () => DateTime.Now.AddMinutes(30)), ("1 hour", "1 h", () => DateTime.Now.AddHours(1)), ("2 hours", "2 h", () => DateTime.Now.AddHours(2)),
            ("Until 8 in the morning", "Until 8:00", () => DateTime.Now.Hour < 8 ? DateTime.Today.AddHours(8) : DateTime.Today.AddDays(1).AddHours(8)), ("Until I turn it off", "No end", () => null),
        };

        static IQuietHours Switchboard() => (IQuietHours)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("F53321FA-34F8-4B7F-B9A3-361877CB94CF"), true));
        static string Ask() { var q = Switchboard(); try { return q.Get(out string p) == 0 ? p : null; } finally { Marshal.ReleaseComObject(q); } }
        static bool Tell(string profile) { var q = Switchboard(); try { return q.Set(profile) == 0; } finally { Marshal.ReleaseComObject(q); } }
    }
}
