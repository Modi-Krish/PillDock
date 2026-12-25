using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text;

namespace PillDock
{
    // The download is packed to keep it small, but a packed program has to unpack itself into memory every time it runs. So the installed copy is written
    // out unpacked: twice the space on the disk, and a good deal less memory, because Windows then reads the parts it needs straight from the file.
    // The layout is the one .NET uses for single-file programs (Microsoft.NET.HostModel, bundle version 6).
    static class Bundle
    {
        // Eight bytes before this mark, the program keeps the place of its table of contents.
        static readonly byte[] mark = { 0x8b, 0x12, 0x02, 0xb9, 0x6a, 0x61, 0x20, 0x38, 0x72, 0x7b, 0x93, 0x02, 0x14, 0xd7, 0xa0, 0x32, 0x13, 0xf5, 0xb9, 0xe6, 0xef, 0xae, 0x33, 0x18, 0xee, 0x3b, 0x2d, 0xce, 0x24, 0xb3, 0x6a, 0xae };
        sealed class Part { public long At, Size, Packed; public byte Kind; public string Name; }

        // Writes an unpacked copy. If the file isn't packed, or isn't built the way this knows, it is simply copied.
        public static void Unpack(string from, string to)
        {
            try { if (Rewrite(from, to)) return; } catch (Exception ex) when (ex is InvalidDataException || ex is EndOfStreamException || ex is ArgumentException) { Log.Error("unpack", ex); }
            File.Copy(from, to, true);
        }

        static bool Rewrite(string from, string to)
        {
            using var f = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20); long pointer = Find(f) - 8; if (pointer < 0) return false;
            using var r = new BinaryReader(f, Encoding.UTF8, true); f.Position = pointer; long table = r.ReadInt64(); if (table <= pointer || table >= f.Length) return false;
            f.Position = table; uint major = r.ReadUInt32(), minor = r.ReadUInt32(); if (major != 6) return false; int count = r.ReadInt32(); if (count is < 1 or > 5000) return false; string id = r.ReadString(); long depsAt = r.ReadInt64(), depsSize = r.ReadInt64(), configAt = r.ReadInt64(), configSize = r.ReadInt64(); ulong flags = r.ReadUInt64();
            var parts = new List<Part>(); bool packed = false; long first = table; for (int i = 0; i < count; i++) { var p = new Part { At = r.ReadInt64(), Size = r.ReadInt64(), Packed = r.ReadInt64(), Kind = r.ReadByte(), Name = r.ReadString() }; if (p.At <= pointer || p.At + (p.Packed > 0 ? p.Packed : p.Size) > f.Length) return false; packed |= p.Packed > 0; first = Math.Min(first, p.At); parts.Add(p); }
            if (!packed) return false;

            using var o = new FileStream(to, FileMode.Create, FileAccess.ReadWrite, FileShare.None, 1 << 20); f.Position = 0; Copy(f, o, first); long newDeps = 0, newConfig = 0;
            foreach (var p in parts)
            {
                if (p.Kind == 1) while (o.Position % 4096 != 0) o.WriteByte(0); // assemblies start on a page of their own, or Windows couldn't map them
                long at = o.Position; f.Position = p.At;
                if (p.Packed > 0) { using var d = new DeflateStream(new Slice(f, p.Packed), CompressionMode.Decompress); d.CopyTo(o, 1 << 18); } else Copy(f, o, p.Size);
                if (o.Position - at != p.Size) throw new InvalidDataException(p.Name + " has the wrong size"); if (p.At == depsAt && depsSize > 0) newDeps = at; if (p.At == configAt && configSize > 0) newConfig = at; p.At = at; p.Packed = 0;
            }
            long now = o.Position; using (var w = new BinaryWriter(o, Encoding.UTF8, true))
            {
                w.Write(major); w.Write(minor); w.Write(count); w.Write(id); w.Write(newDeps); w.Write(depsSize); w.Write(newConfig); w.Write(configSize); w.Write(flags);
                foreach (var p in parts) { w.Write(p.At); w.Write(p.Size); w.Write(p.Packed); w.Write(p.Kind); w.Write(p.Name); } w.Flush(); o.Position = pointer; w.Write(now);
            }
            return true;
        }

        static void Copy(Stream from, Stream to, long bytes) { var b = new byte[1 << 18]; while (bytes > 0) { int n = from.Read(b, 0, (int)Math.Min(b.Length, bytes)); if (n == 0) throw new EndOfStreamException(); to.Write(b, 0, n); bytes -= n; } }
        static long Find(Stream f)
        {
            const int Step = 1 << 20; var b = new byte[Step + 32]; long at = 0; f.Position = 0; int have = f.Read(b, 0, b.Length);
            while (have >= mark.Length) { int i = b.AsSpan(0, have).IndexOf(mark); if (i >= 0) return at + i; if (have < b.Length) return -1; at += Step; f.Position = at; have = f.Read(b, 0, b.Length); }
            return -1;
        }
        // One part of the file, for the unpacker to read to its end.
        sealed class Slice : Stream
        {
            readonly Stream f; long left; public Slice(Stream f, long size) { this.f = f; left = size; }
            public override int Read(byte[] b, int at, int n) { n = f.Read(b, at, (int)Math.Min(n, left)); left -= n; return n; }
            public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => false; public override long Length => throw new NotSupportedException(); public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
            public override void Flush() { } public override long Seek(long o, SeekOrigin w) => throw new NotSupportedException(); public override void SetLength(long v) => throw new NotSupportedException(); public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
        }
    }
}
