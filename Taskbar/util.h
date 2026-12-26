// Small helpers: a smart pointer for COM objects, Windows strings, and a log.
#pragma once
#include <windows.h>
#include <roapi.h>
#include <winstring.h>
#include <cstdio>
#include <cstdarg>
#include <cwchar>
#include <cmath>
#include "abi.h"

template <class T> struct Ref {
  T* p = nullptr;
  Ref() {}
  Ref(T* x) : p(x) { if (p) p->AddRef(); }
  Ref(const Ref& o) : Ref(o.p) {}
  Ref(Ref&& o) : p(o.p) { o.p = nullptr; }
  ~Ref() { clear(); }
  Ref& operator=(Ref o) { T* t = p; p = o.p; o.p = t; return *this; }
  void clear() { if (p) { T* t = p; p = nullptr; t->Release(); } }
  T** put() { clear(); return &p; }
  T* operator->() const { return p; }
  explicit operator bool() const { return p != nullptr; }
  template <class U> Ref<U> as() const { Ref<U> r; if (p) p->QueryInterface(U::iid, (void**)&r.p); return r; }
};
template <class T, class U> Ref<T> as(U* u) { Ref<T> r; if (u) u->QueryInterface(T::iid, (void**)&r.p); return r; }

struct Str {
  HSTRING h = nullptr;
  Str(const wchar_t* s) { WindowsCreateString(s, (UINT32)wcslen(s), &h); }
  Str() {}
  Str(const Str&) = delete;
  ~Str() { WindowsDeleteString(h); }
  operator HSTRING() const { return h; }
  const wchar_t* c() const { return WindowsGetStringRawBuffer(h, nullptr); }
  HSTRING* put() { WindowsDeleteString(h); h = nullptr; return &h; }
};

template <class T> Ref<T> Statics(const wchar_t* cls) { Ref<T> r; Str s(cls); RoGetActivationFactory(s, T::iid, (void**)&r.p); return r; }
template <class T> Ref<T> Make(const wchar_t* cls) { Ref<IInspectable> r; Str s(cls); RoActivateInstance(s, r.put()); return as<T>(r.p); }

extern wchar_t logPath[MAX_PATH];
inline void Log(const wchar_t* f, ...) {
  if (!logPath[0]) return;
  FILE* o = _wfopen(logPath, L"ab"); if (!o) return;
  wchar_t w[2000]; va_list a; va_start(a, f); int n = _vsnwprintf(w, 1999, f, a); va_end(a); if (n < 0) n = 1999; w[n] = 0;
  char u[6000]; int m = WideCharToMultiByte(CP_UTF8, 0, w, n, u, sizeof u, nullptr, nullptr);
  fwrite(u, 1, m, o); fputc('\n', o); fclose(o);
}

static constexpr GUID IInspectableId = {0xaf86e2e0,0xb12d,0x4c6a,{0x9c,0x5a,0xd7,0xaa,0x65,0x10,0x1e,0x90}};

// A COM object that counts its users.
template <class I> struct Object : I {
  LONG refs = 1;
  virtual ~Object() {}
  ULONG STDMETHODCALLTYPE AddRef() override { return InterlockedIncrement(&refs); }
  ULONG STDMETHODCALLTYPE Release() override { LONG n = InterlockedDecrement(&refs); if (!n) delete this; return n; }
};
