#if !SWITCH
// Multiplayer: this player's identity - a key pair made once and kept (docs/MULTIPLAYER_SECURITY.md, "Host approval"). NOT
// shipped code.
//
// A host recognises a returning player by this key, never by name or address: the joiner signs the host's fresh nonce and the
// session certificate's hash with it (MpJoin), so a copied id or an old message gets nobody in. The id is the SHA-256 of the
// public key (type byte + key bytes), shown as its first 64 bits in four groups. The key file
// (<user dir>/multiplayer/identity.key) is owner-only and never sent anywhere; a file that does not read back as a working key
// is replaced by a new one (hosts then see a new player).
//   Key types: 1 = ECDSA P-256 (public key 0x04 | X | Y, 65 bytes; signature r | s, 64 bytes)
//              2 = RSA 2048, e = 65537 (public key = the 256-byte modulus; signature RSASSA-PSS SHA-256, 256 bytes) - where the
//                  runtime has no P-256
using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpIdentity : IDisposable
    {
        public const byte P256 = 1, Rsa2048 = 2;
        const string Named = "udpr-identity-v", Header = Named + "1";

        public byte KeyType { get; private set; }
        public byte[] PublicKey { get; private set; }
        public string Id { get; private set; }

        ECDsa ec;
        RSA rsa;

        static MpIdentity mine;
        static bool persisted = true;    // false: the key of this run exists only in memory (its file could not be written)
        static bool saveWarned;
        static Func<string> kept;              // why the file there stays as it is: this run's key is then never written over it
        static Func<string> news;              // told once, when the player hosts or joins: this is a new identity
        static string pathOverride;

        public static string FilePath => pathOverride ?? Path.Combine(PcPlatform.PcPaths.Multiplayer, "identity.key");

        /// <summary>(tests) Keep the key in another file, or null for the normal one.</summary>
        public static void UseFile(string path) { pathOverride = path; mine = null; persisted = true; saveWarned = false; kept = news = null; }     // (not disposed: a test may still hold it)

        /// <summary>This player's identity: read, or made and saved on first use. Never throws because the file could not be
        /// written (a read-only install folder), or because the one there is a newer Lustre's or cannot be opened (it is left alone): the
        /// identity then lives in memory for this run, <see cref="Persisted"/> is false, and the online entry points refuse
        /// through <see cref="EnsureSaved"/>.</summary>
        public static MpIdentity Mine
        {
            get
            {
                if (mine == null)
                {
                    var read = Read(FilePath);
                    if (read == null)
                    {
                        read = Make();
                        if (kept != null) persisted = false;
                        else try { PcPlatform.PcFileMode.WriteOwnerOnly(FilePath, read.Serialize()); persisted = true; }
                        catch (Exception e)
                        {
                            persisted = false;
                            if (!saveWarned) { saveWarned = true; UnityEngine.Debug.LogWarning("[MpIdentity] the player identity could not be saved to " + FilePath + ": " + e.Message); }
                        }
                        UnityEngine.Debug.Log("[MpIdentity] new player id " + Short(read.Id) + " (" + (read.KeyType == P256 ? "P-256" : "RSA 2048") + ")");
                    }
                    mine = read;
                }
                return mine;
            }
        }

        /// <summary>True when the identity is on disk, so the next start is the same player.</summary>
        public static bool Persisted { get { var m = Mine; return persisted; } }

        /// <summary>For the entry points that publish the identity (host, join): saves a key that is still only in memory.
        /// False, with a message for the player, when it cannot be saved: the same key would otherwise be a new player at the
        /// next start.</summary>
        public static bool EnsureSaved(out string why)
        {
            var m = Mine;
            why = (kept ?? news)?.Invoke();
            news = null;
            if (why != null) return false;
            if (!persisted)
            {
                try { PcPlatform.PcFileMode.WriteOwnerOnly(FilePath, m.Serialize()); persisted = true; }
                catch (Exception e) { UnityEngine.Debug.LogWarning("[MpIdentity] still not saved: " + e.Message); }
            }
            why = persisted ? null : W("Your player id could not be saved. Make the game's folder writable.");
            return persisted;
        }

        // ------------------------------------------------------------------ ids

        public static string IdOf(byte keyType, byte[] publicKey)
        {
            using (var sha = SHA256.Create())
            {
                var b = new byte[1 + publicKey.Length];
                b[0] = keyType;
                Buffer.BlockCopy(publicKey, 0, b, 1, publicKey.Length);
                return Hex(sha.ComputeHash(b));
            }
        }

        /// <summary>A player id as written: 64 lower-case hex digits.</summary>
        public static bool IsId(string s)
        {
            if (s == null || s.Length != 64) return false;
            foreach (char c in s)
                if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'))) return false;
            return true;
        }

        /// <summary>The id as players compare it: its first 64 bits, 3F9A-07C2-11BE-9D40.</summary>
        public static string Short(string id)
        {
            if (!IsId(id)) return "????-????-????-????";
            var u = id.Substring(0, 16).ToUpperInvariant();
            return u.Substring(0, 4) + "-" + u.Substring(4, 4) + "-" + u.Substring(8, 4) + "-" + u.Substring(12, 4);
        }

        // ------------------------------------------------------------------ signing

        public byte[] Sign(byte[] data)
        {
            if (ec != null) return ec.SignData(data, HashAlgorithmName.SHA256);
            return rsa.SignData(data, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
        }

        /// <summary>Whether signature is publicKey's over data. Any malformed input is just false.</summary>
        public static bool Verify(byte keyType, byte[] publicKey, byte[] data, byte[] signature)
        {
            if (publicKey == null || data == null || signature == null) return false;
            try
            {
                if (keyType == P256)
                {
                    if (publicKey.Length != 65 || publicKey[0] != 0x04 || signature.Length != 64) return false;
                    var q = new ECPoint { X = Slice(publicKey, 1, 32), Y = Slice(publicKey, 33, 32) };
                    using (var k = ECDsa.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = q }))
                        return k.VerifyData(data, signature, HashAlgorithmName.SHA256);
                }
                if (keyType == Rsa2048)
                {
                    if (publicKey.Length != 256 || (publicKey[0] & 0x80) == 0 || signature.Length != 256) return false;
                    using (var k = RSA.Create())
                    {
                        k.ImportParameters(new RSAParameters { Modulus = publicKey, Exponent = new byte[] { 1, 0, 1 } });
                        return k.VerifyData(data, signature, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                    }
                }
                return false;
            }
            catch (CryptographicException) { return false; }
            catch (ArgumentException) { return false; }
        }

        public static int SignatureLength(byte keyType) => keyType == P256 ? 64 : keyType == Rsa2048 ? 256 : -1;
        public static int PublicKeyLength(byte keyType) => keyType == P256 ? 65 : keyType == Rsa2048 ? 256 : -1;

        // ------------------------------------------------------------------ making, saving, reading

        static MpIdentity Make()
        {
            try
            {
                var k = ECDsa.Create(ECCurve.NamedCurves.nistP256);
                var id = FromEc(k);
                if (id != null) return id;
            }
            catch (Exception e) when (e is CryptographicException || e is PlatformNotSupportedException || e is NotSupportedException)
            {
                UnityEngine.Debug.Log("[MpIdentity] no P-256 here (" + e.GetType().Name + "): RSA 2048");
            }
            var r = RSA.Create();
            r.KeySize = 2048;
            for (int i = 0; i < 8; i++)
            {
                var id = FromRsa(r);
                if (id != null) return id;
                r.Dispose(); r = RSA.Create(); r.KeySize = 2048;
            }
            throw new CryptographicException("could not make an identity key");
        }

        static MpIdentity FromEc(ECDsa k)
        {
            var p = k.ExportParameters(false);
            if (p.Q.X == null || p.Q.X.Length != 32 || p.Q.Y.Length != 32) { k.Dispose(); return null; }
            var pub = new byte[65];
            pub[0] = 0x04;
            Buffer.BlockCopy(p.Q.X, 0, pub, 1, 32);
            Buffer.BlockCopy(p.Q.Y, 0, pub, 33, 32);
            return new MpIdentity { ec = k, KeyType = P256, PublicKey = pub, Id = IdOf(P256, pub) };
        }

        static MpIdentity FromRsa(RSA k)
        {
            var p = k.ExportParameters(false);
            if (p.Modulus == null || p.Modulus.Length != 256 || (p.Modulus[0] & 0x80) == 0) return null;
            if (p.Exponent == null || p.Exponent.Length != 3 || p.Exponent[0] != 1 || p.Exponent[1] != 0 || p.Exponent[2] != 1) return null;
            return new MpIdentity { rsa = k, KeyType = Rsa2048, PublicKey = (byte[])p.Modulus.Clone(), Id = IdOf(Rsa2048, p.Modulus) };
        }

        string Serialize()
        {
            var sb = new StringBuilder(Header);
            if (ec != null)
            {
                var p = ec.ExportParameters(true);
                sb.Append(" p256 ").Append(B(p.D)).Append(' ').Append(B(p.Q.X)).Append(' ').Append(B(p.Q.Y));
                Array.Clear(p.D, 0, p.D.Length);
            }
            else
            {
                var p = rsa.ExportParameters(true);
                sb.Append(" rsa ");
                foreach (var v in new[] { p.Modulus, p.Exponent, p.D, p.P, p.Q, p.DP, p.DQ, p.InverseQ })
                    sb.Append(B(v)).Append(' ');
                foreach (var v in new[] { p.D, p.P, p.Q, p.DP, p.DQ, p.InverseQ }) Array.Clear(v, 0, v.Length);
            }
            return sb.ToString().TrimEnd() + "\n";
        }

        static MpIdentity Read(string path)
        {
            if (!File.Exists(path)) return null;
            try
            {
                if (new FileInfo(path).Length > 8192) throw new InvalidDataException("too large");
                var f = File.ReadAllText(path, Encoding.UTF8).Trim().Split(' ');
                if (f[0].StartsWith(Named, StringComparison.Ordinal) && int.TryParse(f[0].Substring(Named.Length), out int version) && version > 1)
                {
                    kept = () => W("Your player id was made by a newer version of Lustre. Please update Lustre to play online. Nothing was changed.");
                    UnityEngine.Debug.LogWarning("[MpIdentity] " + path + ": version " + version + ", left alone");
                    return null;
                }
                if (f.Length < 2 || f[0] != Header) throw new InvalidDataException("not an identity file");
                MpIdentity id = null;
                if (f[1] == "p256" && f.Length == 5)
                {
                    var p = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = U(f[2]), Q = new ECPoint { X = U(f[3]), Y = U(f[4]) } };
                    id = FromEc(ECDsa.Create(p));
                }
                else if (f[1] == "rsa" && f.Length == 10)
                {
                    var k = RSA.Create();
                    k.ImportParameters(new RSAParameters { Modulus = U(f[2]), Exponent = U(f[3]), D = U(f[4]), P = U(f[5]), Q = U(f[6]), DP = U(f[7]), DQ = U(f[8]), InverseQ = U(f[9]) });
                    id = FromRsa(k);
                }
                if (id == null) throw new InvalidDataException("key not usable");
                // the key works: it signs what it verifies
                var probe = Encoding.ASCII.GetBytes("udpr-identity-probe");
                if (!Verify(id.KeyType, id.PublicKey, probe, id.Sign(probe))) throw new InvalidDataException("key does not verify");
                PcPlatform.PcFileMode.OwnerOnly(path);
                return id;
            }
            catch (Exception e) when (e is InvalidDataException || e is FormatException || e is CryptographicException || e is ArgumentException)
            {
                UnityEngine.Debug.LogWarning("[MpIdentity] " + path + " not usable (" + e.Message + "): a new identity is made");
                string aside = path + ".bad-" + DateTime.UtcNow.ToString("yyyyMMddHHmmss");
                try
                {
                    File.Move(path, aside);
                    news = () => W("Your player id was damaged. You have a new one now, so friends have to allow you again. Host or join once more to go on.");
                    UnityEngine.Debug.LogWarning("[MpIdentity] the damaged file is kept as " + aside);
                }
                catch (Exception x)
                {
                    kept = () => W("Your player id is damaged. Close Lustre, delete {0} in Lustre's folder and start again: you then get a new one.", "saves/Multiplayer/" + Path.GetFileName(path));
                    UnityEngine.Debug.LogWarning("[MpIdentity] " + path + " could not be put aside: " + x.Message);
                }
                return null;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                UnityEngine.Debug.LogWarning("[MpIdentity] " + path + " cannot be opened: " + e.Message);
                kept = () => W("Your player id cannot be read. Is its file open in another program? Close that program and start Lustre again.");
                return null;
            }
        }

        static string W(string english, params object[] args) => PcPlatform.PcStartMenuWords.W(english, args);

        public void Dispose() { ec?.Dispose(); rsa?.Dispose(); ec = null; rsa = null; }

        // ------------------------------------------------------------------ bytes

        static string B(byte[] b) => Convert.ToBase64String(b);
        static byte[] U(string s) => Convert.FromBase64String(s);

        internal static byte[] Slice(byte[] a, int o, int n) { var r = new byte[n]; Buffer.BlockCopy(a, o, r, 0, n); return r; }

        public static string Hex(byte[] b)
        {
            var sb = new StringBuilder(b.Length * 2);
            foreach (var x in b) sb.Append(x.ToString("x2"));
            return sb.ToString();
        }
    }
}
#endif
