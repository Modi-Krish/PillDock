using System;
using System.IO;
using System.Runtime.InteropServices;

namespace PillDock.Files
{
    // "Show in folder" in browsers and other programs. Windows opens the folder with whoever opens folders, and then looks through its list of folder
    // windows for one showing that folder and asks it to select the file. To be asked, a window of ours has to stand in that list and answer like one of
    // Explorer's. It is invisible and only there for some seconds after a folder was opened from outside. (How Windows goes about this was worked out by
    // Explorer++, Files and rustyfiles; that a folder goes by two different names in that list, by rustyfiles.)
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Reveal : Reveal.IWebBrowserApp, Reveal.IServiceProvider, Reveal.IShellView
    {
        [ComImport, Guid("85CB6900-4D95-11CF-960C-0080C7F4EE85"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        interface IShellWindows
        {
            int Count { get; } [return: MarshalAs(UnmanagedType.IDispatch)] object Item(object i); [return: MarshalAs(UnmanagedType.IUnknown)] object _NewEnum();
            void Register([MarshalAs(UnmanagedType.IDispatch)] object me, int hwnd, int kind, out int cookie); void RegisterPending(int thread, [In] ref object where, [In] ref object root, int kind, out int cookie); void Revoke(int cookie);
            void OnNavigate(int cookie, [In] ref object where); void OnActivated(int cookie, short on); [return: MarshalAs(UnmanagedType.IDispatch)] object FindWindowSW([In] ref object where, [In] ref object root, int kind, out int hwnd, int options); void OnCreated(int cookie, [MarshalAs(UnmanagedType.IUnknown)] object o); void ProcessAttachDetach(short on);
        }
        [ComImport, Guid("9BA05972-F6A8-11CF-A442-00A0C90A8F39")] class ShellWindows { }

        [ComVisible(true), Guid("0002DF05-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsDual)]
        public interface IWebBrowserApp
        {
            void GoBack(); void GoForward(); void GoHome(); void GoSearch(); void Navigate([MarshalAs(UnmanagedType.BStr)] string url, [In] ref object a, [In] ref object b, [In] ref object c, [In] ref object d); void Refresh(); void Refresh2([In] ref object level); void Stop();
            object Application { [return: MarshalAs(UnmanagedType.IDispatch)] get; } object Parent { [return: MarshalAs(UnmanagedType.IDispatch)] get; } object Container { [return: MarshalAs(UnmanagedType.IDispatch)] get; } object Document { [return: MarshalAs(UnmanagedType.IDispatch)] get; }
            bool TopLevelContainer { [return: MarshalAs(UnmanagedType.VariantBool)] get; } string Type { [return: MarshalAs(UnmanagedType.BStr)] get; } int Left { get; set; } int Top { get; set; } int Width { get; set; } int Height { get; set; } string LocationName { [return: MarshalAs(UnmanagedType.BStr)] get; } string LocationURL { [return: MarshalAs(UnmanagedType.BStr)] get; } bool Busy { [return: MarshalAs(UnmanagedType.VariantBool)] get; }
            void Quit(); void ClientToWindow(ref int x, ref int y); void PutProperty([MarshalAs(UnmanagedType.BStr)] string name, object value); object GetProperty([MarshalAs(UnmanagedType.BStr)] string name); string Name { [return: MarshalAs(UnmanagedType.BStr)] get; } IntPtr HWND { get; } string FullName { [return: MarshalAs(UnmanagedType.BStr)] get; } string Path { [return: MarshalAs(UnmanagedType.BStr)] get; }
            bool Visible { [return: MarshalAs(UnmanagedType.VariantBool)] get; [param: MarshalAs(UnmanagedType.VariantBool)] set; }
        }
        [ComVisible(true), Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] public interface IServiceProvider { [PreserveSig] int QueryService(in Guid service, in Guid iid, out IntPtr o); }
        [ComVisible(true), Guid("000214E3-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface IShellView
        {
            [PreserveSig] int GetWindow(out IntPtr h); [PreserveSig] int ContextSensitiveHelp(int on); [PreserveSig] int TranslateAccelerator(IntPtr m); [PreserveSig] int EnableModeless(int on); [PreserveSig] int UIActivate(uint s); [PreserveSig] int RefreshView(); [PreserveSig] int CreateViewWindow(IntPtr last, IntPtr set, IntPtr browser, IntPtr r, out IntPtr h); [PreserveSig] int DestroyViewWindow();
            [PreserveSig] int GetCurrentInfo(IntPtr set); [PreserveSig] int AddPropertySheetPages(uint r, IntPtr f, IntPtr l); [PreserveSig] int SaveViewState(); [PreserveSig] int SelectItem(IntPtr id, uint flags); [PreserveSig] int GetItemObject(uint what, in Guid iid, out IntPtr o);
        }
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHParseDisplayName(string name, IntPtr b, out IntPtr id, uint want, out uint got);
        [DllImport("shell32.dll")] static extern int ILGetSize(IntPtr id); [DllImport("shell32.dll")] static extern IntPtr ILCombine(IntPtr a, IntPtr b);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern int SHGetNameFromIDList(IntPtr id, uint form, out IntPtr name);
        [DllImport("kernel32.dll")] static extern int GetCurrentThreadId();

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] static extern IntPtr ILCreateFromPath(string path);

        readonly string folder; readonly IntPtr id, hwnd; readonly Action<string> picked;
        Reveal(IntPtr hwnd, IntPtr id, string folder, Action<string> picked) { this.hwnd = hwnd; this.id = id; this.folder = folder; this.picked = picked; }

        // "picked" is told the path of the file to select, on a thread of its own.
        internal static void Await(string folder, int ms, Action<string> picked, Action ready = null)
        {
            var t = new System.Threading.Thread(() =>
            {
                var ids = new System.Collections.Generic.List<IntPtr>(); var windows = new System.Collections.Generic.List<System.Windows.Forms.NativeWindow>(); var cookies = new System.Collections.Generic.List<int>(); var alive = new System.Collections.Generic.List<Reveal>(); IShellWindows list = null; bool done = false;
                try
                {
                    if (SHParseDisplayName(folder, IntPtr.Zero, out var a, 0, out _) == 0) ids.Add(a); var b = ILCreateFromPath(folder); if (b != IntPtr.Zero) ids.Add(b); list = (IShellWindows)new ShellWindows();
                    foreach (var id in ids)
                    {
                        var w = new System.Windows.Forms.NativeWindow(); w.CreateHandle(new System.Windows.Forms.CreateParams { Caption = "PillDock folder", Style = unchecked((int)0x80000000), ExStyle = 0x80 | 0x8000000 }); windows.Add(w); var me = new Reveal(w.Handle, id, folder, f => { done = true; picked(f); }); alive.Add(me);
                        object where = Bytes(id), none = null; list.RegisterPending(GetCurrentThreadId(), ref where, ref none, 1, out _); list.Register(me, (int)w.Handle, 1, out int cookie); cookies.Add(cookie); list.OnNavigate(cookie, ref where);
                    }
                    ready?.Invoke(); var end = Environment.TickCount64 + ms; while (!done && Environment.TickCount64 < end) { System.Windows.Forms.Application.DoEvents(); System.Threading.Thread.Sleep(15); }
                }
                catch (Exception ex) when (ex is COMException || ex is InvalidCastException || ex is ArgumentException) { Log.Error("folder windows", ex); }
                finally { foreach (var c in cookies) try { list.Revoke(c); } catch (COMException) { } foreach (var w in windows) w.DestroyHandle(); foreach (var id in ids) Marshal.FreeCoTaskMem(id); GC.KeepAlive(alive); }
            }) { IsBackground = true, Name = "Show in folder" }; t.SetApartmentState(System.Threading.ApartmentState.STA); t.Start();
        }
        static byte[] Bytes(IntPtr id) { var b = new byte[ILGetSize(id)]; Marshal.Copy(id, b, 0, b.Length); return b; }

        // What Windows does, for the test: finds the window for a folder and asks it to select a file. "other" uses the second name of the folder.
        internal static bool Play(string file, bool other)
        {
            string folder = System.IO.Path.GetDirectoryName(file); IntPtr id; if (other) id = ILCreateFromPath(folder); else SHParseDisplayName(folder, IntPtr.Zero, out id, 0, out _); SHParseDisplayName(file, IntPtr.Zero, out var full, 0, out _); object where = Bytes(id), none = null; var list = (IShellWindows)new ShellWindows();
            if (list.FindWindowSW(ref where, ref none, 1, out _, 1) is not IWebBrowserApp app) return false; if (app.Document is not IServiceProvider services || services.QueryService(new Guid("cde725b0-ccc9-4519-917e-325d72fab4ce"), typeof(IShellView).GUID, out var p) != 0) return false; var view = (IShellView)Marshal.GetObjectForIUnknown(p); int last = 0; while (true) { int n = Marshal.ReadInt16(full, last); if (Marshal.ReadInt16(full, last + n) == 0) break; last += n; } return view.SelectItem(IntPtr.Add(full, last), 0x1D) == 0;
        }

        public int SelectItem(IntPtr item, uint flags)
        {
            if (item == IntPtr.Zero || (flags & 0x1B) == 0) return 0; var all = ILCombine(id, item); if (SHGetNameFromIDList(all, 0x80058000, out var name) == 0) { picked(Marshal.PtrToStringUni(name)); Marshal.FreeCoTaskMem(name); } Marshal.FreeCoTaskMem(all); return 0;
        }
        public int QueryService(in Guid service, in Guid iid, out IntPtr o) { var me = Marshal.GetIUnknownForObject(this); var want = iid; int hr = Marshal.QueryInterface(me, ref want, out o); Marshal.Release(me); return hr; }
        public object Document => this; public IntPtr HWND => hwnd; public string LocationName => System.IO.Path.GetFileName(folder); public string LocationURL => new Uri(folder).AbsoluteUri; public bool Visible { get => true; set { } } public bool Busy => false; public bool TopLevelContainer => true; public string Name => "PillDock Files";
        public object Application => this; public object Parent => this; public object Container => null; public string Type => ""; public int Left { get; set; } public int Top { get; set; } public int Width { get; set; } public int Height { get; set; } public string FullName => ""; public string Path => "";
        public void GoBack() { } public void GoForward() { } public void GoHome() { } public void GoSearch() { } public void Navigate(string url, ref object a, ref object b, ref object c, ref object d) { } public void Refresh() { } public void Refresh2(ref object level) { } public void Stop() { } public void Quit() { } public void ClientToWindow(ref int x, ref int y) { } public void PutProperty(string name, object value) { } public object GetProperty(string name) => null;
        const int NO = unchecked((int)0x80004001);
        public int GetWindow(out IntPtr h) { h = hwnd; return 0; } public int ContextSensitiveHelp(int on) => NO; public int TranslateAccelerator(IntPtr m) => NO; public int EnableModeless(int on) => NO; public int UIActivate(uint s) => 0; public int RefreshView() => 0; public int CreateViewWindow(IntPtr last, IntPtr set, IntPtr browser, IntPtr r, out IntPtr h) { h = IntPtr.Zero; return NO; } public int DestroyViewWindow() => NO;
        public int GetCurrentInfo(IntPtr set) => NO; public int AddPropertySheetPages(uint r, IntPtr f, IntPtr l) => NO; public int SaveViewState() => 0; public int GetItemObject(uint what, in Guid iid, out IntPtr o) { o = IntPtr.Zero; return NO; }
    }
}
