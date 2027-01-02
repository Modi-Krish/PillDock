package io.github.modikrish.pilldock;

import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import org.json.JSONObject;

/** Files over a {@link Line}. Needs nothing of Android either. */
final class Transfer {
    private Transfer() { }
    interface Progress { void at(long done, long all); }

    /** Sends one file and returns the name it got on the PC. "size" is -1 when nobody knows. */
    static String send(Line l, String name, long size, InputStream from, Progress p) throws IOException {
        l.patience(60000); l.say(Line.of("t", "file", "name", name, "size", size)); l.message();
        byte[] b = new byte[Line.PIECE]; long done = 0; int n;
        while ((n = from.read(b)) >= 0) { if (n == 0) continue; l.send(b, n); done += n; p.at(done, size); }
        l.say(Line.of("t", "end")); return l.message().optString("name", name);
    }

    /** Asks for a file the PC has offered. Call {@link #receive} next, and {@link #saved} once it is safely stored. */
    static JSONObject ask(Line l, String id) throws IOException { l.patience(60000); l.say(Line.of("t", "get", "id", id)); return l.message(); }
    static void receive(Line l, long size, OutputStream to, Progress p) throws IOException {
        long done = 0;
        while (true) {
            Object o = l.read(); if (o instanceof byte[]) { to.write((byte[]) o); done += ((byte[]) o).length; p.at(done, size); continue; }
            if (!"end".equals(((JSONObject) o).optString("t"))) throw new IOException("cut off"); if (done != size) throw new IOException("incomplete"); return;
        }
    }
    static void saved(Line l) throws IOException { l.say(Line.of("t", "saved")); }
}
