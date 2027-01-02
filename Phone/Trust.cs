using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace PillDock.Phone
{
    // A phone that may come in. Only a hash of its key is kept, so this list is of no use to anybody who reads it.
    sealed class Paired { public string Id { get; set; } public string Name { get; set; } public string Key { get; set; } public DateTime Added { get; set; } public DateTime Seen { get; set; } }

    // Who PillDock is to a phone, and which phones it knows.
    //
    // A new phone is let in with a code that is shown here and typed there. The code itself is never sent. Each side proves to the other that it knows it, and
    // the proof covers the certificate of the connection. Somebody in between would have another certificate, and so fail. The code works once, for three
    // minutes and five tries; it is long enough, and slow enough to try, that it can't be worked out from a proof in that time.
    sealed class Trust
    {
        public const string Letters = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ"; public const int Length = 8, Rounds = 200_000, Tries = 5; public static readonly TimeSpan Lasts = TimeSpan.FromMinutes(3);
        readonly object gate = new object(); readonly List<Paired> phones; readonly Action<List<Paired>> keep; byte[] secret; int tries; DateTime until; string code;
        public X509Certificate2 Certificate { get; } public string Print { get; } public event Action Changed;

        public Trust(X509Certificate2 certificate, List<Paired> phones, Action<List<Paired>> keep) { Certificate = certificate; Print = PrintOf(certificate.RawData); this.phones = phones ?? new List<Paired>(); this.keep = keep; }
        public static string PrintOf(byte[] certificate) => Convert.ToHexString(SHA256.HashData(certificate)).ToLowerInvariant();

        public static byte[] NewCertificate()
        {
            using var key = RSA.Create(2048); var r = new CertificateRequest("CN=PillDock", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var c = r.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddYears(30)); return c.Export(X509ContentType.Pfx);
        }

        // ---- a new phone

        public string Code { get { lock (gate) return Open ? code : null; } } public DateTime Until { get { lock (gate) return until; } } public bool Pairing { get { lock (gate) return Open; } }
        bool Open => secret != null && DateTime.UtcNow < until;
        public string Begin()
        {
            string fresh = RandomNumberGenerator.GetString(Letters, Length); var s = Secret(fresh, Print);
            lock (gate) { code = fresh; secret = s; tries = Tries; until = DateTime.UtcNow + Lasts; } Changed?.Invoke(); return fresh;
        }
        public void End() { lock (gate) { secret = null; code = null; } Changed?.Invoke(); }

        public static byte[] Secret(string code, string print) => Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(code), Encoding.UTF8.GetBytes("PillDock " + print), Rounds, HashAlgorithmName.SHA256, 32);
        public static string Proof(byte[] secret, string side) => Convert.ToHexString(HMACSHA256.HashData(secret, Encoding.UTF8.GetBytes(side))).ToLowerInvariant();

        // Null when the code was wrong or there is none.
        public (Paired phone, string key, string proof)? Pair(string name, string proof)
        {
            Paired p; string key, back;
            lock (gate)
            {
                if (!Open) return null; if (!Same(proof, Proof(secret, "phone"))) { if (--tries <= 0) { secret = null; code = null; } goto wrong; }
                back = Proof(secret, "pc"); secret = null; code = null; key = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
                p = new Paired { Id = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(), Name = Tidy(name), Key = Hash(key), Added = DateTime.Now, Seen = DateTime.Now }; phones.Add(p); keep(phones);
            }
            Changed?.Invoke(); return (p, key, back);
            wrong: Changed?.Invoke(); return null;
        }
        static string Tidy(string name) { name = new string((name ?? "").Where(c => !char.IsControl(c)).Take(40).ToArray()).Trim(); return name.Length == 0 ? "Phone" : name; }

        // ---- phones we know

        public List<Paired> Phones { get { lock (gate) return phones.ToList(); } }
        public Paired Known(string id, string key) { lock (gate) { var p = phones.FirstOrDefault(x => x.Id == id); if (!Same(Hash(key ?? ""), p?.Key ?? new string('0', 64)) || p == null) return null; p.Seen = DateTime.Now; keep(phones); return p; } }
        public void Forget(string id) { lock (gate) { phones.RemoveAll(p => p.Id == id); keep(phones); } Changed?.Invoke(); }

        static string Hash(string key) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key))).ToLowerInvariant();
        static bool Same(string a, string b) => CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(a ?? ""), Encoding.UTF8.GetBytes(b));
    }
}
