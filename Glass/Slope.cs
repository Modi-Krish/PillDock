using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using Windows.Graphics;
using Windows.UI.Composition;
using WinRT;

namespace PillDock.Glass
{
    // The side of a hill: it leaves the ground softly, climbs, and arrives softly at the flat top.
    static class Slope
    {
        // From the foot at the lower left up to the top, "inset" further inside than the outline.
        public static List<Point> Side(double wide, double high, double inset)
        {
            const int Steps = 48; var all = new List<Point>();
            for (int i = 0; i <= Steps; i++)
            {
                // A curve that is level at both ends.
                double t = i / (double)Steps, u = 1 - t, a = .54 * wide, b = .46 * wide;
                double x = 3 * u * u * t * a + 3 * u * t * t * b + t * t * t * wide, y = high * (u * u * u + 3 * u * u * t);
                double dx = 3 * u * u * a + 6 * u * t * (b - a) + 3 * t * t * (wide - b), dy = -6 * high * u * t, far = Math.Sqrt(dx * dx + dy * dy);
                var p = new Point(x - dy / far * inset, y + dx / far * inset);
                if (all.Count == 0 || p.X >= all[^1].X && p.Y <= all[^1].Y) all.Add(p); // a steep side is too sharp at the top to go far inside
            }
            return all;
        }

        // The whole hill for drawing. Without a ground line only its outline, from foot to foot. One that hangs is the same upside down.
        public static Geometry Hill(double left, double top, double width, double height, double side, double inset, bool ground, bool hangs = false)
        {
            double Y(double y) => top + (hangs ? height - y : y); var up = Side(side, height, inset); var all = up.Select(p => new Point(left + p.X, Y(p.Y))).Concat(up.AsEnumerable().Reverse().Select(p => new Point(left + width - p.X, Y(p.Y)))).ToList();
            var g = new StreamGeometry(); using (var c = g.Open()) { c.BeginFigure(all[0], ground, ground); c.PolyLineTo(all.Skip(1).ToList(), true, true); } g.Freeze(); return g;
        }

        // For the compositor. A hill that changes its width all the time is where two of these overlap: one with the left side that goes on to the right, and
        // one with the right side, which moves. Kept, because Windows holds on to them.
        static readonly Dictionary<(float, float, float, bool, bool, int), CompositionPath> paths = new Dictionary<(float, float, float, bool, bool, int), CompositionPath>();
        public static CompositionPath Half(float side, float high, float inset, bool right, bool hangs, int reach)
        {
            var key = (side, high, inset, right, hangs, reach); if (paths.TryGetValue(key, out var path)) return path;
            var p = Side(side, high, inset); p.Add(new Point(reach, p[^1].Y)); p.Add(new Point(reach, high + 2)); p.Add(new Point(p[0].X, high + 2)); int way = right ? -1 : 1;
            return paths[key] = new CompositionPath(new Drawn(p.Select(q => ((float)q.X * way, (float)(hangs ? high - q.Y : q.Y))).ToArray()));
        }

        // A Direct2D shape, handed to the compositor through the one COM interface it asks for.
        sealed unsafe class Drawn : IGeometrySource2D, ICustomQueryInterface
        {
            [StructLayout(LayoutKind.Sequential)] struct Dot { public float X, Y; }
            [DllImport("d2d1.dll")] static extern int D2D1CreateFactory(int type, Guid* iid, IntPtr options, out IntPtr factory);
            static readonly Guid IID_Interop = new Guid("0657AF73-53FD-47CF-84FF-C8492D2A80A3"); static IntPtr factory;
            readonly IntPtr shape, native;

            public Drawn((float x, float y)[] points)
            {
                if (factory == IntPtr.Zero) { var iid = new Guid("06152247-6F50-465A-9245-118BFD3B6007"); Marshal.ThrowExceptionForHR(D2D1CreateFactory(1, &iid, IntPtr.Zero, out factory)); }
                IntPtr path, sink; Marshal.ThrowExceptionForHR(((delegate* unmanaged<IntPtr, IntPtr*, int>)Slot(factory, 10))(factory, &path)); // CreatePathGeometry
                Marshal.ThrowExceptionForHR(((delegate* unmanaged<IntPtr, IntPtr*, int>)Slot(path, 17))(path, &sink)); // Open
                var rest = points.Skip(1).Select(p => new Dot { X = p.x, Y = p.y }).ToArray();
                ((delegate* unmanaged<IntPtr, int, void>)Slot(sink, 3))(sink, 1); ((delegate* unmanaged<IntPtr, Dot, int, void>)Slot(sink, 5))(sink, new Dot { X = points[0].x, Y = points[0].y }, 0);
                fixed (Dot* r = rest) ((delegate* unmanaged<IntPtr, Dot*, uint, void>)Slot(sink, 6))(sink, r, (uint)rest.Length);
                ((delegate* unmanaged<IntPtr, int, void>)Slot(sink, 8))(sink, 1); int closed = ((delegate* unmanaged<IntPtr, int>)Slot(sink, 9))(sink); Marshal.Release(sink); Marshal.ThrowExceptionForHR(closed); shape = path;
                native = Marshal.AllocHGlobal(sizeof(IntPtr) * 2); ((IntPtr*)native)[0] = (IntPtr)Table; ((IntPtr*)native)[1] = GCHandle.ToIntPtr(GCHandle.Alloc(this)); // lives as long as the process, like the effects
            }
            static IntPtr Slot(IntPtr com, int index) => (*(IntPtr**)com)[index];

            CustomQueryInterfaceResult ICustomQueryInterface.GetInterface(ref Guid iid, out IntPtr ppv)
            {
                if (iid == IID_Interop) { ppv = native; return CustomQueryInterfaceResult.Handled; }
                ppv = IntPtr.Zero; return CustomQueryInterfaceResult.NotHandled;
            }
            static readonly IntPtr* Table = Build();
            static IntPtr* Build()
            {
                var t = (IntPtr*)Marshal.AllocHGlobal(sizeof(IntPtr) * 5);
                t[0] = (IntPtr)(delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)&QueryInterface; t[1] = t[2] = (IntPtr)(delegate* unmanaged<IntPtr, uint>)&NoCount;
                t[3] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr*, int>)&GetGeometry; t[4] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)&Other; return t;
            }
            static Drawn Self(IntPtr p) => (Drawn)GCHandle.FromIntPtr(((IntPtr*)p)[1]).Target;
            [UnmanagedCallersOnly] static uint NoCount(IntPtr p) => 1;
            [UnmanagedCallersOnly]
            static int QueryInterface(IntPtr p, Guid* iid, IntPtr* result)
            {
                if (*iid == IID_Interop) { *result = p; return 0; }
                var ccw = MarshalInterface<IGeometrySource2D>.FromManaged(Self(p)); int hr = Marshal.QueryInterface(ccw, ref *iid, out var r); *result = r; Marshal.Release(ccw); return hr;
            }
            [UnmanagedCallersOnly] static int GetGeometry(IntPtr p, IntPtr* result) { var s = Self(p).shape; Marshal.AddRef(s); *result = s; return 0; }
            [UnmanagedCallersOnly] static int Other(IntPtr p, IntPtr with, IntPtr* result) { *result = IntPtr.Zero; return unchecked((int)0x80004001); }
        }
    }
}
