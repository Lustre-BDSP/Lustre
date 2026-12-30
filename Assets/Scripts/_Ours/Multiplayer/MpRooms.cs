#if !SWITCH
// Multiplayer stage 2: rooms inside the session - what the game's own link play (Union Room, Colosseum, Underground, contests:
// its Pia sessions) runs in (docs/MULTIPLAYER_SECURITY.md, "Stage 2 design"). NOT shipped
// code.
//
// A room lives inside the running MpSession: only its approved, DTLS-encrypted members can be in one; no new port opens. The
// session host keeps every room (its game mode, attributes, open / closed, player limits, application data, the Link Code as
// the room's password) and relays all room traffic: a member sends to the host, the host checks and forwards to the room,
// STAMPING the sender from the connection it came on (no member can speak as another). Each member of a room is a station
// (index 0..max-1) with a random 64-bit constant id for that room (never the player id).
// Limits (rule 4): payload <= MaxPayload, per-sender message and byte rates, receive queues bounded per (port, kind) AND for the
// whole room (packets, bytes, number of queues); a room list / state fits MaxHostFrame; an
// oversize or over-quota frame is dropped and counted - never left blocking a queue. A frame that breaks the rules repeatedly
// ends that member's session.
// API for PcPia (the game's Pia natives): poll-based; Create / Browse / Join / Leave / Update / Kick start an operation and
// OpState / OpResult tell when it is done; Send / Receive move the game's packets; Stations / Me / Owner describe the room;
// TakeEvents gives joins and leaves since the last call.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpRooms
    {
        public const int MaxPayload = 1024;            // (the game's PacketReader buffer)
        public const int MaxAttributes = 6;
        public const int MaxAppData = 512;
        public const int MaxRoomsListed = 16;
        public const int MaxRoomsPerSession = 32;
        public const int MaxLinkCode = 8;
        const string Msg = "udpr.room";
        const int MaxFrame = MaxPayload + 64;                      // a frame from a member (the host's receive limit)
        const int MaxHostFrame = 4096;                             // a frame from the host (a member's receive limit): a room list, a room's state
        const int QueueCount = 256, QueueBytes = 256 * 1024;      // per (port, kind)
        const int RoomQueueCount = 1024, RoomQueueBytes = 1024 * 1024, MaxQueues = 64;     // the whole room: all ports and kinds together
        const int RateMsgs = 240, RateBytes = 192 * 1024;          // per sender per second
        const int StrikesToDrop = 50;

        // ------------------------------------------------------------------ what the game asks for and sees

        public sealed class Spec
        {
            public ushort GameMode;
            public ushort MinPlayers = 2, MaxPlayers = 2;
            public bool Open = true;
            public uint[] Attributes = Array.Empty<uint>();      // at most MaxAttributes
            public byte[] AppData = Array.Empty<byte>();          // at most MaxAppData
            public bool HasLinkCode;                              // (the code itself stays with the owner's request / the host)
        }

        public sealed class RoomInfo
        {
            public uint Id;
            public Spec Spec;
            public int Players;
            public ulong OwnerConstantId;
        }

        public sealed class Station
        {
            public int Index;
            public ulong ConstantId;
            public string Name;            // cleaned (MpText)
            public byte Slot;              // the member's session slot (MpWorld / MpChat name players by it): its look
        }

        public enum Op { None, Busy, Done, Failed }
        // (what the Busy operation waits for: only its own reply completes it - a room state or a done from something else does not)
        enum Pend { None, Create, Browse, Join, Update, Kick }
        static Pend pending;
        static uint pendingRoom;                 // (Join: the room asked for)
        public enum EventKind { Joined, Left }
        public struct RoomEvent { public EventKind Kind; public int StationIndex; public ulong ConstantId; }

        /// <summary>The last operation (Create / Browse / Join / Leave / Update / Kick).</summary>
        public static Op OpState { get; private set; }
        /// <summary>Why the last operation failed: refused, full, closed, code, gone, session, busy, invalid.</summary>
        public static string OpResult { get; private set; }
        public static IReadOnlyList<RoomInfo> Browsed => browsed;

        public static bool InRoom => room != null;
        public static uint RoomId => room?.Id ?? 0;
        public static Spec RoomSpec => room?.Spec;
        public static IReadOnlyList<Station> Stations => (IReadOnlyList<Station>)room?.Stations ?? Array.Empty<Station>();
        public static Station Me => room?.Me;
        public static Station Owner => room?.Owner;
        public static bool IAmOwner => room != null && room.Me != null && room.Owner != null && room.Me.ConstantId == room.Owner.ConstantId;
        /// <summary>Frames dropped for size or quota since the room was entered (logged, for tests).</summary>
        public static int Dropped { get; private set; }

        // (tests: packets by kind / port - sent, queued for the game, taken by the game)
        static readonly SortedDictionary<int, int[]> traffic = new SortedDictionary<int, int[]>();
        static void Count(bool reliable, ushort port, int what)
        {
            int key = (reliable ? 1 << 16 : 0) | port;
            if (!traffic.TryGetValue(key, out var c)) traffic[key] = c = new int[3];
            c[what]++;
        }
        /// <summary>(tests) "u3 s12/q10/t10 r1 s4/q4/t3 ..." - unreliable / reliable port: sent / queued / taken.</summary>
        public static string Traffic
        {
            get
            {
                var parts = new List<string>();
                foreach (var kv in traffic) parts.Add(((kv.Key >> 16) == 1 ? "r" : "u") + (kv.Key & 0xFFFF) + " s" + kv.Value[0] + "/q" + kv.Value[1] + "/t" + kv.Value[2]);
                return string.Join("  ", parts);
            }
        }

        static readonly List<RoomInfo> browsed = new List<RoomInfo>();
        static ClientRoom room;
        static readonly Queue<RoomEvent> events = new Queue<RoomEvent>();

        static void Log(string s) => UnityEngine.Debug.Log("[MpRooms] " + s);

        public static List<RoomEvent> TakeEvents()
        {
            var r = new List<RoomEvent>(events);
            events.Clear();
            return r;
        }

        // ------------------------------------------------------------------ the member's side

        sealed class ClientRoom
        {
            public uint Id;
            public Spec Spec;
            public readonly List<Station> Stations = new List<Station>();
            public Station Me, Owner;
            public readonly Dictionary<int, Queue<(byte[] data, ulong src)>> Queues = new Dictionary<int, Queue<(byte[], ulong)>>();
            public readonly Dictionary<int, int> QueueBytesUsed = new Dictionary<int, int>();
            public int TotalPackets, TotalBytes;
        }

        static NetworkManager Nm => NetworkManager.Singleton;
        static bool SessionUp => MpSession.Current != null && (MpSession.Current.State == MpSession.Phase.Hosting || MpSession.Current.State == MpSession.Phase.Joined)
                                 && Nm != null && Nm.IsListening;

        // message types: member -> host 1..19, host -> member 101..119
        const byte TCreate = 1, TBrowse = 2, TJoin = 3, TLeave = 4, TUpdate = 5, TData = 6, TKick = 7, TRules = 8;
        const byte RDone = 101, RFail = 102, RList = 103, RState = 104, RData = 105, RClosed = 106, RRules = 107;
        const int RulesPerWindow = 30;                             // rule frames per sender in RulesWindow seconds: more are dropped
        const float RulesWindow = 30f;

        /// <summary>A rule frame (MpTeamRules) from another station of this room: its station index, the bytes (at most
        /// MpTeamRules.MaxFrame, not looked at yet).</summary>
        public static event Action<int, byte[]> RulesReceived;

        /// <summary>Sends a rule frame to all others in the room.</summary>
        public static bool SendRules(byte[] frame)
        {
            if (room == null || !SessionUp || frame == null || frame.Length > MpTeamRules.MaxFrame) return false;
            return ToHost(new MpWriter(MaxFrame).U8(TRules).Bytes16(frame), true);
        }

        public static void Create(Spec spec, string linkCode)
        {
            if (!Begin(Pend.Create)) return;
            var w = new MpWriter(MaxFrame).U8(TCreate);
            WriteSpec(w, spec);
            WriteCode(w, linkCode);
            Control(w);
        }

        /// <summary>Rooms of a game mode (attributes: a room must have every non-zero one of these at its place).</summary>
        public static void Browse(ushort gameMode, uint[] attributes)
        {
            if (!Begin(Pend.Browse)) return;
            var w = new MpWriter(64).U8(TBrowse).U16(gameMode);
            var a = attributes ?? Array.Empty<uint>();
            w.U8(Math.Min(a.Length, MaxAttributes));
            for (int i = 0; i < Math.Min(a.Length, MaxAttributes); i++) w.U32(a[i]);
            Control(w);
        }

        public static void Join(uint roomId, string linkCode)
        {
            if (!Begin(Pend.Join)) return;
            pendingRoom = roomId;
            var w = new MpWriter(64).U8(TJoin).U32(roomId);
            WriteCode(w, linkCode);
            Control(w);
        }

        public static void Leave()
        {
            if (room == null) { OpState = Op.Done; pending = Pend.None; return; }
            if (SessionUp) ToHost(new MpWriter(8).U8(TLeave), true);
            LeftRoom("left");
            OpState = Op.Done; pending = Pend.None;
        }

        /// <summary>The owner changes its room (open / closed, attributes, application data).</summary>
        public static void Update(Spec spec)
        {
            if (!Begin(Pend.Update)) return;
            if (!IAmOwner) { Fail("invalid"); return; }
            var w = new MpWriter(MaxFrame).U8(TUpdate);
            WriteSpec(w, spec);
            Control(w);
        }

        public static void Kick(ulong constantId)
        {
            if (!Begin(Pend.Kick)) return;
            if (!IAmOwner) { Fail("invalid"); return; }
            Control(new MpWriter(16).U8(TKick).Raw(BitConverter.GetBytes(constantId)));
        }

        /// <summary>A packet to one station (toStation) or to all others (toStation = -1). False when it cannot go (too large,
        /// not in a room, over the rate).</summary>
        public static bool Send(bool reliable, ushort port, int toStation, byte[] data, int offset, int length)
        {
            if (room == null || !SessionUp || length < 0 || length > MaxPayload) return false;
            var w = new MpWriter(MaxFrame).U8(TData).U8(reliable ? 1 : 0).U16(port).U8(toStation < 0 ? 255 : toStation).U16(length);
            var payload = new byte[length];
            Buffer.BlockCopy(data, offset, payload, 0, length);
            w.Raw(payload);
            Count(reliable, port, 0);
            return ToHost(w, reliable);
        }

        /// <summary>The next packet for (port, kind): copied into buffer (at most its length; a larger packet is dropped, not
        /// left at the head), its sender's constant id. False when none.</summary>
        public static bool Receive(bool reliable, ushort port, byte[] buffer, out int length, out ulong srcConstantId)
        {
            length = 0; srcConstantId = 0;
            if (room == null) return false;
            int key = (reliable ? 1 << 16 : 0) | port;
            if (!room.Queues.TryGetValue(key, out var q)) return false;
            bool got = false;
            while (q.Count > 0)
            {
                var (d, src) = q.Dequeue();
                room.QueueBytesUsed[key] -= d.Length;
                room.TotalPackets--; room.TotalBytes -= d.Length;
                if (buffer == null || d.Length > buffer.Length) { Dropped++; Log("dropped a " + d.Length + "-byte packet: the game's buffer is " + (buffer?.Length ?? 0)); continue; }
                Buffer.BlockCopy(d, 0, buffer, 0, d.Length);
                length = d.Length; srcConstantId = src;
                Count(reliable, port, 2);
                got = true;
                break;
            }
            if (q.Count == 0) { room.Queues.Remove(key); room.QueueBytesUsed.Remove(key); }       // (an empty queue is not kept)
            return got;
        }

        /// <summary>The session slot of a station of this room (its player's look: MpLooks), or -1.</summary>
        public static int SlotOfStation(int stationIndex)
        {
            if (room == null) return -1;
            foreach (var s in room.Stations) if (s.Index == stationIndex) return s.Slot;
            return -1;
        }

        /// <summary>The station index of a constant id in this room, or -1 (never an unchecked value).</summary>
        public static int StationOf(ulong constantId)
        {
            if (room == null) return -1;
            foreach (var s in room.Stations) if (s.ConstantId == constantId) return s.Index;
            return -1;
        }

        static bool Begin(Pend what)
        {
            if (!SessionUp) { Fail("session"); return false; }
            if (OpState == Op.Busy) { Fail("busy"); return false; }
            OpState = Op.Busy; OpResult = null; pending = what;
            return true;
        }

        static void Fail(string why) { OpState = Op.Failed; OpResult = why; pending = Pend.None; Log("failed: " + why); }

        static void Complete() { if (OpState == Op.Busy) { OpState = Op.Done; pending = Pend.None; } }

        /// <summary>The request of the pending operation: when it cannot be sent, the operation fails (no reply will come to finish
        /// it, and every later request would only be told "busy"). Ordinary packets (Send) are not operations.</summary>
        static void Control(MpWriter w)
        {
            if (!ToHost(w, true) && OpState == Op.Busy) Fail("session");
        }

        static void LeftRoom(string why)
        {
            if (room == null) return;
            Log("left room " + room.Id + " (" + why + ")");
            foreach (var s in room.Stations) if (s != room.Me) events.Enqueue(new RoomEvent { Kind = EventKind.Left, StationIndex = s.Index, ConstantId = s.ConstantId });
            room = null;
            MpTeamCheck.Reset();
        }

        static bool ToHost(MpWriter w, bool reliable)
        {
            var bytes = w.ToArray();
            if (Nm.IsServer) { HostReceive(NetworkManager.ServerClientId, bytes); return true; }     // (the host's own requests)
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    Nm.CustomMessagingManager.SendNamedMessage(Msg, NetworkManager.ServerClientId, fw,
                        reliable ? NetworkDelivery.ReliableSequenced : NetworkDelivery.Unreliable);
                }
                return true;
            }
            catch (Exception e) { Log("send: " + e.Message); return false; }
        }

        // a frame from the host, on a member (the host's own replies come here directly)
        static void MemberReceive(byte[] d)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t)) return;
            switch (t)
            {
                case RDone:
                    if (!r.End()) return;
                    if (pending == Pend.Update || pending == Pend.Kick) Complete();      // (their own reply - not a state, not a stale one)
                    break;
                case RFail:
                {
                    if (!r.Utf8(16, out var why) || !r.End()) return;
                    if (OpState == Op.Busy) Fail(Array.IndexOf(Fails, why) >= 0 ? why : "refused");
                    break;
                }
                case RList:
                {
                    if (!r.U8(out var n) || n > MaxRoomsListed) return;
                    var list = new List<RoomInfo>();
                    for (int i = 0; i < n; i++)
                    {
                        if (!r.U32(out var id) || !ReadSpec(r, out var spec) || !r.U8(out var players) || !r.Bytes(8, 8, out var owner)) return;
                        list.Add(new RoomInfo { Id = id, Spec = spec, Players = players, OwnerConstantId = BitConverter.ToUInt64(owner, 0) });
                    }
                    if (!r.End()) return;
                    browsed.Clear(); browsed.AddRange(list);
                    if (pending == Pend.Browse) Complete();
                    break;
                }
                case RState:
                {
                    if (!r.U32(out var id) || !ReadSpec(r, out var spec) || !r.U8(out var me) || !r.U8(out var owner) || !r.U8(out var n) || n > MpProtocol.MaxPlayers) return;
                    var st = new List<Station>();
                    for (int i = 0; i < n; i++)
                    {
                        if (!r.U8(out var idx) || !r.Bytes(8, 8, out var cid) || !r.Utf8(MpProtocol.MaxNameBytes, out var name) || !r.U8(out var slot)) return;
                        if (idx >= MpProtocol.MaxPlayers || st.Exists(s => s.Index == idx)) return;
                        st.Add(new Station { Index = idx, ConstantId = BitConverter.ToUInt64(cid, 0), Name = MpText.Clean(name, MpText.MaxName), Slot = slot });
                    }
                    if (!r.End()) return;
                    var meS = st.Find(s => s.Index == me); var ownerS = st.Find(s => s.Index == owner);
                    if (meS == null || ownerS == null) return;
                    bool fresh = room == null || room.Id != id;
                    // (a state completes only the request that asks for it: a Create (any new room) or the Join of this room; a state of
                    // the room we are in - another member came, the owner changed it - is applied but finishes nothing)
                    bool completes = (pending == Pend.Create && fresh) || (pending == Pend.Join && pendingRoom == id);
                    if (fresh) { LeftRoom("another room"); room = new ClientRoom { Id = id }; Dropped = 0; Log("in room " + id + " as station " + me); MpTeamCheck.Entered(); }
                    var before = new Dictionary<ulong, Station>();
                    foreach (var s in room.Stations) before[s.ConstantId] = s;
                    room.Spec = spec;
                    room.Stations.Clear(); room.Stations.AddRange(st);
                    room.Me = meS; room.Owner = ownerS;
                    foreach (var s in st) if (s != meS && !before.ContainsKey(s.ConstantId)) events.Enqueue(new RoomEvent { Kind = EventKind.Joined, StationIndex = s.Index, ConstantId = s.ConstantId });
                    foreach (var s in before.Values) if (!st.Exists(x => x.ConstantId == s.ConstantId)) events.Enqueue(new RoomEvent { Kind = EventKind.Left, StationIndex = s.Index, ConstantId = s.ConstantId });
                    if (completes) Complete();
                    break;
                }
                case RData:
                {
                    if (room == null) return;
                    if (!r.U8(out var rel) || rel > 1 || !r.U16(out var port) || !r.Bytes(8, 8, out var src) || !r.U16(out var len) || len > MaxPayload
                        || !r.Bytes(len, MaxPayload, out var payload) || !r.End()) return;
                    ulong srcId = BitConverter.ToUInt64(src, 0);
                    if (StationOf(srcId) < 0) return;                      // (only from a station of this room)
                    int key = (rel == 1 ? 1 << 16 : 0) | port;
                    bool known = room.Queues.TryGetValue(key, out var q);
                    // (limits per (port, kind) and for the whole room, so many ports cannot add up to more than the room's share)
                    if ((known && (q.Count >= QueueCount || room.QueueBytesUsed[key] + payload.Length > QueueBytes))
                        || room.TotalPackets >= RoomQueueCount || room.TotalBytes + payload.Length > RoomQueueBytes
                        || (!known && room.Queues.Count >= MaxQueues))
                    {
                        Dropped++;
                        if (Dropped % 50 == 1) Log("receive queue full (port " + port + (rel == 1 ? ", reliable" : "") + "): dropped " + Dropped);
                        return;
                    }
                    if (!known) { room.Queues[key] = q = new Queue<(byte[], ulong)>(); room.QueueBytesUsed[key] = 0; }
                    q.Enqueue((payload, srcId));
                    room.QueueBytesUsed[key] += payload.Length;
                    room.TotalPackets++; room.TotalBytes += payload.Length;
                    Count(rel == 1, port, 1);
                    break;
                }
                case RRules:
                {
                    if (room == null) return;
                    if (!r.Bytes(8, 8, out var src) || !r.Bytes16(MpTeamRules.MaxFrame, out var frame) || !r.End()) return;
                    int from = StationOf(BitConverter.ToUInt64(src, 0));
                    if (from >= 0 && from != room.Me.Index) RulesReceived?.Invoke(from, frame);
                    break;
                }
                case RClosed:
                {
                    if (!r.Utf8(16, out var why) || !r.End()) return;
                    LeftRoom(why);
                    break;
                }
            }
        }

        static readonly string[] Fails = { "refused", "full", "closed", "code", "gone", "busy", "invalid", "limit" };

        // ------------------------------------------------------------------ the session host's side

        sealed class HostRoom
        {
            public uint Id;
            public Spec Spec;
            public byte[] LinkCodeKey;                       // HMAC key of the code (never the code), or null
            public readonly Dictionary<ulong, HostStation> ByClient = new Dictionary<ulong, HostStation>();   // NGO client -> station
            public ulong OwnerClient;
        }

        sealed class HostStation { public int Index; public ulong ConstantId; public string Name; public ulong Client; public float Since; }

        const float UnreliableGrace = 0.3f;     // seconds after a join in which unreliable room data is not relayed

        sealed class Rate { public float WindowStart, RulesStart; public int Msgs, Bytes, Strikes, Rules; }

        static readonly Dictionary<uint, HostRoom> rooms = new Dictionary<uint, HostRoom>();
        static readonly Dictionary<ulong, uint> roomOf = new Dictionary<ulong, uint>();       // NGO client -> room
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();
        static readonly RandomNumberGenerator rng = RandomNumberGenerator.Create();
        static readonly byte[] codeSalt = NewRandom(16);

        static byte[] NewRandom(int n) { var b = new byte[n]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return b; }

        static uint NewRoomId() { var b = new byte[4]; do rng.GetBytes(b); while (BitConverter.ToUInt32(b, 0) == 0 || rooms.ContainsKey(BitConverter.ToUInt32(b, 0))); return BitConverter.ToUInt32(b, 0); }
        static ulong NewConstantId() { var b = new byte[8]; rng.GetBytes(b); return BitConverter.ToUInt64(b, 0) | 1UL; }

        static byte[] CodeKey(string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            using (var h = new HMACSHA256(codeSalt)) return h.ComputeHash(System.Text.Encoding.UTF8.GetBytes(code));
        }

        /// <summary>(MpSession) The session started: listen for room frames.</summary>
        internal static void Attach(NetworkManager nm, bool host)
        {
            Reset();
            nm.CustomMessagingManager.RegisterNamedMessageHandler(Msg, (sender, reader) =>
            {
                int len = reader.Length - reader.Position;
                // (a member's frame is at most MaxFrame; the host's room list / state may be larger: MaxHostFrame)
                if (len <= 0 || len > (host ? MaxFrame : MaxHostFrame)) { if (host) Strike(sender, "a frame of " + len + " bytes"); return; }
                var d = new byte[len];
                reader.ReadBytesSafe(ref d, len);
                try
                {
                    if (host) HostReceive(sender, d);
                    else if (sender == NetworkManager.ServerClientId) MemberReceive(d);
                }
                catch (Exception e) { Log("frame handling: " + e.GetType().Name + " " + e.Message); if (host) Strike(sender, "a frame that threw"); }
            });
        }

        /// <summary>(MpSession) The session ended, or a member left it.</summary>
        internal static void Reset()
        {
            LeftRoom("the session ended");
            rooms.Clear(); roomOf.Clear(); rates.Clear(); browsed.Clear();
            if (OpState == Op.Busy) Fail("session");
        }

        internal static void ClientGone(ulong client)
        {
            rates.Remove(client);
            if (roomOf.TryGetValue(client, out var id) && rooms.TryGetValue(id, out var hr)) RemoveFromRoom(hr, client, "left");
        }

        static bool Limit(ulong client, int bytes)
        {
            if (client == NetworkManager.ServerClientId) return true;
            float now = Time.realtimeSinceStartup;
            if (!rates.TryGetValue(client, out var rt)) rates[client] = rt = new Rate { WindowStart = now };
            if (now - rt.WindowStart >= 1f) { rt.WindowStart = now; rt.Msgs = 0; rt.Bytes = 0; }
            rt.Msgs++; rt.Bytes += bytes;
            float seconds = 1f + MpSession.Behind;
            if (rt.Msgs > RateMsgs * seconds || rt.Bytes > RateBytes * seconds) { Strike(client, "over the rate"); return false; }
            return true;
        }

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) return;
            if (!rates.TryGetValue(client, out var rt)) rates[client] = rt = new Rate { WindowStart = Time.realtimeSinceStartup };
            rt.Strikes++;
            if (rt.Strikes == 1 || rt.Strikes % 10 == 0) Log("member " + client + ": " + why + " (" + rt.Strikes + ")");
            if (rt.Strikes >= StrikesToDrop)
            {
                Log("member " + client + " dropped: too many broken frames");
                try { Nm.DisconnectClient(client, "refused"); } catch (Exception) { }
            }
        }

        static void HostReceive(ulong client, byte[] d)
        {
            if (!Limit(client, d.Length)) return;
            var r = new MpReader(d);
            if (!r.U8(out var t)) { Strike(client, "empty"); return; }
            roomOf.TryGetValue(client, out var inRoom);
            rooms.TryGetValue(inRoom, out var hr);
            switch (t)
            {
                case TCreate:
                {
                    if (!ReadSpec(r, out var spec) || !ReadCode(r, out var code) || !r.End()) { Strike(client, "bad create"); Reply(client, RFail, "invalid"); return; }
                    if (hr != null) RemoveFromRoom(hr, client, "left");
                    if (rooms.Count >= MaxRoomsPerSession) { Reply(client, RFail, "limit"); return; }
                    var room = new HostRoom { Id = NewRoomId(), Spec = spec, LinkCodeKey = CodeKey(code), OwnerClient = client };
                    room.Spec.HasLinkCode = room.LinkCodeKey != null;
                    rooms[room.Id] = room;
                    AddToRoom(room, client);
                    Log("room " + room.Id + " made (mode " + spec.GameMode + ", " + spec.MinPlayers + "-" + spec.MaxPlayers + (room.LinkCodeKey != null ? ", with a link code" : "") + ")");
                    break;
                }
                case TBrowse:
                {
                    if (!r.U16(out var mode) || !r.U8(out var na) || na > MaxAttributes) { Strike(client, "bad browse"); Reply(client, RFail, "invalid"); return; }
                    var want = new uint[na];
                    for (int i = 0; i < na; i++) if (!r.U32(out want[i])) { Strike(client, "bad browse"); return; }
                    if (!r.End()) { Strike(client, "bad browse"); return; }
                    var list = new List<HostRoom>();
                    foreach (var room in rooms.Values)
                    {
                        if (list.Count >= MaxRoomsListed) break;
                        if (room.Spec.GameMode != mode || !room.Spec.Open || room.ByClient.Count >= room.Spec.MaxPlayers) continue;
                        bool ok = true;
                        for (int i = 0; i < want.Length && ok; i++)
                            if (want[i] != 0 && (i >= room.Spec.Attributes.Length || room.Spec.Attributes[i] != want[i])) ok = false;
                        if (ok) list.Add(room);
                    }
                    // (the answer must fit what a member accepts, MaxHostFrame: rooms with big application data do not all go in one - the
                    // first ones that fit are listed; the same bytes go to a remote member and to the host's own player)
                    var entries = new List<byte[]>();
                    int used = 2;
                    foreach (var room in list)
                    {
                        var e = new MpWriter(MaxHostFrame).U32(room.Id); WriteSpec(e, room.Spec); e.U8(room.ByClient.Count);
                        e.Raw(BitConverter.GetBytes(room.ByClient.TryGetValue(room.OwnerClient, out var o) ? o.ConstantId : 0UL));
                        var eb = e.ToArray();
                        if (used + eb.Length > MaxHostFrame) break;
                        entries.Add(eb); used += eb.Length;
                    }
                    var w = new MpWriter(MaxHostFrame).U8(RList).U8(entries.Count);
                    foreach (var eb in entries) w.Raw(eb);
                    Send(client, w, true);
                    break;
                }
                case TJoin:
                {
                    if (!r.U32(out var id) || !ReadCode(r, out var code) || !r.End()) { Strike(client, "bad join"); Reply(client, RFail, "invalid"); return; }
                    if (!rooms.TryGetValue(id, out var room)) { Reply(client, RFail, "gone"); return; }
                    if (hr == room) { SendState(room); break; }       // (already in it: its own state again - the same station and constant id)
                    if (!room.Spec.Open) { Reply(client, RFail, "closed"); return; }
                    if (room.ByClient.Count >= room.Spec.MaxPlayers) { Reply(client, RFail, "full"); return; }
                    if (room.LinkCodeKey != null && !MpProtocol.FixedTimeEquals(room.LinkCodeKey, CodeKey(code))) { Reply(client, RFail, "code"); return; }
                    if (hr != null && hr != room) RemoveFromRoom(hr, client, "left");
                    AddToRoom(room, client);
                    break;
                }
                case TLeave:
                    if (!r.End()) { Strike(client, "bad leave"); return; }
                    if (hr != null) RemoveFromRoom(hr, client, "left");
                    break;
                case TUpdate:
                {
                    if (!ReadSpec(r, out var spec) || !r.End()) { Strike(client, "bad update"); Reply(client, RFail, "invalid"); return; }
                    if (hr == null || hr.OwnerClient != client) { Reply(client, RFail, "invalid"); return; }
                    spec.HasLinkCode = hr.LinkCodeKey != null;
                    if (spec.MaxPlayers < hr.ByClient.Count) spec.MaxPlayers = (ushort)hr.ByClient.Count;
                    hr.Spec = spec;
                    SendState(hr);
                    Reply(client, RDone, null);
                    break;
                }
                case TKick:
                {
                    if (!r.Bytes(8, 8, out var cid) || !r.End()) { Strike(client, "bad kick"); return; }
                    if (hr == null || hr.OwnerClient != client) { Reply(client, RFail, "invalid"); return; }
                    ulong target = BitConverter.ToUInt64(cid, 0);
                    ulong targetClient = ulong.MaxValue;
                    foreach (var kv in hr.ByClient) if (kv.Value.ConstantId == target) targetClient = kv.Key;
                    if (targetClient == ulong.MaxValue || targetClient == client) { Reply(client, RFail, "invalid"); return; }
                    RemoveFromRoom(hr, targetClient, "kicked");
                    Reply(client, RDone, null);
                    break;
                }
                case TData:
                {
                    if (!r.U8(out var rel) || rel > 1 || !r.U16(out var port) || !r.U8(out var to) || !r.U16(out var len) || len > MaxPayload
                        || !r.Bytes(len, MaxPayload, out var payload) || !r.End()) { Strike(client, "bad data"); return; }
                    if (hr == null || !hr.ByClient.TryGetValue(client, out var from)) { Strike(client, "data outside a room"); return; }
                    // (an unreliable packet sent in the sender's previous room can arrive after the reliable Join that moved it: the two
                    // travel on separate pipelines. The packet carries no room, so the host drops unreliable data for a moment after
                    // a join instead of relaying it into the new room under the sender's new station. Reliable data is ordered
                    // with the Join. Nothing changes on the wire; unreliable data is resent by its senders anyway.)
                    if (rel == 0 && Time.realtimeSinceStartup - from.Since < UnreliableGrace) break;
                    var w = new MpWriter(MaxFrame).U8(RData).U8(rel).U16(port).Raw(BitConverter.GetBytes(from.ConstantId)).U16(len).Raw(payload);
                    foreach (var kv in hr.ByClient)
                    {
                        if (kv.Key == client) continue;
                        if (to != 255 && kv.Value.Index != to) continue;
                        Send(kv.Key, w, rel == 1);
                    }
                    break;
                }
                case TRules:
                {
                    if (!r.Bytes16(MpTeamRules.MaxFrame, out var frame) || !r.End() || !MpTeamRules.Read(frame, out _, out _)) { Strike(client, "bad rules"); return; }
                    if (hr == null || !hr.ByClient.TryGetValue(client, out var from)) return;      // (the room closed under it)
                    if (client != NetworkManager.ServerClientId)
                    {
                        var rt = rates[client];
                        float now = Time.realtimeSinceStartup;
                        if (now - rt.RulesStart >= RulesWindow) { rt.RulesStart = now; rt.Rules = 0; }
                        if (++rt.Rules > RulesPerWindow) { Strike(client, "rule frames too fast"); return; }
                    }
                    var w = new MpWriter(MaxFrame).U8(RRules).Raw(BitConverter.GetBytes(from.ConstantId)).Bytes16(frame);
                    foreach (var kv in new List<ulong>(hr.ByClient.Keys)) if (kv != client) Send(kv, w, true);
                    break;
                }
                default:
                    Strike(client, "unknown frame type " + t);
                    break;
            }
        }

        static void AddToRoom(HostRoom room, ulong client)
        {
            int idx = 0;
            while (FindIndex(room, idx)) idx++;
            var m = MpSession.Current?.MemberName(client) ?? "Player";
            room.ByClient[client] = new HostStation { Index = idx, ConstantId = NewConstantId(), Name = m, Client = client, Since = Time.realtimeSinceStartup };
            roomOf[client] = room.Id;
            Log("room " + room.Id + ": station " + idx + " joined (" + room.ByClient.Count + "/" + room.Spec.MaxPlayers + ")");
            SendState(room);
        }

        static bool FindIndex(HostRoom room, int idx) { foreach (var s in room.ByClient.Values) if (s.Index == idx) return true; return false; }

        static void RemoveFromRoom(HostRoom room, ulong client, string why)
        {
            if (!room.ByClient.Remove(client)) return;
            roomOf.Remove(client);
            Send(client, new MpWriter(32).U8(RClosed).Utf8(why, 16), true);
            if (client == room.OwnerClient || room.ByClient.Count == 0)
            {
                // (the room's owner left: the room ends for everyone - Pia sessions here have no host migration)
                foreach (var other in new List<ulong>(room.ByClient.Keys))
                {
                    roomOf.Remove(other);
                    Send(other, new MpWriter(32).U8(RClosed).Utf8("gone", 16), true);
                }
                rooms.Remove(room.Id);
                Log("room " + room.Id + " closed (" + why + ")");
                return;
            }
            SendState(room);
        }

        static void SendState(HostRoom room)
        {
            HostStation owner = null;
            room.ByClient.TryGetValue(room.OwnerClient, out owner);
            foreach (var kv in room.ByClient)
            {
                var w = new MpWriter(MaxHostFrame).U8(RState).U32(room.Id);
                WriteSpec(w, room.Spec);
                w.U8(kv.Value.Index).U8(owner?.Index ?? 0).U8(room.ByClient.Count);
                foreach (var s in room.ByClient.Values) w.U8(s.Index).Raw(BitConverter.GetBytes(s.ConstantId)).Utf8(s.Name, MpProtocol.MaxNameBytes).U8(MpSession.SlotOfClient(s.Client));
                Send(kv.Key, w, true);
            }
        }

        static void Reply(ulong client, byte type, string why)
        {
            var w = new MpWriter(32).U8(type);
            if (type == RFail) w.Utf8(why, 16);
            Send(client, w, true);
        }

        static void Send(ulong client, MpWriter w, bool reliable)
        {
            var bytes = w.ToArray();
            if (bytes.Length > MaxHostFrame) { Log("a frame of " + bytes.Length + " bytes is over the limit: not sent"); return; }      // (the same for the host's own player)
            if (client == NetworkManager.ServerClientId) { MemberReceive(bytes); return; }      // (the host is a member too)
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    // (a frame past one datagram - a room list, a big room state - goes fragmented; the others as before)
                    var how = !reliable ? NetworkDelivery.Unreliable : bytes.Length > 1000 ? NetworkDelivery.ReliableFragmentedSequenced : NetworkDelivery.ReliableSequenced;
                    Nm.CustomMessagingManager.SendNamedMessage(Msg, client, fw, how);
                }
            }
            catch (Exception e) { Log("send to " + client + ": " + e.Message); }
        }

        // ------------------------------------------------------------------ wire helpers

        static void WriteSpec(MpWriter w, Spec s)
        {
            int na = Math.Min(s.Attributes?.Length ?? 0, MaxAttributes);
            w.U16(s.GameMode).U8(s.MinPlayers).U8(s.MaxPlayers).U8((s.Open ? 1 : 0) | (s.HasLinkCode ? 2 : 0)).U8(na);
            for (int i = 0; i < na; i++) w.U32(s.Attributes[i]);
            var app = s.AppData ?? Array.Empty<byte>();
            if (app.Length > MaxAppData) app = MpIdentity.Slice(app, 0, MaxAppData);
            w.Bytes16(app);
        }

        static bool ReadSpec(MpReader r, out Spec s)
        {
            s = new Spec();
            if (!r.U16(out s.GameMode) || !r.U8(out var mn) || !r.U8(out var mx) || !r.U8(out var flags) || flags > 3 || !r.U8(out var na) || na > MaxAttributes) return false;
            if (mx < 1 || mx > MpProtocol.MaxPlayers || mn > mx) return false;
            s.MinPlayers = mn; s.MaxPlayers = mx; s.Open = (flags & 1) != 0; s.HasLinkCode = (flags & 2) != 0;
            s.Attributes = new uint[na];
            for (int i = 0; i < na; i++) if (!r.U32(out s.Attributes[i])) return false;
            if (!r.Bytes16(MaxAppData, out s.AppData)) return false;
            return true;
        }

        static void WriteCode(MpWriter w, string code)
        {
            code = code ?? "";
            if (code.Length > MaxLinkCode) code = code.Substring(0, MaxLinkCode);
            w.Utf8(code, MaxLinkCode * 4);
        }

        static bool ReadCode(MpReader r, out string code)
        {
            code = null;
            if (!r.Utf8(MaxLinkCode * 4, out code)) return false;
            return code.Length <= MaxLinkCode;
        }
    }
}
#endif
