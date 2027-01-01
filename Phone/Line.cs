using System;
using System.Buffers.Binary;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace PillDock.Phone
{
    // What PillDock and its Android app say to each other, over an encrypted connection: one byte for the kind, four for the length, then that many bytes.
    // Kind 1 is a message in JSON, kind 2 a piece of a file. The other half of this is android/app/src/main/java/.../Line.java.
    sealed class Line : IDisposable
    {
        public const int Port = 47611, Piece = 64 * 1024;
        const byte MESSAGE = 1, DATA = 2; const int Most = 256 * 1024;
        readonly Stream s; readonly SemaphoreSlim writing = new SemaphoreSlim(1, 1); readonly byte[] head = new byte[5];
        // Somebody who hasn't said who they are yet gets little room and little time.
        public int Room = 4096; public TimeSpan Patience = TimeSpan.FromSeconds(10);

        public Line(Stream s) { this.s = s; }

        // The next message or piece of a file. Null when the other side has hung up.
        public async Task<(JsonObject message, byte[] data)?> Read(CancellationToken stop)
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop); limit.CancelAfter(Patience);
            int got = await s.ReadAtLeastAsync(head, 5, false, limit.Token); if (got == 0) return null; if (got < 5) throw new EndOfStreamException();
            int length = BinaryPrimitives.ReadInt32BigEndian(head.AsSpan(1)); if (length < 0 || length > Math.Min(Room, head[0] == DATA ? Piece : Most)) throw new InvalidDataException("too long");
            var b = new byte[length]; await s.ReadExactlyAsync(b, limit.Token);
            if (head[0] == DATA) return (null, b); if (head[0] != MESSAGE) throw new InvalidDataException("unknown kind");
            return (JsonNode.Parse(b) as JsonObject ?? throw new InvalidDataException("not a message"), null);
        }
        public async Task<JsonObject> Message(CancellationToken stop) { var r = await Read(stop); if (r == null) throw new EndOfStreamException(); return r.Value.message ?? throw new InvalidDataException("a message was expected"); }

        public Task Say(JsonObject m, CancellationToken stop = default) => Write(MESSAGE, JsonSerializer.SerializeToUtf8Bytes(m), stop);
        public Task Send(ReadOnlyMemory<byte> piece, CancellationToken stop = default) => Write(DATA, piece, stop);
        async Task Write(byte kind, ReadOnlyMemory<byte> b, CancellationToken stop)
        {
            var all = new byte[5 + b.Length]; all[0] = kind; BinaryPrimitives.WriteInt32BigEndian(all.AsSpan(1), b.Length); b.CopyTo(all.AsMemory(5));
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(stop); limit.CancelAfter(TimeSpan.FromSeconds(30)); // a phone that went to sleep doesn't take anything any more
            await writing.WaitAsync(limit.Token); try { await s.WriteAsync(all, limit.Token); await s.FlushAsync(limit.Token); } finally { writing.Release(); }
        }
        public void Dispose() => s.Dispose();

        public static string Text(JsonObject m, string name) => m[name] is JsonValue v && v.TryGetValue(out string t) ? t : null;
        public static long Number(JsonObject m, string name, long fallback = 0) => m[name] is JsonValue v ? v.TryGetValue(out long n) ? n : v.TryGetValue(out double d) && Math.Abs(d) < 1e15 ? (long)d : fallback : fallback;
        public static bool Flag(JsonObject m, string name) => m[name] is JsonValue v && v.TryGetValue(out bool b) && b;
    }
}
