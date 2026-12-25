#if !SWITCH
// Multiplayer: the join code a host hands out for direct-address play (docs/MULTIPLAYER_SECURITY.md, "Session design"). NOT
// shipped code.
//
//   <address>:<port>/<the first 128 bits of the session certificate's SHA-256, base32, 26 letters>
//   e.g. 203.0.113.7:7777/K5QG2M3XJ7A4C9VF2T8RWE6YBN
// The address is an IPv4 address or a DNS name. The fingerprint is what makes the code safe to pass around: a joiner refuses
// a host whose certificate does not match it, so a wrong or spoofed address leads nowhere.
using System;
using System.Text;

namespace Udpr.Multiplayer
{
    public static class MpJoinCode
    {
        public const int FingerprintBytes = 16;
        const string Alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";   // (no I, O, 0, 1: read out loud without confusion)

        public static string Make(string address, ushort port, byte[] certSha256)
            => address + ":" + port + "/" + Base32(certSha256, FingerprintBytes);

        /// <summary>The code's parts, or false when it is not exactly a join code.</summary>
        public static bool TryParse(string code, out string address, out ushort port, out byte[] fingerprint)
        {
            address = null; port = 0; fingerprint = null;
            if (code == null) return false;
            code = code.Trim();
            if (code.Length > 300) return false;
            int slash = code.LastIndexOf('/'), colon = slash > 0 ? code.LastIndexOf(':', slash) : -1;
            if (slash < 0 || colon <= 0) return false;
            address = code.Substring(0, colon).ToLowerInvariant();
            if (!IsAddress(address)) return false;
            if (!ushort.TryParse(code.Substring(colon + 1, slash - colon - 1), System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out port) || port < 1024 || port > 65533) return false;      // (the session uses port + 1 as well: the host takes 1024..65533)
            fingerprint = FromBase32(code.Substring(slash + 1).ToUpperInvariant(), FingerprintBytes);
            return fingerprint != null;
        }

        /// <summary>An IPv4 address or a DNS name (letters, digits, '-', dots; labels 1..63, at most 253 in all).</summary>
        public static bool IsAddress(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > 253) return false;
            foreach (var label in s.Split('.'))
            {
                if (label.Length == 0 || label.Length > 63 || label[0] == '-' || label[label.Length - 1] == '-') return false;
                foreach (char c in label)
                    if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '-')) return false;
            }
            return true;
        }

        /// <summary>Whether the certificate hash starts with the code's fingerprint.</summary>
        public static bool Matches(byte[] fingerprint, byte[] certSha256)
        {
            if (fingerprint == null || certSha256 == null || fingerprint.Length != FingerprintBytes || certSha256.Length < FingerprintBytes) return false;
            return MpProtocol.FixedTimeEquals(fingerprint, MpIdentity.Slice(certSha256, 0, FingerprintBytes));
        }

        /// <summary>A short form of a certificate hash for players to compare out loud (LAN list).</summary>
        public static string Short(byte[] certSha256) => Base32(certSha256, 5);      // 8 letters

        static string Base32(byte[] b, int n)
        {
            var sb = new StringBuilder();
            int buffer = 0, bits = 0;
            for (int i = 0; i < n; i++)
            {
                buffer = (buffer << 8) | b[i]; bits += 8;
                while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }

        static byte[] FromBase32(string s, int n)
        {
            if (s.Length != (n * 8 + 4) / 5) return null;
            var r = new byte[n];
            int buffer = 0, bits = 0, k = 0;
            foreach (char c in s)
            {
                int v = Alphabet.IndexOf(c);
                if (v < 0) return null;
                buffer = (buffer << 5) | v; bits += 5;
                if (bits >= 8) { if (k < n) r[k++] = (byte)(buffer >> (bits - 8)); bits -= 8; }
            }
            // (the last letter's spare bits must be zero: one spelling per code)
            if ((buffer & ((1 << bits) - 1)) != 0) return null;
            return k == n ? r : null;
        }
    }
}
#endif
