#if !SWITCH
// Multiplayer: the host's register of the visible wild Pokemon a session shares, and the frames of MpWild.
//
// Every one has an owner (the player whose game moves it) and perhaps a holder (the player battling it). Players ask, the host decides, by
// the places it accepted from them (MpWorld); the rules and the table of frames are in docs/MULTIPLAYER_SECURITY.md. It knows nothing of the
// scene and gets its surroundings as functions, so that MpSelfTest can play a session of three through it.
using System;
using System.Collections.Generic;
using Pml.PokePara;
using UnityEngine;

namespace Udpr.Multiplayer
{
    /// <summary>The frames of MpWild: built and read whole, every value within its limits.</summary>
    internal static class MpWildWire
    {
        // from a player
        public const byte TEnter = 1, TLeave = 2, TOffer = 3, TMoves = 4, TGone = 5, TGive = 6, TTouch = 7, TEnd = 8;
        // from the host
        public const byte RAdd = 21, RRefused = 22, RMoves = 23, ROwner = 24, RHeld = 25, RGone = 26, RNo = 27, RClear = 28;

        public const byte Nobody = 255;
        public const byte Water = 1, Bold = 2;                 // (flags of one)
        public const byte Noticed = 1, Asleep = 2;             // (flags of a move)
        public const int MaxMoves = 16;
        public const int CoreBytes = CoreParam.DATASIZE;
        public const int MaxFrame = 64 + CoreBytes;
        public const int MoveBytes = 18;

        public enum Why : byte { Full = 1, Place = 2, Data = 3, Held = 4, Gone = 5, Far = 6, Busy = 7 }

        public struct Move
        {
            public ushort Id;
            public Vector3 Pos; public float Yaw;
            public byte Clip, Flags;
        }

        public struct Offer
        {
            public ushort Nonce; public byte Flags;
            public Vector3 Home; public float Yaw;
            public byte[] Core;
        }

        public struct Add
        {
            public ushort Id, Nonce, Age; public byte Owner, Holder, Flags, Clip;
            public Vector3 Home, Pos; public float Yaw;
            public byte[] Core;
        }

        static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
        static bool Coord(MpReader r, out float f)
        {
            f = 0;
            if (!r.U32(out var u)) return false;
            f = BitConverter.Int32BitsToSingle((int)u);
            return !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f) <= MpWorld.MaxCoord;
        }
        public static bool Place(MpReader r, out Vector3 v)
        {
            v = default;
            return Coord(r, out v.x) && Coord(r, out v.y) && Coord(r, out v.z);
        }
        public static MpWriter Place(this MpWriter w, Vector3 v) => w.U32(Bits(v.x)).U32(Bits(v.y)).U32(Bits(v.z));
        public static MpWriter Turn(this MpWriter w, float yaw) => w.U16(Mathf.Clamp((int)(Mathf.Repeat(yaw, 360f) * 100f), 0, 35999));
        public static bool Turn(MpReader r, out float yaw)
        {
            yaw = 0f;
            if (!r.U16(out var u) || u >= 36000) return false;
            yaw = u / 100f;
            return true;
        }

        public static byte[] Write(in Offer o) => new MpWriter(MaxFrame).U8(TOffer).U16(o.Nonce).U8(o.Flags).Place(o.Home).Turn(o.Yaw).Raw(o.Core).ToArray();
        public static bool Read(MpReader r, out Offer o)
        {
            o = default;
            return r.U16(out o.Nonce) && r.U8(out o.Flags) && (o.Flags & ~(Water | Bold)) == 0 && Place(r, out o.Home) && Turn(r, out o.Yaw)
                && r.Bytes(CoreBytes, CoreBytes, out o.Core) && r.End();
        }

        public static byte[] Write(in Add a) => new MpWriter(MaxFrame).U8(RAdd).U16(a.Id).U16(a.Nonce).U8(a.Owner).U8(a.Holder).U8(a.Flags).U8(a.Clip).U16(a.Age)
            .Place(a.Home).Place(a.Pos).Turn(a.Yaw).Raw(a.Core).ToArray();
        public static bool Read(MpReader r, out Add a)
        {
            a = default;
            return r.U16(out a.Id) && a.Id != 0 && r.U16(out a.Nonce) && r.U8(out a.Owner) && a.Owner != Nobody && r.U8(out a.Holder) && r.U8(out a.Flags)
                && (a.Flags & ~(Water | Bold)) == 0 && r.U8(out a.Clip) && r.U16(out a.Age) && Place(r, out a.Home) && Place(r, out a.Pos) && Turn(r, out a.Yaw)
                && r.Bytes(CoreBytes, CoreBytes, out a.Core) && r.End();
        }

        /// <summary>Moves: from a player (from null) or passed on by the host with the owner's slot.</summary>
        public static byte[] Write(uint ms, List<Move> moves, byte? from)
        {
            var w = new MpWriter(8 + MaxMoves * MoveBytes);
            if (from == null) w.U8(TMoves); else w.U8(RMoves).U8(from.Value);
            w.U32(ms).U8(moves.Count);
            foreach (var m in moves) w.U16(m.Id).Place(m.Pos).Turn(m.Yaw).U8(m.Clip).U8(m.Flags);
            return w.ToArray();
        }
        public static bool ReadMoves(MpReader r, out uint ms, List<Move> moves)
        {
            moves.Clear();
            if (!r.U32(out ms) || !r.U8(out var n) || n < 1 || n > MaxMoves) return false;
            for (int i = 0; i < n; i++)
            {
                var m = new Move();
                if (!r.U16(out m.Id) || !Place(r, out m.Pos) || !Turn(r, out m.Yaw) || !r.U8(out m.Clip) || !r.U8(out m.Flags) || (m.Flags & ~(Noticed | Asleep)) != 0) return false;
                moves.Add(m);
            }
            return r.End();
        }

        public static byte[] Id(byte type, ushort id) => new MpWriter(4).U8(type).U16(id).ToArray();

        /// <summary>The Pokemon in these bytes when it can be a wild one: sound (MpPeerData), no Egg, nothing on it that only a trainer's has. Null
        /// with a lack of None: refused; with another: sound, but this game does not have all of it.</summary>
        public static bool Wild(byte[] core, out PokemonParam p, out MpLack lack)
        {
            if (!MpPeerData.Pokemon(core, out _, out lack, out p)) return false;
            try
            {
                if (p.IsEgg(EggCheckType.BOTH_EGG) || p.GetEventPokeFlag() || p.HaveNickName()) return false;
                for (int i = 0; i < 6; i++) if (p.GetEffortPower((PowerID)i) != 0) return false;
                return lack == MpLack.Species || lack == MpLack.Form || !NatDex.Fusion.IsFused(p);
            }
            catch (Exception) { return false; }
        }
    }

    internal sealed class MpWildHost
    {
        public struct Seen
        {
            public bool Here;                  // in the field, by a recent state
            public bool Busy, Battling;
            public ushort Area; public Vector3 At;
        }

        // the surroundings
        public Func<ulong, Seen> Where;
        public Func<ulong, byte> SlotOf;
        public Action<ulong, byte[], bool> Send;           // (reliable)
        public Action<ulong, string> Strike;
        public Func<float> Now;
        public Func<int> AtOnce;
        /// <summary>1: an Alpha or a Terastallized one (one of them near a player at a time). 0: an ordinary one. -1: none that this session's options can bring.</summary>
        public Func<PokemonParam, int> Rarity;

        public const float OfferReach = 36f, NearReach = 30f, AlphaReach = 60f, OwnReach = 60f, GiveReach = 34f, TouchReach = 8f, SeeReach = 80f;
        const float MaxSpeed = 12f, SpeedSlack = 3f;
        const int MaxAll = 160;
        const int OffersPer = 30; const float OffersIn = 10f;
        const float BeginIn = 10f, KeepAtMost = 60f;       // a held one whose battle has not begun
        const float BusyFor = 1f;

        sealed class One
        {
            public ushort Id; public ushort Area;
            public byte[] Core; public byte Flags; public bool Rare;
            public Vector3 Home, Pos; public float Yaw; public byte Clip;
            public float Born, MovedAt;
            public ulong Owner; public ulong? Holder;
            public float HeldAt, KeptAt; public bool Fought;
            public HashSet<ulong> Cannot;                  // players whose game has no such Pokemon
        }

        sealed class Viewer
        {
            public ushort Want, Area = MpWorld.AwayArea;   // asked for; what it was sent
            public float BusySince = -1f;
            public float OffersAt = -100f; public int Offers;
        }

        readonly Dictionary<ushort, One> all = new Dictionary<ushort, One>();
        readonly Dictionary<ulong, Viewer> viewers = new Dictionary<ulong, Viewer>();
        readonly List<MpWildWire.Move> moves = new List<MpWildWire.Move>();
        readonly List<One> scratch = new List<One>();
        ushort lastId;

        public int Count => all.Count;
        public byte HolderOf(ushort id) => all.TryGetValue(id, out var o) && o.Holder is ulong h ? SlotOf(h) : MpWildWire.Nobody;

        static float Apart(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x, z = a.z - b.z;
            return Mathf.Sqrt(x * x + z * z);
        }

        void ToArea(ushort area, byte[] frame)
        {
            foreach (var v in viewers) if (v.Value.Area == area) Send(v.Key, frame, true);
        }

        // ------------------------------------------------------------------ frames

        public void Receive(ulong client, byte[] d)
        {
            var r = new MpReader(d);
            if (!r.U8(out var type)) { Strike(client, "empty"); return; }
            if (!viewers.TryGetValue(client, out var v)) viewers[client] = v = new Viewer { Want = MpWorld.AwayArea };
            switch (type)
            {
                case MpWildWire.TEnter:
                    if (!r.U16(out var area) || !r.End() || area == MpWorld.AwayArea) { Strike(client, "bad enter"); return; }
                    if (v.Area != MpWorld.AwayArea) Leave(client, v);
                    v.Want = area;
                    Admit(client, v);
                    return;
                case MpWildWire.TLeave:
                    if (!r.End()) { Strike(client, "bad leave"); return; }
                    v.Want = MpWorld.AwayArea;
                    Leave(client, v);
                    return;
                case MpWildWire.TOffer:
                    if (!MpWildWire.Read(r, out MpWildWire.Offer offer)) { Strike(client, "bad offer"); return; }
                    Offered(client, v, offer);
                    return;
                case MpWildWire.TMoves:
                    if (!MpWildWire.ReadMoves(r, out var ms, moves)) { Strike(client, "bad moves"); return; }
                    Moved(client, v, ms);
                    return;
                case MpWildWire.TEnd:
                    if (!r.U16(out var ended) || !r.U8(out var gone) || gone > 1 || !r.End()) { Strike(client, "bad end"); return; }
                    if (all.TryGetValue(ended, out var held) && held.Holder == client) Over(held, gone == 1);
                    return;
                case MpWildWire.TGone:
                case MpWildWire.TGive:
                case MpWildWire.TTouch:
                    if (!r.U16(out var id) || !r.End()) { Strike(client, "bad frame of type " + type); return; }
                    if (type == MpWildWire.TTouch) { Touched(client, v, id); return; }
                    // (not its own any more: it changed hands while this was on its way)
                    if (!all.TryGetValue(id, out var one) || one.Owner != client || one.Holder != null) return;
                    if (type == MpWildWire.TGone) { Remove(one); return; }
                    if (Near(one.Pos, client, v)) (one.Cannot ?? (one.Cannot = new HashSet<ulong>())).Add(client);
                    if (!GiveAway(one)) Remove(one);
                    return;
                default:
                    Strike(client, "unknown frame type " + type);
                    return;
            }
        }

        // Still close to its owner, who does not want it: its game has no such Pokemon.
        bool Near(Vector3 pos, ulong client, Viewer v)
        {
            var at = Where(client);
            return at.Here && at.Area == v.Area && Apart(at.At, pos) < NearReach;
        }

        /// <summary>Sends an area's Pokemon to a player who asked for it, once the host has seen the player there.</summary>
        void Admit(ulong client, Viewer v)
        {
            if (v.Want == MpWorld.AwayArea || v.Area == v.Want) return;
            var at = Where(client);
            if (!at.Here || at.Area != v.Want) return;
            v.Area = v.Want;
            Send(client, new[] { MpWildWire.RClear }, true);
            foreach (var o in all.Values) if (o.Area == v.Area) Send(client, Added(o, 0), true);
        }

        byte[] Added(One o, ushort nonce) => MpWildWire.Write(new MpWildWire.Add
        {
            Id = o.Id, Nonce = nonce, Owner = SlotOf(o.Owner), Holder = o.Holder is ulong h ? SlotOf(h) : MpWildWire.Nobody, Flags = o.Flags, Clip = o.Clip,
            Age = (ushort)Mathf.Clamp(Now() - o.Born, 0f, 65535f), Home = o.Home, Pos = o.Pos, Yaw = o.Yaw, Core = o.Core,
        });

        void Offered(ulong client, Viewer v, in MpWildWire.Offer offer)
        {
            float now = Now();
            if (now - v.OffersAt >= OffersIn) { v.OffersAt = now; v.Offers = 0; }
            if (++v.Offers > OffersPer * (1f + MpSession.Behind / OffersIn)) { Strike(client, "offers too fast"); return; }
            void No(MpWildWire.Why why, ushort nonce) => Send(client, new MpWriter(4).U8(MpWildWire.RRefused).U16(nonce).U8((byte)why).ToArray(), true);

            var at = Where(client);
            if (v.Area == MpWorld.AwayArea || !at.Here || at.Area != v.Area || Apart(at.At, offer.Home) > OfferReach) { No(MpWildWire.Why.Place, offer.Nonce); return; }
            if (!MpWildWire.Wild(offer.Core, out var p, out var lack)) { Strike(client, "an offer that is no wild Pokemon"); No(MpWildWire.Why.Data, offer.Nonce); return; }
            int rarity = Rarity(p);
            // (no strike: it may be left over from before the session)
            if (rarity < 0) { No(MpWildWire.Why.Data, offer.Nonce); return; }
            bool rare = rarity > 0;
            int near = 0;
            foreach (var o in all.Values)
            {
                if (o.Area != v.Area) continue;
                if (Apart(o.Pos, at.At) < NearReach) near++;
                if (rare && o.Rare && Apart(o.Pos, offer.Home) < AlphaReach) { No(MpWildWire.Why.Full, offer.Nonce); return; }
            }
            if (near >= AtOnce() || all.Count >= MaxAll) { No(MpWildWire.Why.Full, offer.Nonce); return; }

            do { if (++lastId == 0) lastId = 1; } while (all.ContainsKey(lastId));
            var one = new One { Id = lastId, Area = v.Area, Core = offer.Core, Flags = offer.Flags, Rare = rare, Home = offer.Home, Pos = offer.Home, Yaw = offer.Yaw,
                Born = now, MovedAt = now, Owner = client };
            // (the host's game may lack what another player's has: then it is only passed on)
            all[one.Id] = one;
            foreach (var w in viewers) if (w.Value.Area == one.Area) Send(w.Key, Added(one, w.Key == client ? offer.Nonce : (ushort)0), true);
        }

        void Moved(ulong client, Viewer v, uint ms)
        {
            var at = Where(client);
            float now = Now();
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var m = moves[i];
                bool ok = all.TryGetValue(m.Id, out var o) && o.Owner == client && o.Holder == null && at.Here && at.Area == o.Area && Apart(at.At, m.Pos) <= OwnReach
                    && Apart(o.Pos, m.Pos) <= MaxSpeed * (now - o.MovedAt) + SpeedSlack;
                if (!ok) { moves.RemoveAt(i); continue; }
                o.Pos = m.Pos; o.Yaw = m.Yaw; o.Clip = m.Clip; o.MovedAt = now;
            }
            if (moves.Count == 0) return;
            byte[] frame = null;
            foreach (var w in viewers)
            {
                if (w.Key == client || w.Value.Area != v.Area) continue;
                var other = Where(w.Key);
                if (!other.Here || Apart(other.At, at.At) > SeeReach) continue;
                Send(w.Key, frame ?? (frame = MpWildWire.Write(ms, moves, SlotOf(client))), false);
            }
        }

        void Touched(ulong client, Viewer v, ushort id)
        {
            float now = Now();
            void No(MpWildWire.Why why, byte who) => Send(client, new MpWriter(6).U8(MpWildWire.RNo).U16(id).U8((byte)why).U8(who).ToArray(), true);
            if (!all.TryGetValue(id, out var o)) { No(MpWildWire.Why.Gone, MpWildWire.Nobody); return; }
            if (o.Holder == client) { if (now - o.HeldAt < KeepAtMost) o.KeptAt = now; return; }
            if (o.Holder is ulong other) { No(MpWildWire.Why.Held, SlotOf(other)); return; }
            var at = Where(client);
            if (!at.Here || at.Battling || at.Area != o.Area || v.Area != o.Area || Apart(at.At, o.Pos) > TouchReach) { No(MpWildWire.Why.Far, MpWildWire.Nobody); return; }
            foreach (var x in all.Values) if (x.Holder == client) { No(MpWildWire.Why.Busy, MpWildWire.Nobody); return; }
            o.Holder = client; o.HeldAt = o.KeptAt = now; o.Fought = false;
            ToArea(o.Area, Held(o));
        }

        byte[] Held(One o) => new MpWriter(20).U8(MpWildWire.RHeld).U16(o.Id).U8(o.Holder is ulong h ? SlotOf(h) : MpWildWire.Nobody).Place(o.Pos).Turn(o.Yaw).ToArray();

        internal void TestTakeBack() { foreach (var o in new List<One>(all.Values)) if (o.Holder != null) Over(o, false); }

        void Over(One o, bool gone)
        {
            if (gone) { Remove(o); return; }
            o.Holder = null; o.MovedAt = Now();
            ToArea(o.Area, Held(o));
        }

        void Remove(One o)
        {
            all.Remove(o.Id);
            ToArea(o.Area, MpWildWire.Id(MpWildWire.RGone, o.Id));
        }

        // ------------------------------------------------------------------ owners

        /// <summary>To the nearest other player in its area who can look after it now. False: there is none.</summary>
        bool GiveAway(One o)
        {
            ulong? to = null;
            float best = GiveReach;
            foreach (var w in viewers)
            {
                if (w.Key == o.Owner || w.Value.Area != o.Area || o.Cannot != null && o.Cannot.Contains(w.Key)) continue;
                var at = Where(w.Key);
                float d = Apart(at.At, o.Pos);
                if (!at.Here || at.Busy || at.Battling || at.Area != o.Area || d >= best) continue;
                best = d; to = w.Key;
            }
            if (to == null) return false;
            o.Owner = to.Value; o.MovedAt = Now();
            ToArea(o.Area, new MpWriter(20).U8(MpWildWire.ROwner).U16(o.Id).U8(SlotOf(o.Owner)).Place(o.Pos).Turn(o.Yaw).ToArray());
            return true;
        }

        void Leave(ulong client, Viewer v)
        {
            v.Area = MpWorld.AwayArea;
            scratch.Clear();
            foreach (var o in all.Values) if (o.Owner == client && o.Holder == null) scratch.Add(o);
            foreach (var o in scratch) if (!GiveAway(o)) Remove(o);
        }

        /// <summary>A member's connection ended.</summary>
        public void ClientGone(ulong client)
        {
            if (viewers.TryGetValue(client, out var v))
            {
                viewers.Remove(client);
                Leave(client, v);
            }
            // (what it was battling goes with it: it may have been caught, and the save with it written)
            scratch.Clear();
            foreach (var o in all.Values) if (o.Holder == client) scratch.Add(o);
            foreach (var o in scratch) Over(o, o.Fought);
        }

        /// <summary>Twice a second: who arrived, who no longer looks after its own, which battle never began.</summary>
        public void Tick()
        {
            float now = Now();
            foreach (var w in viewers)
            {
                Admit(w.Key, w.Value);
                var at = Where(w.Key);
                bool busy = !at.Here || at.Busy || at.Battling;
                w.Value.BusySince = !busy ? -1f : w.Value.BusySince < 0f ? now : w.Value.BusySince;
            }
            scratch.Clear();
            scratch.AddRange(all.Values);
            foreach (var o in scratch)
            {
                if (o.Holder is ulong h)
                {
                    if (Where(h).Battling) { o.Fought = true; o.KeptAt = now; }
                    else if (now - o.KeptAt > BeginIn) Over(o, false);
                    continue;
                }
                bool there = viewers.TryGetValue(o.Owner, out var v) && v.Area == o.Area;
                if (there && (v.BusySince < 0f || now - v.BusySince < BusyFor)) continue;
                if (!GiveAway(o) && !there) Remove(o);
            }
        }
    }
}
#endif
