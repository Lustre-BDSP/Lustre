#if !SWITCH
// Multiplayer: the visible wild Pokemon (PcRoaming) shared by everybody in the same area.
// Backported from uDPRE (WildClient, WildCore, WildClaim of its 0.5.15 player): what a player sees of it - the same Pokemon for all, one
// that somebody battles is taken for the others and gone or back afterwards. Lustre's: how it is done. uDPRE reckons places and times from
// a clock and keeps the rest in a store on the host; here the game of one player (its owner) moves each of them as it always does, and
// the host keeps the register (MpWildHost) and says who battles which.
//
// This file: the message with its limits, and what this player knows of the area's Pokemon (Known). PcRoaming (PcRoamShared.cs) puts them
// on the field and asks. The table of frames and all checks: docs/MULTIPLAYER_SECURITY.md.
using System;
using System.Collections.Generic;
using Pml.PokePara;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpWild
    {
        const string Msg = "udpr.wild";
        const int MaxRate = 40;                        // frames per sender and second
        const int StrikesToDrop = 50;
        const int MaxKnown = 160;
        const float TickEvery = .5f;
        const int MaxSamples = 32;

        /// <summary>One wild Pokemon of this area, as the host told it.</summary>
        public sealed class Shared
        {
            public ushort Id;
            public byte Owner, Holder = MpWildWire.Nobody;     // slots
            public bool Water, Bold;
            public byte[] Core;
            public PokemonParam Param;                 // null: this game does not have it (never shown, never this player's)
            public Vector3 Home, Pos; public float Yaw;
            public byte Clip; public bool Asleep;
            public float Born;                         // (Time.unscaledTime)
            public int Noticed;                        // counts up: it saw somebody
            internal bool Dropped;                     // (this player has told the host that it is gone)
            internal float GiveAfter;                  // (... to find another owner, and does not ask again before this)
            public bool Mine => Owner == Me;
            public bool Free => Holder == MpWildWire.Nobody;

            internal struct Sample { public uint Ms; public Vector3 Pos; public float Yaw; public byte Clip; public bool Asleep; }
            internal readonly List<Sample> Samples = new List<Sample>();
            double offset; bool hasOffset, seesNow;

            internal void Take(uint ms, in MpWildWire.Move m)
            {
                if (Samples.Count > 0 && unchecked((int)(ms - Samples[Samples.Count - 1].Ms)) <= 0) return;
                if (Samples.Count >= MaxSamples) Samples.RemoveAt(0);
                Samples.Add(new Sample { Ms = ms, Pos = m.Pos, Yaw = m.Yaw, Clip = m.Clip, Asleep = (m.Flags & MpWildWire.Asleep) != 0 });
                Pos = m.Pos; Yaw = m.Yaw; Clip = m.Clip; Asleep = (m.Flags & MpWildWire.Asleep) != 0;
                bool sees = (m.Flags & MpWildWire.Noticed) != 0;
                if (sees && !seesNow) Noticed++;
                seesNow = sees;
            }

            /// <summary>It is somebody else's now, or stands: nothing of before is played on.</summary>
            internal void Still(Vector3 at, float yaw)
            {
                Samples.Clear();
                hasOffset = seesNow = false;
                Pos = at; Yaw = yaw;
            }

            /// <summary>Where to show it now: a little behind its owner, between two of the places it sent (as MpWorldAvatars.Move).</summary>
            internal void Play(out Vector3 pos, out float yaw, out byte clip, out bool asleep)
            {
                pos = Pos; yaw = Yaw; clip = Clip; asleep = Asleep;
                if (Samples.Count == 0) return;
                double now = Time.realtimeSinceStartupAsDouble * 1000.0, o = now - Samples[Samples.Count - 1].Ms;
                if (!hasOffset || o < offset || Math.Abs(o - offset) > 2000.0) { offset = o; hasOffset = true; }
                double at = now - offset - 150.0;
                while (Samples.Count >= 2 && Samples[1].Ms <= at) Samples.RemoveAt(0);
                var a = Samples[0];
                pos = a.Pos; yaw = a.Yaw; clip = a.Clip; asleep = a.Asleep;
                if (Samples.Count < 2) return;
                var b = Samples[1];
                if ((b.Pos - a.Pos).sqrMagnitude >= 25f) return;
                float t = Mathf.Clamp01((float)((at - a.Ms) / Math.Max(1.0, unchecked(b.Ms - a.Ms))));
                pos = Vector3.Lerp(a.Pos, b.Pos, t);
                yaw = Mathf.LerpAngle(a.Yaw, b.Yaw, t);
            }
        }

        /// <summary>What this player holds: the one it touched, from the host's yes until the end of its battle.</summary>
        public sealed class Held
        {
            public ushort Id; public byte[] Core; public bool Water;
        }

        static NetworkManager nm;
        static bool hosting, attached;
        static MpWildHost host;
        static float nextTick, keepAt;
        static readonly Dictionary<ushort, Shared> known = new Dictionary<ushort, Shared>();
        static ushort area = MpWorld.AwayArea;         // asked for
        static bool listed;                            // ... and its Pokemon came
        static ushort nonce;
        static readonly Queue<byte[]> own = new Queue<byte[]>();      // (the host's own player's frames, see Tick)

        sealed class Rate { public float Start; public int Count, Strikes; }
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static void Log(string s) { UnityEngine.Debug.Log("[MpWild] " + s); }

        /// <summary>In a session (PcRoaming shares what it does).</summary>
        public static bool On => attached && MpSession.Current != null;
        /// <summary>In one, and the host has told what is in this area.</summary>
        public static bool Listed => On && listed;
        public static IReadOnlyDictionary<ushort, Shared> Known => known;
        internal static ushort Area => area;
        static byte Me => MpSession.Current != null ? MpSession.Current.OwnSlot : MpWildWire.Nobody;

        // ------------------------------------------------------------------ the session

        /// <summary>MpWildHost.Rarity. canGlow: this session has wild Terastallized ones and this can be one.</summary>
        internal static int Rarity(PokemonParam p, bool canGlow)
        {
            bool alpha = PcPlatform.PcAlphas.Marked(p), glows = global::NatDex.TeraTypes.Stored(p).State == global::NatDex.TeraTypeRecord.State.Stored;
            return glows && (alpha || !canGlow) ? -1 : alpha || glows ? 1 : 0;
        }

        internal static void Attach(NetworkManager manager, bool isHost)
        {
            Reset();
            nm = manager; hosting = isHost; attached = true;
            if (hosting)
                host = new MpWildHost
                {
                    Where = Where, SlotOf = MpSession.SlotOfClient, Strike = Strike, Now = () => Time.realtimeSinceStartup, AtOnce = () => PcPlatform.PcRoaming.AtOnce,
                    Rarity = p => Rarity(p, global::NatDex.TeraTypes.CanChange(p) && PcPlatform.PcGameOptions.On(global::NatDex.TeraWild.Key)),
                    Send = (client, bytes, reliable) => { if (client == NetworkManager.ServerClientId) PlayerReceive(bytes); else SendTo(client, bytes, reliable); },
                };
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                if (len <= 0 || len > MpWildWire.MaxFrame) { if (hosting) Strike(sender, "a frame of " + len + " bytes"); return; }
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
            bool was = attached;
            attached = false; hosting = false; nm = null; host = null;
            rates.Clear(); own.Clear();
            Forget();
            area = MpWorld.AwayArea;
            Now = null; partnerCaught = false;
            if (was) PcPlatform.PcRoaming.SharingEnded();
        }

        static void Forget() { known.Clear(); listed = false; }

        /// <summary>(MpSession, host) A member left.</summary>
        internal static void ClientGone(ulong client) { rates.Remove(client); host?.ClientGone(client); }

        /// <summary>(MpSession, each frame.)</summary>
        internal static void Tick()
        {
            // (not at once when they are made: that is mostly in the middle of telling the others something, and the order would change)
            for (int n = own.Count; n > 0 && own.Count > 0; n--)
                try { HostReceive(NetworkManager.ServerClientId, own.Dequeue()); } catch (Exception e) { Log("own frame: " + e); }
            // (from the touch to the battle's first moment the screen changes, and a slow disk can take its time over it)
            if (Now != null && Time.realtimeSinceStartup >= keepAt && !PlayerWork.isBattling && FieldManager.Instance != null && FieldManager.Instance.IsEncountUpdate())
            {
                keepAt = Time.realtimeSinceStartup + 3f;
                KeepHeld();
            }
            if (host == null || Time.realtimeSinceStartup < nextTick) return;
            nextTick = Time.realtimeSinceStartup + TickEvery;
            host.Tick();
        }

        static MpWildHost.Seen Where(ulong client)
        {
            var s = new MpWildHost.Seen { Battling = MpWorld.HostBattling(client) };
            if (!MpWorld.HostWhere(client, out _, out s.Area, out s.At, out var flags)) return s;
            s.Here = true;
            s.Busy = (flags & (byte)MpWorld.Flag.Busy) != 0;
            return s;
        }

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            var r = RateOf(client);
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 10 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes < StrikesToDrop) return;
            Log("member " + client + " dropped: too many refused frames");
            try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
        }

        static Rate RateOf(ulong client)
        {
            if (!rates.TryGetValue(client, out var r)) rates[client] = r = new Rate { Start = Time.realtimeSinceStartup };
            return r;
        }

        static void HostReceive(ulong client, byte[] d)
        {
            if (host == null || MpSession.Current == null) return;
            if (MpSession.Current.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            if (client != NetworkManager.ServerClientId)
            {
                var r = RateOf(client);
                float now = Time.realtimeSinceStartup;
                if (now - r.Start >= 1f) { r.Start = now; r.Count = 0; }
                int most = (int)(MaxRate * (1f + MpSession.Behind));             // (a game that stood still gets it all in one go)
                if (++r.Count > most) { if (r.Count == most + 1) Strike(client, "too many frames"); return; }
            }
            host.Receive(client, d);
        }

        static bool ToHost(byte[] bytes, bool reliable = true)
        {
            if (hosting) { own.Enqueue(bytes); return true; }
            return nm != null && nm.IsConnectedClient && SendTo(NetworkManager.ServerClientId, bytes, reliable);
        }

        static bool SendTo(ulong client, byte[] bytes, bool reliable)
        {
            if (nm == null) return false;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
                }
                return true;
            }
            catch (Exception e) { Log("send to " + client + ": " + e.GetType().Name); return false; }
        }

        internal static void TestForget() => Forget();
        internal static void TestTakeBack() => host?.TestTakeBack();
        internal static void TestSendRaw(byte[] frame) => ToHost(frame);       // (PcTest: past this side's checks)

        // ------------------------------------------------------------------ this player asks (PcRoaming)

        /// <summary>This player is in an area whose Pokemon it wants, or (AwayArea) in none.</summary>
        internal static void Stay(ushort where)
        {
            if (!On || where == area) return;
            if (!ToHost(where == MpWorld.AwayArea ? new[] { MpWildWire.TLeave } : new MpWriter(4).U8(MpWildWire.TEnter).U16(where).ToArray())) return;
            area = where;
            Forget();
        }

        /// <summary>One this player's game rolled: the host's answer names the number returned (0: it was not sent).</summary>
        internal static ushort Offer(PokemonParam p, Vector3 home, float yaw, bool water, bool bold)
        {
            if (!Listed) return 0;
            if (++nonce == 0) nonce = 1;
            return ToHost(MpWildWire.Write(new MpWildWire.Offer { Nonce = nonce, Flags = (byte)((water ? MpWildWire.Water : 0) | (bold ? MpWildWire.Bold : 0)),
                Home = home, Yaw = yaw, Core = CoreOf(p) })) ? nonce : (ushort)0;
        }

        /// <summary>The bytes of a wild one, as they go to the others.</summary>
        static byte[] CoreOf(PokemonParam p)
        {
            var core = new byte[MpWildWire.CoreBytes];
            p.Serialize_Core(core);
            return core;
        }

        internal static void Moves(List<MpWildWire.Move> moves) => ToHost(MpWildWire.Write((uint)(Time.realtimeSinceStartupAsDouble * 1000.0), moves, null), false);
        internal static void Gone(ushort id) => ToHost(MpWildWire.Id(MpWildWire.TGone, id));
        internal static void Give(ushort id) => ToHost(MpWildWire.Id(MpWildWire.TGive, id));
        internal static bool Touch(ushort id) => ToHost(MpWildWire.Id(MpWildWire.TTouch, id));

        // ------------------------------------------------------------------ the host's word

        internal static void PlayerReceive(byte[] d)               // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var type)) return;
            switch (type)
            {
                case MpWildWire.RClear:
                    if (!r.End()) return;
                    Forget();
                    listed = true;
                    return;
                case MpWildWire.RAdd:
                {
                    if (!MpWildWire.Read(r, out MpWildWire.Add a) || !listed || known.Count >= MaxKnown && !known.ContainsKey(a.Id)) return;
                    if (!MpWildWire.Wild(a.Core, out var p, out var lack)) { Log("broken data for one"); return; }
                    var s = new Shared { Id = a.Id, Owner = a.Owner, Holder = a.Holder, Water = (a.Flags & MpWildWire.Water) != 0, Bold = (a.Flags & MpWildWire.Bold) != 0,
                        Core = a.Core, Param = lack == MpLack.None ? p : null, Home = a.Home, Pos = a.Pos, Yaw = a.Yaw, Clip = a.Clip, Born = Time.unscaledTime - a.Age };
                    known[a.Id] = s;
                    if (a.Nonce != 0 && s.Mine) PcPlatform.PcRoaming.Accepted(a.Nonce, s);
                    else if (s.Mine && s.Param == null) Give(s.Id);
                    return;
                }
                case MpWildWire.RRefused:
                {
                    if (!r.U16(out var n) || !r.U8(out var why) || !r.End()) return;
                    PcPlatform.PcRoaming.Refused(n, (MpWildWire.Why)why);
                    return;
                }
                case MpWildWire.RMoves:
                {
                    if (!r.U8(out var from) || !MpWildWire.ReadMoves(r, out var ms, moves)) return;
                    foreach (var m in moves)
                        if (known.TryGetValue(m.Id, out var s) && s.Owner == from && !s.Mine && s.Free) s.Take(ms, m);
                    return;
                }
                case MpWildWire.ROwner:
                {
                    if (!r.U16(out var id) || !r.U8(out var owner) || !MpWildWire.Place(r, out var at) || !MpWildWire.Turn(r, out var yaw) || !r.End()) return;
                    if (owner == MpWildWire.Nobody || !known.TryGetValue(id, out var s)) return;
                    s.Owner = owner;
                    s.Still(at, yaw);
                    if (s.Mine && s.Param == null) Give(id);
                    return;
                }
                case MpWildWire.RHeld:
                {
                    if (!r.U16(out var id) || !r.U8(out var holder) || !MpWildWire.Place(r, out var at) || !MpWildWire.Turn(r, out var yaw) || !r.End()) return;
                    if (!known.TryGetValue(id, out var s))
                    {
                        if (holder == Me && holder != MpWildWire.Nobody) End(id, false);
                        return;
                    }
                    s.Holder = holder;
                    s.Still(at, yaw);
                    if (holder == Me && holder != MpWildWire.Nobody) Granted(s);
                    else if (Now != null && Now.Id == id) Now = null;       // (the host took it back: its battle never began)
                    return;
                }
                case MpWildWire.RGone:
                {
                    if (!r.U16(out var id) || !r.End()) return;
                    known.Remove(id);
                    return;
                }
                case MpWildWire.RNo:
                {
                    if (!r.U16(out var id) || !r.U8(out var why) || !r.U8(out var who) || !r.End()) return;
                    PcPlatform.PcRoaming.Denied(id, (MpWildWire.Why)why, who);
                    return;
                }
            }
        }
        static readonly List<MpWildWire.Move> moves = new List<MpWildWire.Move>();

        // ------------------------------------------------------------------ the one this player battles, and Team Up's part in it

        static bool partnerCaught;

        /// <summary>What this player holds now; null: nothing.</summary>
        public static Held Now { get; private set; }

        /// <summary>The slot of the player battling it, 255: nobody (or it is not here).</summary>
        public static byte HolderOf(ushort id) => known.TryGetValue(id, out var s) ? s.Holder : MpWildWire.Nobody;

        /// <summary>Called when the host lets this player battle one, before the battle begins. True: the caller takes it from here, with KeepHeld,
        /// StartBattle and Release.</summary>
        public static Func<Held, bool> Intercept;

        /// <summary>While the battle has not begun: at least every 5 s, for a minute at most; then the host frees it.</summary>
        public static void KeepHeld() { if (Now != null) Touch(Now.Id); }

        /// <summary>The ordinary battle on the one this player holds. False: not possible now (it is released).</summary>
        public static bool StartBattle()
        {
            if (Now == null) return false;
            if (known.TryGetValue(Now.Id, out var s) && PcPlatform.PcRoaming.BattleShared(s)) return true;
            Release(false);
            return false;
        }

        /// <summary>It is over: gone for everybody, or it walks on.</summary>
        public static void Release(bool gone)
        {
            if (Now == null) return;
            ushort id = Now.Id;
            Now = null; partnerCaught = false;
            if (gone && known.TryGetValue(id, out var s)) s.Dropped = true;
            End(id, gone);
        }

        /// <summary>Another player of this battle caught it (before the battle's end is noted here).</summary>
        public static void PartnerCaught() => partnerCaught = Now != null;

        static void End(ushort id, bool gone) => ToHost(new MpWriter(4).U8(MpWildWire.TEnd).U16(id).U8(gone ? 1 : 0).ToArray());

        static void Granted(Shared s)
        {
            if (Now != null && Now.Id == s.Id) return;
            // (not waiting any more: the answer came too late, or something else began in the meantime)
            if (!PcPlatform.PcRoaming.Waiting(s.Id) || s.Param == null) { PcPlatform.PcRoaming.StopWaiting(); End(s.Id, false); return; }
            Now = new Held { Id = s.Id, Core = s.Core, Water = s.Water };
            partnerCaught = false;
            PcPlatform.PcRoaming.StopWaiting();
            bool taken = false;
            if (Intercept != null)
                try { taken = Intercept(Now); } catch (Exception e) { Log("Team Up: " + e.GetType().Name + " " + e.Message); }
            if (!taken) StartBattle();
        }

        /// <summary>(PcRoaming.NoteBattleResult) A battle ended. As in uDPRE: beaten, caught or fled is gone, otherwise it walks on.</summary>
        internal static void BattleEnded(Dpr.Battle.Logic.BtlResult r)
        {
            if (Now == null) return;
            Release(partnerCaught || r == Dpr.Battle.Logic.BtlResult.BTL_RESULT_WIN || r == Dpr.Battle.Logic.BtlResult.BTL_RESULT_CAPTURE
                || r == Dpr.Battle.Logic.BtlResult.BTL_RESULT_RUN_ENEMY);
        }
    }
}
#endif
