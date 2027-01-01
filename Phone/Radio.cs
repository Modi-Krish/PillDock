using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Networking.Sockets;

namespace PillDock.Phone
{
    // The way in by Bluetooth, for when there is no Wi-Fi to share. It only carries the bytes: what is said over it is encrypted and checked exactly as in the
    // network. Between two devices each service takes one connection at a time, so files have a service of their own and never keep the mouse waiting.
    sealed class Radio : IDisposable
    {
        // The same two as in android/.../Bluetooth.java.
        static readonly Guid[] services = { new Guid("7b0d5c1e-3f5a-4c0e-9d57-50494c4c0001"), new Guid("7b0d5c1e-3f5a-4c0e-9d57-50494c4c0002") };
        readonly List<(RfcommServiceProvider service, StreamSocketListener listener)> open = new List<(RfcommServiceProvider, StreamSocketListener)>();
        public string Address { get; private set; }

        // Null when this PC has no Bluetooth that can do this.
        public static async Task<Radio> Open(Action<Stream, IDisposable> came)
        {
            var a = await BluetoothAdapter.GetDefaultAsync(); if (a == null || !a.IsClassicSupported) return null;
            var r = new Radio { Address = string.Join(":", Enumerable.Range(0, 6).Select(i => (a.BluetoothAddress >> 8 * (5 - i) & 0xFF).ToString("X2"))) };
            try
            {
                foreach (var id in services)
                {
                    var service = await RfcommServiceProvider.CreateAsync(RfcommServiceId.FromUuid(id)); var l = new StreamSocketListener(); l.ConnectionReceived += (s, e) => came(new Both(e.Socket), e.Socket);
                    await l.BindServiceNameAsync(service.ServiceId.AsString(), SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication); service.StartAdvertising(l, false); r.open.Add((service, l));
                }
                return r;
            }
            catch { r.Dispose(); throw; }
        }
        public void Dispose() { foreach (var (service, l) in open) { try { service.StopAdvertising(); } catch (Exception ex) { Log.Error("bluetooth", ex); } l.Dispose(); } open.Clear(); } // it may have been switched off meanwhile

        // Windows gives two streams, one for each direction.
        sealed class Both : Stream
        {
            readonly StreamSocket socket; readonly Stream from, to; public Both(StreamSocket s) { socket = s; from = s.InputStream.AsStreamForRead(0); to = s.OutputStream.AsStreamForWrite(0); }
            public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken stop = default) => from.ReadAsync(b, stop); public override Task<int> ReadAsync(byte[] b, int at, int n, CancellationToken stop) => from.ReadAsync(b, at, n, stop); public override int Read(byte[] b, int at, int n) => from.Read(b, at, n);
            public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken stop = default) => to.WriteAsync(b, stop); public override Task WriteAsync(byte[] b, int at, int n, CancellationToken stop) => to.WriteAsync(b, at, n, stop); public override void Write(byte[] b, int at, int n) => to.Write(b, at, n);
            public override Task FlushAsync(CancellationToken stop) => to.FlushAsync(stop); public override void Flush() => to.Flush(); protected override void Dispose(bool all) { if (all) socket.Dispose(); base.Dispose(all); }
            public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); } public override long Seek(long o, SeekOrigin w) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException();
        }
    }
}
