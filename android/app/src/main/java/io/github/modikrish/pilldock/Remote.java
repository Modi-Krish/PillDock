package io.github.modikrish.pilldock;

import android.content.Context;
import android.content.SharedPreferences;
import android.os.Handler;
import android.os.Looper;
import java.io.IOException;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.List;
import org.json.JSONException;
import org.json.JSONObject;

/** The line to the PC while the app is open. It comes back by itself, also when the PC has got another address. */
final class Remote {
    enum State { ALONE, SEARCHING, HERE, FORGOTTEN }
    interface Watcher { void changed(); void heard(JSONObject m); }

    private static Remote shared;
    static synchronized Remote of(Context c) { if (shared == null) shared = new Remote(c.getApplicationContext()); return shared; }

    private final SharedPreferences prefs; private final Nearby nearby; private final Handler main = new Handler(Looper.getMainLooper());
    private final Object gate = new Object(); private final ArrayDeque<JSONObject> queue = new ArrayDeque<>(); private final List<JSONObject> later = new ArrayList<>();
    private Line.Pc pc; private Thread thread; private Line line; private volatile boolean wanted; private Watcher watcher; private volatile State state = State.ALONE; private volatile boolean locked, radio; private volatile JSONObject pc0 = new JSONObject();

    private Remote(Context c) {
        prefs = c.getSharedPreferences("pc", Context.MODE_PRIVATE); nearby = new Nearby(c); String s = prefs.getString("pc", null);
        if (s != null) try { pc = Line.Pc.from(new JSONObject(s)); } catch (JSONException ignored) { }
    }

    Line.Pc pc() { synchronized (gate) { return pc; } }
    Nearby nearby() { return nearby; }
    State state() { return state; }
    boolean locked() { return locked; }
    /** Whether it goes by Bluetooth just now. */
    boolean radio() { return radio; }
    /** What the PC last told of itself: volume, muted, and the song. */
    JSONObject now() { return pc0; }
    void watch(Watcher w) { watcher = w; }
    void remember(Line.Pc p) { synchronized (gate) { pc = p; } prefs.edit().putString("pc", p.toJson().toString()).apply(); }
    void forget() { stop(); synchronized (gate) { pc = null; later.clear(); } prefs.edit().clear().apply(); set(State.ALONE); }

    void start() {
        synchronized (gate) { if (pc == null || wanted && thread != null && thread.isAlive()) return; wanted = true; Thread t = new Thread(this::run, "Remote"); thread = t; t.start(); }
    }
    void stop() { Line l; synchronized (gate) { wanted = false; l = line; if (thread != null) thread.interrupt(); thread = null; gate.notifyAll(); } if (l != null) new Thread(l::close).start(); } // closing talks to the network

    private boolean mine() { synchronized (gate) { return wanted && thread == Thread.currentThread(); } }
    private void set(State s) { if (state == s) return; state = s; tell(); }
    private void tell() { main.post(() -> { if (watcher != null) watcher.changed(); }); }

    private void run() {
        int misses = 0;
        while (mine()) {
            Line.Pc p = pc(); if (p == null) return; set(State.SEARCHING);
            try {
                JSONObject[] hello = new JSONObject[1]; boolean[] air = new boolean[1];
                try (Line l = nearby.enter(p, "control", hello, air, () -> { if (pc() == p) remember(p); })) {
                    misses = 0; radio = air[0]; l.patience(20000); told(hello[0]);
                    synchronized (gate) { if (!wanted || thread != Thread.currentThread()) return; line = l; queue.clear(); queue.addAll(later); later.clear(); }
                    set(State.HERE); tell(); Thread out = new Thread(() -> send(l), "Remote out"); out.start();
                    try { while (true) hear(l.message()); } finally { synchronized (gate) { line = null; queue.clear(); gate.notifyAll(); } }
                }
            } catch (Line.Refused e) { if ("unknown".equals(e.why)) { set(State.FORGOTTEN); return; } }
            catch (IOException e) { if (!mine()) return; set(State.SEARCHING); }
            try { Thread.sleep(Math.min(5000, 400L * ++misses)); } catch (InterruptedException e) { return; }
        }
    }

    private void told(JSONObject m) { locked = m.optBoolean("locked"); pc0 = m; }
    private void hear(JSONObject m) {
        String t = m.optString("t"); if (t.equals("pong")) return; if (t.equals("state")) { told(m); tell(); return; }
        main.post(() -> { if (watcher != null) watcher.heard(m); });
    }

    private void send(Line l) {
        try {
            long asked = 0;
            while (true) {
                // The PC only ever answers, so it is asked every few seconds, also in the middle of moving the mouse.
                long now = android.os.SystemClock.elapsedRealtime(); if (now - asked >= 5000) { asked = now; l.say(Line.of("t", "ping")); }
                JSONObject m; synchronized (gate) { if (queue.isEmpty() && line == l) gate.wait(Math.max(1, asked + 5000 - now)); if (line != l) return; m = queue.poll(); }
                if (m != null) l.say(m);
            }
        } catch (IOException | InterruptedException e) { l.close(); }
    }

    /** Something to do now, or not at all: nobody wants a click that comes half a minute late. */
    void say(Object... m) { synchronized (gate) { if (line == null) return; queue.add(Line.of(m)); gate.notifyAll(); } }
    /** Something worth waiting for the connection. */
    void sayLater(Object... m) { synchronized (gate) { if (line == null) { later.add(Line.of(m)); return; } } say(m); }
    void move(int x, int y) { add("move", x, y); }
    void wheel(int x, int y) { add("wheel", x, y); }
    /** Of a slider on the move only the newest place matters. */
    void volume(int v) { synchronized (gate) { if (line == null) return; JSONObject last = queue.peekLast(); if (last != null && "volume".equals(last.optString("t"))) queue.pollLast(); queue.add(Line.of("t", "volume", "v", v)); gate.notifyAll(); } }
    /** Movements that haven't left yet become one, so a slow network makes the pointer coarser but never late. */
    private void add(String what, int x, int y) {
        synchronized (gate) {
            if (line == null) return; JSONObject last = queue.peekLast();
            if (last != null && what.equals(last.optString("t"))) { queue.pollLast(); x += last.optInt("x"); y += last.optInt("y"); } queue.add(Line.of("t", what, "x", x, "y", y)); gate.notifyAll();
        }
    }
    /** Changes a setting. Of a slider on the move only the newest place matters. */
    void set(String id, Object value) { synchronized (gate) { if (line == null) return; JSONObject last = queue.peekLast(); if (last != null && "set".equals(last.optString("t")) && id.equals(last.optString("id"))) queue.pollLast(); queue.add(Line.of("t", "set", "id", id, "value", value)); gate.notifyAll(); } }
    /** Puts the pointer on a place of a screen, in parts of its size. */
    void point(int screen, float x, float y) { synchronized (gate) { if (line == null) return; JSONObject last = queue.peekLast(); if (last != null && "point".equals(last.optString("t"))) queue.pollLast(); queue.add(Line.of("t", "point", "screen", screen, "x", Math.round(Math.max(0, Math.min(1, x)) * 65535), "y", Math.round(Math.max(0, Math.min(1, y)) * 65535))); gate.notifyAll(); } }
    void key(String k, String... with) { say("t", "key", "k", k, "with", new org.json.JSONArray(java.util.Arrays.asList(with))); }
    void act(String what) { say("t", "do", "w", what); }
}
