#if !SWITCH
// Multiplayer: LAN sessions (docs/MULTIPLAYER_SECURITY.md rules 1 + 7, "Session design").
//
// A host that is visible on the LAN broadcasts a small beacon every 2 s to UDP MpProtocol.BeaconPort: the session's name, game
// id, players / max, port and certificate hash - nothing else (no player names, ids or system details). The browser listens on
// that port only while it is open. A beacon is unauthenticated - anyone on the LAN can send one - so the list shows the
// certificate's short form for players to compare, and joining still pins the full hash from the beacon (MpSession).
using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Sockets;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public sealed class MpBeaconSender : IDisposable
    {
        // (the certificate service's socket on port + 1: a socket of its own would be one more open port - rule 1)
        readonly Socket socket;
        float next;
        public Func<MpProtocol.Beacon> What;

        public MpBeaconSender(MpCertService from)
        {
            socket = from.Socket;
            socket.EnableBroadcast = true;
        }

        public void Poll()
        {
            float now = Time.realtimeSinceStartup;
            if (now < next || What == null) return;
            next = now + 2f;
            byte[] data;
            try { data = MpProtocol.Write(What()); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("[MpBeacon] " + e.Message); return; }
            // the LAN, and this machine (another copy of the game here, which a broadcast does not always reach)
            foreach (var to in new[] { IPAddress.Broadcast, IPAddress.Loopback })
                try { socket.SendTo(data, new IPEndPoint(to, MpProtocol.BeaconPort)); }
                catch (SocketException) { }
        }

        public void Dispose() { What = null; }          // (the socket is the certificate service's: it closes it)
    }

    public sealed class MpBeaconBrowser : IDisposable
    {
        public const int MaxHosts = 32;
        const float Forget = 7f;

        public sealed class Host
        {
            public IPAddress Address;
            public MpProtocol.Beacon Beacon;
            public float Seen;
            // (one session is one certificate: heard by broadcast and by loopback, it is listed once)
            public string Key => MpIdentity.Hex(Beacon.CertSha256);
        }

        readonly Socket socket;
        readonly byte[] buf = new byte[512];
        bool disposed;               // (this browser's one Release of the multicast lock)
        readonly Dictionary<string, Host> hosts = new Dictionary<string, Host>();

        public MpBeaconBrowser()
        {
            socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { Blocking = false };
            // (other copies of the game on this machine may browse too)
            socket.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Bind(new IPEndPoint(IPAddress.Any, MpProtocol.BeaconPort));
            MpAndroidLan.Acquire();              // (Android: broadcasts reach the app only with the Wi-Fi multicast lock)
        }

        float otherSeen = float.NegativeInfinity;

        /// <summary>A session of another version of Lustre was heard in the last few seconds.</summary>
        public bool OtherVersion => Time.realtimeSinceStartup - otherSeen <= Forget;

        /// <summary>The hosts heard from in the last few seconds.</summary>
        public List<Host> Hosts
        {
            get
            {
                Poll();
                var r = new List<Host>(hosts.Values);
                r.Sort((a, b) => string.CompareOrdinal(a.Beacon.SessionName, b.Beacon.SessionName));
                return r;
            }
        }

        public void Poll()
        {
            float now = Time.realtimeSinceStartup;
            for (int i = 0; i < 64; i++)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                int n;
                try
                {
                    if (socket.Available <= 0) break;
                    n = socket.ReceiveFrom(buf, ref from);
                }
                catch (SocketException) { break; }
                catch (ObjectDisposedException) { return; }
                var b = MpProtocol.ParseBeacon(buf, n);
                if (b == null)
                {
                    if (MpProtocol.IsOtherBeacon(buf, n)) otherSeen = now;
                    continue;
                }
                var h = new Host { Address = ((IPEndPoint)from).Address, Beacon = b, Seen = now };
                if (hosts.TryGetValue(h.Key, out var had))
                {
                    // the address first heard keeps the entry until it goes quiet: a beacon from elsewhere with the same hash
                    // (spoofed) cannot redirect it (joining would fail on the certificate anyway, but the list stays usable)
                    if (!had.Address.Equals(h.Address)) continue;
                }
                else if (hosts.Count >= MaxHosts) continue;
                hosts[h.Key] = h;
            }
            List<string> old = null;
            foreach (var kv in hosts) if (now - kv.Value.Seen > Forget) (old ??= new List<string>()).Add(kv.Key);
            if (old != null) foreach (var k in old) hosts.Remove(k);
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            try { socket.Close(); } catch (Exception) { }
            MpAndroidLan.Release();
        }
    }
}
#endif
