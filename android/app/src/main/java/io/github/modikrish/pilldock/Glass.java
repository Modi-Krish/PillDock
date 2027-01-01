package io.github.modikrish.pilldock;

import android.graphics.Bitmap;
import android.graphics.BitmapShader;
import android.graphics.BlurMaskFilter;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ColorFilter;
import android.graphics.LinearGradient;
import android.graphics.Matrix;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PixelFormat;
import android.graphics.Rect;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;
import android.view.View;

/**
 * PillDock's glass, made as in Glass/GlassCapsule.cs. From bottom to top: a soft shadow, the picture behind it bent at the rim, the same picture undistorted
 * in the middle, a tint, and then the light: a bright shoulder, a glow along the rim, streaks at the upper left and the lower right, and a hairline border.
 */
final class Glass extends Drawable {
    private static final float ROOM = 40; private static final float[][] PILL = {{0, 1, -1}, {2.2f, 1, 1.7f}, {4.4f, 1, 1.3f}, {7, 1, 1}}, PANEL = {{0, 1.07f, 1.07f}, {2.2f, 1.045f, 1.045f}, {4.4f, 1.02f, 1.02f}, {7, 1, 1}}; // how far in, and how much it is stretched there
    private final View of; private final Scene scene; private final float corner, dp; private final Paint behind = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG), plain = new Paint(Paint.ANTI_ALIAS_FLAG | Paint.FILTER_BITMAP_FLAG); private final BitmapShader shader; private Bitmap light; private final int[] at = new int[2];

    /** Without a corner radius the ends are fully round. */
    Glass(View of, Scene scene, float corner) { this.of = of; this.scene = scene; this.corner = corner; dp = of.getResources().getDisplayMetrics().density; shader = new BitmapShader(scene.soft, Shader.TileMode.MIRROR, Shader.TileMode.MIRROR); behind.setShader(shader); }

    private float radius(float h) { return corner > 0 ? Math.min(corner * dp, h / 2) : h / 2; }
    @Override public void draw(Canvas c) {
        Rect b = getBounds(); float w = b.width(), h = b.height(); if (w <= 0 || h <= 0) return; if (light == null) light = chrome(Math.round(w), Math.round(h));
        // The view may be on its way somewhere; the picture behind it stays where it is.
        of.getLocationInWindow(at); float r = radius(h);
        for (float[] ring : corner > 0 ? PANEL : PILL) {
            Matrix m = new Matrix(); m.setScale(Scene.SMALL, Scene.SMALL); m.postTranslate(-at[0], -at[1]); m.postScale(ring[1], ring[2], w / 2, h / 2); shader.setLocalMatrix(m); float in = ring[0] * dp;
            if (w > 2 * in && h > 2 * in) c.drawRoundRect(in, in, w - in, h - in, Math.max(0, r - in), Math.max(0, r - in), behind); 
        }
        c.drawBitmap(light, -ROOM * dp, -ROOM * dp, plain);
    }

    private static int white(double o) { return Color.argb((int) Math.round(255 * o), 255, 255, 255); }
    private static int black(double o) { return Color.argb((int) Math.round(255 * o), 0, 0, 0); }
    private Paint pen(float wide, float blur) { Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); p.setStyle(Paint.Style.STROKE); p.setStrokeWidth(wide); if (blur > 0) p.setMaskFilter(new BlurMaskFilter(blur, BlurMaskFilter.Blur.NORMAL)); return p; }

    /** Everything that doesn't depend on what is behind: shadow, tint and light. Drawn once for each size. */
    private Bitmap chrome(int w, int h) {
        float room = ROOM * dp, r = radius(h); Bitmap b = Bitmap.createBitmap(Math.round(w + 2 * room), Math.round(h + 2 * room), Bitmap.Config.ARGB_8888); Canvas c = new Canvas(b); c.translate(room, room); RectF all = new RectF(0, 0, w, h); Path shape = new Path(); shape.addRoundRect(all, r, r, Path.Direction.CW);
        // Only outside the glass, so the shadow never dirties what one sees through it.
        c.save(); c.clipOutPath(shape); Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); p.setColor(black(scene.dark ? .30 : .17)); p.setMaskFilter(new BlurMaskFilter(15 * dp, BlurMaskFilter.Blur.NORMAL)); c.drawRoundRect(2 * dp, 11 * dp, w - 2 * dp, h + 7 * dp, r, r, p); p.setColor(black(scene.dark ? .18 : .10)); p.setMaskFilter(new BlurMaskFilter(3.5f * dp, BlurMaskFilter.Blur.NORMAL)); c.drawRoundRect(0, 2 * dp, w, h + 2 * dp, r, r, p); c.restore();

        double lift = scene.dark ? .55 : 1; float end = Math.min(1, 64 * dp / h); p = new Paint(Paint.ANTI_ALIAS_FLAG); p.setColor(scene.dark ? 0x4F101218 : 0x35F8FAFF); c.drawRoundRect(all, r, r, p);
        p.setColor(Color.WHITE); p.setShader(new LinearGradient(0, 0, 0, h, new int[] {white(.30 * lift), white(.10 * lift), white(0), white(.02), white(.15 * lift)}, new float[] {0, .25f * end, .55f * end, Math.max(.56f * end, 1 - .18f * end), 1}, Shader.TileMode.CLAMP)); c.drawRoundRect(all, r, r, p);
        c.save(); c.clipPath(shape); p = pen(3 * dp, 3 * dp); p.setColor(white(.34 * lift)); ring(c, w, h, r, 1.2f * dp, p);
        p = pen(1.3f * dp, .7f * dp); p.setShader(slant(w, h, new double[] {.9 * lift, .30 * lift, 0, .10 * lift, .7 * lift}, .34f, .5f, .68f)); ring(c, w, h, r, 2 * dp, p); c.restore();
        float px = Math.max(1, dp * .45f); p = pen(px, 0); p.setColor(black(scene.dark ? .34 : .12)); ring(c, w, h, r, px * .5f, p); p = pen(px * 1.1f, 0); p.setShader(slant(w, h, new double[] {.95, .62, .26, .36, .80}, .30f, .5f, .72f)); ring(c, w, h, r, px * 1.05f, p); return b;
    }
    private static void ring(Canvas c, float w, float h, float r, float in, Paint p) { c.drawRoundRect(in, in, w - in, h - in, Math.max(0, r - in), Math.max(0, r - in), p); }
    /** From the upper left corner to the lower right one, also when the glass is very wide: light comes from the same side everywhere. */
    private static Shader slant(float w, float h, double[] o, float a, float b, float d) {
        int[] k = new int[5]; for (int i = 0; i < 5; i++) k[i] = white(o[i]); LinearGradient g = new LinearGradient(0, 0, 1, 1, k, new float[] {0, a, b, d, 1}, Shader.TileMode.CLAMP); Matrix m = new Matrix(); m.setScale(w, h); g.setLocalMatrix(m); return g;
    }

    @Override protected void onBoundsChange(Rect b) { light = null; }
    @Override public void setAlpha(int a) { }
    @Override public void setColorFilter(ColorFilter f) { }
    @Override public int getOpacity() { return PixelFormat.TRANSLUCENT; }
}
