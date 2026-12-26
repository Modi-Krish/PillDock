using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Graphics.DirectX;
using Windows.UI.Composition;
using Windows.UI.Composition.Desktop;
using WinRT;

namespace PillDock.Glass
{
    // Owns the Windows compositor and the GPU device, and turns WPF drawings into GPU surfaces.
    static unsafe class GlassEngine
    {
        [StructLayout(LayoutKind.Sequential)] struct QueueOptions { public int Size, ThreadType, ApartmentType; }
        [StructLayout(LayoutKind.Sequential)] struct Box { public uint Left, Top, Front, Right, Bottom, Back; }
        [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }

        [DllImport("CoreMessaging.dll")] static extern int CreateDispatcherQueueController(QueueOptions options, out IntPtr controller);
        [DllImport("d3d11.dll")]
        static extern int D3D11CreateDevice(IntPtr adapter, int driverType, IntPtr software, uint flags, IntPtr levels, uint levelCount,
            uint sdkVersion, out IntPtr device, out int level, out IntPtr context);

        static readonly Guid IID_DesktopInterop = new Guid("29E691FA-4567-4DCA-B319-D0F207EB6807");
        static readonly Guid IID_CompositorInterop = new Guid("25297D5C-3AD4-4C9C-B5CF-E36A38512330");
        static readonly Guid IID_SurfaceInterop = new Guid("FD04E6E3-FE0C-4C3C-AB19-A07601A576EE");
        static readonly Guid IID_Texture2D = new Guid("6F15AAF2-D208-4E89-9AB4-489535D34F9C");

        public static Compositor Compositor { get; private set; }
        static IntPtr queue, d3d, d3dContext;
        static CompositionGraphicsDevice graphics;

        // Raised after the GPU device was lost and rebuilt; every surface must be drawn again.
        public static event Action DeviceReset;

        // Pictures can be drawn as soon as there is a device. On a laptop with two graphics chips Windows first wakes the sleeping one for that, whichever
        // is asked for, and this takes about a second. A window that should open at once doesn't wait: its glass needs no pictures, only its edge does.
        public static bool CanDraw => graphics != null;
        public static event Action NowCanDraw;

        public static void Initialize(bool atOnce = false)
        {
            if (Compositor != null) return;
            Check(CreateDispatcherQueueController(new QueueOptions { Size = sizeof(QueueOptions), ThreadType = 2, ApartmentType = 0 }, out queue));
            Compositor = new Compositor();
            if (!atOnce) CreateDevice();
        }

        // For a window that opened at once: called when everything else is on the screen, because Windows also holds up the rest of the process meanwhile.
        static bool asked;
        public static void PrepareToDraw()
        {
            if (CanDraw || asked) return; asked = true; var ui = System.Windows.Threading.Dispatcher.CurrentDispatcher;
            System.Threading.Tasks.Task.Run(() =>
            {
                try { MakeDevice(); ui.BeginInvoke(new Action(() => { UseDevice(); NowCanDraw?.Invoke(); NowCanDraw = null; })); }
                catch (Exception ex) { Log.Error("graphics device", ex); } // the glass then simply has no edge
            });
        }

        static void CreateDevice() { MakeDevice(); UseDevice(); }
        static void MakeDevice()
        {
            const uint BGRA = 0x20;
            // This device only carries finished pictures over to Windows' compositor, which does all the moving and blending on the graphics card
            // itself. The software device does that just as well, without loading a second copy of the graphics driver into this process.
            int hr = D3D11CreateDevice(IntPtr.Zero, 5, IntPtr.Zero, BGRA, IntPtr.Zero, 0, 7, out d3d, out _, out d3dContext);
            if (hr < 0) Check(D3D11CreateDevice(IntPtr.Zero, 1, IntPtr.Zero, BGRA, IntPtr.Zero, 0, 7, out d3d, out _, out d3dContext));
        }
        static void UseDevice()
        {
            var interop = Query(Compositor, IID_CompositorInterop);
            try
            {
                IntPtr result;
                Check(((delegate* unmanaged<IntPtr, IntPtr, IntPtr*, int>)Slot(interop, 5))(interop, d3d, &result));
                graphics = MarshalInspectable<CompositionGraphicsDevice>.FromAbi(result); Marshal.Release(result);
            }
            finally { Marshal.Release(interop); }
        }

        // Lets the graphics driver drop its spare buffers.
        public static void Trim()
        {
            if (d3d == IntPtr.Zero) return; var iid = new Guid("6007896C-3244-4AFD-BF18-A6D3BEDA5023");
            if (Marshal.QueryInterface(d3d, ref iid, out var p) == 0) { ((delegate* unmanaged<IntPtr, void>)Slot(p, 17))(p); Marshal.Release(p); }
        }

        static bool resetting;
        internal static void ResetDevice()
        {
            if (resetting) return;
            resetting = true;
            try
            {
                Marshal.Release(d3dContext); Marshal.Release(d3d);
                CreateDevice(); DeviceReset?.Invoke();
            }
            finally { resetting = false; }
        }

        // On top of what the window holds, or below its child windows.
        public static DesktopWindowTarget CreateTarget(IntPtr hwnd, bool above = true)
        {
            var interop = Query(Compositor, IID_DesktopInterop);
            try
            {
                IntPtr result;
                Check(((delegate* unmanaged<IntPtr, IntPtr, int, IntPtr*, int>)Slot(interop, 3))(interop, hwnd, above ? 1 : 0, &result));
                var target = MarshalInspectable<DesktopWindowTarget>.FromAbi(result); Marshal.Release(result);
                return target;
            }
            finally { Marshal.Release(interop); }
        }

        // Draws with WPF (so text and curves are fully antialiased) at an exact pixel size and uploads the result.
        public static CompositionSurfaceBrush Draw(int width, int height, double scale, Action<DrawingContext> draw)
        {
            var visual = new DrawingVisual();
            TextOptions.SetTextRenderingMode(visual, TextRenderingMode.Grayscale);
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.HighQuality);
            using (var dc = visual.RenderOpen()) draw(dc);
            return Upload(visual, width, height, scale);
        }

        public static CompositionSurfaceBrush Upload(System.Windows.Media.Visual visual, int width, int height, double scale)
        {
            width = Math.Max(1, width); height = Math.Max(1, height);
            var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            bitmap.Render(visual);
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(pixels, width * 4, 0);

            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    var surface = graphics.CreateDrawingSurface(new Windows.Foundation.Size(width, height),
                        DirectXPixelFormat.B8G8R8A8UIntNormalized, DirectXAlphaMode.Premultiplied);
                    Copy(surface, pixels, width, height);
                    var brush = Compositor.CreateSurfaceBrush(surface);
                    brush.Stretch = CompositionStretch.Fill;
                    return brush;
                }
                // DXGI device removed/reset (driver update, GPU switch, wake from sleep).
                catch (Exception ex) when (attempt == 0 && ((uint)ex.HResult & 0xFFFF0000) == 0x887A0000) { ResetDevice(); }
            }
        }

        static void Copy(CompositionDrawingSurface surface, byte[] pixels, int width, int height)
        {
            var interop = Query(surface, IID_SurfaceInterop);
            try
            {
                var iid = IID_Texture2D; IntPtr texture; POINT offset;
                Check(((delegate* unmanaged<IntPtr, IntPtr, Guid*, IntPtr*, POINT*, int>)Slot(interop, 3))(interop, IntPtr.Zero, &iid, &texture, &offset));
                var box = new Box { Left = (uint)offset.X, Top = (uint)offset.Y, Right = (uint)(offset.X + width), Bottom = (uint)(offset.Y + height), Back = 1 };
                fixed (byte* p = pixels)
                    ((delegate* unmanaged<IntPtr, IntPtr, uint, Box*, byte*, uint, uint, void>)Slot(d3dContext, 48))(d3dContext, texture, 0, &box, p, (uint)width * 4, 0);
                Marshal.Release(texture);
                Check(((delegate* unmanaged<IntPtr, int>)Slot(interop, 4))(interop));
            }
            finally { Marshal.Release(interop); }
        }

        static IntPtr Slot(IntPtr com, int index) => (*(IntPtr**)com)[index];
        static IntPtr Query(object winrt, Guid iid)
        {
            Check(Marshal.QueryInterface(((IWinRTObject)winrt).NativeObject.ThisPtr, ref iid, out var p));
            return p;
        }
        static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    }
}
