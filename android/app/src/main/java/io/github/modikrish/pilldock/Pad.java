package io.github.modikrish.pilldock;

import android.annotation.SuppressLint;
import android.content.Context;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;

/**
 * The touchpad. One finger moves, two scroll. A tap clicks, a tap with two fingers is a right click. Tapping and then, at once, touching again and moving
 * holds the button down.
 */
final class Pad extends View {
    interface Out { void move(int x, int y); void wheel(int x, int y); void button(String which, boolean down); }
    private static final int TAP = 220, AGAIN = 260, STEP = 40;
    private final Out out; private final float dp; private final int slop;
    private float x, y, restX, restY, rollX, rollY, way; private long down, lifted, last; private int most; private boolean moved, maybe, dragging;

    Pad(Context c, Out out) { super(c); this.out = out; dp = getResources().getDisplayMetrics().density; slop = ViewConfiguration.get(c).getScaledTouchSlop(); setHapticFeedbackEnabled(true); }

    private void middle(MotionEvent e, int without) { float sx = 0, sy = 0; int n = 0; for (int i = 0; i < e.getPointerCount(); i++) if (i != without) { sx += e.getX(i); sy += e.getY(i); n++; } if (n > 0) { x = sx / n; y = sy / n; } last = e.getEventTime(); }

    @SuppressLint("ClickableViewAccessibility") @Override public boolean onTouchEvent(MotionEvent e) {
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN:
                down = e.getEventTime(); maybe = down - lifted < AGAIN; most = 1; moved = false; way = restX = restY = rollX = rollY = 0; middle(e, -1); setPressed(true); return true;
            case MotionEvent.ACTION_POINTER_DOWN: most = Math.max(most, e.getPointerCount()); middle(e, -1); return true;
            case MotionEvent.ACTION_POINTER_UP: middle(e, e.getActionIndex()); return true;
            case MotionEvent.ACTION_MOVE: moving(e); return true;
            case MotionEvent.ACTION_UP:
                setPressed(false); lifted = 0;
                if (dragging) release();
                else if (!moved && e.getEventTime() - down < TAP && most <= 3) { String b = most == 1 ? "left" : most == 2 ? "right" : "middle"; out.button(b, true); out.button(b, false); performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY); if (most == 1) lifted = e.getEventTime(); }
                return true;
            case MotionEvent.ACTION_CANCEL: setPressed(false); lifted = 0; release(); return true;
        }
        return false;
    }
    private void release() { if (dragging) { dragging = false; out.button("left", false); } }
    @Override protected void onDetachedFromWindow() { release(); super.onDetachedFromWindow(); }

    private void moving(MotionEvent e) {
        float ox = x, oy = y; long before = last; middle(e, -1); float dx = x - ox, dy = y - oy; way += Math.hypot(dx, dy);
        if (!moved) { if (way < slop) return; moved = true; if (maybe && most == 1) { dragging = true; out.button("left", true); performHapticFeedback(HapticFeedbackConstants.LONG_PRESS); } return; }
        dx /= dp; dy /= dp;
        if (e.getPointerCount() >= 2) {
            // The page follows the fingers, as it does on the phone itself.
            rollX -= dx * 3; rollY += dy * 3; int sx = (int) (rollX / STEP) * STEP, sy = (int) (rollY / STEP) * STEP; if (sx != 0 || sy != 0) { rollX -= sx; rollY -= sy; out.wheel(sx, sy); } return;
        }
        if (most >= 2 && !dragging) return; // the last finger to leave after scrolling
        // Slow is exact, fast gets across the whole screen.
        float speed = (float) Math.hypot(dx, dy) / Math.max(1, last - before), k = 1.1f + Math.min(2.6f, speed * 1.5f); restX += dx * k; restY += dy * k; int mx = (int) restX, my = (int) restY; if (mx != 0 || my != 0) { restX -= mx; restY -= my; out.move(mx, my); }
    }
}
