package io.github.modikrish.pilldock;

import android.app.WallpaperColors;
import android.app.WallpaperManager;
import android.content.Context;
import android.content.res.Configuration;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.ColorFilter;
import android.graphics.ColorMatrix;
import android.graphics.ColorMatrixColorFilter;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.PixelFormat;
import android.graphics.Rect;
import android.graphics.Shader;
import android.graphics.drawable.Drawable;
import android.os.Build;

/**
 * What lies behind the glass: long hills in the colours of the phone's own wallpaper. Android lets no app see the wallpaper itself, only its colours. There
 * is a second, soft copy of the picture, which is what one sees through the glass.
 */
final class Scene extends Drawable {
    static final int SMALL = 8; // the soft copy is that many times smaller
    final boolean dark; final int ink, quiet, tile, tileOn, track, line, accent, onAccent; final Bitmap soft; private final Bitmap sharp; private final Paint paint = new Paint(Paint.FILTER_BITMAP_FLAG);

    Scene(Context c, int w, int h) {
        dark = (c.getResources().getConfiguration().uiMode & Configuration.UI_MODE_NIGHT_MASK) == Configuration.UI_MODE_NIGHT_YES;
        // The same as Parts.Colours on the PC.
        ink = dark ? 0xFFFAFAFA : 0xFF141414; quiet = dark ? 0xBEFFFFFF : 0xB8101010; tile = dark ? 0x1EFFFFFF : 0x69FFFFFF; tileOn = dark ? 0x40FFFFFF : 0xB4FFFFFF; track = dark ? 0x38FFFFFF : 0x26000000; line = dark ? 0x22FFFFFF : 0x1A000000;

        int[] found = {0xFF1F6F78, 0xFFB4654A, 0xFF2E4057};
        try { WallpaperColors p = WallpaperManager.getInstance(c).getWallpaperColors(WallpaperManager.FLAG_SYSTEM); if (p != null) { int a = p.getPrimaryColor().toArgb(); found = new int[] {a, p.getSecondaryColor() == null ? turned(a, 28) : p.getSecondaryColor().toArgb(), p.getTertiaryColor() == null ? turned(a, -24) : p.getTertiaryColor().toArgb()}; } } catch (RuntimeException ignored) { } // some phones don't tell
        if (Build.VERSION.SDK_INT >= 31) accent = c.getColor(dark ? android.R.color.system_accent1_200 : android.R.color.system_accent1_600);
        else { float[] v = hsv(found[0]); accent = v[1] < .12f ? dark ? 0xFF4CC2FF : 0xFF0067C0 : Color.HSVToColor(dark ? new float[] {v[0], .48f, .98f} : new float[] {v[0], .88f, .62f}); }
        onAccent = bright(accent) > 150 ? 0xFF101218 : Color.WHITE;

        int sw = Math.max(1, w / 2), sh = Math.max(1, h / 2); sharp = Bitmap.createBitmap(sw, sh, Bitmap.Config.ARGB_8888); hills(new Canvas(sharp), sw, sh, found);
        Bitmap little = Bitmap.createScaledBitmap(sharp, Math.max(1, w / SMALL), Math.max(1, h / SMALL), true); Bitmap s = Bitmap.createBitmap(little.getWidth(), little.getHeight(), Bitmap.Config.ARGB_8888);
        ColorMatrix vivid = new ColorMatrix(); vivid.setSaturation(1.35f); Paint v = new Paint(Paint.FILTER_BITMAP_FLAG); v.setColorFilter(new ColorMatrixColorFilter(vivid)); new Canvas(s).drawBitmap(little, 0, 0, v); blur(s, Math.max(1, Math.round(7 * c.getResources().getDisplayMetrics().density / SMALL))); soft = s;
    }

    private static float[] hsv(int c) { float[] v = new float[3]; Color.colorToHSV(c, v); return v; }
    private static int turned(int c, float by) { float[] v = hsv(c); v[0] = (v[0] + by + 360) % 360; return Color.HSVToColor(v); }
    private static double bright(int c) { return .299 * Color.red(c) + .587 * Color.green(c) + .114 * Color.blue(c); }
    /** The colour itself, as light or dark as its place in the picture wants it. */
    private int tone(int c, float light) {
        float[] v = hsv(c); return dark ? Color.HSVToColor(new float[] {v[0], Math.min(.72f, v[1] * .9f + (v[1] < .08f ? 0 : .12f)), light}) : Color.HSVToColor(new float[] {v[0], Math.min(.42f, v[1] * .45f) * (1.25f - light * .4f), .80f + light * .18f});
    }

    private void hills(Canvas c, int w, int h, int[] k) {
        Paint p = new Paint(Paint.ANTI_ALIAS_FLAG); p.setShader(new LinearGradient(0, 0, w, h * .5f, tone(k[0], dark ? .46f : 1), tone(k[1], dark ? .40f : .8f), Shader.TileMode.CLAMP)); c.drawRect(0, 0, w, h, p);
        // Where each hill begins at the left, how it goes, and ends at the right, in parts of the height.
        float[][] at = {{.17f, .06f, .27f, .13f}, {.34f, .30f, .47f, .33f}, {.58f, .66f, .46f, .52f}, {.72f, .68f, .84f, .69f}, {.93f, .96f, .80f, .84f}}; int[] of = {1, 0, 2, 0, 2}; float[] light = dark ? new float[] {.50f, .36f, .31f, .22f, .14f} : new float[] {.9f, .7f, .55f, .3f, .1f};
        for (int i = 0; i < at.length; i++) {
            float[] y = at[i]; Path s = new Path(); s.moveTo(0, h * y[0]); s.cubicTo(w * .34f, h * y[1], w * .62f, h * y[2], w, h * y[3]); s.lineTo(w, h); s.lineTo(0, h); s.close(); int a = tone(k[of[i]], light[i]), b = tone(k[of[i]], light[i] * (dark ? .62f : .8f));
            p.setShader(new LinearGradient(0, h * Math.min(y[0], y[3]), w * .3f, h * Math.min(1, y[0] + .34f), a, b, Shader.TileMode.CLAMP)); c.drawPath(s, p);
        }
    }

    /** Three passes of a plain average are as good as a real blur, and quick at this size. */
    private static void blur(Bitmap b, int r) {
        int w = b.getWidth(), h = b.getHeight(); int[] a = new int[w * h], t = new int[w * h]; b.getPixels(a, 0, w, 0, 0, w, h);
        for (int pass = 0; pass < 3; pass++) { smear(a, t, w, h, r); smear(t, a, h, w, r); } b.setPixels(a, 0, w, 0, 0, w, h);
    }
    /** Averages along the rows and turns the picture on its side, so that doing it twice does both directions. */
    private static void smear(int[] in, int[] out, int w, int h, int r) {
        int n = 2 * r + 1;
        for (int y = 0; y < h; y++) {
            int sr = 0, sg = 0, sb = 0; for (int i = -r; i <= r; i++) { int p = in[y * w + Math.max(0, Math.min(w - 1, i))]; sr += p >> 16 & 255; sg += p >> 8 & 255; sb += p & 255; }
            for (int x = 0; x < w; x++) { out[x * h + y] = 0xFF000000 | sr / n << 16 | sg / n << 8 | sb / n; int go = in[y * w + Math.max(0, x - r)], come = in[y * w + Math.min(w - 1, x + r + 1)]; sr += (come >> 16 & 255) - (go >> 16 & 255); sg += (come >> 8 & 255) - (go >> 8 & 255); sb += (come & 255) - (go & 255); }
        }
    }

    @Override public void draw(Canvas c) { c.drawBitmap(sharp, null, getBounds(), paint); }
    @Override public void setAlpha(int a) { }
    @Override public void setColorFilter(ColorFilter f) { }
    @Override public int getOpacity() { return PixelFormat.OPAQUE; }
    @Override public boolean getPadding(Rect r) { return false; }
}
