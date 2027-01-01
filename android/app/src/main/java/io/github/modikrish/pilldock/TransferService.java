package io.github.modikrish.pilldock;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.PendingIntent;
import android.app.Service;
import android.content.ClipData;
import android.content.ContentResolver;
import android.content.ContentValues;
import android.content.Context;
import android.content.Intent;
import android.content.pm.ServiceInfo;
import android.database.Cursor;
import android.net.Uri;
import android.os.Environment;
import android.os.Handler;
import android.os.IBinder;
import android.os.Looper;
import android.os.PowerManager;
import android.provider.MediaStore;
import android.provider.OpenableColumns;
import android.webkit.MimeTypeMap;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;
import org.json.JSONObject;

/** Carries files to and from the PC, one after the other, and goes on when the app is left. */
public final class TransferService extends Service {
    private static final int RUNNING = 1; private static final String CHANNEL = "files", STOP = "stop";
    private static final class Job { Uri from; String offer, name; }

    /** What happens right now, for the open app. Null when there is nothing to do. */
    static volatile String now; static volatile int percent = -1; static volatile boolean well; private static Runnable watcher; private static String result; private static final Handler main = new Handler(Looper.getMainLooper());
    static void watch(Runnable r) { watcher = r; }
    /** How the last one ended, told once. */
    static synchronized String result() { String r = result; result = null; return r; }
    private static synchronized void ended(String text, boolean good) { result = text; well = good; }
    private static void tell() { main.post(() -> { if (watcher != null) watcher.run(); }); }

    private final ArrayDeque<Job> jobs = new ArrayDeque<>(); private final Object gate = new Object(); private Thread thread; private Line line; private volatile boolean stopped; private NotificationManager notes; private long shown; private int next = 10; private final java.util.Set<String> offers = new java.util.HashSet<>(); // those on their way, as the PC repeats itself after every new connection

    static void send(Context c, List<Uri> files) {
        if (files.isEmpty()) return; Intent i = new Intent(c, TransferService.class).putParcelableArrayListExtra("files", new ArrayList<>(files)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION);
        ClipData d = ClipData.newRawUri("files", files.get(0)); for (int k = 1; k < files.size(); k++) d.addItem(new ClipData.Item(files.get(k))); i.setClipData(d); // the right to read them goes along
        c.startForegroundService(i);
    }
    static void fetch(Context c, String offer, String name) {
        try { c.startForegroundService(new Intent(c, TransferService.class).putExtra("offer", offer).putExtra("name", name)); } catch (IllegalStateException ignored) { } // the app has just been left; the PC offers it again next time
    }

    @Override public IBinder onBind(Intent i) { return null; }
    @Override public void onCreate() {
        notes = getSystemService(NotificationManager.class); NotificationChannel c = new NotificationChannel(CHANNEL, getString(R.string.channel), NotificationManager.IMPORTANCE_LOW); notes.createNotificationChannel(c);
    }

    @Override public int onStartCommand(Intent i, int flags, int id) {
        startForeground(RUNNING, note(getString(R.string.preparing), -1), ServiceInfo.FOREGROUND_SERVICE_TYPE_DATA_SYNC);
        if (i != null && STOP.equals(i.getAction())) cancel();
        synchronized (gate) {
            if (i != null) {
                ArrayList<Uri> files = files(i); if (files != null) for (Uri u : files) { Job j = new Job(); j.from = u; jobs.add(j); }
                String offer = i.getStringExtra("offer"); if (offer != null && offers.add(offer)) { Job j = new Job(); j.offer = offer; j.name = i.getStringExtra("name"); jobs.add(j); }
            }
            if (thread == null) { if (jobs.isEmpty()) { finish(); return START_NOT_STICKY; } stopped = false; thread = new Thread(this::run, "Files"); thread.start(); }
        }
        return START_NOT_STICKY;
    }
    @SuppressWarnings("deprecation") private static ArrayList<Uri> files(Intent i) { return i.getParcelableArrayListExtra("files"); }

    private void cancel() { Line l; synchronized (gate) { jobs.clear(); stopped = true; l = line; offers.clear(); } if (l != null) new Thread(l::close).start(); }
    private void finish() { stopForeground(STOP_FOREGROUND_REMOVE); stopSelf(); }
    /** Android gives this kind of work six hours a day. */
    @Override public void onTimeout(int id, int type) { cancel(); finish(); }
    @Override public void onDestroy() { cancel(); now = null; tell(); }

    private void run() {
        PowerManager.WakeLock awake = getSystemService(PowerManager.class).newWakeLock(PowerManager.PARTIAL_WAKE_LOCK, "pilldock:files"); awake.acquire(6 * 60 * 60 * 1000L); int sent = 0, got = 0; String wrong = null, last = null;
        try {
            while (true) {
                Job j; synchronized (gate) { j = jobs.poll(); if (j == null) { thread = null; break; } }
                try { if (j.from != null) { last = send(j); sent++; } else { last = fetch(j); got++; } }
                catch (Line.Refused e) { wrong = why(e.why); if ("unknown".equals(e.why)) synchronized (gate) { jobs.clear(); } }
                catch (FileNotFoundException | SecurityException e) { wrong = getString(R.string.unreadable); }
                catch (IOException e) { if (stopped) { wrong = getString(R.string.cancelled); } else { wrong = getString(R.string.broken); } }
                finally { Line l; synchronized (gate) { l = line; line = null; offers.remove(j.offer); } if (l != null) l.close(); }
            }
        } finally { awake.release(); }
        ended(wrong != null ? wrong : sent + got == 1 ? getString(sent == 1 ? R.string.sent_one : R.string.got_one, last) : sent > 0 ? getString(R.string.sent_many, sent) : getString(R.string.got_many, got), wrong == null);
        now = null; percent = -1; tell(); synchronized (gate) { if (thread == null && jobs.isEmpty()) finish(); }
    }
    private String why(String w) {
        switch (w) { case "full": return getString(R.string.full); case "gone": return getString(R.string.gone); case "unknown": return getString(R.string.forgotten); default: return getString(R.string.refused); }
    }

    private Line enter(String what) throws IOException {
        Remote r = Remote.of(this); Line.Pc pc = r.pc(); if (pc == null) throw new Line.Refused("unknown"); Line l;
        try { l = Line.enter(r.nearby(), pc, what, null); }
        catch (Line.Refused e) { throw e; }
        catch (IOException e) { List<Nearby.Found> f = r.nearby().search(pc.print, 3000); if (f.isEmpty()) throw e; pc.host = f.get(0).host; pc.port = f.get(0).port; r.remember(pc); l = Line.enter(r.nearby(), pc, what, null); }
        synchronized (gate) { line = l; if (stopped) { l.close(); throw new IOException("stopped"); } } return l;
    }

    private String send(Job j) throws IOException {
        ContentResolver c = getContentResolver(); String name = null; long size = -1;
        try (Cursor q = c.query(j.from, new String[] {OpenableColumns.DISPLAY_NAME, OpenableColumns.SIZE}, null, null, null)) { if (q != null && q.moveToFirst()) { name = q.getString(0); if (!q.isNull(1)) size = q.getLong(1); } } catch (IllegalArgumentException | UnsupportedOperationException ignored) { } // not every app tells
        if (name == null) name = j.from.getLastPathSegment(); if (name == null) name = "File"; if (name.lastIndexOf('.') < 1) { String e = MimeTypeMap.getSingleton().getExtensionFromMimeType(c.getType(j.from)); if (e != null) name += "." + e; }
        String title = getString(R.string.sending, name); progress(title, 0, size, true);
        try (InputStream in = c.openInputStream(j.from)) {
            if (in == null) throw new FileNotFoundException(name);
            // Some apps are wrong about the size, for example when a photo is shared without its place. Then the PC only learns the end of it.
            long told = size; if (told == 0 || !"media".equals(j.from.getAuthority()) && !String.valueOf(j.from.getAuthority()).startsWith("com.android.")) told = -1;
            long all = size; return Transfer.send(enter("send"), name, told, in, (done, of) -> progress(title, done, all, false));
        }
    }

    private String fetch(Job j) throws IOException {
        String title = getString(R.string.getting, j.name); progress(title, 0, -1, true); Line l = enter("get"); JSONObject h = Transfer.ask(l, j.offer); long size = h.optLong("size"); String name = h.optString("name", j.name);
        ContentResolver c = getContentResolver(); ContentValues v = new ContentValues(); v.put(MediaStore.Downloads.DISPLAY_NAME, name); v.put(MediaStore.Downloads.MIME_TYPE, type(name)); v.put(MediaStore.Downloads.RELATIVE_PATH, Environment.DIRECTORY_DOWNLOADS); v.put(MediaStore.Downloads.IS_PENDING, 1);
        Uri to = c.insert(MediaStore.Downloads.EXTERNAL_CONTENT_URI, v); if (to == null) throw new IOException("no room"); boolean done = false;
        try {
            try (OutputStream out = c.openOutputStream(to)) { if (out == null) throw new IOException("no room"); Transfer.receive(l, size, out, (at, of) -> progress(title, at, of, false)); }
            v.clear(); v.put(MediaStore.Downloads.IS_PENDING, 0); c.update(to, v, null, null); done = true; Transfer.saved(l);
        } finally { if (!done) c.delete(to, null, null); }
        Intent open = new Intent(Intent.ACTION_VIEW).setDataAndType(to, type(name)).addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION | Intent.FLAG_ACTIVITY_NEW_TASK);
        notes.notify(next, new Notification.Builder(this, CHANNEL).setSmallIcon(R.drawable.ic_pill).setContentTitle(name).setContentText(getString(R.string.in_downloads)).setAutoCancel(true).setContentIntent(PendingIntent.getActivity(this, next, Intent.createChooser(open, name), PendingIntent.FLAG_IMMUTABLE)).build()); next++; return name;
    }
    private static String type(String name) { int dot = name.lastIndexOf('.'); String t = dot < 0 ? null : MimeTypeMap.getSingleton().getMimeTypeFromExtension(name.substring(dot + 1).toLowerCase(Locale.ROOT)); return t == null ? "application/octet-stream" : t; }

    private void progress(String title, long done, long all, boolean anyway) {
        long t = android.os.SystemClock.elapsedRealtime(); if (!anyway && t - shown < 400) return; shown = t; now = title; percent = all > 0 ? (int) Math.min(100, done * 100 / all) : -1; notes.notify(RUNNING, note(title, percent)); tell();
    }
    private Notification note(String title, int percent) {
        PendingIntent app = PendingIntent.getActivity(this, 0, new Intent(this, MainActivity.class), PendingIntent.FLAG_IMMUTABLE), stop = PendingIntent.getService(this, 1, new Intent(this, TransferService.class).setAction(STOP), PendingIntent.FLAG_IMMUTABLE);
        return new Notification.Builder(this, CHANNEL).setSmallIcon(R.drawable.ic_pill).setContentTitle(title).setProgress(100, Math.max(0, percent), percent < 0).setOngoing(true).setOnlyAlertOnce(true).setContentIntent(app).addAction(new Notification.Action.Builder(null, getString(R.string.cancel), stop).build()).build();
    }
}
