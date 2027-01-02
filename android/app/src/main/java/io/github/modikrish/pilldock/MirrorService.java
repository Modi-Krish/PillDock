package io.github.modikrish.pilldock;

import android.app.Activity;
import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.content.res.Configuration;
import android.graphics.Bitmap;
import android.graphics.PixelFormat;
import android.hardware.display.DisplayManager;
import android.hardware.display.VirtualDisplay;
import android.media.Image;
import android.media.ImageReader;
import android.media.projection.MediaProjection;
import android.media.projection.MediaProjectionManager;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.os.Looper;
import android.util.DisplayMetrics;
import android.view.WindowManager;
import java.io.ByteArrayOutputStream;
import java.io.IOException;

/** Shows this phone's screen on the PC. Android asks for it every time, and shows a sign as long as it goes on. */
public final class MirrorService extends Service {
    private static final String CHANNEL = "screen", STOP = "stop"; private static final int LONG = 1280;
    static volatile boolean on; private static Runnable watcher; private static String ended; private static final Handler main = new Handler(Looper.getMainLooper());
    static void watch(Runnable r) { watcher = r; }
    /** Why it ended by itself, told once. */
    static String ended() { String e = ended; ended = null; return e; }
    static void start(Context c, int result, Intent data) { c.startForegroundService(new Intent(c, MirrorService.class).putExtra("result", result).putExtra("data", data)); }
    static void stop(Context c) { c.stopService(new Intent(c, MirrorService.class)); }

    private MediaProjection projection; private VirtualDisplay display; private ImageReader reader; private HandlerThread looper; private Handler work; private volatile Line line; private volatile boolean over; private volatile int free; private Bitmap whole; private final ByteArrayOutputStream out = new ByteArrayOutputStream(); private int wide, high; private long last; private boolean late;

    @Override public IBinder onBind(Intent i) { return null; }
    @Override public int onStartCommand(Intent i, int flags, int id) {
        if (i == null || STOP.equals(i.getAction())) { stopSelf(); return START_NOT_STICKY; } if (projection != null) return START_NOT_STICKY;
        getSystemService(NotificationManager.class).createNotificationChannel(new NotificationChannel(CHANNEL, getString(R.string.channel_screen), NotificationManager.IMPORTANCE_LOW)); Line.Pc pc = Remote.of(this).pc(); String name = pc == null ? "" : pc.name;
        Notification n = new Notification.Builder(this, CHANNEL).setSmallIcon(R.drawable.ic_pill).setContentTitle(getString(R.string.showing, name)).setOngoing(true).setContentIntent(PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE)).addAction(new Notification.Action.Builder(null, getString(R.string.stop), PendingIntent.getService(this, 3, new Intent(this, MirrorService.class).setAction(STOP), PendingIntent.FLAG_IMMUTABLE)).build()).build();
        startForeground(2, n, ServiceInfo.FOREGROUND_SERVICE_TYPE_MEDIA_PROJECTION); @SuppressWarnings("deprecation") Intent data = i.getParcelableExtra("data");
        projection = data == null ? null : getSystemService(MediaProjectionManager.class).getMediaProjection(i.getIntExtra("result", Activity.RESULT_CANCELED), data); if (projection == null || pc == null) { stopSelf(); return START_NOT_STICKY; }
        on = true; tell(); looper = new HandlerThread("Mirror"); looper.start(); work = new Handler(looper.getLooper()); projection.registerCallback(new MediaProjection.Callback() { @Override public void onStop() { stopSelf(); } }, main); new Thread(() -> run(pc), "Mirror line").start(); return START_NOT_STICKY;
    }

    /** Holds the connection and hears when the PC has taken a picture. Two may be under way. */
    private void run(Line.Pc pc) {
        Remote r = Remote.of(this); String why = null;
        try (Line l = r.nearby().network(pc, "show", null, () -> { if (r.pc() == pc) r.remember(pc); })) {
            l.patience(0); free = 2; line = l; work.post(this::open); while (!over) { l.message(); free++; work.post(this::take); }
        } catch (Line.Refused e) { why = "closed".equals(e.why) ? null : getString("off".equals(e.why) ? R.string.screen_off : R.string.forgotten); } catch (IOException e) { why = getString(line == null ? R.string.screen_wifi : R.string.broken); }
        line = null; if (!over) { ended = why; stopSelf(); }
    }

    @SuppressWarnings("deprecation") private void open() {
        if (over) return; DisplayMetrics d = new DisplayMetrics(); getSystemService(WindowManager.class).getDefaultDisplay().getRealMetrics(d); float k = Math.min(1, (float) LONG / Math.max(d.widthPixels, d.heightPixels)); int w = Math.round(d.widthPixels * k) & ~1, h = Math.round(d.heightPixels * k) & ~1; if (w == wide && h == high) return; wide = w; high = h;
        ImageReader was = reader; reader = ImageReader.newInstance(w, h, PixelFormat.RGBA_8888, 3); reader.setOnImageAvailableListener(x -> take(), work);
        // Newer versions of Android allow one display for each permission, so it is turned and not made anew.
        if (display == null) display = projection.createVirtualDisplay("PillDock", w, h, d.densityDpi, DisplayManager.VIRTUAL_DISPLAY_FLAG_AUTO_MIRROR, reader.getSurface(), null, work); else { display.resize(w, h, d.densityDpi); display.setSurface(reader.getSurface()); } if (was != null) was.close();
    }
    @Override public void onConfigurationChanged(Configuration c) { super.onConfigurationChanged(c); if (work != null && line != null) work.post(this::open); }

    /** Sends the newest picture, if the PC is ready for one. */
    private void take() {
        Line l = line; if (over || l == null || reader == null || free <= 0) return; long wait = last + 50 - android.os.SystemClock.uptimeMillis(); if (wait > 0) { if (!late) { late = true; work.postDelayed(() -> { late = false; take(); }, wait); } return; }
        try (Image i = reader.acquireLatestImage()) {
            if (i == null) return; Image.Plane p = i.getPlanes()[0]; int w = p.getRowStride() / p.getPixelStride(), h = i.getHeight(); if (whole == null || whole.getWidth() != w || whole.getHeight() != h) whole = Bitmap.createBitmap(w, h, Bitmap.Config.ARGB_8888); whole.copyPixelsFromBuffer(p.getBuffer());
            Bitmap b = w == i.getWidth() ? whole : Bitmap.createBitmap(whole, 0, 0, i.getWidth(), h); out.reset(); b.compress(Bitmap.CompressFormat.JPEG, 68, out); byte[] all = out.toByteArray(); free--; last = android.os.SystemClock.uptimeMillis(); l.say(Line.of("t", "frame", "bytes", all.length), all);
        } catch (IOException | IllegalStateException e) { l.close(); } // the other thread notices
    }

    private static void tell() { main.post(() -> { if (watcher != null) watcher.run(); }); }
    @Override public void onDestroy() {
        over = true; on = false; Line l = line; if (l != null) new Thread(l::close).start(); if (projection != null) projection.stop(); if (work != null) work.post(() -> { if (display != null) display.release(); if (reader != null) reader.close(); reader = null; looper.quitSafely(); }); tell(); stopForeground(STOP_FOREGROUND_REMOVE);
    }
}
