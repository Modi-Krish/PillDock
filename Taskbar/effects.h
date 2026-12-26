// Two Direct2D effects the Windows compositor can run on the GPU: blur, then stronger colours.
#pragma once
#include "util.h"
struct INamedEffect : IUnknown { // IGraphicsEffectD2D1Interop
  static constexpr GUID iid = {0x2fc57384,0xa068,0x44d7,{0xa3,0x31,0x30,0x98,0x2f,0xcf,0x71,0x77}};
  virtual HRESULT STDMETHODCALLTYPE GetEffectId(GUID*) = 0;
  virtual HRESULT STDMETHODCALLTYPE GetNamedPropertyMapping(LPCWSTR, UINT*, int*) = 0;
  virtual HRESULT STDMETHODCALLTYPE GetPropertyCount(UINT*) = 0;
  virtual HRESULT STDMETHODCALLTYPE GetProperty(UINT, abi::IPropertyValue**) = 0;
  virtual HRESULT STDMETHODCALLTYPE GetSource(UINT, abi::IGraphicsEffectSource**) = 0;
  virtual HRESULT STDMETHODCALLTYPE GetSourceCount(UINT*) = 0;
};
struct INameWalk : IInspectable { virtual HRESULT STDMETHODCALLTYPE get_Current(HSTRING*) = 0; virtual HRESULT STDMETHODCALLTYPE get_HasCurrent(boolean*) = 0; virtual HRESULT STDMETHODCALLTYPE MoveNext(boolean*) = 0; virtual HRESULT STDMETHODCALLTYPE GetMany(UINT32, HSTRING*, UINT32*) = 0; };
struct INameList : IInspectable { virtual HRESULT STDMETHODCALLTYPE First(INameWalk**) = 0; };
// A list with one name in it, which is all the compositor wants to know here.
struct OneName final : Object<INameList> {
  struct Walk final : Object<INameWalk> {
    Str s; bool at = true; Walk(const wchar_t* n) : s(n) {}
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { static const GUID me = {0x8c304ebb,0x6615,0x50a4,{0x88,0x29,0x87,0x9e,0xcd,0x44,0x32,0x36}}; if (i == me || i == IID_IUnknown || i == IInspectableId || i == IID_IAgileObject) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
    HRESULT STDMETHODCALLTYPE GetIids(ULONG* n, IID** i) override { *n = 0; *i = nullptr; return S_OK; } HRESULT STDMETHODCALLTYPE GetRuntimeClassName(HSTRING* h) override { *h = nullptr; return S_OK; } HRESULT STDMETHODCALLTYPE GetTrustLevel(TrustLevel* t) override { *t = BaseTrust; return S_OK; }
    HRESULT STDMETHODCALLTYPE get_Current(HSTRING* h) override { if (!at) return E_BOUNDS; return WindowsDuplicateString(s, h); }
    HRESULT STDMETHODCALLTYPE get_HasCurrent(boolean* b) override { *b = at; return S_OK; }
    HRESULT STDMETHODCALLTYPE MoveNext(boolean* b) override { at = false; *b = 0; return S_OK; }
    HRESULT STDMETHODCALLTYPE GetMany(UINT32 n, HSTRING* h, UINT32* got) override { *got = 0; if (n && at) { WindowsDuplicateString(s, h); at = false; *got = 1; } return S_OK; }
  };
  const wchar_t* name; OneName(const wchar_t* n) : name(n) {}
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { static const GUID me = {0xe2fcc7c1,0x3bfc,0x5a0b,{0xb2,0xb0,0x72,0xe7,0x69,0xd1,0xcb,0x7e}}; if (i == me || i == IID_IUnknown || i == IInspectableId || i == IID_IAgileObject) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE GetIids(ULONG* n, IID** i) override { *n = 0; *i = nullptr; return S_OK; } HRESULT STDMETHODCALLTYPE GetRuntimeClassName(HSTRING* h) override { *h = nullptr; return S_OK; } HRESULT STDMETHODCALLTYPE GetTrustLevel(TrustLevel* t) override { *t = BaseTrust; return S_OK; }
  HRESULT STDMETHODCALLTYPE First(INameWalk** o) override { *o = new Walk(name); return S_OK; }
};
struct Effect final : abi::IGraphicsEffect, abi::IGraphicsEffectSource, INamedEffect {
  LONG refs = 1; GUID id; Ref<abi::IGraphicsEffectSource> source; Ref<IInspectable> values[3]; UINT count; Str name;
  Effect(const GUID& g, abi::IGraphicsEffectSource* s) : id(g), source(s), count(0), name(L"") {}
  static Ref<abi::IPropertyValueStatics> Box() { return Statics<abi::IPropertyValueStatics>(L"Windows.Foundation.PropertyValue"); }
  void add(float v) { if (auto b = Box()) b->CreateSingle(v, values[count++].put()); }
  void add(UINT32 v) { if (auto b = Box()) b->CreateUInt32(v, values[count++].put()); }
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override {
    if (i == INamedEffect::iid) *o = static_cast<INamedEffect*>(this);
    else if (i == abi::IGraphicsEffectSource::iid) *o = static_cast<abi::IGraphicsEffectSource*>(this);
    else if (i == IID_IUnknown || i == IInspectableId || i == abi::IGraphicsEffect::iid || i == IID_IAgileObject) *o = static_cast<abi::IGraphicsEffect*>(this);
    else { *o = nullptr; return E_NOINTERFACE; }
    AddRef(); return S_OK;
  }
  ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&refs); }
  ULONG STDMETHODCALLTYPE Release() override { LONG n = InterlockedDecrement(&refs); if (!n) delete this; return n; }
  HRESULT STDMETHODCALLTYPE GetIids(ULONG* n, IID** i) override { *n = 0; *i = nullptr; return S_OK; }
  HRESULT STDMETHODCALLTYPE GetRuntimeClassName(HSTRING* s) override { return WindowsCreateString(L"PillBar.Effect", 14, s); }
  HRESULT STDMETHODCALLTYPE GetTrustLevel(TrustLevel* t) override { *t = BaseTrust; return S_OK; }
  HRESULT STDMETHODCALLTYPE get_Name(HSTRING* s) override { return WindowsDuplicateString(name, s); }
  HRESULT STDMETHODCALLTYPE put_Name(HSTRING s) override { return WindowsDuplicateString(s, name.put()); }
  HRESULT STDMETHODCALLTYPE GetEffectId(GUID* g) override { *g = id; return S_OK; }
  HRESULT STDMETHODCALLTYPE GetNamedPropertyMapping(LPCWSTR n, UINT* at, int* how) override { if (wcscmp(n, L"BlurAmount")) return E_INVALIDARG; *at = 0; *how = 1; return S_OK; }
  HRESULT STDMETHODCALLTYPE GetPropertyCount(UINT* n) override { *n = count; return S_OK; }
  HRESULT STDMETHODCALLTYPE GetProperty(UINT i, abi::IPropertyValue** v) override { if (i >= count || !values[i]) return E_INVALIDARG; return values[i]->QueryInterface(abi::IPropertyValue::iid, (void**)v); }
  HRESULT STDMETHODCALLTYPE GetSource(UINT i, abi::IGraphicsEffectSource** s) override { if (i) return E_INVALIDARG; *s = source.p; if (*s) (*s)->AddRef(); return S_OK; }
  HRESULT STDMETHODCALLTYPE GetSourceCount(UINT* n) override { *n = 1; return S_OK; }
};
// The live picture behind the window, blurred and with fuller colours.
inline Ref<abi::ICompositionEffectBrush> GlassBrush(abi::ICompositor* c, float blur) {
  static const GUID Blur = {0x1feb6d69,0x2fe6,0x4ac9,{0x8c,0x58,0x1d,0x7f,0x93,0xe7,0xa6,0xa5}}, Saturation = {0x5cb2d9cf,0x327d,0x459f,{0xa0,0xce,0x40,0xc0,0xb2,0x08,0x6b,0xf7}};
  Ref<abi::ICompositionEffectBrush> out; auto f = Statics<abi::ICompositionEffectSourceParameterFactory>(L"Windows.UI.Composition.CompositionEffectSourceParameter"); if (!f) return out;
  Str behind(L"behind"); Ref<abi::ICompositionEffectSourceParameter> p; f->Create(behind, p.put()); auto ps = p.as<abi::IGraphicsEffectSource>(); if (!ps) return out;
  auto b = new Effect(Blur, ps.p); { Str n(L"Blur"); b->put_Name(n); } b->add(blur); b->add(1u); b->add(1u); auto s = new Effect(Saturation, static_cast<abi::IGraphicsEffectSource*>(b)); s->add(1.5f); b->AddRef(); b->Release();
  Ref<abi::ICompositionEffectFactory> made; auto moving = new OneName(L"Blur.BlurAmount"); HRESULT hr = c->CreateEffectFactoryWithProperties(s, moving, made.put()); moving->Release(); static_cast<abi::IGraphicsEffect*>(s)->Release(); static_cast<abi::IGraphicsEffect*>(b)->Release();
  if (FAILED(hr) || !made) { Log(L"effect %08lx", hr); return out; }
  hr = made->CreateBrush(out.put()); auto c3 = as<abi::ICompositor3>(c); Ref<abi::ICompositionBackdropBrush> host; if (c3) c3->CreateHostBackdropBrush(host.put());
  auto hb = host.as<abi::ICompositionBrush>(); if (out && hb) out->SetSourceParameter(behind, hb.p); else Log(L"glass %08lx", hr);
  return out;
}
