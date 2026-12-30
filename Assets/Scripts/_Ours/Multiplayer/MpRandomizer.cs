#if !SWITCH
// Multiplayer: the wild Pokemon randomizer in a session.
//
// Players travelling together should meet the same Pokemon, so in a session everyone uses the HOST's randomizer (PcRandomizer:
// mode, degree, rules, seed - or off, when the host has none): the host sends it to each player as they join (RRand), the
// player uses it until the session ends, then its own again. The player's save and its randomizer.txt are never changed.
// docs/MULTIPLAYER_SECURITY.md: only the host sends (a frame from anyone else is struck on the host / ignored on a player),
// one fixed-size record (17 bytes: species and level options), every value checked to its range (PcRandomizer.Unpack refuses, never clamps), the
// first valid one is used for the whole session on a player (a host that resends is ignored); no text, nothing else read.
using System;
using Unity.Collections;
using Unity.Netcode;

namespace Udpr.Multiplayer
{
    public static class MpRandomizer
    {
        const string Msg = "udpr.rand";
        const byte RRand = 11;
        static int Frame => 1 + global::PcRandomizer.RecordSize;    // the type byte + the record (17 bytes, format 2)

        static NetworkManager nm;
        static bool hosting, attached;
        static bool applied;            // a valid record was used in this session

        static void Log(string s) { UnityEngine.Debug.Log("[MpRandomizer] " + s); }

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; attached = true;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                if (hosting) { Log("a frame from player " + sender + " - only the host sends this"); return; }
                if (sender != NetworkManager.ServerClientId || len != Frame) return;
                var d = new byte[len];
                reader.ReadBytesSafe(ref d, len);
                try { PlayerReceive(d); }
                catch (Exception e) { Log("frame handling: " + e.GetType().Name); }
            });
            // the host plays with its own randomizer, as it is
        }

        /// <summary>The session ended: this player's own randomizer again.</summary>
        internal static void Reset()
        {
            if (attached && !hosting && global::PcRandomizer.InSession)
            {
                var hosts = global::PcRandomizer.Current;
                global::PcRandomizer.SetSession(null);
                // (said too when both read the same and only the seed or a finer rule differs: other Pokemon appear again)
                if (!global::PcRandomizer.Current.PlaysAs(hosts))
                    MpChat.Notice(PcPlatform.PcStartMenuWords.W("Randomizer: your own again ({0}).", global::PcRandomizer.Current.InWords()));
            }
            attached = false; hosting = false; nm = null;
            applied = false;
        }

        // ------------------------------------------------------------------ host

        /// <summary>A player joined: it gets the host's randomizer.</summary>
        internal static void MemberIn(ulong client)
        {
            if (!attached || !hosting || nm == null) return;
            var rec = global::PcRandomizer.Pack(global::PcRandomizer.Current);
            try
            {
                using (var fw = new FastBufferWriter(Frame, Allocator.Temp))
                {
                    fw.WriteByteSafe(RRand);
                    fw.WriteBytesSafe(rec);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception e) { Log("send: " + e.GetType().Name); }
        }

        // ------------------------------------------------------------------ player

        static void PlayerReceive(byte[] d)
        {
            if (d[0] != RRand) return;
            if (applied) return;                                                           // (a host resending: the first valid one stands)
            var rec = new byte[global::PcRandomizer.RecordSize];
            Array.Copy(d, 1, rec, 0, rec.Length);
            var s = global::PcRandomizer.Unpack(rec);
            if (s == null) { Log("a randomizer record out of range - ignored"); return; }
            applied = true;
            global::PcRandomizer.SetSession(s);
            Log("the host's randomizer: " + s.Describe());
            MpChat.Notice(PcPlatform.PcStartMenuWords.W("Randomizer: the host's while you are here ({0}).", s.InWords()));
        }
    }
}
#endif
