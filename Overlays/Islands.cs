using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // The pills beside the apps when the dock is a row of pills: how full the PC is, what plays, the time, a code that has just come, a timer. Each is glass of
    // its own, exists only while it has something to show, and moves along when icons swell or another pill comes.
    sealed class Islands : IDisposable
    {
        public sealed class Part { public double From, To; public string Name, Setting; public Action Click; public Island Of; }
        public sealed class Island
        {
            public string Key; public bool Right, There; public int Spare; // Spare: the higher, the sooner it goes where there is no room
            public ContainerVisual Slot; public GlassCapsule Glass; public SpriteVisual Face, Wash; public CompositionRoundedRectangleGeometry WashShape; public string Drawn; public double Least;
            public float Width, Rest = float.NaN; public List<Part> Parts = new List<Part>();
        }

        readonly Compositor C = GlassEngine.Compositor; readonly Settings S; readonly SystemInfo info; readonly Action<string, Part> open; readonly ContainerVisual under; readonly CompositionPropertySet wave; readonly Func<string, CompositionPropertySet, ExpressionAnimation> formula; readonly string start, end;
        readonly List<Island> all; readonly SoundBars bars; readonly DispatcherTimer minute = new DispatcherTimer(), second = new DispatcherTimer(DispatcherPriority.Normal); CompositionBrush washBrush; bool shown, watching, gone, dark; double scale = 1; float height, top; GlassLook look; Part hot; string barsAt;

        public event Action Changed; // one came, went or has another width
        public Part Hot => hot; public IEnumerable<Island> Shown => all.Where(i => i.There); public float Gap => Px(8);
        float Px(double dip) => (float)Math.Round(dip * scale);

        // "open" is told the name of the panel to show and the part that was clicked. The formulas say how far the ends of the pill with the apps are pushed out.
        public Islands(Settings s, SystemInfo info, ContainerVisual under, CompositionPropertySet wave, Func<string, CompositionPropertySet, ExpressionAnimation> formula, string start, string end, Action<string, Part> open)
        {
            S = s; this.info = info; this.under = under; this.wave = wave; this.formula = formula; this.start = start; this.end = end; this.open = open;
            all = new (string key, bool right, int spare)[] { ("drive", false, 6), ("memory", false, 5), ("processor", false, 4), ("song", false, 3), ("status", false, 0), ("code", false, 0), ("work", true, 1), ("timer", true, 1) }.Select(x => new Island { Key = x.key, Right = x.right, Spare = x.spare }).ToList();
            foreach (var i in all) Build(i); bars = new SoundBars(all.First(i => i.Key == "song").Slot, info);
            minute.Tick += (a, b) => Minute(); second.Tick += (a, b) => { Update(); Second(); };
            info.Changed += Update; info.Media.Changed += Update; Quiet.Changed += Update; Works.Changed += Update; Senses.Changed += Update; Codes.Changed += Update; Vitals.Changed += Update; Countdown.Changed += Counting;
        }
        public void Dispose()
        {
            if (gone) return; Show(false); gone = true; info.Changed -= Update; info.Media.Changed -= Update; Quiet.Changed -= Update; Works.Changed -= Update; Senses.Changed -= Update; Codes.Changed -= Update; Vitals.Changed -= Update; Countdown.Changed -= Counting;
            foreach (var i in all) { under.Children.Remove(i.Slot); i.Glass.Drop(); GlassEngine.Free(i.Face.Brush); i.Slot.Dispose(); } GlassEngine.Free(washBrush);
        }

        void Build(Island i)
        {
            i.Slot = C.CreateContainerVisual(); i.Slot.Opacity = 0; i.Slot.IsVisible = false; i.Glass = new GlassCapsule(); i.Slot.Children.InsertAtTop(i.Glass.Visual);
            i.Wash = C.CreateSpriteVisual(); i.Wash.Opacity = 0; i.WashShape = C.CreateRoundedRectangleGeometry(); i.Wash.Clip = C.CreateGeometricClip(i.WashShape); i.Slot.Children.InsertAtTop(i.Wash); i.Face = C.CreateSpriteVisual(); i.Slot.Children.InsertAtTop(i.Face); under.Children.InsertAtTop(i.Slot);
        }

        // ---- while it is in sight

        // Nothing is read or counted for a dock that is away.
        public void Show(bool on)
        {
            if (gone || shown == on) return; shown = on; info.Listen(on); Numbers();
            if (on) { info.Refresh(); Minute(); Second(); } else { minute.Stop(); second.Stop(); } bars.Move(on && Is("song"));
        }
        void Numbers() { bool want = shown && (S.RowDrive || S.RowMemory || S.RowProcessor); if (want == watching) return; watching = want; Vitals.Watch(want); }
        bool Is(string key) => all.First(i => i.Key == key).There;
        // Wakes once a minute, on the minute.
        void Minute() { var now = DateTime.Now; minute.Interval = TimeSpan.FromMilliseconds(60050 - now.Second * 1000 - now.Millisecond); minute.Start(); Update(); }
        void Counting() { Second(); Update(); }
        void Second() { second.Stop(); if (!shown || !Countdown.On || Countdown.Paused) return; second.Interval = TimeSpan.FromMilliseconds(Countdown.Left.TotalMilliseconds % 1000 + 12); second.Start(); }

        void Update() { if (!gone && look != null && Draw()) Changed?.Invoke(); }

        // Everything anew, for another size or another kind of glass.
        public void Repaint(double scale, float height, float top, GlassLook look)
        {
            bool grown = scale != this.scale || height != this.height || top != this.top; this.scale = scale; this.height = height; this.top = top; this.look = look; dark = look.Dark; byte v = (byte)(dark ? 255 : 0);
            var old = washBrush; washBrush = C.CreateColorBrush(global::Windows.UI.Color.FromArgb((byte)(dark ? 34 : 22), v, v, v)); bars.Forget(); barsAt = null;
            foreach (var i in all) { i.Glass.Apply(height, scale, look); i.Drawn = null; i.Wash.Brush = washBrush; if (grown) { i.Least = 0; Hold(i); } } GlassEngine.Free(old); Numbers(); Draw();
        }
        void Hold(Island i) => i.Slot.StartAnimation("Offset", i.Right ? Formula($"Vector3(w.Left + w.Width + {end} + t.Rest, top, 0)", i) : Formula($"Vector3(w.Left + {start} + t.Rest, top, 0)", i));
        ExpressionAnimation Formula(string text, Island i) { if (float.IsNaN(i.Rest)) i.Slot.Properties.InsertScalar("Rest", 0); var e = formula(text, i.Slot.Properties); e.SetScalarParameter("top", top); return e; }

        // ---- what is in them

        // Draws one pill from left to right. All sizes are for a pill 46 high.
        sealed class Line
        {
            public DrawingContext Dc; public double X, K, Mid; public bool Dark; public Brush Ink, Quiet, Faint; public Island Of; double from; public Line(double k, double high, bool dark) { K = k; Mid = high / 2; Dark = dark; X = 15 * k; from = 0; Ink = Tone(.95); Quiet = Tone(.66); Faint = Tone(.3); }
            public SolidColorBrush Tone(double opacity) { byte v = (byte)(Dark ? 255 : 18); return new SolidColorBrush(Color.FromArgb((byte)(255 * opacity), v, v, (byte)(Dark ? 255 : 24))); }
            public void Space(double dip) => X += dip * K;
            public void Word(string s, bool strong = false, Brush ink = null, string least = null)
            {
                // Numbers keep their place while they change, so the pill doesn't tremble.
                var t = Signs.Type(s, Signs.Words, 13 * K, ink ?? Ink, strong ? FontWeights.SemiBold : FontWeights.Medium); double w = t.WidthIncludingTrailingWhitespace, room = least == null ? w : Math.Max(w, Signs.Type(least, Signs.Words, 13 * K, Ink, strong ? FontWeights.SemiBold : FontWeights.Medium).WidthIncludingTrailingWhitespace);
                Dc.DrawText(t, new Point(X + room - w, Mid - t.Height / 2)); X += room;
            }
            public void Symbol(string glyph, Brush ink = null, string under = null, double size = 15.5) { foreach (var (g, b) in new[] { (under, Faint), (glyph, ink ?? Ink) }) if (g != null) { var t = Signs.Type(g, Signs.Symbols, size * K, b, FontWeights.Normal); Dc.DrawText(t, new Point(X + (size * K - t.Width) / 2, Mid - t.Height / 2)); } X += size * K; }
            public void Ring(double part, Brush tone, bool empties = false) { double r = 7.8 * K; Signs.Ring(Dc, new Point(X + r, Mid), r, 2.5 * K, part, Tone(.2), tone, empties); X += 2 * r; }
            // What came since the last one is a thing to point at and to click. Half of the gap to the next one belongs to it.
            public void End(string name, string setting, Action click, double gap = 0) { X += gap * K / 2; Of.Parts.Add(new Part { Of = Of, From = from, To = X, Name = name, Setting = setting, Click = click }); from = X; X += gap * K / 2; }
        }

        static Color Of(bool dark, uint onDark, uint onLight) { uint c = dark ? onDark : onLight; return Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c); }
        SolidColorBrush Tone(uint onDark, uint onLight) => new SolidColorBrush(Of(dark, onDark, onLight)); SolidColorBrush Tight => Tone(0xFF7A6E, 0xD02B20);

        // True if any of them came, went or changed its width.
        bool Draw()
        {
            double h = height / scale, k = h / 46; bool other = false; var c = CultureInfo.CurrentCulture; var now = DateTime.Now; string G(double b) => Meter.Size(b);

            One("drive", S.RowDrive && Vitals.All > 0, $"{G(Vitals.Free)}{Vitals.Full:0.00}", l => { l.Ring(Vitals.Full, Vitals.Full > .9 ? Tight : Tone(0x7EA6FF, 0x2F63D8)); l.Space(8); l.Word(G(Vitals.Free), true); l.Word(" free", false, l.Quiet); l.End($"{Vitals.Root.TrimEnd('\\')} has {G(Vitals.Free)} free of {G(Vitals.All)}", nameof(Settings.RowDrive), () => open("clean", null)); });
            One("memory", S.RowMemory && Vitals.MemoryAll > 0, $"{Vitals.Memory:0.00}{Used}", l => { l.Ring(Vitals.Memory, Vitals.Memory > .9 ? Tight : Tone(0xFFC266, 0xC87400)); l.Space(8); l.Word($"{Vitals.Memory:0%}", true, null, "88%"); l.Space(5); l.Word(Used, false, l.Quiet, "88.8 GB"); l.End($"Memory: {G(Vitals.MemoryUsed)} of {G(Vitals.MemoryAll)} in use", nameof(Settings.RowMemory), () => open("care", null)); });
            One("processor", S.RowProcessor && Vitals.Lately.Count > 0, $"{string.Join(",", Vitals.Lately.Select(v => (int)(v * 50)))}{Vitals.Cpu:0.00}", l => { l.Symbol("\uE950", l.Quiet); l.Space(7); l.Word($"{Vitals.Cpu:0%}", true, null, "88%"); l.Space(8); Wave(l); l.End($"The processor is {Vitals.Cpu:0%} busy", nameof(Settings.RowProcessor), () => open("care", null)); });

            var song = S.ShowMedia && info.Media.Playing ? info.Media.Current : null; var sound = S.ShowMedia && song == null ? info.Sounding.FirstOrDefault(a => !a.Muted) : null; double at = 0;
            One("song", S.RowSong && (song != null || sound != null), $"{song?.Title}{song?.Art?.GetHashCode()}{sound?.Name}", l =>
            {
                double side = 28 * k; l.X = 9 * k; Signs.Cover(l.Dc, new Rect(l.X, l.Mid - side / 2, side, side), song?.Art, k, l.Tone(.16), l.Ink); l.X += side + 9 * k; var name = Signs.Type(song?.Title ?? sound.Name, Signs.Words, 13 * k, l.Ink, FontWeights.Medium); name.MaxTextWidth = 132 * k; name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis;
                l.Dc.DrawText(name, new Point(l.X, l.Mid - name.Height / 2)); l.X += name.Width + 9 * k; at = l.X; l.X += SoundBars.Wide * k; l.End(song?.Line ?? sound.Name, nameof(Settings.RowSong), () => open("media", l.Of.Parts[0])); barsAt = $"{at}|{song?.Tint}"; bars.Show(Px(at), (float)Math.Round(height / 2), k, scale, song?.Tint ?? NowPlaying.Plain, dark);
            });

            bool cam = S.ShowSenses && Senses.Camera.Count > 0, mic = S.ShowSenses && Senses.Microphone.Count > 0, bell = info.Notifications > 0 || Quiet.On; string date = now.ToString("ddd d", c), time = now.ToShortTimeString();
            One("status", S.RowStatus, $"{cam}{mic}|{info.Notifications > 0}{Quiet.On}|{info.HasBluetooth && info.BluetoothOn}|{info.Network}{info.WifiBars}|{info.Volume}{info.Muted}|{info.HasBattery}{info.BatteryPercent}{info.Charging}|{date}{time}", l =>
            {
                Action Go(string what) { int i = l.Of.Parts.Count; return () => open(what, l.Of.Parts[Math.Min(i, l.Of.Parts.Count - 1)]); } const string set = nameof(Settings.RowStatus);
                if (cam || mic) { if (cam) l.Symbol("\uE722", Signs.Camera(dark)); if (cam && mic) l.Space(5); if (mic) l.Symbol("\uE720", Signs.Microphone(dark)); l.End(cam ? "The camera is in use" : "The microphone is in use", set, () => open(cam ? "ms-settings:privacy-webcam" : "ms-settings:privacy-microphone", null), 12); }
                if (bell) { double dot = l.X + 13 * k; l.Symbol(Quiet.On ? "\uE708" : "\uEA8F"); if (info.Notifications > 0) l.Dc.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 69, 58)), null, new Point(dot, l.Mid - 5.5 * k), 3.2 * k, 3.2 * k); l.End(info.Notifications == 0 ? "Do not disturb" : info.Notifications == 1 ? "One notification" : $"{info.Notifications} notifications", set, Go("notices"), 12); }
                if (info.HasBluetooth && info.BluetoothOn) { l.Symbol("\uE702"); l.End("Bluetooth is on", set, Go("bluetooth"), 10); }
                if (info.Network == Link.Wireless) l.Symbol(Signs.Wifi(info.WifiBars), null, "\uE701"); else if (info.Network == Link.Wired) l.Symbol("\uE839"); else l.Symbol("\uF384", l.Quiet); l.End(info.Network == Link.Offline ? "Not connected" : info.NetworkName ?? "Connected", set, Go(info.HasWifi ? "wifi" : "quick"), 12);
                if (info.Volume is int v) { l.Symbol(Signs.Volume(v, info.Muted), info.Muted ? l.Quiet : null, info.Muted || v == 0 ? null : "\uE995"); l.End(info.Muted ? "Muted" : $"Volume {v}%", set, Go("quick"), 12); }
                if (info.HasBattery) { Signs.Battery(l.Dc, l.X, l.Mid, k, info.BatteryPercent, info.Charging, dark, l.Ink, l.Tone(.5)); l.X += (Signs.BatteryWide + 7) * k; l.Word($"{info.BatteryPercent}%"); l.End(info.Charging ? "Charging" : info.MinutesLeft is int m ? $"About {(m >= 60 ? m / 60 + " h " : "")}{m % 60} min left" : "Battery", set, Go("quick"), 14); }
                l.Word(date, false, l.Quiet); l.Space(8); l.Word(time, true); l.End(now.ToString("D", c), set, Go("day"));
            });

            One("code", S.RowCode && Codes.Last != null, $"{Codes.Last}{Codes.Taken}", l =>
            {
                l.Symbol(Codes.Taken ? "\uE73E" : "\uE8D7", Codes.Taken ? Tone(0x5CDB7E, 0x178036) : l.Quiet, null, 14); l.Space(8); l.Word(Codes.Taken ? "Copied" : Codes.Nice(Codes.Last), true); if (!Codes.Taken) { l.Space(9); l.Symbol("\uE8C8", l.Quiet, null, 14); }
                l.End(Codes.Taken ? "Ready to be pasted" : "The code from a message. Click to copy it", nameof(Settings.RowCode), () => { if (Codes.Last != null) Codes.Copy(Codes.Last); });
            });
            int work = Works.Now.Count == 0 ? -1 : (int)(Works.Part * 100);
            One("work", work >= 0, work.ToString(), l => { l.Ring(work / 100.0, Tone(0x5AA9FF, 0x0A6CDD)); l.Space(8); l.Word(work + "%", true, null, "88%"); l.End("PillDock Files is at work", null, () => open("work", l.Of.Parts[0])); });
            One("timer", S.RowTimer && Countdown.On, $"{Countdown.Words}{Countdown.Paused}{Countdown.Focus}", l => { var tone = Signs.Timer(Countdown.Focus); if (Countdown.Paused) tone.Opacity = .45; l.Ring(1 - Countdown.Part, tone, true); l.Space(8); l.Word(Countdown.Words, true, Countdown.Paused ? l.Quiet : null, Countdown.All.TotalMinutes >= 10 ? "88:88" : null); l.End(Countdown.Focus ? "Focus" : "Timer", nameof(Settings.RowTimer), () => open("day", l.Of.Parts[0])); });
            if (hot != null && !(hot.Of.There && hot.Of.Parts.Contains(hot))) { var was = hot; hot = was.Of.There ? was.Of.Parts.FirstOrDefault(p => p.From < (was.From + was.To) / 2 && p.To > (was.From + was.To) / 2) : null; if (hot != null) Wash(hot, 0); } return other;

            void One(string key, bool there, string what, Action<Line> draw)
            {
                var i = all.First(x => x.Key == key); if (there != i.There) { i.There = there; other = true; if (there) i.Drawn = null; else { i.Least = 0; if (key == "song") bars.Hide(); } } if (!there) return;
                string stamp = $"{what}|{dark}|{height}|{scale}"; if (stamp == i.Drawn) return; i.Drawn = stamp; i.Parts.Clear(); var picture = new DrawingGroup(); var l = new Line(k, h, dark) { Of = i }; using (l.Dc = picture.Open()) draw(l);
                l.X += 15 * k; i.Parts[^1].To = l.X; i.Least = Math.Max(i.Least, key is "status" or "song" or "code" ? 0 : l.X); float wide = Px(Math.Max(l.X, i.Least)); var old = i.Face.Brush; i.Face.Brush = GlassEngine.Draw((int)wide, (int)height, scale, dc => dc.DrawDrawing(picture)); GlassEngine.Free(old); i.Face.Size = new Vector2(wide, height);
                if (key == "song") bars.Move(shown); if (wide != i.Width) { i.Width = wide; other = true; }
            }
        }
        static string Used { get { double g = Vitals.MemoryUsed / (1 << 30); return $"{g:0.0} GB"; } }

        // The last minute of the processor as a line.
        void Wave(Line l)
        {
            double w = 44 * l.K, t = 15 * l.K, y = l.Mid + t / 2; var v = Vitals.Lately; var tone = Of(dark, 0x7EA6FF, 0x2F63D8); Point At(int i) => new Point(l.X + w - (v.Count - 1 - i) * w / (Vitals.Points - 1), y - t * Math.Clamp(v[i], .02, 1));
            var line = new StreamGeometry(); var below = new StreamGeometry(); using (var a = line.Open()) using (var b = below.Open()) { var p = At(0); a.BeginFigure(p, false, false); b.BeginFigure(new Point(p.X, y), true, true); b.LineTo(p, false, false); for (int i = 1; i < v.Count; i++) { var q = At(i); double m = (p.X + q.X) / 2; foreach (var g in new[] { a, b }) g.BezierTo(new Point(m, p.Y), new Point(m, q.Y), q, true, true); p = q; } b.LineTo(new Point(p.X, y), false, false); }
            l.Dc.DrawLine(new Pen(l.Tone(.16), l.K), new Point(l.X, y), new Point(l.X + w, y)); l.Dc.DrawGeometry(new LinearGradientBrush(Color.FromArgb(96, tone.R, tone.G, tone.B), Color.FromArgb(6, tone.R, tone.G, tone.B), 90), null, below); l.Dc.DrawGeometry(null, new Pen(new SolidColorBrush(tone), 1.6 * l.K) { LineJoin = PenLineJoin.Round }, line); l.X += w;
        }

        // ---- where they stand

        // How much room they take on both sides, once those that don't fit beside pills "apps" wide are left out.
        readonly HashSet<Island> left = new HashSet<Island>(); // out for want of room
        public (float left, float right) Fit(double apps, double room)
        {
            left.Clear(); float Wide(bool right) => all.Where(i => i.There && i.Right == right && !left.Contains(i)).Sum(i => i.Width + Gap);
            while (apps + Wide(false) + Wide(true) > room) { var next = all.Where(i => i.There && i.Spare > 0 && !left.Contains(i)).OrderByDescending(i => i.Spare).FirstOrDefault(); if (next == null) break; left.Add(next); } return (Wide(false), Wide(true));
        }

        public void Place(double ms)
        {
            foreach (bool right in new[] { false, true })
            {
                var side = all.Where(i => i.Right == right).ToList(); float x = right ? 0 : -side.Where(On).Sum(i => i.Width + Gap);
                foreach (var i in side)
                {
                    bool on = On(i), was = i.Slot.IsVisible && !float.IsNaN(i.Rest); if (right && on) x += Gap;
                    if (on)
                    {
                        // One that comes grows where it belongs; the others make room for it.
                        double glide = was ? ms : 0; if (i.Rest != x || !was) Motion.To(i.Slot.Properties, "Rest", i.Rest = x, glide); var size = new Vector2(i.Width, height);
                        if (glide > 0) Motion.Stretch(i.Glass.Visual, size, glide); else { i.Glass.Visual.StopAnimation("Size"); i.Glass.Visual.Size = size; }
                        if (!was) { i.Slot.IsVisible = true; i.Slot.CenterPoint = new Vector3(size / 2, 0); i.Glass.Refresh(); if (ms > 0) { i.Slot.Scale = new Vector3(.8f, .8f, 1); Motion.Zoom(i.Slot, 1, ms); Motion.Fade(i.Slot, 1, 200); } else { i.Slot.StopAnimation("Opacity"); i.Slot.StopAnimation("Scale"); i.Slot.Scale = Vector3.One; i.Slot.Opacity = 1; } }
                        x += i.Width; if (!right) x += Gap;
                    }
                    else if (was) { i.Rest = float.NaN; var slot = i.Slot; if (hot?.Of == i) hot = null; if (ms > 0) Motion.WhenDone(() => { Motion.Fade(slot, 0, 160); Motion.Zoom(slot, .8f, 200, Ease.In); }, () => { if (!gone && float.IsNaN(i.Rest)) slot.IsVisible = false; }); else { slot.StopAnimation("Opacity"); slot.Opacity = 0; slot.IsVisible = false; } } // away it costs nothing
                }
            }
        }
        bool On(Island i) => i.There && !left.Contains(i);
        // From the left end of the pill with the apps, or from its right end.
        public IEnumerable<(Island island, float from, float to)> Places(float appsLeft, float appsRight) => all.Where(i => On(i) && !float.IsNaN(i.Rest)).Select(i => { float x = (i.Right ? appsRight : appsLeft) + i.Rest; return (i, x, x + i.Width); });

        // ---- the pointer

        public Part At(float x, float appsLeft, float appsRight)
        {
            foreach (var (i, from, to) in Places(appsLeft, appsRight)) if (x >= from && x < to) { double at = (x - from) / scale; return i.Parts.FirstOrDefault(p => at >= p.From && at < p.To) ?? i.Parts[^1]; } return null;
        }
        // True if another part is meant now.
        public bool Aim(Part p)
        {
            if (p == hot) return false; var was = hot; hot = p; if (was != null && was.Of != p?.Of) Motion.Fade(was.Of.Wash, 0, 160); if (p != null) Wash(p, was?.Of == p.Of ? 240 : 0); return true;
        }
        void Wash(Part p, double ms)
        {
            var i = p.Of; float inset = Px(4), from = Px(p.From) + (p == i.Parts[0] ? inset : 0), to = p == i.Parts[^1] ? i.Width - inset : Px(p.To); var size = new Vector2(to - from, height - 2 * inset); var at = new Vector3(from, inset, 0); i.WashShape.CornerRadius = new Vector2(size.Y / 2);
            if (ms > 0) { Motion.Move(i.Wash, at, ms); Motion.Stretch(i.Wash, size, ms); } else { i.Wash.StopAnimation("Offset"); i.Wash.StopAnimation("Size"); i.Wash.Offset = at; i.Wash.Size = size; }
            var follow = C.CreateExpressionAnimation("v.Size"); follow.SetReferenceParameter("v", i.Wash); i.WashShape.StartAnimation("Size", follow); Motion.Fade(i.Wash, 1, 160);
        }
        public void Press(bool down) { if (hot != null) Motion.Fade(hot.Of.Wash, down ? .45f : 1, down ? 60 : 200); }
    }
}
