// PillDock's liquid glass, drawn by the Windows compositor. From bottom to top: a soft shadow, the live picture behind the
// taskbar bent at the rim, the same picture undistorted in the middle, a tint, then light and border.
// Everything follows the size of "root", so it can grow and move on the GPU alone.
#pragma once
#include <initializer_list>
#include "effects.h"
using namespace abi;

struct Look { bool dark = true, border = true, solid = false, magnify = false, tray = false, widgets = false, start = false; float clear = 85, blur = 30, shadow = 60, round = 100, high = 48, icon = 24, wide = 0, below = 0; bool operator==(const Look&) const = default; };

template <class T> struct List : IInspectable { // IVector
  virtual HRESULT STDMETHODCALLTYPE GetAt(UINT32, T**) = 0; virtual HRESULT STDMETHODCALLTYPE get_Size(UINT32*) = 0; virtual HRESULT STDMETHODCALLTYPE GetView(IInspectable**) = 0;
  virtual HRESULT STDMETHODCALLTYPE IndexOf(T*, UINT32*, boolean*) = 0; virtual HRESULT STDMETHODCALLTYPE SetAt(UINT32, T*) = 0; virtual HRESULT STDMETHODCALLTYPE InsertAt(UINT32, T*) = 0;
  virtual HRESULT STDMETHODCALLTYPE RemoveAt(UINT32) = 0; virtual HRESULT STDMETHODCALLTYPE Append(T*) = 0; virtual HRESULT STDMETHODCALLTYPE RemoveAtEnd() = 0; virtual HRESULT STDMETHODCALLTYPE Clear() = 0;
};
struct Stops : List<ICompositionColorGradientStop> { static constexpr GUID iid = {0xbf2e107e,0xf3db,0x56cd,{0x91,0xed,0xc1,0x12,0x94,0x06,0xd5,0x52}}; };
struct Arg { const wchar_t* name; ICompositionObject* object; float number; };

template <class T> void Bind(ICompositor* c, T* on, const wchar_t* property, const wchar_t* formula, std::initializer_list<Arg> args) {
  Ref<IExpressionAnimation> e; Str f(formula), p(property); if (FAILED(c->CreateExpressionAnimationWithExpression(f, e.put()))) return;
  auto a = e.template as<ICompositionAnimation>(); auto o = as<ICompositionObject>(on); if (!a || !o) return;
  for (auto& x : args) { Str n(x.name); if (x.object) a->SetReferenceParameter(n, x.object); else a->SetScalarParameter(n, x.number); }
  HRESULT hr = o->StartAnimation(p, a.p); if (FAILED(hr)) Log(L"formula %s %08lx %s", property, hr, formula);
}
inline Ref<ICompositionEasingFunction> Ease(ICompositor* c) { Ref<ICubicBezierEasingFunction> e; c->CreateCubicBezierEasingFunction({.2f, .8f}, {.2f, 1}, e.put()); return e.as<ICompositionEasingFunction>(); }
template <class T> void Glide(ICompositor* c, T* on, const wchar_t* property, float to, int ms) {
  Ref<IScalarKeyFrameAnimation> k; if (FAILED(c->CreateScalarKeyFrameAnimation(k.put()))) return; k->InsertKeyFrameWithEasingFunction(1, to, Ease(c).p);
  k.as<IKeyFrameAnimation>()->put_Duration(ms * 10000LL); Str p(property); if (auto o = as<ICompositionObject>(on)) o->StartAnimation(p, k.as<ICompositionAnimation>().p);
}

struct Capsule {
  Ref<ICompositor> c; Ref<IContainerVisual> root; Ref<IVisual> visual; Ref<ICompositionPropertySet> place; // place: where the glass rests
  Ref<ICompositionObject> self; float height = 0, blur = 0; Ref<ICompositionEffectBrush> behind; float round = 1; bool shown = false, calm = false; float left = 0, width = 0;

  Ref<IVisual> Full(IInspectable* v) { auto two = as<IVisual2>(v); if (two) two->put_RelativeSizeAdjustment({1, 1}); return as<IVisual>(v); }
  void Top(IContainerVisual* in, IVisual* v) { Ref<IVisualCollection> k; in->get_Children(k.put()); if (k) k->InsertAtTop(v); }
  Ref<ICompositionRoundedRectangleGeometry> Shape(float inset) {
    Ref<ICompositionRoundedRectangleGeometry> g; auto c5 = c.as<ICompositor5>(); if (!c5) return g; c5->CreateRoundedRectangleGeometry(g.put());
    float r = height / 2 * round - inset; if (r < 0) r = 0; g->put_Offset({inset, inset}); g->put_CornerRadius({r, r});
    Bind(c.p, g.p, L"Size", L"Vector2(Max(0, v.Size.X - i * 2), Max(0, v.Size.Y - i * 2))", {{L"v", self.p, 0}, {L"i", nullptr, inset}}); return g;
  }
  void Clip(IVisual* v, float inset) {
    auto c6 = c.as<ICompositor6>(); auto g = Shape(inset); Ref<ICompositionGeometricClip> k; if (!c6 || !g) return;
    c6->CreateGeometricClipWithGeometry(g.as<ICompositionGeometry>().p, k.put()); v->put_Clip(k.as<ICompositionClip>().p); v->put_BorderMode(1);
  }
  Ref<ICompositionBrush> Plain(Color k) { Ref<ICompositionColorBrush> b; c->CreateColorBrushWithColor(k, b.put()); return b.as<ICompositionBrush>(); }
  Ref<ICompositionBrush> Fall(std::initializer_list<Vector2> stops) { // white, from top to bottom
    Ref<ICompositionLinearGradientBrush> b; auto c4 = c.as<ICompositor4>(); c4->CreateLinearGradientBrush(b.put()); b->put_StartPoint({0, 0}); b->put_EndPoint({0, 1});
    Ref<ICompositionColorGradientStopCollection> k; b.as<ICompositionGradientBrush>()->get_ColorStops(k.put()); auto l = k.as<Stops>(); if (!l) return b.as<ICompositionBrush>();
    for (auto s : stops) { Ref<ICompositionColorGradientStop> g; float o = s.Y < 0 ? 0 : s.Y > 1 ? 1 : s.Y; c4->CreateColorGradientStopWithOffsetAndColor(s.X, {(BYTE)(255 * o), 255, 255, 255}, g.put()); l->Append(g.p); }
    return b.as<ICompositionBrush>();
  }
  void Draw(IShapeVisual* on, float inset, ICompositionBrush* fill, ICompositionBrush* line, float thick) {
    auto c5 = c.as<ICompositor5>(); Ref<ICompositionSpriteShape> s; c5->CreateSpriteShapeWithGeometry(Shape(inset).as<ICompositionGeometry>().p, s.put()); if (!s) return;
    if (fill) s->put_FillBrush(fill); if (line) { s->put_StrokeBrush(line); s->put_StrokeThickness(thick); }
    Ref<IInspectable> k; on->get_Shapes(k.put()); if (k) ((List<ICompositionShape>*)k.p)->Append(s.as<ICompositionShape>().p);
  }
  Ref<IShapeVisual> Paper() { Ref<IShapeVisual> s; c.as<ICompositor5>()->CreateShapeVisual(s.put()); Full(s.p); return s; }

  bool Make(ICompositor* with, float h, const Look& look, float px) {
    c = Ref<ICompositor>(with); height = h; round = fmaxf(.2f, look.round / 100); auto c2 = c.as<ICompositor2>(); auto cs = c.as<ICompositorWithVisualSurface>(); if (!c2 || !cs || !c.as<ICompositor4>() || !c.as<ICompositor5>() || !c.as<ICompositor6>()) return false;
    if (FAILED(c->CreateContainerVisual(root.put()))) return false; visual = root.as<IVisual>(); self = root.as<ICompositionObject>(); visual->put_Size({0, h}); c->CreatePropertySet(place.put()); { Str L(L"Left"), W(L"Width"); place->InsertScalar(L, 0); place->InsertScalar(W, 0); }

    // Shadow, on a plain shape in the colour of the glass: that shape is also what shows when Windows turns transparency off.
    Ref<ILayerVisual> layer; c2->CreateLayerVisual(layer.put()); auto lv = Full(layer.p); auto body = Paper();
    Draw(body.p, .5f, Plain(look.dark ? Color{255, 32, 35, 43} : Color{255, 236, 239, 245}).p, nullptr, 0); Top(layer.as<IContainerVisual>().p, body.as<IVisual>().p);
    if (look.shadow > 0) { Ref<IDropShadow> d; c2->CreateDropShadow(d.put()); d->put_BlurRadius(20); d->put_Offset({0, 5, 0}); d->put_Color({255, 0, 0, 0}); d->put_Opacity(.006f * look.shadow); if (auto p = d.as<IDropShadow2>()) p->put_SourcePolicy(1); if (auto l2 = layer.as<ILayerVisual2>()) l2->put_Shadow(d.as<ICompositionShadow>().p); }
    Top(root.p, lv.p);

    blur = look.blur * .3f; behind = GlassBrush(c.p, blur); auto& glass = behind;
    if (glass) {
      Ref<ISpriteVisual> back; c->CreateSpriteVisual(back.put()); auto bv = Full(back.p); back->put_Brush(glass.as<ICompositionBrush>().p);
      // Windows can't bend the backdrop itself, but it can bend a live copy of our picture of it.
      Ref<ICompositionVisualSurface> copy; cs->CreateVisualSurface(copy.put()); copy->put_SourceVisual(bv.p); Bind(c.p, copy.p, L"SourceSize", L"v.Size", {{L"v", self.p, 0}});
      const float rim[3][2] = {{0, -1}, {2.2f, 1.7f}, {4.4f, 1.3f}};
      for (auto& r : rim) {
        Ref<ICompositionSurfaceBrush> b; c->CreateSurfaceBrushWithSurface(copy.as<ICompositionSurface>().p, b.put()); b->put_Stretch(1);
        if (auto b2 = b.as<ICompositionSurfaceBrush2>()) { b2->put_CenterPoint({0, h / 2}); b2->put_Scale({1, r[1]}); }
        Ref<ISpriteVisual> ring; c->CreateSpriteVisual(ring.put()); auto rv = Full(ring.p); ring->put_Brush(b.as<ICompositionBrush>().p); Clip(rv.p, r[0]); Top(root.p, rv.p);
      }
      Ref<IContainerVisual> middle; c->CreateContainerVisual(middle.put()); auto mv = Full(middle.p); Clip(mv.p, 7); Top(middle.p, bv.p); Top(root.p, mv.p);
      // Windows can leave the copy empty until its source changes, so the glass settles into focus while it appears.
      Settle();
    }
    float solid = 1 - look.clear / 100; BYTE a = look.solid ? 242 : (BYTE)(255 * (look.dark ? .20f + .72f * solid : .08f + .84f * solid));
    Ref<ISpriteVisual> tint; c->CreateSpriteVisual(tint.put()); auto tv = Full(tint.p); tint->put_Brush(Plain(look.dark ? look.solid ? Color{a, 34, 36, 46} : Color{a, 16, 18, 24} : Color{a, 248, 250, 255}).p); Clip(tv.p, 0); Top(root.p, tv.p);

    float l = look.dark ? .55f : 1; auto shine = Paper();
    Draw(shine.p, 0, Fall({{0, .30f * l}, {.25f, .10f * l}, {.55f, 0}, {.82f, .02f}, {1, .15f * l}}).p, nullptr, 0);
    Draw(shine.p, 1.5f, nullptr, Plain({(BYTE)(52 * l), 255, 255, 255}).p, 2); Draw(shine.p, 3, nullptr, Plain({(BYTE)(26 * l), 255, 255, 255}).p, 3); Draw(shine.p, 5, nullptr, Plain({(BYTE)(13 * l), 255, 255, 255}).p, 4);
    if (look.border) {
      Draw(shine.p, px * .5f, nullptr, Plain({(BYTE)(look.dark ? 87 : 31), 0, 0, 0}).p, px);
      Draw(shine.p, px * 1.5f, nullptr, Fall({{0, .80f}, {.30f, .42f}, {.55f, .20f}, {.75f, .26f}, {1, .58f}}).p, px * 1.1f);
    }
    Top(root.p, shine.as<IVisual>().p); visual->put_Opacity(0); return true;
  }

  void Settle() {
    Ref<ICompositionPropertySet> p; if (!behind) return; behind.as<ICompositionObject>()->get_Properties(p.put()); Str n(L"Blur.BlurAmount"); Ref<IScalarKeyFrameAnimation> k; c->CreateScalarKeyFrameAnimation(k.put());
    k->InsertKeyFrame(0, blur + 1); k->InsertKeyFrame(1, blur); k.as<IKeyFrameAnimation>()->put_Duration(5000000); HRESULT hr = p.as<ICompositionObject>()->StartAnimation(n, k.as<ICompositionAnimation>().p); if (FAILED(hr)) Log(L"settle %08lx", hr);
  }
  // Where the glass rests. The first time it appears there at once, later it glides.
  void Rest(float x, float w) {
    if (shown && fabsf(x - left) < .5f && fabsf(w - width) < .5f) return; int ms = shown ? 260 : 0; left = x; width = w;
    Str L(L"Left"), W(L"Width"); if (!ms) { place->InsertScalar(L, x); place->InsertScalar(W, w); } else { Glide(c.p, place.p, L"Left", x, ms); Glide(c.p, place.p, L"Width", w, ms); }
    if (!shown) { shown = true; if (calm) visual->put_Opacity(1); else Glide(c.p, visual.p, L"Opacity", 1, 300); }
  }
  void Hide() { if (!shown) return; shown = false; Glide(c.p, visual.p, L"Opacity", 0, 200); }
};
