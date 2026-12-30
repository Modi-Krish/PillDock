using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media;
using Windows.Media.Control;

namespace PillDock
{
    // One player and what it is playing, as the app itself reports it to Windows.
    sealed class Track
    {
        public string AppId, App, Title = "", Artist = ""; public BitmapSource Art, Icon; public Color Tint = NowPlaying.Plain;
        public bool Playing, CanToggle, CanPrevious, CanNext, CanSeek, CanShuffle, CanRepeat, Shuffle, Video; public MediaPlaybackAutoRepeatMode Repeat;
        public TimeSpan Length; public double Rate = 1;
        internal TimeSpan At; internal DateTimeOffset Since, Stamp; internal GlobalSystemMediaTransportControlsSession Session; internal int Reading; internal Action Leave; // stops listening to that session

        // Apps report their position now and then; in between it is worked out from the clock.
        public TimeSpan Now { get { var t = Playing ? At + (DateTimeOffset.Now - Since) * Rate : At; return t < TimeSpan.Zero ? TimeSpan.Zero : Length > TimeSpan.Zero && t > Length ? Length : t; } }
        public string Line => string.IsNullOrWhiteSpace(Artist) ? Title : Title + "  \u2022  " + Artist;
    }

    // Follows every app that tells Windows what it is playing: browsers, Spotify, the Media Player and so on. Everything runs on the
    // UI thread except Windows' own callbacks, which are passed on to it.
    sealed class NowPlaying
    {
        public static readonly Color Plain = Color.FromRgb(98, 160, 255);
        public static string Only; // the self-test looks only at its own player, never at the user's

        readonly Dispatcher ui = Dispatcher.CurrentDispatcher; readonly Dictionary<string, (string name, BitmapSource icon)> known = new Dictionary<string, (string, BitmapSource)>();
        GlobalSystemMediaTransportControlsSessionManager manager; List<Track> all = new List<Track>(); string picked;

        public IReadOnlyList<Track> All => all;
        public Track Current { get; private set; }
        public bool Playing => Current?.Playing == true;
        public event Action Changed;

        public async Task Start()
        {
            manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            manager.SessionsChanged += (s, e) => Post(Collect); manager.CurrentSessionChanged += (s, e) => Post(Choose); Collect();
        }
        void Post(Action a) => ui.BeginInvoke(new Action(() => { try { a(); } catch (Exception ex) { Log.Error("media", ex); } }));

        public void Collect()
        {
            if (manager == null) return;
            var old = all; all = new List<Track>();
            foreach (var s in manager.GetSessions())
            {
                string id = s.SourceAppUserModelId; if (Only != null && id != Only) continue;
                var t = new Track { AppId = id, Session = s, App = id }; var was = old.FirstOrDefault(o => o.AppId == id);
                if (was != null) { was.Session = null; t.Title = was.Title; t.Artist = was.Artist; t.Art = was.Art; t.Tint = was.Tint; t.At = was.At; t.Since = was.Since; t.Stamp = was.Stamp; t.Playing = was.Playing; }
                Name(t); all.Add(t);
                Listen(t, s); ReadState(t); ReadTime(t); ReadWork(t);
            }
            foreach (var o in old) { o.Session = null; o.Leave?.Invoke(); o.Leave = null; } // late events of replaced sessions are ignored
            Choose();
        }

        void Listen(Track t, GlobalSystemMediaTransportControlsSession s)
        {
            Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, PlaybackInfoChangedEventArgs> state = (x, e) => Post(() => { if (t.Session != null) { ReadState(t); Choose(); } });
            Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, TimelinePropertiesChangedEventArgs> time = (x, e) => Post(() => { if (t.Session != null) ReadTime(t); });
            Windows.Foundation.TypedEventHandler<GlobalSystemMediaTransportControlsSession, MediaPropertiesChangedEventArgs> work = (x, e) => Post(() => ReadWork(t));
            s.PlaybackInfoChanged += state; s.TimelinePropertiesChanged += time; s.MediaPropertiesChanged += work;
            t.Leave = () => { try { s.PlaybackInfoChanged -= state; s.TimelinePropertiesChanged -= time; s.MediaPropertiesChanged -= work; } catch (COMException) { } }; // the player may be gone already
        }

        // What plays wins; the player the user picked wins over that; otherwise the one Windows considers current.
        void Choose()
        {
            string now = null; try { now = manager?.GetCurrentSession()?.SourceAppUserModelId; } catch (COMException) { }
            bool Shown(Track t) => t.Title.Length > 0;
            Current = all.FirstOrDefault(t => t.AppId == picked && Shown(t)) ?? all.FirstOrDefault(t => t.Playing && t.AppId == now && Shown(t)) ?? all.FirstOrDefault(t => t.Playing && Shown(t)) ?? all.FirstOrDefault(t => t.AppId == now && Shown(t)) ?? all.FirstOrDefault(Shown);
            Changed?.Invoke();
        }
        public void Pick(Track t) { picked = t.AppId; Choose(); }

        void ReadState(Track t)
        {
            var i = t.Session.GetPlaybackInfo(); if (i == null) return; var c = i.Controls; bool playing = i.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            if (playing != t.Playing) { t.At = t.Now; t.Since = DateTimeOffset.Now; t.Playing = playing; if (!playing && picked == t.AppId) picked = null; }
            t.Rate = i.PlaybackRate is double r && r > 0 ? r : 1; t.Shuffle = i.IsShuffleActive == true; t.Repeat = i.AutoRepeatMode ?? MediaPlaybackAutoRepeatMode.None; t.Video = i.PlaybackType == MediaPlaybackType.Video;
            t.CanToggle = c.IsPlayPauseToggleEnabled || c.IsPlayEnabled || c.IsPauseEnabled; t.CanNext = c.IsNextEnabled; t.CanPrevious = c.IsPreviousEnabled; t.CanSeek = c.IsPlaybackPositionEnabled; t.CanShuffle = c.IsShuffleEnabled; t.CanRepeat = c.IsRepeatEnabled;
        }

        void ReadTime(Track t)
        {
            var l = t.Session.GetTimelineProperties(); if (l == null) return;
            t.Length = l.EndTime > l.StartTime ? l.EndTime - l.StartTime : TimeSpan.Zero;
            if (l.LastUpdatedTime == t.Stamp) return; // nothing new: our own clock is the better source
            // Some apps never fill in when they measured; then it was just now.
            t.Stamp = l.LastUpdatedTime; t.At = l.Position - l.StartTime; var age = DateTimeOffset.Now - l.LastUpdatedTime; t.Since = age < TimeSpan.Zero || age > TimeSpan.FromHours(12) ? DateTimeOffset.Now : l.LastUpdatedTime;
        }

        async void ReadWork(Track t)
        {
            if (t.Session == null) return;
            int turn = ++t.Reading;
            try
            {
                GlobalSystemMediaTransportControlsSessionMediaProperties p = null;
                // A player that has only just started isn't always ready to answer.
                for (int i = 0; p == null && i < 4; i++) try { p = await t.Session.TryGetMediaPropertiesAsync(); } catch (COMException) when (i < 3) { await Task.Delay(300); if (turn != t.Reading || t.Session == null) return; } if (turn != t.Reading || t.Session == null || p == null) return;
                string title = (p.Title ?? "").Trim(), artist = (p.Artist ?? "").Trim(); if (artist.Length == 0) artist = (p.AlbumArtist ?? "").Trim();
                bool other = title != t.Title || artist != t.Artist; BitmapSource art = null;
                try { if (p.Thumbnail != null) art = await Picture(p.Thumbnail); } catch (Exception ex) when (ex is COMException || ex is IOException || ex is NotSupportedException || ex is ArgumentException || ex is UnauthorizedAccessException) { } // gone again, or a format Windows can't read
                if (turn != t.Reading) return;
                t.Title = title; t.Artist = artist;
                // The same song often arrives twice, first without its cover.
                if (art != null || other) { t.Art = art; t.Tint = art == null ? Plain : Vivid(art); }
                if (t.Session != null) { ReadState(t); ReadTime(t); }
                Choose();
            }
            catch (Exception ex) when (ex is COMException || ex is TaskCanceledException) { Log.Error("media " + t.AppId, ex); } // the app closed meanwhile
        }

        static async Task<BitmapSource> Picture(Windows.Storage.Streams.IRandomAccessStreamReference from)
        {
            using var s = await from.OpenReadAsync(); using var copy = new MemoryStream(); await s.AsStreamForRead().CopyToAsync(copy); if (copy.Length == 0) return null;
            copy.Position = 0; var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = copy; b.EndInit();
            if (b.PixelWidth > 900) { copy.Position = 0; b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 900; b.StreamSource = copy; b.EndInit(); }
            b.Freeze(); return b;
        }

        // The most telling colour of a cover: strong colours count for more than large grey areas.
        internal static Color Vivid(BitmapSource art)
        {
            const int N = 24; var small = new TransformedBitmap(art, new ScaleTransform((double)N / art.PixelWidth, (double)N / art.PixelHeight)); var px = new FormatConvertedBitmap(small, PixelFormats.Bgr32, null, 0);
            int w = px.PixelWidth, h = px.PixelHeight; var b = new byte[w * h * 4]; px.CopyPixels(b, w * 4, 0); var bins = new (double weight, double r, double g, double b)[12];
            for (int i = 0; i < b.Length; i += 4)
            {
                double B = b[i], G = b[i + 1], R = b[i + 2], max = Math.Max(R, Math.Max(G, B)), min = Math.Min(R, Math.Min(G, B)), d = max - min; if (max < 40 || d < 24) continue;
                double hue = max == R ? (G - B) / d % 6 : max == G ? (B - R) / d + 2 : (R - G) / d + 4; int k = (int)((hue + 6) % 6 * 2) % 12; double s = d / max * d; bins[k] = (bins[k].weight + s, bins[k].r + R * s, bins[k].g + G * s, bins[k].b + B * s);
            }
            var best = bins.OrderByDescending(x => x.weight).First(); if (best.weight < 400) return Color.FromRgb(214, 219, 230); // a grey cover
            double r = best.r / best.weight, g = best.g / best.weight, bl = best.b / best.weight, top = Math.Max(r, Math.Max(g, bl)), lift = 236 / top; r *= lift; g *= lift; bl *= lift;
            double light = .299 * r + .587 * g + .114 * bl; if (light < 105) { double m = (105 - light) / (255 - light); r += (255 - r) * m; g += (255 - g) * m; bl += (255 - bl) * m; } // dark blues and reds stay readable
            return Color.FromRgb((byte)Math.Min(255, r), (byte)Math.Min(255, g), (byte)Math.Min(255, bl));
        }

        void Name(Track t)
        {
            if (known.TryGetValue(t.AppId, out var k)) { t.App = k.name; t.Icon = k.icon; return; }
            string id = t.AppId, target = null, name = null;
            // Browsers add the profile to their id, e.g. Chrome.UserData.Profile1; plain programs report just their file name.
            foreach (var guess in new[] { id, id.Split('.')[0] }) if (name == null && guess.Length > 0 && !guess.Contains('\\')) { name = Icons.DisplayName(@"shell:AppsFolder\" + guess); if (name != null) target = @"shell:AppsFolder\" + guess; }
            if (name == null && Catalog.Apps.FirstOrDefault(a => a.Target != null && Path.GetFileName(a.Target).Equals(id, StringComparison.OrdinalIgnoreCase)) is Entry e) { name = e.Name; target = e.Open; }
            if (name == null) name = Path.GetFileNameWithoutExtension(id.Split('!')[0]); if (string.IsNullOrWhiteSpace(name)) name = "App";
            known[id] = (name, null); t.App = name;
            if (target != null) Icons.Get(target, i => { known[id] = (name, i); foreach (var x in all) if (x.AppId == id) x.Icon = i; Changed?.Invoke(); }, 64);
        }

        // ---- controls. The app answers with an event, which updates what is shown.

        public void Toggle(Track t) => Ask(t, s => s.TryTogglePlayPauseAsync().AsTask());
        public void Next(Track t) => Ask(t, s => s.TrySkipNextAsync().AsTask());
        public void Previous(Track t) => Ask(t, s => s.TrySkipPreviousAsync().AsTask());
        public void Shuffle(Track t) => Ask(t, s => s.TryChangeShuffleActiveAsync(!t.Shuffle).AsTask());
        public void Repeat(Track t) => Ask(t, s => s.TryChangeAutoRepeatModeAsync(t.Repeat switch { MediaPlaybackAutoRepeatMode.None => MediaPlaybackAutoRepeatMode.List, MediaPlaybackAutoRepeatMode.List => MediaPlaybackAutoRepeatMode.Track, _ => MediaPlaybackAutoRepeatMode.None }).AsTask());
        public void Seek(Track t, TimeSpan to) { t.At = to; t.Since = DateTimeOffset.Now; Ask(t, s => s.TryChangePlaybackPositionAsync(to.Ticks).AsTask()); }
        static async void Ask(Track t, Func<GlobalSystemMediaTransportControlsSession, Task<bool>> what)
        {
            if (t?.Session == null) return;
            try { await what(t.Session); } catch (Exception ex) when (ex is COMException || ex is TaskCanceledException) { Log.Error("media control", ex); }
        }
    }
}
