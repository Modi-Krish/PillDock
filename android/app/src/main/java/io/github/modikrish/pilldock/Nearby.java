package io.github.modikrish.pilldock;

import android.content.Context;
import android.net.ConnectivityManager;
import android.net.Network;
import android.net.NetworkCapabilities;
import java.io.IOException;
import java.net.DatagramPacket;
import java.net.DatagramSocket;
import java.net.InetAddress;
import java.net.InterfaceAddress;
import java.net.NetworkInterface;
import java.net.Socket;
import java.net.SocketTimeoutException;
import java.nio.charset.StandardCharsets;
import java.util.ArrayList;
import java.util.Collections;
import java.util.LinkedHashMap;
import java.util.LinkedHashSet;
import java.util.List;
import java.util.Map;
import java.util.Set;
import org.json.JSONException;
import org.json.JSONObject;

/** The way to PCs in the same network, and the search for them. */
final class Nearby implements Line.Sockets {
    static final class Found { String name, host, print; int port; final long seen = android.os.SystemClock.elapsedRealtime(); }
    private final Context context;
    Nearby(Context c) { context = c.getApplicationContext(); }

    /** The Wi-Fi, also when it has no internet and Android would rather use mobile data. Null when this phone is the hotspot itself. */
    @SuppressWarnings("deprecation") private Network wifi() {
        ConnectivityManager m = context.getSystemService(ConnectivityManager.class);
        for (Network n : m.getAllNetworks()) { NetworkCapabilities c = m.getNetworkCapabilities(n); if (c != null && !c.hasTransport(NetworkCapabilities.TRANSPORT_VPN) && (c.hasTransport(NetworkCapabilities.TRANSPORT_WIFI) || c.hasTransport(NetworkCapabilities.TRANSPORT_ETHERNET))) return n; }
        return null;
    }
    @Override public Socket make() throws IOException { Socket s = new Socket(); Network n = wifi(); if (n != null) n.bindSocket(s); return s; }

    /** Asks around for a moment. With "print" only the PC with this certificate answers, without it every PC that shows a code. */
    List<Found> search(String print, int ms) {
        Map<String, Found> all = new LinkedHashMap<>();
        try (DatagramSocket s = new DatagramSocket()) {
            Network n = wifi(); if (n != null) n.bindSocket(s); s.setBroadcast(true);
            byte[] ask = (print == null ? Line.of("pilldock", 1) : Line.of("pilldock", 1, "print", print)).toString().getBytes(StandardCharsets.UTF_8);
            long end = System.currentTimeMillis() + ms, next = 0; byte[] room = new byte[1024];
            while (true) {
                long now = System.currentTimeMillis(); if (now >= end) break;
                if (now >= next) { for (InetAddress a : everybody()) try { s.send(new DatagramPacket(ask, ask.length, a, Line.PORT)); } catch (IOException ignored) { } next = now + 500; } // one may get lost
                s.setSoTimeout((int) Math.max(1, Math.min(end, next) - now)); DatagramPacket r = new DatagramPacket(room, room.length);
                try { s.receive(r); } catch (SocketTimeoutException e) { continue; }
                try {
                    JSONObject o = new JSONObject(new String(r.getData(), 0, r.getLength(), StandardCharsets.UTF_8)); Found f = new Found(); f.name = o.getString("name"); f.print = o.getString("print"); f.port = o.getInt("port"); f.host = r.getAddress().getHostAddress();
                    if (print != null && !print.equals(f.print)) continue; all.put(f.print, f); if (print != null) break;
                } catch (JSONException ignored) { }
            }
        } catch (IOException ignored) { } // no network just now
        return new ArrayList<>(all.values());
    }
    private static Set<InetAddress> everybody() throws IOException {
        Set<InetAddress> all = new LinkedHashSet<>(); all.add(InetAddress.getByName("255.255.255.255"));
        for (NetworkInterface i : Collections.list(NetworkInterface.getNetworkInterfaces())) if (i.isUp() && !i.isLoopback()) for (InterfaceAddress a : i.getInterfaceAddresses()) if (a.getBroadcast() != null) all.add(a.getBroadcast());
        return all;
    }
}
