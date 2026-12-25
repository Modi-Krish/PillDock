using System;
using System.Runtime;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace PillDock
{
    // Gives memory back to Windows when PillDock has been left alone for a moment. What was only needed while a panel was open is thrown away, and the
    // rest is handed to Windows, which keeps it at the ready but may use it for other programs. Windows does the same with its own Start and Search.
    static class Thrift
    {
        [StructLayout(LayoutKind.Sequential)] struct OPTIMIZE { public int Version, Flags; }
        [DllImport("kernel32.dll")] static extern bool HeapSetInformation(IntPtr heap, int what, ref OPTIMIZE info, nuint size);
        [DllImport("kernel32.dll")] static extern bool K32EmptyWorkingSet(IntPtr process);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();

        public static Task Rest() => Task.Run(() =>
        {
            GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
            GC.Collect(2, GCCollectionMode.Aggressive, true, true); GC.WaitForPendingFinalizers(); GC.Collect(2, GCCollectionMode.Aggressive, true, true);
            var o = new OPTIMIZE { Version = 1 }; HeapSetInformation(IntPtr.Zero, 3, ref o, (nuint)Marshal.SizeOf<OPTIMIZE>()); // all heaps give back what they keep spare
            Glass.GlassEngine.Trim(); K32EmptyWorkingSet(GetCurrentProcess());
        });
        // For the helper processes, which only wait.
        public static void Sleep() => K32EmptyWorkingSet(GetCurrentProcess());
    }
}
