#if !SWITCH
// Multiplayer: the time of day in a session.
//
// Players travelling together see the same sky and meet the same Pokemon, so everyone has the HOST's time of day (PcGameClock): the host sends
// it to each player as they join, when it changes its option and once a minute, and between two words a guest's clock runs on by itself. The
// real date stays each player's own, and so does what happens once a day.
// docs/MULTIPLAYER_SECURITY.md: only the host sends (a frame from anyone else is ignored), one fixed-size frame of 6 bytes, both numbers
// checked to their range and refused whole otherwise; no text, nothing else read. A host of an earlier version sends none: each player keeps
// their own clock then, as before.
using System;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpClock
    {
        const string Msg = "udpr.clock";
        const byte RClock = 11;
        internal const int Frame = 1 + 3 + 2;       // the type | the second of the day | minutes a day takes
        const float Every = 60f;

        static NetworkManager nm;
        static bool hosting, told;
        static float next;

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; next = 0f;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                if (hosting || sender != NetworkManager.ServerClientId || reader.Length - reader.Position != Frame) return;
                var d = new byte[Frame];
                reader.ReadBytesSafe(ref d, Frame);
                if (!Receive(d)) { Debug.Log("[MpClock] not a time - ignored"); return; }
                if (told) return;
                told = true;
                MpChat.Notice(PcPlatform.PcStartMenuWords.W("Time of day: the host's while you are here."));
            });
        }

        internal static void Reset()
        {
            PcPlatform.PcGameClock.HostGone();
            nm = null; hosting = false; told = false;
        }

        internal static byte[] Pack(int second, int day) => new[] { RClock, (byte)second, (byte)(second >> 8), (byte)(second >> 16), (byte)day, (byte)(day >> 8) };

        internal static bool Receive(byte[] d) =>
            d.Length == Frame && d[0] == RClock && PcPlatform.PcGameClock.FromHost(d[1] | d[2] << 8 | d[3] << 16, d[4] | d[5] << 8);

        /// <summary>A player joined: it gets the host's time.</summary>
        internal static void MemberIn(ulong client) { if (hosting && nm != null) Send(client); }

        /// <summary>The host changed its option, or a minute is over.</summary>
        internal static void Changed()
        {
            if (!hosting || nm == null || !nm.IsListening) return;
            next = Time.realtimeSinceStartup + Every;
            foreach (ulong client in nm.ConnectedClientsIds)
                if (client != nm.LocalClientId) Send(client);
        }

        /// <summary>Each picture of a session (MpSession).</summary>
        internal static void Tick() { if (hosting && Time.realtimeSinceStartup >= next) Changed(); }

        static void Send(ulong client)
        {
            var (second, day) = PcPlatform.PcGameClock.Told;
            try
            {
                using (var fw = new FastBufferWriter(Frame, Allocator.Temp))
                {
                    fw.WriteBytesSafe(Pack(second, day));
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception e) { Debug.Log("[MpClock] send: " + e.GetType().Name); }
        }
    }
}
#endif
