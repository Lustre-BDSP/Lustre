#if !SWITCH
// Multiplayer: the session layer's messages (docs/MULTIPLAYER_SECURITY.md, "Session design" + "Host approval"). NOT shipped
// code.
//
// Every message has a magic word and the protocol version first, fixed-size or length-prefixed fields with a maximum each,
// and must be read to its exact end (MpReader). Parse returns null on anything else.
//   Certificate request (joiner -> host port + 1, UDP): "UDPC" u16 version, zero padding to exactly CertRequestSize bytes
//     (larger than any reply: answering cannot amplify a spoofed request).
//   Certificate reply (host -> joiner): "UDPR" u16 version, u8 flags (1 = password), nonce[32], salt[16], u16 n, cert DER[n].
//   Info request (joiner -> host port + 1, UDP): "UDPI" u16 version, zero padding to CertRequestSize bytes.
//   Info reply (host -> joiner): "UDPN" u16 version, game id, content (MpContent), u8 policy (MpRules.Policy), the host's Match
//     values (MpRules) - what a joiner needs to see whether it fits before connecting (and to say what to change if not).
//   Proof request (joiner of a saved session -> host port + 1, UDP): "UDPH" u16 version, nonce[32], the certificate reply's nonce[32],
//     mark[32] (HostMark: which host is asked), zero padding to CertRequestSize bytes.
//   Proof reply (host -> joiner): "UDPK" u16 version, the request's nonce[32], u8 key type, signature over HostSignedPart; key type 0 and no
//     signature: not the host that is asked for.
//   Welcome (host -> a player it let in, named message inside DTLS): u8 key type, public key, session name, signature over HostSignedPart - the
//     host's identity, for the player's saved sessions.
//   Join request (NGO connection data, inside DTLS): "UDPJ" u16 version, game id, name, look[4], rules (MpRules), key type, public key, nonce[32],
//     u8 has-mac + mac[32], signature - the signature over SignedPart (everything but the mac and itself, plus the session
//     certificate's SHA-256), so it is good for this session and this host only.
//   Beacon (host -> LAN broadcast port, UDP): "UDPB" u16 version, game id, session name, u8 players, u8 max, u16 port,
//     cert SHA-256[32].
using System;
using System.Collections.Generic;
using System.Text;

namespace Udpr.Multiplayer
{
    public static class MpProtocol
    {
        public const ushort Version = 15;          // 2: battle deals carry each player's Key Stone (MpDeal TInvite / TAnswer / RStart); 3: a reserved bit 1 in that byte (never set, ignored on read); 4: Revival Blessing asks the player (RevivalChoice): an older build would open a switch screen; 5: an Alpha follower in the profile (MpWorld.Profile.FRare bit 1); 6: games imported from different games play together - the Mega table is no longer part of the game id, link battles and trades compare their Pokemon (MpRooms TRules, MpDeal TLacks / TSums); 7: a host tells players it let in who it is (Welcome) and proves it when they come back (Proof); 8: bit 1 of the Key Stone byte is the Z-Power Ring; 9: Z-Moves have a rule of their own ("zmoves"); 10: teams, and wild and Trainer battles fought together (MpTeam; MpDeal Kind.Team); 11: emotes (MpEmote) and shared visible wild Pokemon (MpWild): messages of their own, which an older build would drop unread; 12: all of that joined with 1.1.0; 13: raids fought together (MpTeam FightKind.Raid); 14: a side may say "each Pokemon's own Tera type" (MpTeamSide.Tera 21); 15: a state says that its player's door is open (MpWorld.Flag.Door) (10 to 14 were never published)
        public const int CertRequestSize = 1200;
        public const int MaxCertBytes = 1100;          // an RSA 2048 self-signed certificate is ~800
        public const int MaxGameId = 32;
        public const int MaxNameBytes = MpText.MaxName * 4;
        public const int MaxSessionNameBytes = 24 * 4;
        public const int NonceSize = 32, SaltSize = 16, MacSize = 32, HashSize = 32;
        public const int BeaconPort = 7776;
        public const int MaxJoinBytes = 2048;
        public const int MaxPlayers = 16;              // (uDPRE: a session of 2..16, PcLan.Create; each mode asks the game's own number)

        static readonly byte[] MagicCertReq = Encoding.ASCII.GetBytes("UDPC");
        static readonly byte[] MagicInfoReq = Encoding.ASCII.GetBytes("UDPI");
        static readonly byte[] MagicInfoReply = Encoding.ASCII.GetBytes("UDPN");
        static readonly byte[] MagicCertReply = Encoding.ASCII.GetBytes("UDPR");
        static readonly byte[] MagicJoin = Encoding.ASCII.GetBytes("UDPJ");
        static readonly byte[] MagicBeacon = Encoding.ASCII.GetBytes("UDPB");
        static readonly byte[] MagicProofReq = Encoding.ASCII.GetBytes("UDPH");
        static readonly byte[] MagicProofReply = Encoding.ASCII.GetBytes("UDPK");
        // (an identity key signs as a joiner and as a host: each text begins with a word of its own, all of one length, so no signature is good for
        // the other purpose)
        static readonly byte[] SignContext = Encoding.ASCII.GetBytes("udpr-join-v1");
        static readonly byte[] HostContext = Encoding.ASCII.GetBytes("udpr-host-v1");
        static readonly byte[] MarkContext = Encoding.ASCII.GetBytes("udpr-mark-v1");

        /// <summary>A game id: 1..32 of a-z 0-9 . _ - (vanilla, or the mod set's id).</summary>
        public static bool IsGameId(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length > MaxGameId) return false;
            foreach (char c in s)
                if (!((c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '-')) return false;
            return true;
        }

        // ------------------------------------------------------------------ certificate request / reply

        public static byte[] CertRequest() => new MpWriter(CertRequestSize).Raw(MagicCertReq).U16(Version).Zeros(CertRequestSize - 6).ToArray();
        public static byte[] InfoRequest() => new MpWriter(CertRequestSize).Raw(MagicInfoReq).U16(Version).Zeros(CertRequestSize - 6).ToArray();

        /// <summary>A certificate request of this protocol version (exact size, zero padding). Anything else: false.</summary>
        public static bool IsCertRequest(byte[] d, int len) => IsRequest(d, len, MagicCertReq);

        /// <summary>An info request of this protocol version (exact size, zero padding).</summary>
        public static bool IsInfoRequest(byte[] d, int len) => IsRequest(d, len, MagicInfoReq);

        // ---- another version of Lustre. Every version answers and understands these, so a player reads "another version" and not that nobody is
        // there: of a message with another version only its mark and the version are read, and only our own words are shown. Nothing here is
        // authenticated: it explains a join that failed anyway and decides nothing.

        /// <summary>The mark and the version of a message, when the version is not this one's.</summary>
        static bool OtherVersion(byte[] d, int len, byte[] magic)
        {
            if (d == null || len < 6 || len > d.Length) return false;
            var r = new MpReader(d, 0, 6);
            return r.Expect(magic) && r.U16(out var v) && v != 0 && v != Version;
        }

        /// <summary>A certificate request of another version. (Not from a short message: the answer is never longer than the question.)</summary>
        public static bool IsOtherCertRequest(byte[] d, int len) => len >= 64 && OtherVersion(d, len, MagicCertReq);
        /// <summary>The answer to it: this version's number.</summary>
        public static byte[] VersionReply() => new MpWriter(6).Raw(MagicCertReply).U16(Version).ToArray();
        public static bool IsOtherCertReply(byte[] d, int len) => OtherVersion(d, len, MagicCertReply);
        public static bool IsOtherBeacon(byte[] d, int len) => OtherVersion(d, len, MagicBeacon);

        static bool IsRequest(byte[] d, int len, byte[] magic, int content = 0)
        {
            if (d == null || len != CertRequestSize || len > d.Length) return false;
            var r = new MpReader(d, 0, len);
            if (!r.Expect(magic) || !r.U16(out var v) || v != Version) return false;
            for (int i = 6 + content; i < len; i++) if (d[i] != 0) return false;
            return true;
        }

        // ------------------------------------------------------------------ info reply

        public sealed class Info
        {
            public string GameId;
            public List<MpContent.Part> Content;
            public bool ContentCut;            // (more parts than the reply carries)
            public MpRules.Policy Policy;
            public List<MpRules.Value> Match;
        }

        public static byte[] Write(Info m)
        {
            var w = new MpWriter(CertRequestSize).Raw(MagicInfoReply).U16(Version).Utf8(m.GameId, MaxGameId);
            MpContent.Write(w, m.Content);
            w.U8(m.Policy.Flags);
            MpRules.Write(w, false, m.Match);
            return w.ToArray();
        }

        public static Info ParseInfo(byte[] d, int len)
        {
            if (d == null || len < 0 || len > CertRequestSize || len > d.Length) return null;
            var r = new MpReader(d, 0, len);
            if (!r.Expect(MagicInfoReply) || !r.U16(out var v) || v != Version) return null;
            var m = new Info();
            if (!r.Utf8(MaxGameId, out m.GameId) || !IsGameId(m.GameId)) return null;
            if (!MpContent.Read(r, out m.Content, out m.ContentCut)) return null;
            if (!r.U8(out var flags) || flags > 3) return null;
            m.Policy = MpRules.Policy.Of(flags);
            if (!MpRules.Read(r, out _, out m.Match) || !r.End()) return null;
            return m;
        }

        public sealed class CertReply
        {
            public bool Password;
            public byte[] Nonce, Salt, Cert;
        }

        public static byte[] Write(CertReply m) => new MpWriter(16 + NonceSize + SaltSize + MaxCertBytes)
            .Raw(MagicCertReply).U16(Version).U8(m.Password ? 1 : 0).Raw(m.Nonce).Raw(m.Salt).Bytes16(m.Cert).ToArray();

        public static CertReply ParseCertReply(byte[] d, int len)
        {
            if (d == null || len < 0 || len > d.Length) return null;
            var r = new MpReader(d, 0, len);
            if (!r.Expect(MagicCertReply) || !r.U16(out var v) || v != Version) return null;
            if (!r.U8(out var flags) || (flags & ~1) != 0) return null;
            if (!r.Bytes(NonceSize, NonceSize, out var nonce) || !r.Bytes(SaltSize, SaltSize, out var salt)) return null;
            if (!r.Bytes16(MaxCertBytes, out var cert) || cert.Length < 64 || !r.End()) return null;
            return new CertReply { Password = (flags & 1) != 0, Nonce = nonce, Salt = salt, Cert = cert };
        }

        // ------------------------------------------------------------------ the host's identity (saved sessions)

        /// <summary>Which host is asked, in a form that only somebody with its public key can make or recognise: a stranger does not learn who
        /// hosts at an address. With the nonce that host has just given out: a mark somebody saw on the way is worth nothing at another address.</summary>
        public static byte[] HostMark(byte keyType, byte[] publicKey, byte[] nonce, byte[] hostNonce)
        {
            using (var sha = System.Security.Cryptography.SHA256.Create())
                return sha.ComputeHash(new MpWriter(512).Raw(MarkContext).U8(keyType).Bytes16(publicKey).Raw(nonce).Raw(hostNonce).ToArray());
        }

        /// <summary>What a host signs to prove that this session's certificate is its own. For a proof reply: over both nonces, and the password flag
        /// and salt of its certificate reply, so that nobody on the way can change them. For a Welcome (reply null): over the join request's nonce.</summary>
        public static byte[] HostSignedPart(byte[] nonce, byte[] certSha256, CertReply reply)
        {
            var w = new MpWriter(256).Raw(HostContext).U16(Version).U8(reply != null ? 1 : 2).Raw(nonce).Raw(certSha256);
            if (reply != null) w.Raw(reply.Nonce).U8(reply.Password ? 1 : 0).Raw(reply.Salt);
            return w.ToArray();
        }

        public static byte[] ProofRequest(byte keyType, byte[] publicKey, byte[] nonce, byte[] hostNonce) => new MpWriter(CertRequestSize).Raw(MagicProofReq).U16(Version)
            .Raw(nonce).Raw(hostNonce).Raw(HostMark(keyType, publicKey, nonce, hostNonce)).Zeros(CertRequestSize - 6 - 2 * NonceSize - HashSize).ToArray();

        public static bool ParseProofRequest(byte[] d, int len, out byte[] nonce, out byte[] hostNonce, out byte[] mark)
        {
            nonce = hostNonce = mark = null;
            if (!IsRequest(d, len, MagicProofReq, 2 * NonceSize + HashSize)) return false;
            nonce = MpIdentity.Slice(d, 6, NonceSize);
            hostNonce = MpIdentity.Slice(d, 6 + NonceSize, NonceSize);
            mark = MpIdentity.Slice(d, 6 + 2 * NonceSize, HashSize);
            return true;
        }

        /// <summary>The answer: signature null = another host is here.</summary>
        public static byte[] ProofReply(byte[] nonce, byte keyType, byte[] signature)
        {
            var w = new MpWriter(CertRequestSize).Raw(MagicProofReply).U16(Version).Raw(nonce).U8(signature != null ? keyType : 0);
            return (signature != null ? w.Raw(signature) : w).ToArray();
        }

        /// <summary>Whether this is an answer to the request with this nonce; signature null: another host is there.</summary>
        public static bool ParseProofReply(byte[] d, int len, byte[] nonce, out byte keyType, out byte[] signature)
        {
            keyType = 0; signature = null;
            if (d == null || nonce == null || len < 0 || len > CertRequestSize || len > d.Length) return false;
            var r = new MpReader(d, 0, len);
            if (!r.Expect(MagicProofReply) || !r.U16(out var v) || v != Version || !r.Expect(nonce) || !r.U8(out keyType)) return false;
            return (keyType == 0 || r.Bytes(MpIdentity.SignatureLength(keyType), 256, out signature)) && r.End();
        }

        public sealed class Welcome
        {
            public byte KeyType;
            public byte[] PublicKey, Signature;
            public string SessionName;
        }

        public const int MaxWelcomeBytes = 1024;

        public static byte[] Write(Welcome m) => new MpWriter(MaxWelcomeBytes).U8(m.KeyType).Raw(m.PublicKey).Utf8(m.SessionName, MaxSessionNameBytes).Raw(m.Signature).ToArray();

        /// <summary>The Welcome, or null when it is not exactly one or not signed for this join and certificate.</summary>
        public static Welcome ParseWelcome(byte[] d, byte[] joinNonce, byte[] certSha256)
        {
            if (d == null || d.Length > MaxWelcomeBytes || joinNonce == null || certSha256 == null) return null;
            var r = new MpReader(d);
            var m = new Welcome();
            if (!r.U8(out m.KeyType) || !r.Bytes(MpIdentity.PublicKeyLength(m.KeyType), 256, out m.PublicKey)) return null;
            if (!r.Utf8(MaxSessionNameBytes, out var name)) return null;
            m.SessionName = MpText.Clean(name, 24);
            if (!r.Bytes(MpIdentity.SignatureLength(m.KeyType), 256, out m.Signature) || !r.End()) return null;
            return MpIdentity.Verify(m.KeyType, m.PublicKey, HostSignedPart(joinNonce, certSha256, null), m.Signature) ? m : null;
        }

        // ------------------------------------------------------------------ join request

        public sealed class Join
        {
            public ushort ProtocolVersion;
            public string GameId;
            public string Name;            // cleaned on parse (MpText.Clean)
            public byte[] Look;            // 4 bytes: sex, fashion, (2 reserved, 0) - checked against the game's ranges where used
            public bool UsedCheats;        // MpRules
            public List<MpRules.Value> Rules;
            public List<MpRules.Value> SignedRules;   // (parsed requests: every rule entry as sent, also those Rules skips - what the signature covers; null = Rules)
            public byte KeyType;
            public byte[] PublicKey;
            public byte[] Nonce;
            public byte[] Mac;             // null without a session password
            public byte[] Signature;
        }

        /// <summary>The bytes a joiner signs: the context, the request's fields (but mac and signature) and the session
        /// certificate's SHA-256.</summary>
        public static byte[] SignedPart(Join j, byte[] certSha256)
        {
            var w = new MpWriter(2048).Raw(SignContext).U16(j.ProtocolVersion).Utf8(j.GameId, MaxGameId).Utf8(j.Name, MaxNameBytes).Raw(j.Look);
            MpRules.Write(w, j.UsedCheats, j.SignedRules ?? j.Rules);
            return w.U8(j.KeyType).Bytes16(j.PublicKey).Raw(j.Nonce).Raw(certSha256).ToArray();
        }

        public static byte[] Write(Join j)
        {
            var w = new MpWriter(MaxJoinBytes).Raw(MagicJoin).U16(j.ProtocolVersion).Utf8(j.GameId, MaxGameId).Utf8(j.Name, MaxNameBytes).Raw(j.Look);
            MpRules.Write(w, j.UsedCheats, j.Rules);
            w.U8(j.KeyType).Raw(j.PublicKey).Raw(j.Nonce);
            if (j.Mac != null) w.U8(1).Raw(j.Mac); else w.U8(0);
            return w.Raw(j.Signature).ToArray();
        }

        /// <summary>The join request, or null when it is not exactly one. The version is read before anything else so a
        /// different version can be told apart (VersionOnly).</summary>
        public static Join ParseJoin(byte[] d, out ushort versionSeen)
        {
            versionSeen = 0;
            if (d == null || d.Length > MaxJoinBytes) return null;
            var r = new MpReader(d);
            if (!r.Expect(MagicJoin) || !r.U16(out versionSeen) || versionSeen != Version) return null;
            var j = new Join { ProtocolVersion = versionSeen };
            if (!r.Utf8(MaxGameId, out j.GameId) || !IsGameId(j.GameId)) return null;
            if (!r.Utf8(MaxNameBytes, out var name)) return null;
            j.Name = MpText.Clean(name, MpText.MaxName);
            if (j.Name.Length == 0 || j.Name != name) return null;           // a name that needed cleaning was not made by us
            if (!r.Bytes(4, 4, out j.Look)) return null;
            if (!MpRules.Read(r, out j.UsedCheats, out j.Rules, out j.SignedRules)) return null;
            if (!r.U8(out j.KeyType)) return null;
            int keyLen = MpIdentity.PublicKeyLength(j.KeyType), sigLen = MpIdentity.SignatureLength(j.KeyType);
            if (keyLen < 0) return null;
            if (!r.Bytes(keyLen, keyLen, out j.PublicKey) || !r.Bytes(NonceSize, NonceSize, out j.Nonce)) return null;
            if (!r.U8(out var hasMac) || hasMac > 1) return null;
            if (hasMac == 1 && !r.Bytes(MacSize, MacSize, out j.Mac)) return null;
            if (!r.Bytes(sigLen, sigLen, out j.Signature) || !r.End()) return null;
            return j;
        }

        // ------------------------------------------------------------------ beacon

        public sealed class Beacon
        {
            public string GameId, SessionName;
            public byte Players, Max;
            public ushort Port;
            public byte[] CertSha256;
        }

        public static byte[] Write(Beacon b) => new MpWriter(256).Raw(MagicBeacon).U16(Version).Utf8(b.GameId, MaxGameId)
            .Utf8(b.SessionName, MaxSessionNameBytes).U8(b.Players).U8(b.Max).U16(b.Port).Raw(b.CertSha256).ToArray();

        public static Beacon ParseBeacon(byte[] d, int len)
        {
            if (d == null || len < 0 || len > 256 || len > d.Length) return null;
            var r = new MpReader(d, 0, len);
            if (!r.Expect(MagicBeacon) || !r.U16(out var v) || v != Version) return null;
            var b = new Beacon();
            if (!r.Utf8(MaxGameId, out b.GameId) || !IsGameId(b.GameId)) return null;
            if (!r.Utf8(MaxSessionNameBytes, out var name)) return null;
            b.SessionName = MpText.Clean(name, 24);
            if (b.SessionName.Length == 0) return null;
            if (!r.U8(out b.Players) || !r.U8(out b.Max) || b.Max == 0 || b.Max > MaxPlayers || b.Players > b.Max) return null;
            if (!r.U16(out b.Port) || b.Port < 1024 || b.Port > 65533) return null;     // (what MpSession.Host accepts)
            if (!r.Bytes(HashSize, HashSize, out b.CertSha256) || !r.End()) return null;
            return b;
        }

        // ------------------------------------------------------------------ helpers

        /// <summary>Equal contents, in time that does not depend on where they differ.</summary>
        public static bool FixedTimeEquals(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }
    }
}
#endif
