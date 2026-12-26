// Development only: writes down what the taskbar is made of, and changes nothing.
#include "../util.h"
#include <ocidl.h>
#include <xamlom.h>
wchar_t logPath[MAX_PATH];
// {5B0E6C51-6F0B-4C0B-9C44-6A2F5B1D7E01}
static const GUID CLSID_Reader = {0x5b0e6c51,0x6f0b,0x4c0b,{0x9c,0x44,0x6a,0x2f,0x5b,0x1d,0x7e,0x01}};

struct Eye : Object<IVisualTreeServiceCallback2> {
  Ref<IXamlDiagnostics> d; int n = 0;
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override {
    if (i == IID_IUnknown || i == __uuidof(IVisualTreeServiceCallback) || i == __uuidof(IVisualTreeServiceCallback2)) { *o = this; AddRef(); return S_OK; }
    *o = nullptr; return E_NOINTERFACE;
  }
  HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation r, VisualElement e, VisualMutationType m) override {
    if (m != Add) return S_OK;
    wchar_t size[200] = L"";
    Ref<IInspectable> o; if (SUCCEEDED(d->GetIInspectableFromHandle(e.Handle, o.put()))) {
      if (auto f = o.as<abi::IFrameworkElement>()) {
        double w = 0, h = 0; abi::Thickness t{}; INT32 ha = 0, va = 0; f->get_ActualWidth(&w); f->get_ActualHeight(&h); f->get_Margin(&t); f->get_HorizontalAlignment(&ha); f->get_VerticalAlignment(&va);
        swprintf(size, 200, L"%.1fx%.1f m=%g,%g,%g,%g a=%d,%d", w, h, t.Left, t.Top, t.Right, t.Bottom, ha, va);
      }
    }
    Log(L"%llx\t%llx\t%u\t%s\t%s\t%s\t%lu", e.Handle, r.Parent, r.ChildIndex, e.Type ? e.Type : L"", e.Name ? e.Name : L"", size, GetCurrentThreadId()); n++;
    return S_OK;
  }
  HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) override { return S_OK; }
};

struct Site : Object<IObjectWithSite> {
  Ref<IUnknown> site;
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == IID_IUnknown || i == IID_IObjectWithSite) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE GetSite(REFIID i, void** o) override { return site ? site->QueryInterface(i, o) : E_FAIL; }
  HRESULT STDMETHODCALLTYPE SetSite(IUnknown* s) override {
    site = Ref<IUnknown>(s); if (!s) return S_OK;
    IXamlDiagnostics* d = nullptr; s->QueryInterface(__uuidof(IXamlDiagnostics), (void**)&d); if (!d) return E_FAIL;
    BSTR b = nullptr; d->GetInitializationData(&b); if (b) wcsncpy(logPath, b, MAX_PATH - 1); SysFreeString(b);
    // Asking from the thread that called us can lock up, so another one asks.
    CloseHandle(CreateThread(nullptr, 0, [](void* p) -> DWORD {
      CoInitializeEx(nullptr, COINIT_MULTITHREADED); auto d = (IXamlDiagnostics*)p; IVisualTreeService3* v = nullptr; d->QueryInterface(__uuidof(IVisualTreeService3), (void**)&v);
      auto eye = new Eye; eye->d = Ref<IXamlDiagnostics>(d); HRESULT hr = v ? v->AdviseVisualTreeChange(eye) : E_NOINTERFACE; Sleep(1500); if (v) v->UnadviseVisualTreeChange(eye);
      Log(L"done %08lx %d", hr, eye->n); if (v) v->Release(); eye->Release(); d->Release(); CoUninitialize(); return 0; }, d, 0, nullptr));
    return S_OK;
  }
};
struct Factory : Object<IClassFactory> {
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == IID_IUnknown || i == IID_IClassFactory) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* u, REFIID i, void** o) override { if (u) return CLASS_E_NOAGGREGATION; auto s = new Site; HRESULT hr = s->QueryInterface(i, o); s->Release(); return hr; }
  HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};
extern "C" __declspec(dllexport) HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID c, REFIID i, void** o) { if (c != CLSID_Reader) return CLASS_E_CLASSNOTAVAILABLE; auto f = new Factory; HRESULT hr = f->QueryInterface(i, o); f->Release(); return hr; }
extern "C" __declspec(dllexport) HRESULT STDAPICALLTYPE DllCanUnloadNow() { return S_FALSE; }
