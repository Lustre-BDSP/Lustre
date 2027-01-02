#if !SWITCH
// Multiplayer stage 3: world presence - every player of the session sees the others walking in the overworld
// (docs/MULTIPLAYER_SECURITY.md).
//
// This file is the network half (MpWorldAvatars draws the avatars). It runs inside the MpSession (approved, DTLS members; no
// new port), with the session host as the authority (rule 4):
//   - a player sends its STATE (zone, position, yaw, animation clip, bike / surf form, busy / battle, its follower's pose, its
//     own clock) at up to 30 Hz while it changes and 4 Hz while still, and its PROFILE (look = a position in the wardrobe table
//     MpWardrobe, skin colour, bike colour, follower identity) when it changes;
//   - the host checks every value against the game's limits (zone ids, finite positions, a speed limit inside a zone, a known
//     wardrobe position - with the same mod list every honest one is known, so an unknown one is refused and struck), stamps
//     the sender (one byte, the member slot MpSession's member list uses) and relays: states only to players in the same AREA
//     (the zone's MapInfo AreaID, worked out by the host, never taken from the sender), profiles and WHERE (zone + away /
//     battle, for the Town Map and the player list) to everyone, GONE when a player leaves an area or the session;
//   - names are never in these messages: the receiver takes the cleaned name from the member list.
// Limits: frames of a fixed size per type (a wrong size is a broken frame), MaxRate frames per sender per second, a strike per
// broken / refused frame and the connection dropped after StrikesToDrop (rules 3 + 4). Exceptions stop at the dispatch.
// Inspired by uDPRE 0.5.15's PcWorld (state v2 / profile v4, area relay, 1/30 s send tick, 0.25 s idle resend, 10 s where):
// re-designed for the host-checked session; no code taken over.
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpWorld
    {
        const string Msg = "udpr.world";
        // player -> host
        const byte TState = 1, TProfile = 2, TCell = 3;
        // host -> players
        const byte RState = 11, RProfile = 12, RWhere = 13, RGone = 14, RCell = 15;
        // (the Town Map's grid - Dpr.UI.Townmap CellNumX / CellNumY; NoCell: not on the map)
        public const int MapCellsX = 34, MapCellsY = 27;
        public const byte NoCell = 0xFF;
        public const int StateBytes = 3 + 2 + 16 + 2 + 16 + 4;     // flags form anim | zone | pos yaw | fflags fanim | fpos fyaw | ms
        public const int ProfileBytes = 2 + 1 + 1 + 1 + 2 + 1 + 1 + 1 + 4;
        const int MaxFrame = 2 + StateBytes;
        const int MaxRate = 50;                       // frames per sender per second (30 Hz states + profiles + margin)
        const int StrikesToDrop = 50;
        public const float MaxCoord = 20000f;          // world units (the largest zone is far smaller)
        const float MaxSpeed = 30f;                    // world units per second inside a zone (cycling is ~ 12)
        const float SpeedSlack = 4f;                   // (one jump / ledge / lift step)
        const float WhereEvery = 10f;
        const float StateFresh = 3f;                   // an accepted state counts for HostNear this long (the avatars' own expiry)
        public const ushort AwayArea = 0xFFFF;

        [Flags]
        public enum Flag : byte { Away = 1, Dash = 2, Busy = 4, Battle = 8, Follower = 16, Door = 32 }   // (Door: MpDoors)
        // (FieldPlayerEntity.WorkApplyVisibility: the protagonist's cap, shoes and watch show only once the story gave them)
        [Flags] public enum Part : byte { Cap = 1, Shoes = 2, Watch = 4, All = 7 }

        public struct State
        {
            public byte Flags, Form, Anim;            // Form: 0 walking, 1 bicycle, 2 surfing; Anim: the AnimationPlayer clip index
            public ushort Zone;
            public Vector3 Pos; public float Yaw;
            public byte FFlags, FAnim;                // the follower Pokemon's (bit 0: shown)
            public Vector3 FPos; public float FYaw;
            public uint Ms;                           // the sender's clock (ms): playback order and timing
            public bool Is(Flag f) => (Flags & (byte)f) != 0;
        }

        public struct Profile
        {
            public ushort Look;                       // MpWardrobe position
            public byte Color, BikeColor;
            public byte Parts;                        // story-given parts shown (Part): the cap, the running shoes, the Poketch
            public ushort FMons; public byte FForm, FSex, FRare; public uint FRnd;   // the follower (FMons 0: none; FRare: bit 0 shiny, bit 1 an Alpha)
            public bool FShiny => (FRare & 1) != 0;
            public bool FFemale => FSex == (byte)global::Pml.Sex.FEMALE;
            public bool FAlpha => (FRare & 2) != 0;
        }

        public sealed class Peer
        {
            public byte Id;
            public bool HasProfile, HasState;
            public Profile Profile;
            public State Last;
            public float LastAt;                      // (realtimeSinceStartup at arrival)
            public ushort WhereZone = 0xFFFF; public byte WhereFlags;
            public readonly List<State> Samples = new List<State>();     // newest last, at most MaxSamples (MpWorldAvatars plays them)
            public int ProfileGen;                    // a new number per profile change, never repeated for any peer (MpWorldAvatars respawns on a look change)
            public byte CellX = NoCell, CellY = NoCell;   // its Town Map cell (MpTownmap)
        }
        public const int MaxSamples = 64;

        static int profileGens;                       // (ProfileGen is taken from one counter: a slot given to the next member never repeats the old one's)
        static readonly Dictionary<byte, Peer> peers = new Dictionary<byte, Peer>();
        public static IReadOnlyDictionary<byte, Peer> Peers => peers;
        public static int Refused { get; private set; }
        static bool attached, hosting;
        static NetworkManager nm;

        static void Log(string s) { UnityEngine.Debug.Log("[MpWorld] " + s); }

        /// <summary>The player's name in the session (cleaned by MpSession), null when not a member.</summary>
        public static string NameOf(byte id)
        {
            var s = MpSession.Current;
            if (s == null) return null;
            foreach (var m in s.Members) if (MpSession.SlotOf(m) == id) return m.Name;
            return null;
        }

        /// <summary>(MpSession) The member list changed: a peer whose slot no longer names a member goes, with everything it showed
        /// (its slot may be given to the next member, which starts from nothing).</summary>
        internal static void MembersChanged()
        {
            if (peers.Count == 0) return;
            List<byte> gone = null;
            foreach (var id in peers.Keys) if (NameOf(id) == null) (gone ?? (gone = new List<byte>())).Add(id);
            if (gone != null) foreach (var id in gone) peers.Remove(id);
        }

        // ------------------------------------------------------------------ wire (shared, and tested in MpSelfTest)

        static uint Bits(float f) => (uint)BitConverter.SingleToInt32Bits(f);
        static bool Coord(MpReader r, out float f)
        {
            f = 0;
            if (!r.U32(out var u)) return false;
            f = BitConverter.Int32BitsToSingle((int)u);
            return !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f) <= MaxCoord;
        }
        static bool Angle(MpReader r, out float f)
        {
            f = 0;
            if (!r.U32(out var u)) return false;
            f = BitConverter.Int32BitsToSingle((int)u);
            return !float.IsNaN(f) && !float.IsInfinity(f) && Math.Abs(f) <= 100000f;
        }

        public static MpWriter WriteState(MpWriter w, in State s)
        {
            return w.U8(s.Flags).U8(s.Form).U8(s.Anim).U16(s.Zone)
                .U32(Bits(s.Pos.x)).U32(Bits(s.Pos.y)).U32(Bits(s.Pos.z)).U32(Bits(s.Yaw))
                .U8(s.FFlags).U8(s.FAnim).U32(Bits(s.FPos.x)).U32(Bits(s.FPos.y)).U32(Bits(s.FPos.z)).U32(Bits(s.FYaw))
                .U32(s.Ms);
        }

        /// <summary>A state from the network: false for anything outside the limits (zone id, form, finite coordinates).</summary>
        public static bool ReadState(MpReader r, int zoneCount, out State s)
        {
            s = default;
            if (!r.U8(out s.Flags) || !r.U8(out s.Form) || !r.U8(out s.Anim) || !r.U16(out s.Zone)) return false;
            if ((s.Flags & ~0x3F) != 0 || s.Form > 2) return false;
            if (s.Zone >= zoneCount && !s.Is(Flag.Away)) return false;
            if (!Coord(r, out s.Pos.x) || !Coord(r, out s.Pos.y) || !Coord(r, out s.Pos.z) || !Angle(r, out s.Yaw)) return false;
            if (!r.U8(out s.FFlags) || !r.U8(out s.FAnim) || (s.FFlags & ~1) != 0) return false;
            if (!Coord(r, out s.FPos.x) || !Coord(r, out s.FPos.y) || !Coord(r, out s.FPos.z) || !Angle(r, out s.FYaw)) return false;
            return r.U32(out s.Ms);
        }

        public static MpWriter WriteProfile(MpWriter w, in Profile p)
        {
            return w.U16(p.Look).U8(p.Color).U8(p.BikeColor).U8(p.Parts).U16(p.FMons).U8(p.FForm).U8(p.FSex).U8(p.FRare).U32(p.FRnd);
        }

        /// <summary>A profile from the network: false outside the limits - a look the wardrobe table does not have (with the
        /// session's shared mod list, only a tampered / broken client sends one), species past any game's limit (one this player's
        /// own import lacks is fine: MpWorldAvatars shows no Pokemon there).</summary>
        public static bool ReadProfile(MpReader r, int lookCount, int monsLimit, out Profile p)
        {
            p = default;
            if (!r.U16(out p.Look) || !r.U8(out p.Color) || !r.U8(out p.BikeColor) || !r.U8(out p.Parts) || !r.U16(out p.FMons)
                || !r.U8(out p.FForm) || !r.U8(out p.FSex) || !r.U8(out p.FRare) || !r.U32(out p.FRnd)) return false;
            if (p.Look >= lookCount || p.Color > 15 || p.BikeColor > 15 || (p.Parts & ~(int)Part.All) != 0) return false;
            if (p.FMons > monsLimit || p.FForm > 127 || p.FSex > 2 || p.FRare > 3) return false;
            return true;
        }

        static int ZoneCount
        {
            get
            {
                var mi = GameManager.mapInfo;
                return mi != null && mi.ZoneData != null ? mi.ZoneData.Length : 0;
            }
        }

        const int AnySpecies = 4095;
        static int MonsLimit
        {
            get
            {
                return AnySpecies;
            }
        }

        /// <summary>The area a zone belongs to (MapInfo AreaID): players see each other's avatars inside one area.</summary>
        public static ushort AreaOf(ushort zone)
        {
            var mi = GameManager.mapInfo;
            if (mi == null || mi.ZoneData == null || zone >= mi.ZoneData.Length) return AwayArea;
            return (ushort)mi.ZoneData[zone].AreaID;
        }

        // ------------------------------------------------------------------ attach / detach (MpSession)

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; attached = true;
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                if (len <= 0 || len > MaxFrame + 1) { if (hosting) Strike(sender, "a frame of " + len + " bytes"); return; }
                var d = new byte[len];
                reader.ReadBytesSafe(ref d, len);
                try
                {
                    if (hosting) HostReceive(sender, d);
                    else if (sender == NetworkManager.ServerClientId) PlayerReceive(d);
                }
                catch (Exception e) { Log("frame handling: " + e.GetType().Name + " " + e.Message); if (hosting) Strike(sender, "a frame that threw"); }
            });
        }

        internal static void Reset()
        {
            attached = false; hosting = false; nm = null;
            peers.Clear(); hostSeen.Clear(); rates.Clear();
            lastSent = null; lastSentAt = -1f; lastProfile = null; lastProfileAt = -100f; Refused = 0;
            lastCellX = lastCellY = NoCell; lastCellAt = -100f;
        }

        // ------------------------------------------------------------------ sending (this player)

        static byte[] lastSent;
        static float lastSentAt = -1f;
        static byte[] lastProfile;
        const float IdleEvery = 0.25f;

        /// <summary>This player's state (MpWorldAvatars, once per 1/30 s tick): sent when it changed, else every IdleEvery.</summary>
        public static void SendState(in State s)
        {
            if (!attached) return;
            var body = WriteState(new MpWriter(StateBytes), s).ToArray();
            float now = Time.realtimeSinceStartup;
            if (lastSent != null && now - lastSentAt < IdleEvery && SameState(lastSent, body)) return;
            if (ToHost(new MpWriter(MaxFrame).U8(TState).Raw(body), false)) { lastSent = body; lastSentAt = now; }
        }

        // (the clock at the end does not count as a change)
        static bool SameState(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length - 4; i++) if (a[i] != b[i]) return false;
            return true;
        }

        static byte lastCellX = NoCell, lastCellY = NoCell;
        static float lastCellAt = -100f;

        public static bool CellOk(byte x, byte y) => (x < MapCellsX && y < MapCellsY) || (x == NoCell && y == NoCell);

        /// <summary>This player's Town Map cell (MpWorldAvatars, once a second): sent when it changed, and every ProfileResend.</summary>
        public static void SendCell(byte x, byte y)
        {
            if (!attached || !CellOk(x, y)) return;
            float now = Time.realtimeSinceStartup;
            if (x == lastCellX && y == lastCellY && now - lastCellAt < ProfileResend) return;
            if (ToHost(new MpWriter(4).U8(TCell).U8(x).U8(y), true)) { lastCellX = x; lastCellY = y; lastCellAt = now; }
        }

        static float lastProfileAt = -100f;
        const float ProfileResend = 10f;

        /// <summary>This player's profile: sent when it changed (and every ProfileResend, 13 bytes - a host that lost it, or a
        /// first send that went before the connection was up, heals by itself).</summary>
        public static void SendProfile(in Profile p)
        {
            if (!attached) return;
            var body = WriteProfile(new MpWriter(ProfileBytes), p).ToArray();
            float now = Time.realtimeSinceStartup;
            if (lastProfile != null && lastProfile.AsSpan().SequenceEqual(body) && now - lastProfileAt < ProfileResend) return;
            if (ToHost(new MpWriter(MaxFrame).U8(TProfile).Raw(body), true)) { lastProfile = body; lastProfileAt = now; }
        }

        /// <summary>To the host; false when nothing went (a joiner not connected yet - the caller sends it again later).</summary>
        static bool ToHost(MpWriter w, bool reliable)
        {
            var bytes = w.ToArray();
            if (hosting) { HostReceive(NetworkManager.ServerClientId, bytes); return true; }      // (the host's own player)
            if (nm == null || !nm.IsConnectedClient) return false;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, NetworkManager.ServerClientId, fw,
                        reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
                }
                return true;
            }
            catch (Exception e) { Log("send: " + e.Message); return false; }
        }

        // ------------------------------------------------------------------ host

        sealed class Seen
        {
            public bool HasState, HasProfile;
            public State State; public float StateAt;                // the last ACCEPTED state (HostNear, HostZoneOf, the relay)
            public State Ref; public float RefAt; public bool HasRef;   // the last state SEEN, accepted or not: only the speed check uses it
            public ushort Area = AwayArea;
            public Profile Profile;
            public float WhereAt = -100f;
            public bool HasCell; public byte CellX, CellY;
            public ushort WhereZone = 0xFFFF; public byte WhereFlags;
            public float JumpWindowStart; public int Jumps;
        }
        const int MaxJumps = 4;                        // jumps faster than MaxSpeed per JumpWindow (warp tiles, a warp seen before
        const float JumpWindow = 10f;                  //  its zone change, an in-zone teleport); more are refused and struck
        static readonly Dictionary<ulong, Seen> hostSeen = new Dictionary<ulong, Seen>();
        sealed class Rate { public float WindowStart; public int Msgs, Strikes; }
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static byte Slot(ulong client) => MpSession.SlotOfClient(client);

        static bool Limit(ulong client)
        {
            if (client == NetworkManager.ServerClientId) return true;
            float now = Time.realtimeSinceStartup;
            if (!rates.TryGetValue(client, out var rt)) rates[client] = rt = new Rate { WindowStart = now };
            if (now - rt.WindowStart >= 1f) { rt.WindowStart = now; rt.Msgs = 0; }
            if (++rt.Msgs > MaxRate * (1f + MpSession.Behind)) { Strike(client, "over the rate"); return false; }
            return true;
        }

        static void Strike(ulong client, string why)
        {
            Refused++;
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            if (!rates.TryGetValue(client, out var rt)) rates[client] = rt = new Rate { WindowStart = Time.realtimeSinceStartup };
            rt.Strikes++;
            if (rt.Strikes == 1 || rt.Strikes % 10 == 0) Log("member " + client + ": " + why + " (" + rt.Strikes + ")");
            if (rt.Strikes >= StrikesToDrop)
            {
                Log("member " + client + " dropped: too many broken frames");
                try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
            }
        }

        static void HostReceive(ulong client, byte[] d)
        {
            if (!Limit(client)) return;
            if (MpSession.Current == null || MpSession.Current.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            var r = new MpReader(d);
            if (!r.U8(out var t)) { Strike(client, "empty"); return; }
            if (!hostSeen.TryGetValue(client, out var seen)) hostSeen[client] = seen = new Seen();
            float now = Time.realtimeSinceStartup;
            switch (t)
            {
                case TState:
                {
                    if (!ReadState(r, ZoneCount, out var s) || !r.End()) { Strike(client, "bad state"); return; }
                    bool away = s.Is(Flag.Away);
                    // (speed: inside one zone, never faster than MaxSpeed - warps, doors and Fly change the zone or pass through away.
                    // A jump is still legal now and then: warp tiles teleport inside a zone, and a warp's new position can arrive
                    // a frame before its zone id. Up to MaxJumps per JumpWindow pass (avatars snap); past that the frame is refused
                    // and struck - and it becomes the reference either way, so one refusal never makes every later frame "too fast")
                    if (seen.HasRef && !away && !seen.Ref.Is(Flag.Away) && seen.Ref.Zone == s.Zone)
                    {
                        float dt = Mathf.Max(0.05f, now - seen.RefAt);
                        float dist = Vector3.Distance(new Vector3(s.Pos.x, 0, s.Pos.z), new Vector3(seen.Ref.Pos.x, 0, seen.Ref.Pos.z));
                        if (dist > MaxSpeed * dt + SpeedSlack)
                        {
                            if (now - seen.JumpWindowStart >= JumpWindow) { seen.JumpWindowStart = now; seen.Jumps = 0; }
                            if (++seen.Jumps > MaxJumps)
                            {
                                seen.Ref = s; seen.RefAt = now; seen.HasRef = true;      // (the reference for the next frame - never the position HostNear sees)
                                Strike(client, "too fast (" + dist.ToString("0.0") + " in " + dt.ToString("0.00") + " s, " + seen.Jumps + " jumps)");
                                return;
                            }
                        }
                    }
                    ushort area = away ? AwayArea : AreaOf(s.Zone);
                    ushort oldArea = seen.HasState ? seen.Area : AwayArea;
                    seen.HasState = true; seen.State = s; seen.StateAt = now; seen.Area = area;
                    seen.Ref = s; seen.RefAt = now; seen.HasRef = true;
                    byte id = Slot(client);
                    if (oldArea != area && oldArea != AwayArea)
                        foreach (var kv in hostSeen) if (kv.Key != client && kv.Value.Area == oldArea) Send(kv.Key, new MpWriter(4).U8(RGone).U8(id), true);
                    if (area != AwayArea)
                    {
                        var w = WriteState(new MpWriter(MaxFrame).U8(RState).U8(id), s);
                        foreach (var kv in hostSeen) if (kv.Key != client && kv.Value.Area == area) Send(kv.Key, w, false);
                    }
                    byte wf = (byte)(s.Flags & (byte)(Flag.Away | Flag.Battle | Flag.Busy));
                    if (s.Zone != seen.WhereZone || wf != seen.WhereFlags || now - seen.WhereAt >= WhereEvery)
                    {
                        seen.WhereZone = s.Zone; seen.WhereFlags = wf; seen.WhereAt = now;
                        var w = new MpWriter(8).U8(RWhere).U8(id).U16(s.Zone).U8(wf);
                        foreach (var c in Clients()) if (c != client) Send(c, w, true);
                    }
                    break;
                }
                case TCell:
                {
                    if (!r.U8(out var cx) || !r.U8(out var cy) || !r.End() || !CellOk(cx, cy)) { Strike(client, "bad map cell"); return; }
                    seen.HasCell = true; seen.CellX = cx; seen.CellY = cy;
                    var w = new MpWriter(4).U8(RCell).U8(Slot(client)).U8(cx).U8(cy);
                    foreach (var c in Clients()) if (c != client) Send(c, w, true);
                    break;
                }
                case TProfile:
                {
                    if (!ReadProfile(r, MpWardrobe.Count, MonsLimit, out var p) || !r.End()) { Strike(client, "bad profile (look " + p.Look + " of " + MpWardrobe.Count + ")"); return; }
                    seen.HasProfile = true; seen.Profile = p;
                    var w = WriteProfile(new MpWriter(MaxFrame).U8(RProfile).U8(Slot(client)), p);
                    foreach (var c in Clients()) if (c != client) Send(c, w, true);
                    break;
                }
                default:
                    Strike(client, "unknown frame type " + t);
                    break;
            }
        }

        /// <summary>(host) Two members stand in one zone within reach of each other (MpDeal's invites), by the positions they
        /// last sent - the host's checked copy, not anything the asker claims.</summary>
        internal static bool HostNear(ulong a, ulong b, float reach)
        {
            if (!hostSeen.TryGetValue(a, out var x) || !hostSeen.TryGetValue(b, out var y)) return false;
            if (!x.HasState || !y.HasState || x.State.Is(Flag.Away) || y.State.Is(Flag.Away) || x.State.Zone != y.State.Zone) return false;
            // (both samples recent: a member that went quiet - or whose frames are all refused - is not "near" where it was last accepted)
            float now = Time.realtimeSinceStartup;
            if (now - x.StateAt > StateFresh || now - y.StateAt > StateFresh) return false;
            float dx = x.State.Pos.x - y.State.Pos.x, dz = x.State.Pos.z - y.State.Pos.z;
            return dx * dx + dz * dz <= reach * reach;
        }

        /// <summary>(host) A member is in a menu, a script or a battle by its last state (MpTeam: not asked now).</summary>
        internal static bool HostBusy(ulong client) => hostSeen.TryGetValue(client, out var x) && (!x.HasState || x.State.Is(Flag.Busy) || x.State.Is(Flag.Battle));

        /// <summary>(host) The zone a member stands in by its last accepted state (false: none yet, or away).</summary>
        internal static bool HostZoneOf(ulong client, out ushort zone)
        {
            zone = 0;
            if (!hostSeen.TryGetValue(client, out var x) || !x.HasState || x.State.Is(Flag.Away)) return false;
            zone = x.State.Zone;
            return true;
        }

        /// <summary>(host) Where a member is by its last accepted state, while that is recent (false: none yet, away, or gone quiet).</summary>
        internal static bool HostWhere(ulong client, out ushort zone, out ushort area, out Vector3 at, out byte flags)
        {
            zone = 0; area = AwayArea; at = default; flags = 0;
            if (!hostSeen.TryGetValue(client, out var x) || !x.HasState || x.State.Is(Flag.Away) || Time.realtimeSinceStartup - x.StateAt > StateFresh) return false;
            zone = x.State.Zone; area = x.Area; at = x.State.Pos; flags = x.State.Flags;
            return area != AwayArea;
        }

        /// <summary>(host) A member is in a battle by its last accepted state (loading one can take a few seconds without a frame).</summary>
        internal static bool HostBattling(ulong client) =>
            hostSeen.TryGetValue(client, out var x) && x.HasState && x.State.Is(Flag.Battle) && Time.realtimeSinceStartup - x.StateAt < 10f;

        /// <summary>(host) The members whose last accepted state is in an area (the parts of the world that are loaded together).</summary>
        internal static List<ulong> HostInArea(ushort area)
        {
            var list = new List<ulong>();
            foreach (var kv in hostSeen) if (kv.Value.HasState && kv.Value.Area == area && area != AwayArea) list.Add(kv.Key);
            return list;
        }

        /// <summary>(host) The members standing in a zone now.</summary>
        internal static List<ulong> HostInZone(ushort zone)
        {
            var list = new List<ulong>();
            foreach (var kv in hostSeen) if (kv.Value.HasState && !kv.Value.State.Is(Flag.Away) && kv.Value.State.Zone == zone) list.Add(kv.Key);
            return list;
        }

        static IEnumerable<ulong> Clients()
        {
            if (nm == null) yield break;
            foreach (var c in nm.ConnectedClientsIds) yield return c;
        }

        /// <summary>(MpSession, host) A member is in: it gets everyone's profile and where (states follow as they move).</summary>
        internal static void MemberIn(ulong client)
        {
            if (!hosting) return;
            foreach (var kv in hostSeen)
            {
                if (kv.Key == client) continue;
                byte id = Slot(kv.Key);
                if (kv.Value.HasProfile) Send(client, WriteProfile(new MpWriter(MaxFrame).U8(RProfile).U8(id), kv.Value.Profile), true);
                if (kv.Value.HasState) Send(client, new MpWriter(8).U8(RWhere).U8(id).U16(kv.Value.WhereZone).U8(kv.Value.WhereFlags), true);
                if (kv.Value.HasCell) Send(client, new MpWriter(4).U8(RCell).U8(id).U8(kv.Value.CellX).U8(kv.Value.CellY), true);
            }
        }

        /// <summary>(MpSession, host) A member left the session.</summary>
        internal static void ClientGone(ulong client)
        {
            if (!hosting) return;
            hostSeen.Remove(client); rates.Remove(client);
            var w = new MpWriter(4).U8(RGone).U8(Slot(client));
            foreach (var c in Clients()) if (c != client) Send(c, w, true);
        }

        static void Send(ulong client, MpWriter w, bool reliable)
        {
            var bytes = w.ToArray();
            if (client == NetworkManager.ServerClientId) { PlayerReceive(bytes); return; }      // (the host plays too)
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.UnreliableSequenced);
                }
            }
            catch (Exception e) { Log("send to " + client + ": " + e.Message); }
        }

        // ------------------------------------------------------------------ players (from the host only)

        static Peer PeerOf(byte id)
        {
            if (!peers.TryGetValue(id, out var p)) peers[id] = p = new Peer { Id = id };
            return p;
        }

        internal static void PlayerReceive(byte[] d)      // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t) || !r.U8(out var id)) return;
            switch (t)
            {
                case RState:
                {
                    // (the host checked it; checked again - this side's limits are its own)
                    if (!ReadState(r, ZoneCount, out var s) || !r.End()) return;
                    var p = PeerOf(id);
                    if (p.Samples.Count > 0 && unchecked((int)(s.Ms - p.Samples[p.Samples.Count - 1].Ms)) < 0)
                    {
                        // (an older sample than the newest: dropped; far older = the sender restarted its clock)
                        if (unchecked((int)(p.Samples[p.Samples.Count - 1].Ms - s.Ms)) < 2000) return;
                        p.Samples.Clear();
                    }
                    p.Samples.Add(s);
                    if (p.Samples.Count > MaxSamples) p.Samples.RemoveAt(0);
                    p.Last = s; p.HasState = true; p.LastAt = Time.realtimeSinceStartup;
                    break;
                }
                case RProfile:
                {
                    if (!ReadProfile(r, MpWardrobe.Count, MonsLimit, out var prof) || !r.End()) { if (++Refused <= 5) Log("a profile this game cannot show (look " + prof.Look + " of " + MpWardrobe.Count + ") - refused"); return; }
                    var p = PeerOf(id);
                    if (!p.HasProfile || p.Profile.Look != prof.Look || p.Profile.Color != prof.Color || p.Profile.BikeColor != prof.BikeColor || p.Profile.Parts != prof.Parts) p.ProfileGen = ++profileGens;
                    p.Profile = prof; p.HasProfile = true;
                    break;
                }
                case RWhere:
                {
                    if (!r.U16(out var zone) || !r.U8(out var wf) || !r.End()) return;
                    if ((zone >= ZoneCount && zone != AwayArea) || (wf & ~0x1F) != 0) return;
                    var p = PeerOf(id);
                    p.WhereZone = zone; p.WhereFlags = wf;
                    break;
                }
                case RCell:
                {
                    if (!r.U8(out var cx) || !r.U8(out var cy) || !r.End() || !CellOk(cx, cy)) return;
                    var p = PeerOf(id);
                    p.CellX = cx; p.CellY = cy;
                    break;
                }
                case RGone:
                {
                    if (!r.End()) return;
                    // (left the area or the session: its samples end; a member still in the session keeps its profile / where)
                    if (peers.TryGetValue(id, out var p))
                    {
                        p.Samples.Clear(); p.HasState = false;
                        if (NameOf(id) == null) peers.Remove(id);
                    }
                    break;
                }
            }
        }
    }
}
#endif
