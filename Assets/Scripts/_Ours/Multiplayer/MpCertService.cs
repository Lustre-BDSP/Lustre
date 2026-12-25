#if !SWITCH
// Multiplayer: the host's certificate service on the session port + 1, UDP (docs/MULTIPLAYER_SECURITY.md, "Session design").
//
// A joiner needs the session certificate to pin DTLS to it, and a fresh nonce to sign. It asks with one padded request
// (MpProtocol.CertRequestSize, larger than the reply - a spoofed request cannot be amplified); the host answers with the
// certificate (public), a nonce bound to the requester's address (single use, 60 s) and the password salt. Open only while
// hosting; per-address and overall rate limits; anything that is not exactly a request is dropped without an answer. An info
// request (same size) gets the session's content and rules (MpProtocol.Info, made when hosting starts) - no nonce. A proof request (same size) of a
// player who saved this host gets a signature of the host's identity: only with a nonce this address has just received, so never for a false
// sender address, and at most ProofsPerSecond (beyond it: no answer, the joiner asks again). Polled
// from the main thread (non-blocking socket), at most 32 datagrams a frame.
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpCertService : IDisposable
    {
        const float NonceLife = 60f;
        const int NoncesPerAddress = 4, NoncesTotal = 256;
        const int BurstPerAddress = 10;             // requests, then one every RefillSeconds (a join takes two: certificate + info)
        const float RefillSeconds = 3f;
        const int PerMinuteTotal = 120;
        const int MaxAddresses = 1024;
        const int ProofsPerSecond = 4;

        readonly Socket socket;
        readonly byte[] certDer, certSha256, salt, info;
        readonly MpIdentity host;
        float proofSecond; int proofs;
        readonly bool password;
        readonly byte[] buf = new byte[2048];
        readonly RandomNumberGenerator rng = RandomNumberGenerator.Create();

        sealed class Nonce { public byte[] Value; public float Until; }
        sealed class Bucket { public float Tokens = BurstPerAddress; public float Last; }
        readonly Dictionary<string, List<Nonce>> nonces = new Dictionary<string, List<Nonce>>();
        readonly Dictionary<string, Bucket> buckets = new Dictionary<string, Bucket>();
        int nonceCount;
        float minuteStart; int minuteCount;
        public int Answered { get; private set; }
        public int Dropped { get; private set; }

        public ushort Port { get; }

        /// <summary>(the LAN beacon sends from it: no other port is opened for it)</summary>
        internal Socket Socket => socket;

        public MpCertService(ushort port, byte[] certDer, byte[] certSha256, byte[] salt, bool password, byte[] info, MpIdentity host)
        {
            Port = port;
            this.certSha256 = certSha256; this.host = host;
            this.certDer = certDer; this.salt = salt; this.password = password; this.info = info;
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            try { socket.Bind(new IPEndPoint(IPAddress.Any, port)); }
            catch
            {
                // (a port that is taken: the host reports it, and nothing of this object is left open)
                socket.Dispose(); rng.Dispose();
                throw;
            }
        }

        public void Poll()
        {
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < 32; i++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try
                {
                    if (socket.Available <= 0) break;
                    n = socket.ReceiveFrom(buf, ref from);
                }
                catch (SocketException) { break; }        // (would block, or an ICMP error from an earlier send)
                catch (ObjectDisposedException) { return; }
                var ep = (IPEndPoint)from;
                if (MpProtocol.ParseProofRequest(buf, n, out var asked, out var given, out var mark))
                {
                    var answer = Allow(ep.Address.ToString(), now) ? Prove(ep.Address.ToString(), now, asked, given, mark) : null;
                    if (answer == null) { Dropped++; continue; }
                    try { socket.SendTo(answer, ep); Answered++; } catch (SocketException) { Dropped++; }
                    continue;
                }
                bool isInfo = MpProtocol.IsInfoRequest(buf, n);
                if (!isInfo && MpProtocol.IsOtherCertRequest(buf, n) && Allow(ep.Address.ToString(), now))
                {
                    try { socket.SendTo(MpProtocol.VersionReply(), ep); Answered++; } catch (SocketException) { Dropped++; }
                    continue;
                }
                if ((!isInfo && !MpProtocol.IsCertRequest(buf, n)) || !Allow(ep.Address.ToString(), now)) { Dropped++; continue; }
                if (isInfo)
                {
                    try { socket.SendTo(info, ep); Answered++; } catch (SocketException) { Dropped++; }
                    continue;
                }
                var nonce = Issue(ep.Address.ToString(), now);
                if (nonce == null) { Dropped++; continue; }
                var reply = MpProtocol.Write(new MpProtocol.CertReply { Password = password, Nonce = nonce, Salt = salt, Cert = certDer });
                try { socket.SendTo(reply, ep); Answered++; }
                catch (SocketException) { Dropped++; }
            }
        }

        byte[] Prove(string addr, float now, byte[] asked, byte[] given, byte[] mark)
        {
            Expire(now);
            if (!nonces.TryGetValue(addr, out var list) || !list.Exists(x => MpProtocol.FixedTimeEquals(x.Value, given))) return null;
            if (!MpProtocol.FixedTimeEquals(mark, MpProtocol.HostMark(host.KeyType, host.PublicKey, asked, given))) return MpProtocol.ProofReply(asked, 0, null);
            if (now - proofSecond >= 1f) { proofSecond = now; proofs = 0; }
            if (++proofs > ProofsPerSecond) return null;
            var reply = new MpProtocol.CertReply { Password = password, Nonce = given, Salt = salt };
            return MpProtocol.ProofReply(asked, host.KeyType, host.Sign(MpProtocol.HostSignedPart(asked, certSha256, reply)));
        }

        bool Allow(string addr, float now)
        {
            if (now - minuteStart > 60f) { minuteStart = now; minuteCount = 0; }
            if (minuteCount >= PerMinuteTotal) return false;
            if (!buckets.TryGetValue(addr, out var b))
            {
                if (buckets.Count >= MaxAddresses) Prune(now);
                if (buckets.Count >= MaxAddresses) return false;
                buckets[addr] = b = new Bucket { Last = now };
            }
            b.Tokens = Mathf.Min(BurstPerAddress, b.Tokens + (now - b.Last) / RefillSeconds);
            b.Last = now;
            if (b.Tokens < 1f) return false;
            // (both limits passed: only now are both debited, so a request one of them refuses costs the other nothing)
            b.Tokens -= 1f;
            minuteCount++;
            return true;
        }

        byte[] Issue(string addr, float now)
        {
            Expire(now);
            if (nonceCount >= NoncesTotal) return null;
            if (!nonces.TryGetValue(addr, out var list)) nonces[addr] = list = new List<Nonce>();
            if (list.Count >= NoncesPerAddress) { list.RemoveAt(0); nonceCount--; }      // (the oldest of this address goes)
            var v = new byte[MpProtocol.NonceSize];
            rng.GetBytes(v);
            list.Add(new Nonce { Value = v, Until = now + NonceLife });
            nonceCount++;
            return v;
        }

        /// <summary>Whether this nonce was issued to this address and is still good; it is used up either way when found.</summary>
        public bool Take(string addr, byte[] nonce)
        {
            Expire(Time.realtimeSinceStartup);
            if (addr == null || nonce == null || !nonces.TryGetValue(addr, out var list)) return false;
            for (int i = 0; i < list.Count; i++)
                if (MpProtocol.FixedTimeEquals(list[i].Value, nonce))
                {
                    list.RemoveAt(i); nonceCount--;
                    return true;
                }
            return false;
        }

        void Expire(float now)
        {
            List<string> empty = null;
            foreach (var kv in nonces)
            {
                int before = kv.Value.Count;
                kv.Value.RemoveAll(x => x.Until < now);
                nonceCount -= before - kv.Value.Count;
                if (kv.Value.Count == 0) (empty ??= new List<string>()).Add(kv.Key);
            }
            if (empty != null) foreach (var k in empty) nonces.Remove(k);
        }

        void Prune(float now)
        {
            var old = new List<string>();
            foreach (var kv in buckets) if (now - kv.Value.Last > 60f) old.Add(kv.Key);
            foreach (var k in old) buckets.Remove(k);
        }

        public void Dispose()
        {
            try { socket.Close(); } catch (Exception) { }
            rng.Dispose();
        }
    }
}
#endif
