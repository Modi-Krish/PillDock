package io.github.modikrish.pilldock;

import java.io.Closeable;
import java.io.DataInputStream;
import java.io.DataOutputStream;
import java.io.BufferedInputStream;
import java.io.BufferedOutputStream;
import java.io.EOFException;
import java.io.IOException;
import java.net.Socket;
import java.nio.charset.StandardCharsets;
import java.security.GeneralSecurityException;
import java.security.MessageDigest;
import java.security.cert.CertificateException;
import java.security.cert.X509Certificate;
import javax.crypto.Mac;
import javax.crypto.SecretKeyFactory;
import javax.crypto.spec.PBEKeySpec;
import javax.crypto.spec.SecretKeySpec;
import javax.net.ssl.SSLContext;
import javax.net.ssl.SSLSocket;
import javax.net.ssl.TrustManager;
import javax.net.ssl.X509TrustManager;
import org.json.JSONException;
import org.json.JSONObject;

/**
 * One encrypted connection to PillDock: one byte for the kind, four for the length, then that many bytes. Kind 1 is a message in JSON, kind 2 a piece of a file.
 * The other half of this is Phone/Line.cs. Nothing here needs Android, so it can be tried on any computer.
 */
final class Line implements Closeable {
    static final int PORT = 47611, PIECE = 64 * 1024;
    private static final int MESSAGE = 1, DATA = 2, MOST = 256 * 1024;

    /** Gets through to an address, by whatever way. */
    interface Sockets { Socket open(String host, int port) throws IOException; }

    /** The PC answered, and said no. */
    static final class Refused extends IOException {
        final String why;
        Refused(String why) { super(why); this.why = why; }
    }

    private final SSLSocket socket; private final DataInputStream in; private final DataOutputStream out;
    /** What the PC showed of itself, as a fingerprint. */
    final String print;

    private Line(SSLSocket socket, String print) throws IOException {
        this.socket = socket; this.print = print;
        in = new DataInputStream(new BufferedInputStream(socket.getInputStream(), PIECE)); out = new DataOutputStream(new BufferedOutputStream(socket.getOutputStream(), PIECE + 5));
    }

    /** Connects. With "print", only to the PC that has exactly this certificate; without, to anybody, who then has to prove to know the code. */
    static Line open(Sockets sockets, String host, int port, String print) throws IOException {
        final String[] seen = new String[1];
        X509TrustManager only = new X509TrustManager() {
            @Override public void checkClientTrusted(X509Certificate[] c, String a) throws CertificateException { throw new CertificateException("not for servers"); }
            @Override public void checkServerTrusted(X509Certificate[] c, String a) throws CertificateException {
                if (c == null || c.length == 0) throw new CertificateException("no certificate");
                seen[0] = hex(digest(c[0].getEncoded())); if (print != null && !print.equals(seen[0])) throw new CertificateException("another PC");
            }
            @Override public X509Certificate[] getAcceptedIssuers() { return new X509Certificate[0]; }
        };
        Socket plain = sockets.open(host, port); boolean done = false;
        try {
            plain.setTcpNoDelay(true); plain.setSoTimeout(10000);
            SSLContext tls = SSLContext.getInstance("TLS"); tls.init(null, new TrustManager[] {only}, null);
            SSLSocket s = (SSLSocket) tls.getSocketFactory().createSocket(plain, "pilldock", port, true); s.startHandshake();
            if (seen[0] == null) throw new IOException("the PC didn't show who it is");
            Line l = new Line(s, seen[0]); done = true; return l;
        } catch (GeneralSecurityException e) { throw new IOException(e); }
        finally { if (!done) try { plain.close(); } catch (IOException ignored) { } }
    }

    void patience(int ms) throws IOException { socket.setSoTimeout(ms); }

    synchronized void say(JSONObject m) throws IOException { write(MESSAGE, m.toString().getBytes(StandardCharsets.UTF_8), -1); }
    /** A message and what belongs to it, with nothing in between. */
    synchronized void say(JSONObject m, byte[] with) throws IOException { say(m); for (int i = 0; i < with.length; i += PIECE) { int n = Math.min(PIECE, with.length - i); out.writeByte(DATA); out.writeInt(n); out.write(with, i, n); } out.flush(); }
    synchronized void send(byte[] piece, int length) throws IOException { write(DATA, piece, length); }
    private void write(int kind, byte[] b, int length) throws IOException { int n = length < 0 ? b.length : length; out.writeByte(kind); out.writeInt(n); out.write(b, 0, n); out.flush(); }

    /** Either a JSONObject or a byte[] with a piece of a file. */
    Object read() throws IOException {
        int kind = in.readUnsignedByte(), length = in.readInt(); if (length < 0 || length > (kind == DATA ? PIECE : MOST)) throw new IOException("too long");
        byte[] b = new byte[length]; in.readFully(b); if (kind == DATA) return b; if (kind != MESSAGE) throw new IOException("unknown kind");
        try { return new JSONObject(new String(b, StandardCharsets.UTF_8)); } catch (JSONException e) { throw new IOException(e); }
    }
    /** So many bytes, which come in pieces. */
    byte[] bytes(int size) throws IOException {
        if (size < 0 || size > 16 << 20) throw new IOException("too large"); byte[] all = new byte[size]; int got = 0;
        while (got < size) { Object o = read(); if (!(o instanceof byte[]) || got + ((byte[]) o).length > size) throw new IOException("cut off"); System.arraycopy(o, 0, all, got, ((byte[]) o).length); got += ((byte[]) o).length; } return all;
    }
    JSONObject message() throws IOException {
        Object o = read(); if (!(o instanceof JSONObject)) throw new IOException("a message was expected"); JSONObject m = (JSONObject) o;
        if ("no".equals(m.optString("t"))) throw new Refused(m.optString("why")); return m;
    }

    @Override public void close() { try { socket.close(); } catch (IOException ignored) { } }

    // ---- getting to know each other, see Phone/Trust.cs

    /** A PC this phone is paired with. */
    static final class Pc {
        String name, host = "", print, id, key, bt = ""; int port = PORT; // either of host and bt may be unknown
        JSONObject toJson() { return of("name", name, "host", host, "port", port, "print", print, "id", id, "key", key, "bt", bt); }
        static Pc from(JSONObject o) { Pc p = new Pc(); p.name = o.optString("name"); p.host = o.optString("host"); p.port = o.optInt("port", PORT); p.print = o.optString("print"); p.id = o.optString("id"); p.key = o.optString("key"); p.bt = o.optString("bt"); return p; }
    }

    /** Pairs with the code the PC shows. The code isn't sent, only a proof of knowing it, and the PC has to prove the same. */
    static Pc pair(Sockets sockets, String host, int port, String code, String phone) throws IOException {
        try (Line l = open(sockets, host, port, null)) {
            byte[] secret = secret(code, l.print); l.say(of("t", "pair", "name", phone, "proof", proof(secret, "phone"))); JSONObject m = l.message();
            if (!"paired".equals(m.optString("t")) || !MessageDigest.isEqual(proof(secret, "pc").getBytes(StandardCharsets.UTF_8), m.optString("proof").getBytes(StandardCharsets.UTF_8))) throw new Refused("stranger");
            Pc p = new Pc(); p.name = m.optString("name"); p.host = host; p.port = port; p.print = l.print; p.id = m.optString("id"); p.key = m.optString("key"); p.bt = m.optString("bt"); return p;
        }
    }

    /** Connects to a PC this phone knows. "what" is control, send or get. The PC's answer is put into "hello". */
    static Line enter(Sockets sockets, Pc pc, String what, JSONObject[] hello) throws IOException {
        Line l = open(sockets, pc.host, pc.port, pc.print); boolean done = false;
        try { l.say(of("t", "hello", "id", pc.id, "key", pc.key, "for", what)); JSONObject m = l.message(); if (hello != null) hello[0] = m; done = true; return l; } finally { if (!done) l.close(); }
    }

    /** Capitals, and only letters that can be in a code. */
    static String tidy(String code) { return code.toUpperCase(java.util.Locale.ROOT).replaceAll("[^2-9A-HJ-NP-Z]", ""); }

    static byte[] secret(String code, String print) throws IOException {
        try { return SecretKeyFactory.getInstance("PBKDF2WithHmacSHA256").generateSecret(new PBEKeySpec(code.toCharArray(), ("PillDock " + print).getBytes(StandardCharsets.UTF_8), 200_000, 256)).getEncoded(); } catch (GeneralSecurityException e) { throw new IOException(e); }
    }
    static String proof(byte[] secret, String side) throws IOException {
        try { Mac m = Mac.getInstance("HmacSHA256"); m.init(new SecretKeySpec(secret, "HmacSHA256")); return hex(m.doFinal(side.getBytes(StandardCharsets.UTF_8))); } catch (GeneralSecurityException e) { throw new IOException(e); }
    }
    private static byte[] digest(byte[] b) throws CertificateException { try { return MessageDigest.getInstance("SHA-256").digest(b); } catch (GeneralSecurityException e) { throw new CertificateException(e); } }
    private static String hex(byte[] b) { StringBuilder s = new StringBuilder(); for (byte x : b) s.append(Character.forDigit(x >> 4 & 15, 16)).append(Character.forDigit(x & 15, 16)); return s.toString(); }

    /** A message from names and values in turn. */
    static JSONObject of(Object... all) {
        try { JSONObject o = new JSONObject(); for (int i = 0; i < all.length; i += 2) o.put((String) all[i], all[i + 1]); return o; } catch (JSONException e) { throw new IllegalArgumentException(e); }
    }
}
