using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Windows.Graphics.Effects;
using WinRT;

namespace PillDock.Glass
{
    // A Direct2D effect the Windows compositor can run on the GPU. Windows only ships these
    // wrapped inside Win2D, so this exposes the one COM interface the compositor asks for.
    sealed unsafe class D2DEffect : IGraphicsEffect, IGraphicsEffectSource, ICustomQueryInterface
    {
        static readonly Guid IID_Interop = new Guid("2FC57384-A068-44D7-A331-30982FCF7177");
        static readonly Guid IID_PropertyValue = new Guid("4BD682DD-7554-40E9-9A9B-82654EDE7E62");
        const int E_INVALIDARG = unchecked((int)0x80070057);

        readonly Guid id;
        readonly object[] values;
        readonly Dictionary<string, uint> names;
        readonly IGraphicsEffectSource[] sources;
        readonly IntPtr native;

        public string Name { get; set; }

        D2DEffect(string name, string clsid, IGraphicsEffectSource source, object[] values, Dictionary<string, uint> names = null)
        {
            Name = name; id = new Guid(clsid); this.values = values; this.names = names ?? new Dictionary<string, uint>();
            sources = new[] { source };
            // Lives as long as the process: only a handful are ever created.
            native = Marshal.AllocHGlobal(sizeof(IntPtr) * 2);
            ((IntPtr*)native)[0] = (IntPtr)Table;
            ((IntPtr*)native)[1] = GCHandle.ToIntPtr(GCHandle.Alloc(this));
        }

        public static D2DEffect Blur(string name, IGraphicsEffectSource src, float amount) =>
            new D2DEffect(name, "1FEB6D69-2FE6-4AC9-8C58-1D7F93E7A6A5", src, new object[] { amount, 1u, 1u }, new Dictionary<string, uint> { ["BlurAmount"] = 0 });
        public static D2DEffect Saturation(string name, IGraphicsEffectSource src, float amount) =>
            new D2DEffect(name, "5CB2D9CF-327D-459F-A0CE-40C0B2086BF7", src, new object[] { amount }, new Dictionary<string, uint> { ["Saturation"] = 0 });
        // Matrix is m11, m12, m21, m22, dx, dy.
        public static D2DEffect Transform(string name, IGraphicsEffectSource src, float[] matrix) =>
            new D2DEffect(name, "6AA97485-6354-4CFC-908C-E4A74F62C96C", src, new object[] { 1u, 1u, matrix, 0f }, new Dictionary<string, uint> { ["TransformMatrix"] = 2 });

        CustomQueryInterfaceResult ICustomQueryInterface.GetInterface(ref Guid iid, out IntPtr ppv)
        {
            if (iid == IID_Interop) { ppv = native; return CustomQueryInterfaceResult.Handled; }
            ppv = IntPtr.Zero; return CustomQueryInterfaceResult.NotHandled;
        }

        static readonly IntPtr* Table = BuildTable();
        static IntPtr* BuildTable()
        {
            var t = (IntPtr*)Marshal.AllocHGlobal(sizeof(IntPtr) * 9);
            t[0] = (IntPtr)(delegate* unmanaged<IntPtr, Guid*, IntPtr*, int>)&QueryInterface;
            t[1] = (IntPtr)(delegate* unmanaged<IntPtr, uint>)&NoCount;
            t[2] = (IntPtr)(delegate* unmanaged<IntPtr, uint>)&NoCount;
            t[3] = (IntPtr)(delegate* unmanaged<IntPtr, Guid*, int>)&GetEffectId;
            t[4] = (IntPtr)(delegate* unmanaged<IntPtr, char*, uint*, int*, int>)&GetNamedPropertyMapping;
            t[5] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetPropertyCount;
            t[6] = (IntPtr)(delegate* unmanaged<IntPtr, uint, IntPtr*, int>)&GetProperty;
            t[7] = (IntPtr)(delegate* unmanaged<IntPtr, uint, IntPtr*, int>)&GetSource;
            t[8] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetSourceCount;
            return t;
        }
        static D2DEffect Self(IntPtr p) => (D2DEffect)GCHandle.FromIntPtr(((IntPtr*)p)[1]).Target;

        [UnmanagedCallersOnly] static uint NoCount(IntPtr p) => 1;
        [UnmanagedCallersOnly]
        static int QueryInterface(IntPtr p, Guid* iid, IntPtr* result)
        {
            if (*iid == IID_Interop) { *result = p; return 0; }
            var ccw = MarshalInterface<IGraphicsEffect>.FromManaged(Self(p));
            int hr = Marshal.QueryInterface(ccw, ref *iid, out var r); *result = r;
            Marshal.Release(ccw); return hr;
        }
        [UnmanagedCallersOnly] static int GetEffectId(IntPtr p, Guid* id) { *id = Self(p).id; return 0; }
        [UnmanagedCallersOnly]
        static int GetNamedPropertyMapping(IntPtr p, char* name, uint* index, int* mapping)
        {
            if (!Self(p).names.TryGetValue(new string(name), out uint i)) return E_INVALIDARG;
            *index = i; *mapping = 1; return 0; // 1 = direct
        }
        [UnmanagedCallersOnly] static int GetPropertyCount(IntPtr p, uint* count) { *count = (uint)Self(p).values.Length; return 0; }
        [UnmanagedCallersOnly]
        static int GetProperty(IntPtr p, uint index, IntPtr* value)
        {
            var self = Self(p);
            if (index >= self.values.Length) return E_INVALIDARG;
            var boxed = MarshalInspectable<object>.FromManaged(self.values[index]);
            var iid = IID_PropertyValue;
            int hr = Marshal.QueryInterface(boxed, ref iid, out var r); *value = r;
            Marshal.Release(boxed); return hr;
        }
        [UnmanagedCallersOnly]
        static int GetSource(IntPtr p, uint index, IntPtr* source)
        {
            var self = Self(p);
            if (index >= self.sources.Length) return E_INVALIDARG;
            *source = MarshalInterface<IGraphicsEffectSource>.FromManaged(self.sources[index]); return 0;
        }
        [UnmanagedCallersOnly] static int GetSourceCount(IntPtr p, uint* count) { *count = (uint)Self(p).sources.Length; return 0; }
    }
}
