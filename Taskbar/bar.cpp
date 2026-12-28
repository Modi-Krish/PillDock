// Runs inside Explorer and gives the real Windows taskbar PillDock's look. It only adds glass and moves pictures: every
// button is still Windows' own. All of it is undone when the app that started it says so, or is gone.
#include "glass.h"
#include <ocidl.h>
#include <xamlom.h>
#include <dwmapi.h>
#include <commctrl.h>
#include <shcore.h>
wchar_t logPath[MAX_PATH]; static wchar_t iniPath[MAX_PATH];
static const GUID CLSID_Bar = {0x5b0e6c51,0x6f0b,0x4c0b,{0x9c,0x44,0x6a,0x2f,0x5b,0x1d,0x7e,0x11}};
static Look asked; static volatile bool wanted = false; // asked: the look PillDock wants; every taskbar has its own copy of it
static HWND hub; static DWORD hubOwner; static UINT startAsked, iconAsked, iconReady; // PillDock's own window, which hears about clicks on Start
static HANDLE fault; static volatile LONG broken = 0; // set when something went wrong in here

// ---- handlers

struct AnyHandler : IUnknown { static constexpr GUID iid = {0xc50898f6,0xc536,0x5f47,{0x85,0x83,0x8b,0x2c,0x24,0x38,0xa1,0x3b}}; virtual HRESULT STDMETHODCALLTYPE Invoke(IInspectable*, IInspectable*) = 0; };
// A mistake in here must never take Explorer down: the taskbar then simply keeps what it has, and we stop touching it.
template <class F> static void Safely(F& f, bool always = false) { if (broken && !always) return; __try { f(); } __except (EXCEPTION_EXECUTE_HANDLER) { InterlockedExchange(&broken, 1); Log(L"stopped after a fault %08lx", GetExceptionCode()); SetEvent(fault); } }
#define HANDLER(Name, I, A, B) \
  template <class F> struct Name final : Object<I> { F f; Name(F x) : f(x) {} \
    HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == I::iid || i == IID_IUnknown || i == IID_IAgileObject) { *o = this; this->AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; } \
    HRESULT STDMETHODCALLTYPE Invoke(A a, B b) override { auto run = [&] { f(b); }; Safely(run); return S_OK; } };
HANDLER(OnAny, AnyHandler, IInspectable*, IInspectable*)
HANDLER(OnPointer, PointerEventHandler, IInspectable*, IPointerRoutedEventArgs*)
HANDLER(OnTap, TappedEventHandler, IInspectable*, ITappedRoutedEventArgs*)
template <class F> struct OnThread final : Object<DispatchedHandler> { F f; OnThread(F x) : f(x) {}
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == DispatchedHandler::iid || i == IID_IUnknown || i == IID_IAgileObject) { *o = this; this->AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE Invoke() override { Safely(f, true); return S_OK; } };
template <class F> static bool Run(ICoreDispatcher* d, F f) { auto h = new OnThread<F>(f); Ref<IAsyncAction> a; HRESULT hr = d->RunAsync(1, h, (IAsyncAction**)a.put()); h->Release(); return SUCCEEDED(hr); }

// ---- finding parts

static Ref<IVisualTreeHelperStatics>& Tree() { static thread_local Ref<IVisualTreeHelperStatics> t; if (!t) t = Statics<IVisualTreeHelperStatics>(L"Windows.UI.Xaml.Media.VisualTreeHelper"); return t; }
static Ref<IElementCompositionPreviewStatics>& Hand() { static thread_local Ref<IElementCompositionPreviewStatics> t; if (!t) t = Statics<IElementCompositionPreviewStatics>(L"Windows.UI.Xaml.Hosting.ElementCompositionPreview"); return t; }
static int Count(IDependencyObject* o) { INT32 n = 0; Tree()->GetChildrenCount(o, &n); return n; }
static Ref<IDependencyObject> Child(IDependencyObject* o, int i) { Ref<IDependencyObject> c; Tree()->GetChild(o, i, c.put()); return c; }
static bool Named(IDependencyObject* o, const wchar_t* name) {
  auto f = as<IFrameworkElement>(o); if (!f) return false; Str n; f->get_Name(n.put()); if (!wcscmp(n.c(), name)) return true;
  Str c; f->GetRuntimeClassName(c.put()); return !wcscmp(c.c(), name);
}
static Ref<IDependencyObject> Find(IDependencyObject* o, const wchar_t* name, int deep) {
  Ref<IDependencyObject> r; if (!o) return r; int n = Count(o);
  for (int i = 0; i < n; i++) { auto c = Child(o, i); if (c && Named(c.p, name)) return c; }
  if (deep > 1) for (int i = 0; i < n && !r; i++) { auto c = Child(o, i); if (c) r = Find(c.p, name, deep - 1); }
  return r;
}
static Ref<IVisual> VisualOf(IUIElement* e) { Ref<IVisual> v; Hand()->GetElementVisual(e, v.put()); return v; }
// Where an element rests. Added up from the layout, because asking for it directly also counts movements that are still going on.
static Vector2 Corner(IUIElement* e) {
  Vector2 at{}; Ref<IUIElement> u(e);
  while (u) { if (auto ten = u.as<IUIElement10>()) { Vector3 o{}; ten->get_ActualOffset(&o); at.X += o.X; at.Y += o.Y; } Ref<IDependencyObject> up; Tree()->GetParent(u.as<IDependencyObject>().p, up.put()); u = up.as<IUIElement>(); }
  return at;
}
static bool Box(IUIElement* e, Vector2 from, Rect& r) {
  auto f = as<IFrameworkElement>(e); if (!f) return false; double w = 0, h = 0; f->get_ActualWidth(&w); f->get_ActualHeight(&h); INT32 v = 0; e->get_Visibility(&v); if (v || w < 1 || h < 1) return false;
  auto at = Corner(e); r = {at.X - from.X, at.Y - from.Y, (float)w, (float)h}; return true;
}

// ---- one taskbar

struct Item {
  Ref<IUIElement> button, icon, back, mark; Ref<IFrameworkElement> panel; Thickness backMargin{}; bool wider = false, words = false; double least = 0, most = INFINITY; Ref<IVisual> move, grow; CornerRadius backWas{}; double widthWas = NAN; bool seen = false, start = false, asked = false; wchar_t app[300] = L""; Ref<ISpriteVisual> sharp; Ref<IInsetClip> open; float edges[3]{};
};

// Every taskbar window. "PillDockStage" is the test window.
template <class F> static void EachWindow(F f) { for (auto c : {L"Shell_TrayWnd", L"Shell_SecondaryTrayWnd", L"PillDockStage"}) for (HWND w = nullptr; (w = FindWindowExW(nullptr, w, c, nullptr));) { DWORD pid = 0, t = GetWindowThreadProcessId(w, &pid); if (pid == GetCurrentProcessId()) f(w, t); } }
static HWND Mine() { HWND r = nullptr; EachWindow([&](HWND w, DWORD t) { if (t == GetCurrentThreadId()) r = w; }); return r; }
static HWND Inside(HWND w) { return FindWindowExW(w, nullptr, L"Windows.UI.Composition.DesktopWindowContentBridge", nullptr); }

struct Bar {
  Ref<IFrameworkElement> frame; Ref<IUIElement> frameUi, host, fill, line, edge, tray, weather, firstOne, lastOne; Ref<IDependencyObject> repeater; Ref<ICoreDispatcher> thread; Ref<ICompositor> c;
  Ref<ICompositionPropertySet> wave; Ref<ICompositionObject> waveObject; Capsule apps, left, right; Ref<IContainerVisual> layer; Item items[80]; int count = 0;
  Look look; bool built = false, busy = false, inside = false, calm = false; float last = -1000, dpi = 1; ULONGLONG gone = 0; HWND window = nullptr; INT64 onLayout = 0, onMove = 0, onExit = 0, onTap = 0; Bar* next = nullptr;
  Thickness trayWas{}, marginWas{}; INT32 seatWas = 3; double lowestWas = 0, highestWas = INFINITY; bool trayMoved = false, sized = false;

  bool Alive() { return thread && (!window || IsWindow(window)); }
  static void Hidden(Ref<IUIElement>& e, bool on) { if (!e) return; double o = 1; e->get_Opacity(&o); double to = on ? 0 : 1; if (o != to) e->put_Opacity(to); }
  // Out of sight and out of the way of the mouse, or back again.
  static void Gone(IUIElement* e, bool on) { if (!e) return; double o = 1; e->get_Opacity(&o); double to = on ? 0 : 1; if (o != to) e->put_Opacity(to); boolean h = 1; e->get_IsHitTestVisible(&h); if (h == on) e->put_IsHitTestVisible(!on); }

  bool Parts() {
    auto f = frame.as<IDependencyObject>(); auto root = Find(f.p, L"RootGrid", 1); if (!root) return false;
    auto bg = Find(root.p, L"BackgroundControl", 1); repeater = Find(root.p, L"TaskbarFrameRepeater", 2); if (!bg || !repeater) return false;
    host = bg.as<IUIElement>(); fill = Find(bg.p, L"BackgroundFill", 3).as<IUIElement>(); line = Find(bg.p, L"BackgroundStroke", 3).as<IUIElement>(); edge = Find(root.p, L"ScreenEdgeStroke", 1).as<IUIElement>();
    Ref<IDependencyObject> up; Tree()->GetParent(f.p, up.put()); if (up) { auto t = Find(up.p, L"SystemTray.SystemTrayFrame", 1); if (!t) t = Find(up.p, L"SystemTrayFrame", 1); tray = t.as<IUIElement>(); }
    return host && fill;
  }

  // ---- proportions, the same as in PillDock's dock (DockOverlay.Arrange)

  float high = 60, size = 36, gap = 11, pitch = 47, pad = 8, more = 0, room = 0, over = 0, base = 1.5f, plain = 24; // plain: how large Windows draws an icon
  void Proportions() {
    high = look.high; size = fminf(look.icon, high - 14); gap = fmaxf(fmaxf(8, size * .30f), (plain < 20 ? 32 : 44) - size); /* never narrower than Windows' own buttons, which would cut the icons off */ pad = (high - size) / 2 + 2 - gap / 2; more = look.magnify ? .6f : 0; base = size / plain;
    room = look.magnify ? fmaxf(0, high * .45f - (pad + gap / 2) * (1 + more)) : 0;
    over = fmaxf(16, look.magnify ? size * more - (high - size) / 2 + 10 : 0); // above the glass, for icons that grow out of it, and for the shadow
  }
  // A minimum width moves the icons further apart, evenly.
  float Pitch(int n, double display) { // Windows keeps the width of its tray free on both sides, and folds up what doesn't fit in between
    double beside = 0; if (auto t = tray.as<IFrameworkElement>()) t->get_ActualWidth(&beside); float all = 2 * pad + n * (size + gap), most = (float)(display - 2 * fmax(beside + 40, 40)), each = size + gap; if (n > 0 && look.wide > all) each += fmaxf(0, fminf(look.wide, most) - all) / n; return each; }

  // ---- the wave: whatever is under the pointer stays there, its neighbours make room

  static void Span(wchar_t* o, int n, const wchar_t* x) { swprintf(o, n, L"Clamp((%s - w.Cursor - w.Lag) / w.Reach, -1, 1)", x); }
  static void Swell(wchar_t* o, int n, const wchar_t* x) { wchar_t s[300]; Span(s, 300, x); swprintf(o, n, L"(w.Amount * Square(Cos(1.5707963 * %s)))", s); }
  static void Push(wchar_t* o, int n, const wchar_t* x) { wchar_t s[300]; Span(s, 300, x); swprintf(o, n, L"(w.Amount * w.More * w.Reach * (%s / 2 + Sin(3.1415927 * %s) / 6.2831853))", s, s); }

  void Follow(Capsule& k) {
    auto p = k.place.as<ICompositionObject>();
    Bind(c.p, k.visual.p, L"Offset", L"Vector3(p.Left, 0, 0)", {{L"p", p.p, 0}}); Bind(c.p, k.visual.p, L"Size", L"Vector2(p.Width, h)", {{L"p", p.p, 0}, {L"h", nullptr, k.height}});
  }
  // The glass under the apps glides to its new place, but never lets go of its first and last button while Windows still moves them.
  void Hold(IUIElement* first, IUIElement* last) {
    if (firstOne.p == first && lastOne.p == last) return; firstOne = Ref<IUIElement>(first); lastOne = Ref<IUIElement>(last);
    auto p = apps.place.as<ICompositionObject>(), f = VisualOf(first).as<ICompositionObject>(), l = VisualOf(last).as<ICompositionObject>(); if (!f || !l) return;
    const wchar_t *L = L"Min(p.Left, f.Offset.X - pad)", *R = L"Max(p.Left + p.Width, l.Offset.X + l.Size.X + pad)";
    wchar_t a[900], b[900], s1[500], s2[500], t[4000]; Push(a, 900, L); Push(b, 900, R); Swell(s1, 500, L); Swell(s2, 500, R);
    swprintf(t, 4000, L"Vector3(%s + %s - w.Room * %s, 0, 0)", L, a, s1); Bind(c.p, apps.visual.p, L"Offset", t, {{L"p", p.p, 0}, {L"w", waveObject.p, 0}, {L"f", f.p, 0}, {L"pad", nullptr, pad}});
    swprintf(t, 4000, L"Vector2(%s + %s + w.Room * %s - %s - %s + w.Room * %s, h)", R, b, s2, L, a, s1); Bind(c.p, apps.visual.p, L"Size", t, {{L"p", p.p, 0}, {L"w", waveObject.p, 0}, {L"f", f.p, 0}, {L"l", l.p, 0}, {L"pad", nullptr, pad}, {L"h", nullptr, apps.height}});
  }

  // ---- the window. Explorer makes it as high as the taskbar's own parts, so those get the height we want. Icons that grow out of the glass need some room
  // above it as well. Explorer doesn't know about that: whatever it asks for is translated on the way.

  bool force = false; int extra = 0, low = 0; // in pixels: the room above, and the height Explorer has in mind
  static constexpr int Sliver = 2; // what stays on the screen of a hidden taskbar
  LONG Floor() { MONITORINFO m = {sizeof m, {}, {}, 0}; GetMonitorInfoW(MonitorFromWindow(window, MONITOR_DEFAULTTONEAREST), &m); return m.rcMonitor.bottom; }
  void Translate(WINDOWPOS* p) {
    if (!extra) return; if (force) p->flags &= ~(SWP_NOSIZE | SWP_NOMOVE); // Explorer sees nothing to change in it, but there is
    if (!(p->flags & SWP_NOSIZE) && p->cy > 20) { low = p->cy; p->cy += extra; }
    int up = Floor() - p->y; if (low > Sliver && !(p->flags & SWP_NOMOVE) && up >= Sliver && up <= low) p->y = Floor() - (Sliver + (up - Sliver) * (low + extra - Sliver) / (low - Sliver)); // up: how far it reaches up
  }
  void Stretch() { // what is drawn in the window has a size of its own
    HWND in = Inside(window); RECT a, b; GetClientRect(window, &a); if (!in || !GetClientRect(in, &b) || (a.right == b.right && a.bottom == b.bottom)) return; SetWindowPos(in, nullptr, 0, 0, a.right, a.bottom, SWP_NOZORDER | SWP_NOACTIVATE);
  }
  void Room(int to) {
    if (!window || !Inside(window) || to == extra) return; RECT r; GetWindowRect(window, &r); if (!extra) low = r.bottom - r.top;
    extra = to; bool away = Floor() - r.top <= Sliver + 2; force = true; SetWindowPos(window, nullptr, r.left, Floor() - (away ? Sliver : low), r.right - r.left, low, SWP_NOZORDER | SWP_NOACTIVATE); force = false; Stretch(); // its place as Explorer sees it, translated on the way
  }
  void Seat() { // the taskbar's own parts, as high as the glass and the space below it
    auto r = repeater.as<IFrameworkElement>(); if (!sized) { frame->get_MinHeight(&lowestWas); frame->get_MaxHeight(&highestWas); frame->get_VerticalAlignment(&seatWas); r->get_Margin(&marginWas); sized = true; }
    double h = 0, all = high + look.below; INT32 v = 0; // limits, not a height: that one belongs to Explorer, which sets it again and again
    frame->get_MinHeight(&h); if (fabs(h - all) > .1) { frame->put_MinHeight(0); frame->put_MaxHeight(all); frame->put_MinHeight(all); } frame->get_VerticalAlignment(&v); if (v != 2) frame->put_VerticalAlignment(2);
    Thickness m = marginWas, is{}; m.Bottom += look.below; r->get_Margin(&is); if (fabs(is.Bottom - m.Bottom) > .1) r->put_Margin(m);
  }
  void Unseat() { if (sized) { frame->put_MinHeight(lowestWas); frame->put_MaxHeight(highestWas); frame->put_VerticalAlignment(seatWas); if (auto r = repeater.as<IFrameworkElement>()) r->put_Margin(marginWas); sized = false; } Room(0); }

  // It is as wide as the display; everything beside the glass belongs to what is behind it, so clicks go there.
  static constexpr UINT_PTR Tick = 0x50494C; HRGN shape = nullptr; bool shaping = false; RECT cut[4]{}; ULONGLONG narrow = 0;
  void Cut() {
    if (!window || shaping || !built || !apps.shown) return; // not before it is known where the glass is
    HRGN now = CreateRectRgn(0, 0, 0, 0); int kind = GetWindowRgn(window, now); bool ours = kind != ERROR && shape && EqualRgn(now, shape); DeleteObject(now);
    if (kind == NULLREGION) return; // PillDock's own dock has put the taskbar away
    RECT w, r; GetClientRect(window, &w); GetWindowRect(window, &r); RECT want[4]{}; bool up = inside || GetTickCount64() - gone < 400; int i = 0;
    for (auto k : {&apps, &left, &right}) { float side = k == &apps ? 60 : 20; if (k->shown) want[i] = {(LONG)((k->left - side) * dpi), (LONG)(k == &apps && up ? 0 : fmaxf(0, over - 16) * dpi), (LONG)((k->left + k->width + side) * dpi), w.bottom}; i++; }
    // The thin line that brings a hidden taskbar back reaches a little further, as with our dock.
    if (Floor() - r.top <= Sliver + 2) { int slack = w.right / 10; want[3] = {want[0].left - slack, 0, want[0].right + slack, Sliver}; }
    // Wider at once, narrower only when nothing moves any more.
    if (cut[0].right > cut[0].left && (want[0].left > cut[0].left || want[0].right < cut[0].right)) {
      if (!narrow) narrow = GetTickCount64(); if (GetTickCount64() - narrow < 900) { SetTimer(window, Tick, 300, nullptr); if (want[0].left > cut[0].left) want[0].left = cut[0].left; if (want[0].right < cut[0].right) want[0].right = cut[0].right; } else narrow = 0;
    } else narrow = 0;
    if (ours && !memcmp(want, cut, sizeof cut)) return;
    memcpy(cut, want, sizeof cut); if (shape) DeleteObject(shape); shape = CreateRectRgn(0, 0, 0, 0); for (auto& q : cut) if (q.right > q.left) { HRGN one = CreateRectRgnIndirect(&q); CombineRgn(shape, shape, one, RGN_OR); DeleteObject(one); }
    HRGN give = CreateRectRgn(0, 0, 0, 0); CombineRgn(give, shape, nullptr, RGN_COPY); shaping = true; if (!SetWindowRgn(window, give, TRUE)) DeleteObject(give); shaping = false;
    // A window with a shape turns black where it is empty, unless Windows is told that it may be seen through.
    HRGN none = CreateRectRgn(0, 0, -1, -1); DWM_BLURBEHIND see = {DWM_BB_ENABLE | DWM_BB_BLURREGION, TRUE, none, FALSE}; HRESULT hr = DwmEnableBlurBehindWindow(window, &see); DeleteObject(none); if (FAILED(hr)) Log(L"see-through %08lx", hr);
  }
  void Uncut() {
    if (!shape) return; HRGN now = CreateRectRgn(0, 0, 0, 0); if (window && GetWindowRgn(window, now) != ERROR && EqualRgn(now, shape)) { shaping = true; SetWindowRgn(window, nullptr, TRUE); shaping = false; }
    DeleteObject(now); DeleteObject(shape); shape = nullptr; memset(cut, 0, sizeof cut); narrow = 0;
  }
  // The pointer can go without a word, for example when the taskbar slides away under it.
  void Check() {
    if (!inside && !narrow && GetTickCount64() - gone > 500) KillTimer(window, Tick);
    if (inside) { POINT p; RECT r; GetCursorPos(&p); GetWindowRect(window, &r); float x = (p.x - r.left) / dpi; if (!PtInRect(&r, p) || x < apps.left - 60 || x > apps.left + apps.width + 60) Leave(); } Cut();
  }
  static LRESULT CALLBACK Heard(HWND h, UINT m, WPARAM w, LPARAM l, UINT_PTR, DWORD_PTR me) {
    auto b = (Bar*)me; if (m == iconReady && iconReady) { auto run = [b] { b->SharpenAll(); }; Safely(run); return 0; }
    if (m == WM_TIMER && w == Tick) { auto run = [b] { b->Check(); }; Safely(run); return 0; }
    LRESULT r = DefSubclassProc(h, m, w, l);
    if (m == WM_WINDOWPOSCHANGING) { auto run = [&] { b->Translate((WINDOWPOS*)l); }; Safely(run); }
    if (m == WM_WINDOWPOSCHANGED && !b->shaping) { auto run = [b] { if (b->extra) b->Stretch(); b->Cut(); }; Safely(run); } return r;
  }

  bool Build() {
    if (!Parts()) return false; auto v = VisualOf(frameUi.p); auto o = v.as<ICompositionObject>(); if (!o || FAILED(o->get_Compositor(c.put()))) return false;
    double h = 0; frame->get_ActualHeight(&h); if (h < 30) return false; if (!sized) plain = h < 40 ? 16 : 24;
    if (!window) window = Mine(); if (window) { BOOL on = TRUE; DwmSetWindowAttribute(window, 17, &on, 4); } // lets glass show what is behind the window
    dpi = window ? GetDpiForWindow(window) / 96.f : 1; Proportions();

    c->CreatePropertySet(wave.put()); waveObject = wave.as<ICompositionObject>(); const wchar_t* names[] = {L"Cursor", L"Lag", L"Amount", L"Reach", L"More", L"Room"}; float values[] = {-1000, 0, 0, 2.6f * (size + gap), more, room};
    for (int i = 0; i < 6; i++) { Str n(names[i]); wave->InsertScalar(n, values[i]); }
    c->CreateContainerVisual(layer.put()); as<IVisual2>(layer.p)->put_RelativeSizeAdjustment({1, 1}); Ref<IVisualCollection> kids; layer->get_Children(kids.put());
    for (auto k : {&left, &right, &apps}) { *k = Capsule(); k->calm = calm; if (!k->Make(c.p, high, look, 1 / dpi)) return false; Follow(*k); kids->InsertAtTop(k->visual.p); }
    if (FAILED(Hand()->SetElementChildVisual(host.p, layer.as<IVisual>().p))) return false;
    int at = GetPrivateProfileIntW(L"look", L"cursor", -1, iniPath); if (at >= 0) { Set(L"Cursor", (float)at); Set(L"Amount", 1); } // for tests: a wave without a mouse
    built = true; if (window) { SetWindowSubclass(window, Heard, 1, (DWORD_PTR)this); SetTimer(window, Tick, 300, nullptr); } Seat(); Room((int)ceilf(over * dpi));
    Log(L"glass is on, height %.0f, icons %.0f, scale %.2f, parts %d%d", high, size, dpi, look.widgets, look.tray); return true;
  }

  // ---- sharp icons. Windows draws them for its own size, so a larger one would look soft. PillDock keeps larger pictures ready; one of
  // those lies over the icon whenever it is larger. The icon underneath stays the one from Windows.

  static void AppOf(IUIElement* b, wchar_t* app) {
    static thread_local Ref<IAutomationPropertiesStatics> names; if (!names) names = Statics<IAutomationPropertiesStatics>(L"Windows.UI.Xaml.Automation.AutomationProperties");
    Str id; app[0] = 0; if (names) names->GetAutomationId(as<IDependencyObject>(b).p, id.put()); wcsncpy(app, id.c(), 299); app[299] = 0;
  }
  void Sharpen(Item& t) {
    if ((!look.magnify && base < 1.05f) || t.sharp || !t.icon || !t.grow || !hub || wcsncmp(t.app, L"Appid: ", 7) || !t.icon.as<IImage>()) return;
    const wchar_t* app = t.app + 7; int px = (int)ceilf(size * (1 + more) * dpi / 8) * 8; UINT64 h = 14695981039346656037ull; for (auto p = app; *p; p++) h = (h ^ *p) * 1099511628211ull;
    wchar_t path[MAX_PATH]; wcscpy(path, iniPath); if (auto cut = wcsrchr(path, L'\\')) *cut = 0; if (wcslen(path) > MAX_PATH - 50) return; swprintf(path + wcslen(path), 48, L"\\icons\\%016llx-%d.png", h, px);
    if (GetFileAttributesW(path) == INVALID_FILE_ATTRIBUTES) { if (!t.asked) if (ATOM name = GlobalAddAtomW(app)) { t.asked = true; if (!PostMessageW(hub, iconAsked, name, px)) GlobalDeleteAtom(name); } return; }
    auto make = Statics<ILoadedImageSurfaceStatics>(L"Windows.UI.Xaml.Media.LoadedImageSurface"); static const GUID stream = {0x905a0fe1,0xbc53,0x11df,{0x8c,0x49,0x00,0x1e,0x4f,0xc6,0x86,0xda}};
    Ref<IInspectable> file; if (!make || FAILED(CreateRandomAccessStreamOnFile(path, 0, stream, (void**)file.put()))) return;
    Ref<ILoadedImageSurface> pic; if (FAILED(make->StartLoadFromStream((IRandomAccessStream*)file.p, pic.put())) || !pic) return;
    Ref<ICompositionSurfaceBrush> brush; c->CreateSurfaceBrushWithSurface(pic.as<ICompositionSurface>().p, brush.put()); if (!brush) return; brush->put_Stretch(1);
    c->CreateSpriteVisual(t.sharp.put()); auto v = t.sharp.as<IVisual>(); t.sharp.as<IVisual2>()->put_RelativeSizeAdjustment({1, 1}); t.sharp->put_Brush(brush.as<ICompositionBrush>().p);
    if (base < 1.05f) { wchar_t s[700], f[800]; v->put_Opacity(0); Swell(s, 700, Middle); swprintf(f, 800, L"Clamp(%s * 6, 0, 1)", s); Bind(c.p, v.p, L"Opacity", f, {{L"b", t.move.as<ICompositionObject>().p, 0}, {L"w", waveObject.p, 0}}); }
    Hand()->SetElementChildVisual(t.icon.p, v.p);
  }
  void SharpenAll() { if (built) for (int i = 0; i < count; i++) Sharpen(items[i]); }

  // ---- buttons

  static constexpr const wchar_t* Middle = L"(b.Offset.X + b.Size.X / 2)";
  static void Shift(IUIElement* e, Vector3 by) { // a lasting little move
    static thread_local Ref<IElementCompositionPreviewStatics2> two; if (!two) two = Statics<IElementCompositionPreviewStatics2>(L"Windows.UI.Xaml.Hosting.ElementCompositionPreview"); if (!two || !e) return;
    two->SetIsTranslationEnabled(e, 1); auto o = VisualOf(e).as<ICompositionObject>(); if (!o) return; Str p(L"Translation"); o->StopAnimation(p); Ref<ICompositionPropertySet> s; o->get_Properties(s.put()); if (s) s->InsertVector3(p, by);
  }
  // Windows cuts each app button off at its own edges. An enlarged icon needs more than that; only the lower edge stays, where new icons rise from.
  static void Open(Item& t) {
    if (!t.move) return; Ref<ICompositionClip> k; t.move->get_Clip(k.put()); auto i = k.as<IInsetClip>(); if (!i || i.p == t.open.p) return;
    t.open = i; i->get_LeftInset(&t.edges[0]); i->get_TopInset(&t.edges[1]); i->get_RightInset(&t.edges[2]); i->put_LeftInset(-200); i->put_TopInset(-200); i->put_RightInset(-200);
  }
  Item* Known(IUIElement* b) { for (int i = 0; i < count; i++) if (items[i].button.p == b) return &items[i]; return nullptr; }
  void Still(Item& t) { // puts one button back
    if (t.move) Shift(t.button.p, {0, 0, 0}); if (t.mark) Shift(t.mark.p, {0, 0, 0});
    if (t.grow) if (auto o = t.grow.as<ICompositionObject>()) { Str p(L"TransformMatrix"); o->StopAnimation(p); t.grow->put_TransformMatrix({{1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1}}); }
    if (t.back) if (auto b = t.back.as<IBorder>()) b->put_CornerRadius(t.backWas); if (t.start && t.button) t.button->put_IsHitTestVisible(1);
    if (t.panel) { t.panel->put_MinWidth(t.least); t.panel->put_MaxWidth(t.most); }
    if (t.wider) if (auto k = t.back.as<IFrameworkElement>()) k->put_Margin(t.backMargin);
    if (t.sharp && t.icon) Hand()->SetElementChildVisual(t.icon.p, nullptr);
    if (t.open) { t.open->put_LeftInset(t.edges[0]); t.open->put_TopInset(t.edges[1]); t.open->put_RightInset(t.edges[2]); }
  }
  void Widen(Item& t, double to) { if (auto f = t.button.as<IFrameworkElement>()) { double w = 0; f->get_Width(&w); if (isnan(to) ? !isnan(w) : isnan(w) || fabs(w - to) > .4) f->put_Width(to); } }
  void Join(IUIElement* b) {
    if (count >= 80) return; Item t; t.button = Ref<IUIElement>(b); auto d = as<IDependencyObject>(b); if (auto f = as<IFrameworkElement>(b)) f->get_Width(&t.widthWas);
    if (auto back = Find(d.p, L"BackgroundElement", 4)) { t.back = back.as<IUIElement>(); if (auto border = back.as<IBorder>()) { border->get_CornerRadius(&t.backWas); double r = high * .28; border->put_CornerRadius({r, r, r, r}); } }
    // With our Start, the button itself lets clicks through to the taskbar behind it, where Tap picks them up.
    AppOf(b, t.app); if (look.start && !wcscmp(t.app, L"StartButton")) { t.start = true; b->put_IsHitTestVisible(0); }
    // The highlight behind an icon follows its size. In Start and its like the part around it has to follow as well; app buttons have the icon in a fixed place.
    if (auto in = Find(d.p, L"ExperienceToggleButtonRootPanel", 2)) { t.panel = in.as<IFrameworkElement>(); t.panel->get_MinWidth(&t.least); t.panel->get_MaxWidth(&t.most); t.panel->put_MinWidth(0); t.panel->put_MaxWidth(size + gap); t.panel->put_MinWidth(size + gap); }
    else if (auto list = Find(d.p, L"IconPanel", 2)) {
      double w = 0; list.as<IFrameworkElement>()->get_ActualWidth(&w); t.words = w >= 70; // a name beside the icon
      if (auto k = t.back.as<IFrameworkElement>(); k && !t.words && w > 20) { k->get_Margin(&t.backMargin); t.wider = true; auto m = t.backMargin; double wider = (size + gap * .5 - w) / 2; m.Left -= wider; m.Right -= wider; k->put_Margin(m); }
    }
    t.icon = Find(d.p, L"Icon", 4).as<IUIElement>(); t.mark = Find(d.p, L"RunningIndicator", 4).as<IUIElement>(); if (t.mark) Shift(t.mark.p, {0, 2.5f - (high - size) / 4, 0}); // midway between the icon and the lower rim
    static thread_local Ref<IElementCompositionPreviewStatics2> two; if (!two) two = Statics<IElementCompositionPreviewStatics2>(L"Windows.UI.Xaml.Hosting.ElementCompositionPreview");
    wchar_t f[1400], s[700]; t.move = VisualOf(b); auto self = t.move.as<ICompositionObject>(); if (!two || !self) return;
    two->SetIsTranslationEnabled(b, 1); Push(s, 700, Middle); swprintf(f, 1400, L"Vector3(%s, 0, 0)", s); Bind(c.p, t.move.p, L"Translation", f, {{L"b", self.p, 0}, {L"w", waveObject.p, 0}});
    if (t.icon) { // grows from its lower edge, like in our dock
      // Through its matrix, because Windows animates the scale of an icon itself on every click and leaves it at 1. Both then count together.
      t.grow = VisualOf(t.icon.p); Swell(s, 700, Middle); wchar_t m[4000], k[900]; swprintf(k, 900, L"(k * (1 + w.More * %s))", s);
      swprintf(m, 4000, L"Matrix4x4(%s, 0, 0, 0, 0, %s, 0, 0, 0, 0, 1, 0, half * (1 - %s), half * (1 - %s) - up * w.More * %s, 0, 1)", k, k, k, k, s);
      Bind(c.p, t.grow.p, L"TransformMatrix", m, {{L"b", self.p, 0}, {L"w", waveObject.p, 0}, {L"k", nullptr, base}, {L"half", nullptr, plain / 2}, {L"up", nullptr, size / 2}});
    }
    items[count++] = t; Sharpen(items[count - 1]);
  }

  LONGLONG spent = 0; int times = 0; static LONGLONG Now() { LARGE_INTEGER t; QueryPerformanceCounter(&t); return t.QuadPart; }
  void Arrange() {
    if (busy || !wanted || broken) return; busy = true; LONGLONG began = Now();
    if (!built && !Build()) { busy = false; return; }
    Hidden(fill, true); Hidden(line, true); Hidden(edge, true); Seat();
    double fw = 0; frame->get_ActualWidth(&fw); auto from = Corner(frameUi.p); float a = 1e9f, b = -1e9f, wa = 0, wb = 0; bool widgets = false; Ref<IUIElement> first, last;
    for (int i = 0; i < count; i++) items[i].seen = false;
    int n = Count(repeater.p), mine = 0; bool words = false; // words: buttons with names on them keep their own widths
    for (int i = 0; i < n; i++) {
      auto e = Child(repeater.p, i).as<IUIElement>(); Rect r{}; if (!e || !Box(e.p, from, r) || r.X < -1 || r.X > fw) continue;
      if (Named(as<IDependencyObject>(e.p).p, L"AugmentedEntryPointButton")) {
        auto in = Find(as<IDependencyObject>(e.p).p, L"BackgroundElement", 3).as<IUIElement>(); Rect k{}; if (!look.widgets) { weather = e; Gone(e.p, true); } else if (in && Box(in.p, from, k)) { widgets = true; wa = k.X; wb = k.X + k.Width; } continue;
      }
      if (r.X < a) { a = r.X; first = e; } if (r.X + r.Width > b) { b = r.X + r.Width; last = e; }
      // Windows uses a button again for another app, so its name is checked too.
      auto t = Known(e.p); if (t) { wchar_t now[300]; AppOf(e.p, now); if (wcscmp(now, t->app)) { double w = t->widthWas; Still(*t); *t = items[--count]; items[count] = Item(); Join(e.p); t = Known(e.p); if (t) t->widthWas = w; } }
      else { Join(e.p); t = Known(e.p); } if (t) { t->seen = true; mine++; Open(*t); words |= t->words; }
    }
    for (int i = 0; i < count;) if (!items[i].seen) { Still(items[i]); Widen(items[i], items[i].widthWas); items[i] = items[--count]; items[count] = Item(); } else i++;
    float each = Pitch(mine, fw); if (!words) for (int i = 0; i < count; i++) Widen(items[i], each); if (each != pitch) { pitch = each; Set(L"Reach", 2.6f * pitch); }
    if (b > a) { Hold(first.p, last.p); apps.Rest(a - pad, b - a + 2 * pad); } else apps.Hide();
    if (widgets) left.Rest(wa - 4, wb - wa + 8); else left.Hide();
    if (tray && !look.tray) { Gone(tray.p, true); right.Hide(); }
    else if (tray) {
      if (auto t = tray.as<IFrameworkElement>()) { if (!trayMoved) { t->get_Margin(&trayWas); trayMoved = true; } double h = 0; t->get_ActualHeight(&h); auto m = trayWas; m.Right += 12; m.Bottom += look.below + (high - h) / 2; Thickness is{}; t->get_Margin(&is); if (is.Right != m.Right || fabs(is.Bottom - m.Bottom) > .1) t->put_Margin(m); }
      Rect r{}; if (Box(tray.p, from, r)) right.Rest(r.X - 6, r.Width + 8); else right.Hide();
    }
    Cut(); busy = false; spent += Now() - began; times++;
  }

  void Set(const wchar_t* n, float v) { Str s(n); wave->InsertScalar(s, v); }
  void Move(IPointerRoutedEventArgs* e) {
    if (!built || !wanted) return; Ref<IPointerPoint> p; if (FAILED(e->GetCurrentPoint(frameUi.p, p.put())) || !p) return; Point at{}; p->get_Position(&at);
    float lo = apps.left, hi = apps.left + apps.width; bool in = apps.shown && at.X >= lo && at.X <= hi && at.Y >= 0; if (!in) { Leave(); return; }
    if (!inside) {
      // Coming back while the last wave is still settling: glide over from there instead of jumping.
      inside = true; if (window) SetTimer(window, Tick, 300, nullptr); float lag = GetTickCount64() - gone < 300 ? last - at.X : 0; Set(L"Lag", lag); if (lag) Glide(c.p, wave.p, L"Lag", 0, 220); Glide(c.p, wave.p, L"Amount", 1, 280); Cut();
    }
    Set(L"Cursor", last = at.X);
  }
  // Going from one button to the next also counts as leaving a button, so what matters is where the pointer is now.
  void Out(IPointerRoutedEventArgs* e) {
    if (!inside) return; Ref<IPointerPoint> p; Point at{}; double h = 0; frame->get_ActualHeight(&h); if (SUCCEEDED(e->GetCurrentPoint(frameUi.p, p.put())) && p && SUCCEEDED(p->get_Position(&at)) && at.X > apps.left && at.X < apps.left + apps.width && at.Y > 0 && at.Y < h - .5) return; Leave();
  }
  void Tap(ITappedRoutedEventArgs* e) {
    if (!built || !look.start || !wanted) return; Point at{}; e->GetPosition(frameUi.p, &at); auto from = Corner(frameUi.p);
    for (int i = 0; i < count; i++) { Rect r{}; if (items[i].start && Box(items[i].button.p, from, r) && at.X >= r.X && at.X <= r.X + r.Width) { e->put_Handled(1); AllowSetForegroundWindow(hubOwner); PostMessageW(hub, startAsked, 0, 0); return; } }
  }
  void Leave() { if (!inside) return; inside = false; gone = GetTickCount64(); Glide(c.p, wave.p, L"Amount", 0, 260); }

  // Takes our look off. Unless another look follows at once, everything goes back to how Windows made it.
  void Undress(bool another = false) {
    if (!built) return; built = false; { LARGE_INTEGER f; QueryPerformanceFrequency(&f); if (!another) Log(L"glass is off; layout looked at %d times, %.1f ms in all", times, spent * 1000.0 / f.QuadPart); times = 0; spent = 0; }
    for (int i = 0; i < count; i++) { Still(items[i]); Widen(items[i], items[i].widthWas); items[i] = Item(); } count = 0; inside = false; pitch = 0;
    if (host) Hand()->SetElementChildVisual(host.p, nullptr); if (window) { KillTimer(window, Tick); }
    if (!another) {
      Hidden(fill, false); Hidden(line, false); Hidden(edge, false); if (window) { Unseat(); RemoveWindowSubclass(window, Heard, 1); } Uncut();
      Gone(tray.p, false); Gone(weather.p, false); weather.clear(); if (trayMoved) { if (auto t = tray.as<IFrameworkElement>()) t->put_Margin(trayWas); trayMoved = false; }
    }
    firstOne.clear(); lastOne.clear(); apps = Capsule(); left = Capsule(); right = Capsule(); layer.clear(); wave.clear(); waveObject.clear();
  }
  // Another look. Both steps happen in one go, so nothing flickers while a slider is being dragged.
  void Wear(const Look& l, bool again) {
    if (built && l == look && !again) { Arrange(); return; }
    if (built && (l.tray != look.tray || l.widgets != look.widgets)) Undress(); calm = built; Undress(true); look = l; Arrange(); calm = false;
  }
  void Watch() {
    auto l = [this](IInspectable*) { Arrange(); }; auto h = new OnAny<decltype(l)>(l); frame->add_LayoutUpdated((IInspectable*)(IUnknown*)h, &onLayout); h->Release();
    auto m = [this](IPointerRoutedEventArgs* e) { Move(e); }; auto hm = new OnPointer<decltype(m)>(m); frameUi->add_PointerMoved(hm, &onMove); hm->Release();
    auto x = [this](IPointerRoutedEventArgs* e) { if (built) Out(e); }; auto hx = new OnPointer<decltype(x)>(x); frameUi->add_PointerExited(hx, &onExit); hx->Release();
    auto t = [this](ITappedRoutedEventArgs* e) { Tap(e); }; auto ht = new OnTap<decltype(t)>(t); frameUi->add_Tapped(ht, &onTap); ht->Release();
  }
};

// ---- finding taskbars

static Bar* bars = nullptr; static SRWLOCK lock = SRWLOCK_INIT; static Ref<IXamlDiagnostics>* eyes = nullptr; static IVisualTreeService3* service = nullptr; static volatile LONG found = 0;

static void Meet(IInspectable* o) {
  auto f = as<IFrameworkElement>(o); if (!f) return; for (Bar* b = bars; b; b = b->next) if (b->frame.p == f.p) return;
  auto b = new Bar; b->window = Mine(); b->frame = f; b->frameUi = f.as<IUIElement>(); f.as<IDependencyObject>()->get_Dispatcher(b->thread.put());
  AcquireSRWLockExclusive(&lock); b->next = bars; bars = b; ReleaseSRWLockExclusive(&lock); InterlockedIncrement(&found); b->look = asked; b->Watch(); Log(L"taskbar found, dispatcher %d", b->thread ? 1 : 0);
  if (b->thread) Run(b->thread.p, [b] { b->Arrange(); });
}
struct Eye final : Object<IVisualTreeServiceCallback2> {
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == IID_IUnknown || i == __uuidof(IVisualTreeServiceCallback) || i == __uuidof(IVisualTreeServiceCallback2)) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE OnVisualTreeChange(ParentChildRelation, VisualElement e, VisualMutationType m) override {
    if (m == Add && e.Name && !wcscmp(e.Name, L"TaskbarFrame")) { auto run = [&] { Ref<IInspectable> o; if (SUCCEEDED((*eyes)->GetIInspectableFromHandle(e.Handle, o.put()))) Meet(o.p); }; Safely(run); }
    return S_OK;
  }
  HRESULT STDMETHODCALLTYPE OnElementStateChanged(InstanceHandle, VisualElementState, LPCWSTR) override { return S_OK; }
};

// Windows reports every change in the layout while somebody is looking, so we only look until the taskbar is found.
static void Search(int seconds) {
  auto eye = new Eye; LONG before = found; HRESULT hr = service->AdviseVisualTreeChange(eye); for (int i = 0; i < seconds * 10 && found == before; i++) Sleep(100);
  Sleep(300); service->UnadviseVisualTreeChange(eye); Log(L"search %08lx, %ld found", hr, found); eye->Release();
}

static int Number(const wchar_t* k, int d) { return GetPrivateProfileIntW(L"look", k, d, iniPath); }
static DWORD Read(Look& l) {
  l.magnify = Number(L"magnify", 0); l.border = Number(L"border", 1); l.solid = Number(L"solid", 0); l.dark = Number(L"dark", 1); l.clear = (float)Number(L"clear", 85); l.blur = (float)Number(L"blur", 30); l.shadow = (float)Number(L"shadow", 60); l.round = (float)Number(L"round", 100);
  l.tray = Number(L"tray", 0); l.widgets = Number(L"widgets", 0); l.start = Number(L"start", 0); l.high = (float)Number(L"high", 48); l.icon = (float)Number(L"icon", 24); l.wide = (float)Number(L"wide", 0); l.below = (float)Number(L"below", 0); hub = (HWND)(INT_PTR)Number(L"hub", 0); hubOwner = (DWORD)Number(L"host", 0); startAsked = RegisterWindowMessageW(L"PillDock.Start"); iconAsked = RegisterWindowMessageW(L"PillDock.Icon"); iconReady = RegisterWindowMessageW(L"PillDock.IconReady");
  return (DWORD)Number(L"host", 0);
}
// Does something on the thread of every taskbar that still exists, and waits until it is done.
template <class F> static void Everywhere(F f) {
  AcquireSRWLockShared(&lock); Bar* first = bars; ReleaseSRWLockShared(&lock);
  for (Bar* b = first; b; b = b->next) if (b->Alive()) {
    HANDLE done = CreateEventW(nullptr, TRUE, FALSE, nullptr), copy; DuplicateHandle(GetCurrentProcess(), done, GetCurrentProcess(), &copy, 0, FALSE, DUPLICATE_SAME_ACCESS);
    if (Run(b->thread.p, [b, f, copy] { f(b); SetEvent(copy); CloseHandle(copy); })) WaitForSingleObject(done, 3000); else CloseHandle(copy);
    CloseHandle(done);
  }
}
static bool Missing() { int have = 0, all = 0; AcquireSRWLockShared(&lock); for (Bar* b = bars; b; b = b->next) if (b->Alive()) have++; ReleaseSRWLockShared(&lock); EachWindow([&](HWND, DWORD) { all++; }); return have < all; }

// Waits for PillDock: when a setting changes, when it wants the look gone, and when it has ended for any reason.
static DWORD WINAPI Keep(void*) {
  CoInitializeEx(nullptr, COINIT_MULTITHREADED); wchar_t id[40], n[90]; GetPrivateProfileStringW(L"look", L"id", L"test", id, 40, iniPath); swprintf(n, 90, L"Local\\PillDock.Taskbar.%s.%lu", id, GetCurrentProcessId());
  HANDLE changed = CreateEventW(nullptr, FALSE, FALSE, n), app = nullptr; fault = CreateEventW(nullptr, FALSE, FALSE, nullptr); bool first = true;
  for (;;) {
    Look l; DWORD pid = Read(l); if (app) CloseHandle(app); app = pid ? OpenProcess(SYNCHRONIZE, FALSE, pid) : nullptr; bool now = app != nullptr, again = Number(L"again", 0); wanted = now;
    if (!now) Everywhere([](Bar* b) { b->Undress(); });
    else { asked = l; if (first || Missing()) Search(first ? 60 : 4); first = false; Everywhere([l, again](Bar* b) { b->Wear(l, again); }); }
    HANDLE all[3] = {changed, fault, app}; DWORD why = WaitForMultipleObjects(app ? 3 : 2, all, FALSE, INFINITE) - WAIT_OBJECT_0;
    if (why == 0) continue;
    wanted = false; Everywhere([](Bar* b) { b->Undress(); });
    if (why == 1) return 0; // our own mistake: everything is put back, and we stay out until Explorer starts again
    Log(L"PillDock is gone, taskbar put back"); CloseHandle(app); app = nullptr; WaitForSingleObject(changed, INFINITE);
  }
}

struct Site final : Object<IObjectWithSite> {
  Ref<IUnknown> site;
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == IID_IUnknown || i == IID_IObjectWithSite) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE GetSite(REFIID i, void** o) override { return site ? site->QueryInterface(i, o) : E_FAIL; }
  HRESULT STDMETHODCALLTYPE SetSite(IUnknown* s) override {
    site = Ref<IUnknown>(s); if (!s || eyes) return S_OK; // one of us is enough
    IXamlDiagnostics* d = nullptr; s->QueryInterface(__uuidof(IXamlDiagnostics), (void**)&d); if (!d) return E_FAIL; s->QueryInterface(__uuidof(IVisualTreeService3), (void**)&service); if (!service) return E_FAIL;
    BSTR b = nullptr; d->GetInitializationData(&b); if (b) { wcsncpy(iniPath, b, MAX_PATH - 1); wcsncpy(logPath, b, MAX_PATH - 5); if (auto dot = wcsrchr(logPath, L'.')) wcscpy(dot, L".log"); DeleteFileW(logPath); } SysFreeString(b);
    eyes = new Ref<IXamlDiagnostics>(d); d->Release(); HMODULE me; GetModuleHandleExW(GET_MODULE_HANDLE_EX_FLAG_PIN | GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS, (LPCWSTR)&Keep, &me);
    CloseHandle(CreateThread(nullptr, 0, Keep, nullptr, 0, nullptr)); return S_OK;
  }
};
struct Factory final : Object<IClassFactory> {
  HRESULT STDMETHODCALLTYPE QueryInterface(REFIID i, void** o) override { if (i == IID_IUnknown || i == IID_IClassFactory) { *o = this; AddRef(); return S_OK; } *o = nullptr; return E_NOINTERFACE; }
  HRESULT STDMETHODCALLTYPE CreateInstance(IUnknown* u, REFIID i, void** o) override { if (u) return CLASS_E_NOAGGREGATION; auto s = new Site; HRESULT hr = s->QueryInterface(i, o); s->Release(); return hr; }
  HRESULT STDMETHODCALLTYPE LockServer(BOOL) override { return S_OK; }
};
extern "C" __declspec(dllexport) HRESULT STDAPICALLTYPE DllGetClassObject(REFCLSID c, REFIID i, void** o) { if (c != CLSID_Bar) return CLASS_E_CLASSNOTAVAILABLE; auto f = new Factory; HRESULT hr = f->QueryInterface(i, o); f->Release(); return hr; }
extern "C" __declspec(dllexport) HRESULT STDAPICALLTYPE DllCanUnloadNow() { return S_FALSE; }
