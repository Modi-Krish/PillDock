package io.github.modikrish.pilldock;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Paint;
import android.os.SystemClock;
import android.view.View;

/** How far a file is, as the ring in the status pill shows it on the PC. Without a number it goes round. */
final class Ring extends View {
    private final Scene scene; private final float dp; private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); private int percent = -1;
    Ring(Context c, Scene scene) { super(c); this.scene = scene; dp = getResources().getDisplayMetrics().density; p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(2.5f * dp); p.setStrokeCap(Paint.Cap.ROUND); }
    void show(int percent) { this.percent = percent; invalidate(); }
    @Override protected void onDraw(Canvas c) {
        float in = 2 * dp, w = getWidth() - in, h = getHeight() - in; p.setColor(scene.track); c.drawOval(in, in, w, h, p); p.setColor(scene.accent);
        if (percent >= 0) c.drawArc(in, in, w, h, -90, Math.max(4, percent * 3.6f), false, p); else { c.drawArc(in, in, w, h, SystemClock.uptimeMillis() / 3 % 360, 80, false, p); if (isShown()) postInvalidateOnAnimation(); }
    }
}
