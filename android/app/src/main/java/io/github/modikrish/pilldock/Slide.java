package io.github.modikrish.pilldock;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.view.MotionEvent;
import android.widget.SeekBar;

/** The thick slider of PillDock's quick settings. Underneath it is an ordinary one, so screen readers know what to do with it. */
final class Slide extends SeekBar {
    private final Scene scene; private final float dp; private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    Slide(Context c, Scene scene) { super(c); this.scene = scene; dp = getResources().getDisplayMetrics().density; setThumb(null); setProgressDrawable(null); setBackground(null); setSplitTrack(false); int side = Math.round(13 * dp); setPadding(side, 0, side, 0); setMax(100); }
    @Override protected synchronized void onMeasure(int w, int h) { setMeasuredDimension(getDefaultSize(0, w), Math.round(44 * dp)); }
    @Override protected synchronized void onDraw(Canvas c) {
        float r = 13 * dp, y = getHeight() / 2f, w = getWidth(), x = r + (w - 2 * r) * getProgress() / getMax(); p.setColor(scene.track); c.drawRoundRect(0, y - r, w, y + r, r, r, p);
        p.setColor(scene.accent); p.setAlpha(isEnabled() ? 255 : 90); c.drawRoundRect(0, y - r, x + r, y + r, r, r, p); p.setAlpha(255); p.setColor(Color.WHITE); p.setShadowLayer(2 * dp, 0, dp, 0x50000000); c.drawCircle(x, y, 10 * dp, p); p.clearShadowLayer();
    }
    @Override public boolean onTouchEvent(MotionEvent e) { if (e.getActionMasked() == MotionEvent.ACTION_DOWN && getParent() != null) getParent().requestDisallowInterceptTouchEvent(true); boolean b = super.onTouchEvent(e); invalidate(); return b; }
}
