using System;
using System.Globalization;
using System.Numerics;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using PillDock.Glass;
using Windows.UI.Composition;
using ContainerVisual = Windows.UI.Composition.ContainerVisual;

namespace PillDock.Overlays
{
    // What has just changed (the volume, the charger, a USB drive, a finished download) floats in at the top for a moment and goes again by itself. It
    // never takes the focus, and full-screen apps are left in peace.
    sealed class Moment : IDisposable
    {
        const double Tall = 44, Room = 46; readonly OverlayWindow window = new OverlayWindow("PillDock moment"); readonly GlassCapsule glass = new GlassCapsule(); readonly ContainerVisual stage; readonly SpriteVisual face; readonly Compositor C = GlassEngine.Compositor;
        readonly DispatcherTimer end = new DispatcherTimer(); readonly Settings settings; readonly Func<Display, (RECT? pill, bool dark)> above; double scale = 1; Action click; bool over, gone; GlassLook look; string key;
        public bool IsOpen { get; private set; } public RECT Area { get; private set; } public string Text { get; private set; } public event Action Opened;

        public Moment(Settings settings, Func<Display, (RECT?, bool)> above)
        {
            this.settings = settings; this.above = above; stage = C.CreateContainerVisual(); stage.RelativeSizeAdjustment = Vector2.One; stage.Opacity = 0; window.Root.Children.InsertAtTop(stage); stage.Children.InsertAtTop(glass.Visual); face = C.CreateSpriteVisual(); stage.Children.InsertAtTop(face);
            end.Tick += (s, e) => { if (!over) Close(); }; window.Message = (m, w, l) => { if (m == 0x202) { var c = click; Close(); c?.Invoke(); } return m is 0x201 or 0x202 or 0x203; };
        }
        float Px(double dip) => (float)Math.Round(dip * scale);
        static FormattedText Words(string s, double size, Brush ink, FontWeight weight, string font = "Segoe UI Variable Text, Segoe UI") => new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(new FontFamily(font), FontStyles.Normal, weight, FontStretches.Normal), size, ink, 1);

        // The same kind again only changes what is written; it doesn't come in anew. "part" is a bar from 0 to 1.
        public void Show(string kind, string glyph, string title, string more, double? part, Action clicked = null, bool good = false, int ms = 1900, bool always = false)
        {
            if (gone || !settings.ShowMoments && !always) return; Native.GetCursorPos(out var at); Display d = null; foreach (var x in Display.All()) if (settings.AllDisplays ? x.Bounds.Contains(at) : x.Primary) d = x; if (d == null || Native.FullScreenOn(d)) return;
            var (pill, dark) = above(d); if (pill == null) { var b = d.Bounds; int half = (int)(130 * d.Scale), y = b.Top + (int)(settings.StatusTop * d.Scale); dark = settings.Theme == GlassTheme.Adaptive ? IsOpen ? look.Dark : PillOverlay.Brightness(new RECT(b.Left + b.Width / 2 - half, y, b.Left + b.Width / 2 + half, y + (int)(Tall * d.Scale))) < .55 : settings.Theme == GlassTheme.Dark; } scale = d.Scale; click = clicked; Text = title + (more == null ? "" : " | " + more); bool same = IsOpen && key == kind; key = kind; look = new GlassLook { Transparency = settings.Transparency * .8, Blur = settings.Blur, Shadow = settings.Shadow, Border = settings.Border, Dark = dark };
            byte v = (byte)(dark ? 255 : 18); Brush Ink(double o) => new SolidColorBrush(Color.FromArgb((byte)(255 * o), v, v, v)); var name = Words(title, 13, Ink(.96), FontWeights.SemiBold); name.MaxTextWidth = 250; name.MaxLineCount = 1; name.Trimming = TextTrimming.CharacterEllipsis; var under = more == null ? null : Words(more, 11.5, Ink(.66), FontWeights.Normal); if (under != null) { under.MaxTextWidth = 250; under.MaxLineCount = 1; under.Trimming = TextTrimming.CharacterEllipsis; }
            const double Bar = 150; double text = Math.Max(name.Width, under?.Width ?? 0), wide = part != null ? 42 + Bar + 12 + name.Width + 18 : 42 + text + 20; int w = (int)Px(wide), h = (int)Px(Tall), room = (int)Px(Room), top = pill is RECT p ? p.Bottom + (int)Px(8) : d.Bounds.Top + (int)Px(settings.StatusTop), left = settings.StatusPlace == PillPlace.Right ? d.Bounds.Right - (int)Px(settings.StatusRight) - w : d.Bounds.Left + (d.Bounds.Width - w) / 2; Area = new RECT(left, top, left + w, top + h);
            window.SetBounds(left - room, Math.Max(d.Bounds.Top, top - room), w + 2 * room, h + room + (top - Math.Max(d.Bounds.Top, top - room))); var spot = new Vector3(room, top - window.Y, 0); glass.Visual.StopAnimation("Size"); glass.Visual.StopAnimation("Offset"); glass.Visual.Offset = spot; glass.Visual.Size = new Vector2(w, h); glass.Apply(h, scale, look); var old = face.Brush;
            var accent = new global::Windows.UI.ViewManagement.UISettings().GetColorValue(dark ? global::Windows.UI.ViewManagement.UIColorType.AccentLight2 : global::Windows.UI.ViewManagement.UIColorType.Accent); Brush strong = new SolidColorBrush(good ? Color.FromRgb(48, 209, 88) : Color.FromRgb(accent.R, accent.G, accent.B));
            face.Brush = GlassEngine.Draw(w, h, scale, dc =>
            {
                if (good) dc.DrawEllipse(strong, null, new Point(23, Tall / 2), 14, 14); var g = Words(glyph, good ? 15 : 18, good ? Brushes.White : Ink(.96), FontWeights.Normal, "Segoe Fluent Icons, Segoe MDL2 Assets"); dc.DrawText(g, new Point(23 - g.Width / 2, Tall / 2 - g.Height / 2));
                if (part is double x) { dc.DrawRoundedRectangle(Ink(.2), null, new Rect(44, Tall / 2 - 3, Bar, 6), 3, 3); if (x > 0) dc.DrawRoundedRectangle(strong, null, new Rect(44, Tall / 2 - 3, Math.Max(6, Bar * Math.Clamp(x, 0, 1)), 6), 3, 3); dc.DrawText(name, new Point(44 + Bar + 12, Tall / 2 - name.Height / 2)); }
                else { double both = name.Height + (under?.Height ?? 0), y = Tall / 2 - both / 2; dc.DrawText(name, new Point(44, y)); if (under != null) dc.DrawText(under, new Point(44, y + name.Height - 1)); }
            }); GlassEngine.Free(old); face.Size = new Vector2(w, h); face.Offset = spot;
            if (!IsOpen) { IsOpen = true; window.Show(); glass.Refresh(); stage.CenterPoint = new Vector3(window.Width / 2f, spot.Y, 0); stage.StopAnimation("Offset"); stage.Offset = new Vector3(0, -Px(16), 0); stage.Scale = new Vector3(.9f, .9f, 1); Motion.Move(stage, Vector3.Zero, 340); Motion.Zoom(stage, 1, 340); Motion.Fade(stage, 1, 140); } else if (!same) glass.Refresh();
            end.Interval = TimeSpan.FromMilliseconds(ms); end.Stop(); end.Start(); Native.GetCursorPos(out var now); PointerMoved(now); Opened?.Invoke();
        }
        // Waits while the pointer rests on it.
        public void PointerMoved(POINT p) { if (!IsOpen) return; bool on = Area.Contains(p); window.ClickThrough = !(on && click != null); if (on == over) return; over = on; if (!on) { end.Stop(); end.Interval = TimeSpan.FromMilliseconds(700); end.Start(); } }
        public void Close() { if (!IsOpen) return; IsOpen = false; over = false; end.Stop(); window.ClickThrough = true; Motion.WhenDone(() => { Motion.Fade(stage, 0, 200, Ease.In); Motion.Move(stage, new Vector3(0, -Px(14), 0), 220, Ease.In); }, () => { if (!gone && !IsOpen) window.Hide(); }); }
        public void Dispose() { if (gone) return; gone = true; end.Stop(); window.Dispose(); }
    }
}
