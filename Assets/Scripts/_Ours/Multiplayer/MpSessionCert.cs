#if !SWITCH
// Multiplayer: the host's per-session certificate for Unity Transport's DTLS (docs/MULTIPLAYER_SECURITY.md, "Session design").
// RSA 2048, CN udpr-session, valid one day either side of now; the key lives in memory only (never written).
// PEM for UnityTransport.SetServerSecrets (certificate + PKCS#1 private key), the DER for the certificate reply, and its
// SHA-256 for pinning (join code, beacon). Verified in a test: the right certificate connects, any other
// fails the DTLS handshake.
using System;
using System.IO;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Udpr.Multiplayer
{
public sealed class MpSessionCert
{
    public const string CommonName = "udpr-session";
    public string CertificatePem { get; private set; }
    public string PrivateKeyPem { get; private set; }
    public byte[] Sha256 { get; private set; }
    public byte[] Der { get; private set; }

    public static MpSessionCert Create()
    {
        using (var rsa = RSA.Create())
        {
            rsa.KeySize = 2048;
            var req = new CertificateRequest(new X500DistinguishedName("CN=" + CommonName), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var now = DateTimeOffset.UtcNow;
            using (var cert = req.CreateSelfSigned(now.AddDays(-1), now.AddDays(1)))
            {
                byte[] der = cert.RawData;
                var p = rsa.ExportParameters(true);
                byte[] key = Pkcs1(p);
                var s = new MpSessionCert
                {
                    CertificatePem = Pem("CERTIFICATE", der),
                    PrivateKeyPem = Pem("RSA PRIVATE KEY", key),
                    Sha256 = SHA256.Create().ComputeHash(der),
                    Der = der,
                };
                Array.Clear(key, 0, key.Length);
                return s;
            }
        }
    }

    /// <summary>The SHA-256 of a PEM certificate's DER bytes (what a joiner compares with its expected fingerprint).</summary>
    public static byte[] Fingerprint(string pem)
    {
        var b64 = new StringBuilder();
        foreach (var line in pem.Split('\n'))
            if (!line.StartsWith("-----", StringComparison.Ordinal)) b64.Append(line.Trim());
        return SHA256.Create().ComputeHash(Convert.FromBase64String(b64.ToString()));
    }

    public static string CertificatePemOf(byte[] der) => Pem("CERTIFICATE", der);

    static string Pem(string label, byte[] der)
    {
        var sb = new StringBuilder("-----BEGIN " + label + "-----\n");
        string b = Convert.ToBase64String(der);
        for (int i = 0; i < b.Length; i += 64) sb.Append(b, i, Math.Min(64, b.Length - i)).Append('\n');
        return sb.Append("-----END " + label + "-----\n").ToString();
    }

    // RSAPrivateKey (PKCS#1): SEQUENCE { 0, n, e, d, p, q, dp, dq, qinv } in DER
    static byte[] Pkcs1(RSAParameters p)
    {
        var body = new MemoryStream();
        Int(body, new byte[] { 0 });
        Int(body, p.Modulus); Int(body, p.Exponent); Int(body, p.D); Int(body, p.P); Int(body, p.Q);
        Int(body, p.DP); Int(body, p.DQ); Int(body, p.InverseQ);
        var all = new MemoryStream();
        Tlv(all, 0x30, body.ToArray());
        return all.ToArray();
    }

    static void Int(Stream s, byte[] v)
    {
        int i = 0;
        while (i < v.Length - 1 && v[i] == 0) i++;           // (minimal: no leading zeros)
        var t = new MemoryStream();
        if ((v[i] & 0x80) != 0) t.WriteByte(0);              // (positive: a leading 0 when the top bit is set)
        t.Write(v, i, v.Length - i);
        Tlv(s, 0x02, t.ToArray());
    }

    static void Tlv(Stream s, byte tag, byte[] v)
    {
        s.WriteByte(tag);
        int n = v.Length;
        if (n < 0x80) s.WriteByte((byte)n);
        else if (n < 0x100) { s.WriteByte(0x81); s.WriteByte((byte)n); }
        else { s.WriteByte(0x82); s.WriteByte((byte)(n >> 8)); s.WriteByte((byte)n); }
        s.Write(v, 0, n);
    }
}
}
#endif
