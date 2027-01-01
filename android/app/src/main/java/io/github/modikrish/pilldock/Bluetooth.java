package io.github.modikrish.pilldock;

import android.Manifest;
import android.annotation.SuppressLint;
import android.bluetooth.BluetoothAdapter;
import android.bluetooth.BluetoothClass;
import android.bluetooth.BluetoothDevice;
import android.bluetooth.BluetoothManager;
import android.bluetooth.BluetoothSocket;
import android.content.Context;
import android.content.pm.PackageManager;
import android.os.Build;
import java.io.IOException;
import java.net.Socket;
import java.util.ArrayList;
import java.util.List;
import java.util.UUID;

/** The way to the PC by Bluetooth. Only to computers this phone is already paired with in Android's own settings, so it never has to look around. */
@SuppressLint("MissingPermission") // asked for in allowed(), before anything else
final class Bluetooth {
    // The same two as in Phone/Radio.cs.
    private static final UUID CONTROL = UUID.fromString("7b0d5c1e-3f5a-4c0e-9d57-50494c4c0001"), FILES = UUID.fromString("7b0d5c1e-3f5a-4c0e-9d57-50494c4c0002");
    private Bluetooth() { }

    private static BluetoothAdapter adapter(Context c) { BluetoothManager m = c.getSystemService(BluetoothManager.class); return m == null ? null : m.getAdapter(); }
    static boolean exists(Context c) { return adapter(c) != null; }
    static boolean allowed(Context c) { return Build.VERSION.SDK_INT < 31 || c.checkSelfPermission(Manifest.permission.BLUETOOTH_CONNECT) == PackageManager.PERMISSION_GRANTED; }
    static boolean on(Context c) { BluetoothAdapter a = adapter(c); return a != null && a.isEnabled(); }

    /** The computers this phone is paired with. Those that don't say what they are come last. */
    static List<Nearby.Found> computers(Context c) {
        List<Nearby.Found> sure = new ArrayList<>(), maybe = new ArrayList<>(); if (!allowed(c) || !on(c)) return sure;
        for (BluetoothDevice d : adapter(c).getBondedDevices()) {
            BluetoothClass k = d.getBluetoothClass(); int kind = k == null ? BluetoothClass.Device.Major.UNCATEGORIZED : k.getMajorDeviceClass(); boolean pc = kind == BluetoothClass.Device.Major.COMPUTER; if (!pc && kind != BluetoothClass.Device.Major.UNCATEGORIZED && kind != BluetoothClass.Device.Major.MISC) continue;
            Nearby.Found f = new Nearby.Found(); f.name = d.getName() == null ? d.getAddress() : d.getName(); f.bt = f.print = d.getAddress(); (pc ? sure : maybe).add(f);
        }
        sure.addAll(maybe); return sure;
    }
    static boolean paired(Context c, String address) { if (!allowed(c) || !on(c) || address.isEmpty()) return false; for (BluetoothDevice d : adapter(c).getBondedDevices()) if (d.getAddress().equalsIgnoreCase(address)) return true; return false; }

    static Socket open(Context c, String address, boolean files) throws IOException {
        if (!paired(c, address)) throw new IOException("not paired by Bluetooth");
        BluetoothSocket s = adapter(c).getRemoteDevice(address.toUpperCase(java.util.Locale.ROOT)).createRfcommSocketToServiceRecord(files ? FILES : CONTROL); boolean done = false;
        try { s.connect(); Socket all = Bridge.over(s.getInputStream(), s.getOutputStream(), s, files ? 64 * 1024 : 8 * 1024); done = true; return all; } catch (SecurityException e) { throw new IOException(e); } finally { if (!done) s.close(); }
    }
}
