using System;
using System.Collections.Generic;
using System.Numerics;
using Windows.UI.Composition;

namespace PillDock.Glass
{
    enum Ease { Out, In, Soft }

    // Every movement in the app goes through here. Animations run inside the Windows compositor at the display's
    // refresh rate and always start from where the element is now, so interrupting one never makes it jump.
    static class Motion
    {
        public static double Speed = 1;
        static readonly Dictionary<Ease, CompositionEasingFunction> curves = new Dictionary<Ease, CompositionEasingFunction>();
        static Compositor C => GlassEngine.Compositor;

        static CompositionEasingFunction Curve(Ease e)
        {
            if (curves.TryGetValue(e, out var f)) return f;
            return curves[e] = e switch
            {
                Ease.Out => C.CreateCubicBezierEasingFunction(new Vector2(.16f, 1), new Vector2(.3f, 1)),
                Ease.In => C.CreateCubicBezierEasingFunction(new Vector2(.4f, 0), new Vector2(.9f, .6f)),
                _ => C.CreateCubicBezierEasingFunction(new Vector2(.25f, .1f), new Vector2(.25f, 1)),
            };
        }

        static void Run(CompositionObject v, string property, KeyFrameAnimation a, double ms)
        {
            // Respect "Animation effects" being off in Windows settings.
            if (!System.Windows.SystemParameters.ClientAreaAnimation) ms = 1;
            a.Duration = TimeSpan.FromMilliseconds(Math.Max(1, ms / Speed)); v.StartAnimation(property, a);
        }
        public static void Fade(Visual v, float to, double ms, Ease e = Ease.Soft) { var a = C.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, to, Curve(e)); Run(v, "Opacity", a, ms); }
        public static void Move(Visual v, Vector3 to, double ms, Ease e = Ease.Out) { var a = C.CreateVector3KeyFrameAnimation(); a.InsertKeyFrame(1, to, Curve(e)); Run(v, "Offset", a, ms); }
        public static void Zoom(Visual v, float to, double ms, Ease e = Ease.Out) { var a = C.CreateVector3KeyFrameAnimation(); a.InsertKeyFrame(1, new Vector3(to, to, 1), Curve(e)); Run(v, "Scale", a, ms); }
        public static void Stretch(Visual v, Vector2 to, double ms, Ease e = Ease.Out) { var a = C.CreateVector2KeyFrameAnimation(); a.InsertKeyFrame(1, to, Curve(e)); Run(v, "Size", a, ms); }

        public static void To(CompositionObject o, string property, float to, double ms, Ease e = Ease.Out)
        {
            if (ms <= 0) { o.StopAnimation(property); (o as CompositionPropertySet ?? o.Properties).InsertScalar(property, to); return; }
            var a = C.CreateScalarKeyFrameAnimation(); a.InsertKeyFrame(1, to, Curve(e)); Run(o, property, a, ms);
        }

        // A slow breathing glow, for charging and apps asking for attention. Zero repeats means until stopped.
        public static void Pulse(Visual v, float low, float high, double ms, int repeats)
        {
            var a = C.CreateScalarKeyFrameAnimation();
            a.InsertKeyFrame(0, low); a.InsertKeyFrame(.5f, high, Curve(Ease.Soft)); a.InsertKeyFrame(1, low, Curve(Ease.Soft));
            if (repeats > 0) a.IterationCount = repeats; else a.IterationBehavior = AnimationIterationBehavior.Forever;
            Run(v, "Opacity", a, ms * Speed);
        }

        public static void WhenDone(Action animations, Action then)
        {
            var batch = C.CreateScopedBatch(CompositionBatchTypes.Animation);
            animations(); batch.End(); batch.Completed += (s, e) => then();
        }
    }
}
