using System;
using System.IO;
using System.Media;
using System.Threading.Tasks;

namespace PillDock
{
    // A short sound for a new notification. The sounds are worked out here, not recorded, so there are no files to carry along.
    static class Chime
    {
        const int Rate = 44100; static SoundPlayer player; static NoticeSound made; static DateTime last;
        internal static int Played; // for the self-test

        // Windows plays a sound of its own for most notifications, but some programs send theirs without one. Ours only fills in for those.
        public static async void ForNotice(AudioMonitor audio, NoticeSound sound)
        {
            if (sound == NoticeSound.Off || DateTime.UtcNow - last < TimeSpan.FromSeconds(1.5)) return; last = DateTime.UtcNow; // several at once are one sound
            for (int i = 0; i < 14; i++) { if (await audio.WindowsHeard()) return; await Task.Delay(40); } Play(sound);
        }

        public static void Play(NoticeSound sound)
        {
            if (sound == NoticeSound.Off) return; Played++;
            try { if (player == null || made != sound) { player?.Dispose(); player = new SoundPlayer(new MemoryStream(Wave(Tone(sound)))); player.Load(); made = sound; } player.Play(); }
            catch (Exception ex) when (ex is InvalidOperationException || ex is IOException || ex is TimeoutException) { Log.Error("chime", ex); }
        }
        // It is made again in no time, so it isn't kept while nobody needs it.
        public static void Tidy() { if (DateTime.UtcNow - last < TimeSpan.FromSeconds(5)) return; player?.Dispose(); player = null; }

        internal static double[] Tone(NoticeSound sound)
        {
            var s = new double[(int)(Rate * (sound == NoticeSound.Drop ? .34 : sound == NoticeSound.Glass ? .95 : 1.05))];
            // One struck note: when it starts, how high and loud it is, how fast it fades, and the overtones that give it its colour.
            void Note(double at, double pitch, double loud, double fade, params (double times, double part, double faster)[] over)
            {
                for (int i = (int)(at * Rate); i < s.Length; i++) { double t = i / (double)Rate - at, soft = Math.Min(1, t / .004), v = 0; foreach (var (times, part, faster) in over) v += part * Math.Sin(2 * Math.PI * pitch * times * t) * Math.Exp(-t * fade * faster); s[i] += loud * soft * v; }
            }
            switch (sound)
            {
                case NoticeSound.Chime: foreach (var (at, pitch) in new[] { (0.0, 880.0), (.13, 1318.5) }) Note(at, pitch, .5, 5.2, (1, 1, 1), (2, .22, 1.8), (3, .07, 2.6)); break;
                case NoticeSound.Glass: Note(0, 1568, .5, 6.5, (1, 1, 1), (2.32, .34, 1.7), (4.25, .12, 3)); Note(.07, 2349, .22, 8, (1, 1, 1), (2.32, .2, 2)); break;
                case NoticeSound.Drop: { double turn = 0; for (int i = 0; i < s.Length; i++) { double t = i / (double)Rate; turn += 2 * Math.PI * (430 + 760 * (1 - Math.Exp(-t * 26))) / Rate; s[i] = .8 * Math.Min(1, t / .005) * Math.Exp(-t * 15) * Math.Sin(turn); } break; }
            }
            // About as loud as the one of Windows, and gone softly at the end.
            double most = 0; foreach (double v in s) most = Math.Max(most, Math.Abs(v)); int tail = (int)(.06 * Rate); for (int i = 0; i < s.Length; i++) s[i] *= .34 / most * Math.Min(1, (s.Length - 1 - i) / (double)tail); return s;
        }

        static byte[] Wave(double[] s)
        {
            var m = new MemoryStream(); using var w = new BinaryWriter(m); int bytes = s.Length * 2;
            w.Write("RIFF".ToCharArray()); w.Write(36 + bytes); w.Write("WAVEfmt ".ToCharArray()); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data".ToCharArray()); w.Write(bytes);
            foreach (double v in s) w.Write((short)Math.Round(v * short.MaxValue)); w.Flush(); return m.ToArray();
        }
    }
}
