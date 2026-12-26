// Development only: a window that draws XAML like the taskbar does, to try things without touching the real one.
#include "../util.h"
#include <cstdlib>
wchar_t logPath[MAX_PATH];
struct INative : IUnknown { static constexpr GUID iid = {0x3cbcf1bf,0x2f76,0x4e9c,{0x96,0xab,0xe8,0x4b,0x37,0x97,0x25,0x54}}; virtual HRESULT STDMETHODCALLTYPE AttachToWindow(HWND) = 0; virtual HRESULT STDMETHODCALLTYPE get_WindowHandle(HWND*) = 0; };
static LRESULT CALLBACK Proc(HWND h, UINT m, WPARAM w, LPARAM l) { if (m == WM_DESTROY) { PostQuitMessage(0); return 0; } if (m == WM_ERASEBKGND) return 1; return DefWindowProcW(h, m, w, l); }
int wmain(int n, wchar_t** a) {
  // stage.exe <markup file> <x> <y> <width> <height> <seconds>
  if (n < 7) return 2; SetProcessDpiAwarenessContext(DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2); RoInitialize(RO_INIT_SINGLETHREADED);
  FILE* f = _wfopen(a[1], L"rb"); if (!f) return 3; static char u[200000]; size_t len = fread(u, 1, sizeof u - 1, f); fclose(f); static wchar_t w[200000]; w[MultiByteToWideChar(CP_UTF8, 0, u, (int)len, w, 199999)] = 0;
  WNDCLASSW c{}; c.lpfnWndProc = Proc; c.hInstance = GetModuleHandleW(nullptr); c.lpszClassName = L"PillDockStage"; c.hCursor = LoadCursor(nullptr, IDC_ARROW); RegisterClassW(&c);
  int x = _wtoi(a[2]), y = _wtoi(a[3]), W = _wtoi(a[4]), H = _wtoi(a[5]);
  HWND h = CreateWindowExW(WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_NOREDIRECTIONBITMAP, c.lpszClassName, L"stage", WS_POPUP | WS_CLIPCHILDREN, x, y, W, H, nullptr, nullptr, c.hInstance, nullptr);
  auto man = Statics<abi::IWindowsXamlManagerStatics>(L"Windows.UI.Xaml.Hosting.WindowsXamlManager"); Ref<abi::IWindowsXamlManager> m; HRESULT hr = man ? man->InitializeForCurrentThread(m.put()) : E_FAIL; wprintf(L"manager %08lx\n", hr);
  auto fac = Statics<abi::IDesktopWindowXamlSourceFactory>(L"Windows.UI.Xaml.Hosting.DesktopWindowXamlSource"); Ref<abi::IDesktopWindowXamlSource> s; Ref<IInspectable> inner; hr = fac ? fac->CreateInstance(nullptr, inner.put(), s.put()) : E_FAIL; wprintf(L"source %08lx\n", hr); if (FAILED(hr)) return 4;
  struct IClear : IInspectable { virtual HRESULT STDMETHODCALLTYPE get(boolean*) = 0; virtual HRESULT STDMETHODCALLTYPE put(boolean) = 0; }; const GUID clear = {0x06636c29,0x5a17,0x458d,{0x8e,0xa2,0x24,0x22,0xd9,0x97,0xa9,0x22}};
  if (auto ws = Statics<abi::IWindowStatics>(L"Windows.UI.Xaml.Window")) { Ref<abi::IWindow> cur; ws->get_Current(cur.put()); IClear* k = nullptr; if (cur) cur->QueryInterface(clear, (void**)&k); wprintf(L"clear %d\n", k != nullptr); if (k) { k->put(1); k->Release(); } }
  auto nat = s.as<INative>(); hr = nat->AttachToWindow(h); HWND island = nullptr; nat->get_WindowHandle(&island); wprintf(L"attach %08lx\n", hr);
  auto rd = Statics<abi::IXamlReaderStatics>(L"Windows.UI.Xaml.Markup.XamlReader"); Ref<IInspectable> o; Str text(w); hr = rd->Load(text, o.put()); wprintf(L"markup %08lx\n", hr);
  if (auto e = o.as<abi::IUIElement>()) s->put_Content(e.p);
  SetWindowPos(island, nullptr, 0, 0, W, H, SWP_SHOWWINDOW); ShowWindow(h, SW_SHOWNOACTIVATE); wprintf(L"pid %lu\n", GetCurrentProcessId()); fflush(stdout);
  SetTimer(h, 1, _wtoi(a[6]) * 1000, [](HWND h, UINT, UINT_PTR, DWORD) { DestroyWindow(h); });
  MSG g; while (GetMessageW(&g, nullptr, 0, 0) > 0) { TranslateMessage(&g); DispatchMessageW(&g); } fflush(stdout); TerminateProcess(GetCurrentProcess(), 0);
}
