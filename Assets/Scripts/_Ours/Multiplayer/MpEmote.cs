#if !SWITCH
// Multiplayer: emotes - one of the game's own balloons above a player, for everyone near them.
// Backported from uDPRE (PcWorldTalk.EmoteMenu, PcWorld.Emote, PcWorldAvatar.Emote of its 0.5.15 player): its twelve emotes in its
// order, shown with the game's own Emoticon. Lustre's: the message and its checks, the field button, the languages.
//
// Chosen from a list (MpTalk.PickEmote): "Emote" in the talk menu, or the game's L button, which does nothing else in the field; so its
// key (E), pad button and touch button are the ones the Options and the touch controls already have for L.
//
// A player sends TEmote + the emote's number to the host; the host passes it on with the sender's slot (REmote) to the players in the
// same area within Reach of the sender, by the positions it accepted (MpWorld), at most Burst per Window. A player shows it on the
// avatar it already shows for that slot, unless it muted that player. Display only (docs/MULTIPLAYER_SECURITY.md).
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpEmote
    {
        const string Msg = "udpr.emote";
        const byte TEmote = 1, REmote = 11;
        const int MaxFrame = 3;
        const float Reach = 40f;                       // world units: farther than an avatar can be seen
        const int Burst = 8;
        const float Window = 10f;
        const float OwnGap = 1.5f;                     // (this player's own pace, well below what the host lets through)
        const int StrikesToDrop = 20;

        // uDPRE's names and the balloon each one shows (FieldCanvas.SetBalloon's type)
        static readonly (string name, int balloon)[] Emotes =
        {
            ("Hello!", 21), ("Wow!", 0), ("Huh?", 7), ("Happy", 3), ("Love", 2), ("Sparkle", 11), ("...", 9), ("Sleepy", 10), ("Sad", 8), ("Angry", 12),
            ("Yes!", 19), ("No!", 20),
        };
        public static int Count => Emotes.Length;
        public static string Name(int emote) => emote == 6 ? Emotes[6].name : PcPlatform.PcStartMenuWords.W(Emotes[emote].name);
        public static bool Ok(int emote) => emote >= 0 && emote < Emotes.Length;

        static NetworkManager nm;
        static bool hosting, attached;
        static float lastOwn = -100f;

        sealed class Rate { public float WindowStart; public int Count, Strikes; }
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static void Log(string s) { UnityEngine.Debug.Log("[MpEmote] " + s); }

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; attached = true;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                if (len <= 0 || len > MaxFrame) { if (hosting) Strike(sender, "a frame of " + len + " bytes"); return; }
                var d = new byte[len];
                reader.ReadBytesSafe(ref d, len);
                try
                {
                    if (hosting) HostReceive(sender, d);
                    else if (sender == NetworkManager.ServerClientId) PlayerReceive(d);
                }
                catch (Exception e) { Log("frame handling: " + e.GetType().Name); if (hosting) Strike(sender, "a frame that threw"); }
            });
        }

        internal static void Reset()
        {
            attached = false; hosting = false; nm = null;
            rates.Clear();
            lastOwn = -100f;
        }

        /// <summary>(MpSession, host) A member left.</summary>
        internal static void ClientGone(ulong client) => rates.Remove(client);

        // ------------------------------------------------------------------ this player

        /// <summary>Shows an emote above this player, here and for the players near. False: nothing was shown (none like that, no session, too
        /// soon after the last).</summary>
        public static bool Send(int emote)
        {
            var me = EntityManager.activeFieldPlayer;
            if (!attached || !Ok(emote) || me == null || Time.realtimeSinceStartup - lastOwn < OwnGap) return false;
            lastOwn = Time.realtimeSinceStartup;
            Balloon(me.gameObject, emote);
            ToHost(new[] { TEmote, (byte)emote });
            return true;
        }

        internal static void TestSendRaw(byte[] frame) => ToHost(frame);        // (PcTest: past this side's checks)

        static void ToHost(byte[] bytes)
        {
            if (hosting) { HostReceive(NetworkManager.ServerClientId, bytes); return; }
            if (nm != null && nm.IsConnectedClient) SendTo(NetworkManager.ServerClientId, bytes);
        }

        static void SendTo(ulong client, byte[] bytes)
        {
            if (nm == null) return;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, NetworkDelivery.ReliableSequenced);
                }
            }
            catch (Exception e) { Log("send to " + client + ": " + e.GetType().Name); }
        }

        // ------------------------------------------------------------------ host

        static Rate RateOf(ulong client)
        {
            if (!rates.TryGetValue(client, out var r)) rates[client] = r = new Rate { WindowStart = Time.realtimeSinceStartup };
            return r;
        }

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            var r = RateOf(client);
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 5 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes < StrikesToDrop) return;
            Log("member " + client + " dropped: too many refused emote frames");
            try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
        }

        /// <summary>A player's frame, read whole: the emote's number, or -1.</summary>
        internal static int Read(byte[] d)
        {
            var r = new MpReader(d);
            return r.U8(out var t) && t == TEmote && r.U8(out var emote) && r.End() && Ok(emote) ? emote : -1;
        }

        internal static void HostReceive(ulong client, byte[] d)      // (internal: MpSelfTest)
        {
            if (MpSession.Current == null || MpSession.Current.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            int emote = Read(d);
            if (emote < 0) { Strike(client, "bad emote frame"); return; }
            var r = RateOf(client);
            float now = Time.realtimeSinceStartup;
            if (now - r.WindowStart >= Window) { r.WindowStart = now; r.Count = 0; }
            if (++r.Count > Burst * (1f + MpSession.Behind / Window)) { Strike(client, "emotes too fast"); return; }
            if (!MpWorld.HostWhere(client, out _, out var area, out var at, out _)) return;       // (in a menu, a battle, or not seen yet)
            var w = new[] { REmote, MpSession.SlotOfClient(client), (byte)emote };
            foreach (var c in MpWorld.HostInArea(area))
            {
                if (c == client || !MpWorld.HostWhere(c, out _, out _, out var to, out _)) continue;
                float dx = to.x - at.x, dz = to.z - at.z;
                if (dx * dx + dz * dz > Reach * Reach) continue;
                if (c == NetworkManager.ServerClientId) PlayerReceive(w); else SendTo(c, w);
            }
        }

        // ------------------------------------------------------------------ players (from the host only)

        public static int Shown { get; private set; }          // (PcTest) other players' emotes shown here so far
        public static int LastShown { get; private set; } = -1;

        internal static void PlayerReceive(byte[] d)            // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t) || t != REmote || !r.U8(out var from) || !r.U8(out var emote) || !r.End() || !Ok(emote)) return;
            if (MpWorld.NameOf(from) == null || MpChat.IsMuted(from)) return;
            var go = MpWorldAvatars.ObjectOf(from);
            if (go == null || !Balloon(go, emote)) return;
            Shown++; LastShown = emote;
            Log("#" + from + ": " + Emotes[emote].name);
        }

        // The game's balloon with its sound, for a second. Not for one behind the camera, whose balloon would be drawn upside down over the
        // picture (uDPRE shows it).
        static bool Balloon(GameObject on, int emote)
        {
            var cam = GameManager.fieldCamera != null ? GameManager.fieldCamera.GetCamera() : null;
            if (cam == null || cam.WorldToViewportPoint(on.transform.position).z <= 0f) return false;
            var icon = on.GetComponent<Dpr.FureaiHiroba.Emoticon>();
            if (icon == null) icon = on.AddComponent<Dpr.FureaiHiroba.Emoticon>();
            icon.Enter(Emotes[emote].balloon, true);
            return true;
        }
    }
}
#endif
