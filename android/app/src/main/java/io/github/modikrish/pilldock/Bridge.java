package io.github.modikrish.pilldock;

import java.io.Closeable;
import java.io.IOException;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.InetAddress;
import java.net.InetSocketAddress;
import java.net.ServerSocket;
import java.net.Socket;

/**
 * Makes an ordinary socket out of two streams, because encryption on Android wants one and Bluetooth doesn't have any. The way through this phone itself
 * carries only what is encrypted already.
 */
final class Bridge {
    private Bridge() { }

    /** "room" is how much may be under way inside: little for the mouse, so that it never lags behind. */
    static Socket over(InputStream in, OutputStream out, Closeable end, int room) throws IOException {
        InetAddress self = InetAddress.getByAddress(new byte[] {127, 0, 0, 1}); Socket near = new Socket(), far = null; boolean done = false;
        try (ServerSocket door = new ServerSocket()) {
            door.setReceiveBufferSize(room); door.bind(new InetSocketAddress(self, 0), 2); door.setSoTimeout(3000); near.setSendBufferSize(room); near.setReceiveBufferSize(room); near.connect(door.getLocalSocketAddress(), 3000);
            while (far == null) { Socket s = door.accept(); if (s.getPort() == near.getLocalPort()) far = s; else s.close(); } // nobody but ourselves
            far.setSendBufferSize(room); far.setTcpNoDelay(true); Socket f = far; Closeable all = () -> { try { f.close(); } finally { end.close(); } }; pump(in, f.getOutputStream(), all, "in"); pump(f.getInputStream(), out, all, "out"); done = true; return near;
        } finally { if (!done) { near.close(); if (far != null) far.close(); end.close(); } }
    }
    private static void pump(InputStream from, OutputStream to, Closeable end, String name) {
        Thread t = new Thread(() -> { byte[] b = new byte[16 * 1024]; try { int n; while ((n = from.read(b)) >= 0) { to.write(b, 0, n); to.flush(); } } catch (IOException ignored) { } finally { try { end.close(); } catch (IOException ignored) { } } }, "Bridge " + name); t.setDaemon(true); t.start();
    }
}
