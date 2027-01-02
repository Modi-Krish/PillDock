package io.github.modikrish.pilldock;

import android.annotation.SuppressLint;
import android.content.Context;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Canvas;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.os.Handler;
import android.os.Looper;
import android.view.HapticFeedbackConstants;
import android.view.MotionEvent;
import android.view.View;
import android.view.ViewConfiguration;
import java.io.IOException;
import org.json.JSONObject;

/**
 * The screen of the PC, to look at and to touch. A tap clicks there, a finger on the move scrolls, as on the phone itself. Holding still and then moving drags,
 * holding still and letting go is a right click. Two fingers make it larger and move it about.
 */
final class ScreenView extends View {
    interface Out { void point(float x, float y); void wheel(int x, int y); void button(String which, boolean down); void state(int screens, int text); }
    private final Out out; private final Remote remote; private final float dp; private final int slop; private final Handler main = new Handler(Looper.getMainLooper());
    private final Object gate = new Object(); private Bitmap picture; private Canvas onto; private int px = -1, py = -1, screens = 1; private volatile int screen; private volatile boolean wanted; private Thread thread; private Line line;
    private final Paint paint = new Paint(Paint.FILTER_BITMAP_FLAG), fill = new Paint(Paint.ANTI_ALIAS_FLAG), edge = new Paint(Paint.ANTI_ALIAS_FLAG); private final Path arrow = new Path(); private final Matrix m = new Matrix(); private float zoom = 1, left, top, lastX = .5f, lastY = .5f; private boolean closer;

    ScreenView(Context c, Remote remote, Out out) {
        super(c); this.remote = remote; this.out = out; dp = getResources().getDisplayMetrics().density; slop = ViewConfiguration.get(c).getScaledTouchSlop(); fill.setColor(0xFFFFFFFF); edge.setColor(0xFF101218); edge.setStyle(Paint.Style.STROKE); edge.setStrokeWidth(1.2f * dp); edge.setStrokeJoin(Paint.Join.ROUND);
        float[] p = {0, 0, 0, 15, 3.6f, 11.8f, 6, 17.2f, 8.4f, 16.1f, 6, 10.9f, 10.8f, 10.9f}; arrow.moveTo(0, 0); for (int i = 2; i < p.length; i += 2) arrow.lineTo(p[i] * dp, p[i + 1] * dp); arrow.close();
    }

    // ---- the pictures

    void start() { if (wanted) return; wanted = true; Thread t = new Thread(this::run, "Screen"); thread = t; t.start(); }
    void stop() { wanted = false; Line l; synchronized (gate) { l = line; line = null; } if (thread != null) thread.interrupt(); if (l != null) new Thread(l::close).start(); }
    int screen() { return screen; }
    void next() { screen = (screen + 1) % Math.max(1, screens); Line l; synchronized (gate) { l = line; } if (l != null) new Thread(() -> { try { look(l); } catch (IOException ignored) { } }).start(); }
    /** No more than this phone can show; a little more than fits, for when it is made larger. */
    private void look(Line l) throws IOException { int w = Math.max(getResources().getDisplayMetrics().widthPixels, getResources().getDisplayMetrics().heightPixels); l.say(Line.of("t", "look", "screen", screen, "wide", Math.max(1280, Math.min(1920, w)))); }

    private void run() {
        Thread me = Thread.currentThread();
        while (wanted && thread == me) {
            Line.Pc pc = remote.pc(); if (pc == null) return;
            try (Line l = remote.nearby().network(pc, "screen", null, () -> { if (remote.pc() == pc) remote.remember(pc); })) {
                synchronized (gate) { if (!wanted || thread != me) return; line = l; } l.patience(20000); look(l);
                while (wanted && thread == me) {
                    JSONObject f = l.message(); int size = f.optInt("bytes"); byte[] b = size > 0 ? l.bytes(size) : null; Bitmap part = b == null ? null : BitmapFactory.decodeByteArray(b, 0, size); int n = f.optInt("screens", 1), w = f.optInt("w"), h = f.optInt("h");
                    synchronized (gate) {
                        if (part != null && w > 0 && h > 0 && w <= 4096 && h <= 4096) { if (picture == null || picture.getWidth() != w || picture.getHeight() != h) { picture = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888); onto = new Canvas(picture); } onto.drawBitmap(part, f.optInt("x"), f.optInt("y"), null); }
                        if (w > 0) { px = f.optInt("px", -1); py = f.optInt("py", -1); }
                    }
                    screens = n; postInvalidateOnAnimation(); boolean there = picture != null; main.post(() -> { if (wanted) out.state(n, remote.locked() ? R.string.hint_locked : there ? 0 : R.string.screen_wait); }); l.say(Line.of("t", "next"));
                }
            } catch (Line.Refused e) { main.post(() -> out.state(1, "off".equals(e.why) ? R.string.screen_off : R.string.forgotten)); if (!"off".equals(e.why)) return; pause(3000); }
            catch (IOException | RuntimeException e) { if (!wanted) return; main.post(() -> { if (wanted) out.state(screens, R.string.screen_wifi); }); pause(1200); }
            finally { synchronized (gate) { line = null; } }
        }
    }
    private static void pause(int ms) { try { Thread.sleep(ms); } catch (InterruptedException ignored) { } }

    // ---- drawing

    private float fit() { return Math.min((float) getWidth() / picture.getWidth(), (float) getHeight() / picture.getHeight()); }
    private void place() {
        float k = fit() * zoom, w = picture.getWidth() * k, h = picture.getHeight() * k; left = w <= getWidth() ? (getWidth() - w) / 2 : Math.max(getWidth() - w, Math.min(0, left)); top = h <= getHeight() ? (getHeight() - h) / 2 : Math.max(getHeight() - h, Math.min(0, top)); m.setScale(k, k); m.postTranslate(left, top);
    }
    @Override protected void onDraw(Canvas c) {
        synchronized (gate) {
            if (picture == null || getWidth() == 0) return; place(); c.drawBitmap(picture, m, paint); if (px < 0) return; float k = fit() * zoom; c.save(); c.translate(left + px * k, top + py * k); c.drawPath(arrow, fill); c.drawPath(arrow, edge); c.restore();
        }
    }

    /** There is little room above a keyboard. What was touched last is brought close then, because that is most likely where one types. */
    void near(boolean on) { closer = on; synchronized (gate) { if (picture == null) return; zoom = 1; if (on) zoom = Math.max(1, Math.min(6, getWidth() * .9f / (picture.getWidth() * fit()))); float k = fit() * zoom; left = getWidth() / 2f - lastX * picture.getWidth() * k; top = getHeight() / 2f - lastY * picture.getHeight() * k; } invalidate(); }
    @Override protected void onSizeChanged(int w, int h, int ow, int oh) { super.onSizeChanged(w, h, ow, oh); if (closer) near(true); }

    // ---- fingers

    private float sx, sy, x, y, apart, rollX, rollY; private boolean moved, held, two; private final Runnable hold = () -> { held = true; performHapticFeedback(HapticFeedbackConstants.LONG_PRESS); };
    private boolean at(float vx, float vy) { synchronized (gate) { if (picture == null) return false; float k = fit() * zoom, w = picture.getWidth() * k, h = picture.getHeight() * k; if (vx < left - slop || vy < top - slop || vx > left + w + slop || vy > top + h + slop) return false; lastX = Math.max(0, Math.min(1, (vx - left) / w)); lastY = Math.max(0, Math.min(1, (vy - top) / h)); out.point(lastX, lastY); return true; } }
    private void letGo() { main.removeCallbacks(hold); if (held && moved) out.button("left", false); held = false; }

    @SuppressLint("ClickableViewAccessibility") @Override public boolean onTouchEvent(MotionEvent e) {
        switch (e.getActionMasked()) {
            case MotionEvent.ACTION_DOWN: sx = x = e.getX(); sy = y = e.getY(); moved = held = two = false; rollX = rollY = 0; main.postDelayed(hold, 380); return true;
            case MotionEvent.ACTION_POINTER_DOWN: letGo(); two = true; if (e.getPointerCount() == 2) pinch(e, true); return true;
            case MotionEvent.ACTION_POINTER_UP: apart = 0; return true;
            case MotionEvent.ACTION_MOVE:
                if (two) { if (e.getPointerCount() == 2) pinch(e, apart == 0); return true; } float dx = e.getX() - x, dy = e.getY() - y;
                if (!moved) { if (Math.hypot(e.getX() - sx, e.getY() - sy) < slop) return true; moved = true; main.removeCallbacks(hold); if (!at(sx, sy)) { two = true; return true; } if (held) out.button("left", true); }
                x = e.getX(); y = e.getY(); if (held) { at(x, y); return true; }
                rollX -= dx / dp * 2.4f; rollY += dy / dp * 2.4f; int wx = (int) (rollX / 40) * 40, wy = (int) (rollY / 40) * 40; if (wx != 0 || wy != 0) { rollX -= wx; rollY -= wy; out.wheel(wx, wy); } return true;
            case MotionEvent.ACTION_UP: {
                main.removeCallbacks(hold); if (!two && !moved && at(sx, sy)) { String b = held ? "right" : "left"; out.button(b, true); out.button(b, false); } letGo(); return true;
            }
            case MotionEvent.ACTION_CANCEL: letGo(); return true;
        }
        return false;
    }
    private void pinch(MotionEvent e, boolean first) {
        float d = (float) Math.hypot(e.getX(0) - e.getX(1), e.getY(0) - e.getY(1)), cx = (e.getX(0) + e.getX(1)) / 2, cy = (e.getY(0) + e.getY(1)) / 2; if (!first && apart > 0 && d > 0) { float was = zoom; zoom = Math.max(1, Math.min(6, zoom * d / apart)); float k = zoom / was; left = cx - (x - left) * k; top = cy - (y - top) * k; invalidate(); } apart = d; x = cx; y = cy;
    }
    @Override protected void onDetachedFromWindow() { letGo(); stop(); super.onDetachedFromWindow(); }
}
