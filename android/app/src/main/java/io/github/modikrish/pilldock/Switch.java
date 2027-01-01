package io.github.modikrish.pilldock;

import android.animation.ValueAnimator;
import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.widget.CompoundButton;

/** A switch as in PillDock's settings. */
final class Switch extends CompoundButton {
    private final Scene scene; private final float dp; private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); private float at; private ValueAnimator moving;
    Switch(Context c, Scene scene, boolean on) { super(c); this.scene = scene; dp = getResources().getDisplayMetrics().density; setBackground(null); setButtonDrawable(null); setChecked(on); at = on ? 1 : 0; if (moving != null) moving.cancel(); }
    @Override public void setChecked(boolean on) { super.setChecked(on); if (scene == null) return; if (moving != null) moving.cancel(); moving = ValueAnimator.ofFloat(at, on ? 1 : 0); moving.setDuration(170); moving.addUpdateListener(a -> { at = (float) a.getAnimatedValue(); invalidate(); }); moving.start(); }
    @Override protected void onMeasure(int w, int h) { setMeasuredDimension(Math.round(48 * dp), Math.round(28 * dp)); }
    @Override protected void onDraw(Canvas c) {
        float w = getWidth(), h = getHeight(), r = h / 2; p.setColor(scene.track); c.drawRoundRect(0, 0, w, h, r, r, p); p.setColor(scene.accent); p.setAlpha(Math.round(255 * at)); c.drawRoundRect(0, 0, w, h, r, r, p); p.setColor(0xFFFFFFFF); p.setShadowLayer(2 * dp, 0, dp, 0x40000000); c.drawCircle(r + (w - h) * at, r, 10.5f * dp, p); p.clearShadowLayer();
    }
}
