#if !SWITCH
// Multiplayer teams: who is teamed up, and the setting-up of a battle several players fight on one side - the network half
// (MpTeamField asks and answers in the field, MpTeamBattle runs the battle, MpTeamData is what a side and the foes look like on
// the wire). The behaviour is backported from uDPRE's Team Up; the messages are Lustre's own.
// docs/MULTIPLAYER_SECURITY.md "Team battles".
//
// The session host decides (rule 4). A team is a list of members; it starts with an invite and a yes (MpDeal, Kind.Team). A FIGHT is one
// battle: the leader (whoever met the foes) offers it with their own side, the host asks the members close by, and whoever
// answers yes sends their side:
//   Asking  - AskWait seconds for the answers. Nobody: the leader battles alone.
//   Setup   - the host sent everybody the list of people (leader first), the private room's code and each other's sides; the leader sends the
//             foes (TSpec) and makes the room (TReady -> RGo: the others join); each says TLoaded with its rule sums when all of it is
//             there. All in and the sums equal -> RBegin to all at once. SetupWait seconds for all of this.
//   Playing - the battle's own commands go through its room. Here only: a person's learnt moves to the leader (TLearnt), an item used up to
//             its owner (TUsed), done (TDone).
// Before RBegin any refusal, timeout or member leaving stops the fight for all of them (RStop + why).
// Nothing here is limited to two people: MaxMembers is what a field team may have, MaxPeople what one battle side can have.
// A raid (MpRaidLobby) is a fight whose asking is a lobby: the team or everybody near is asked, RaidWait seconds, the leader hears who comes (RLobby) and may
// begin sooner (TBegin). Each person brings one Pokemon and needs the raid scenes (MpTeamSide.Scenes).
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpTeam
    {
        const string Msg = "udpr.team";
        const byte TLeave = 1, TOffer = 2, TAnswer = 3, TSpec = 4, TReady = 5, TLoaded = 6, TStop = 7, TLearnt = 8, TUsed = 9, TDone = 10, TBegin = 11;
        const byte RTeam = 20, RWait = 21, RAsk = 22, RStart = 23, RSide = 24, RSpec = 25, RGo = 26, RBegin = 27, RStop = 28, RLearnt = 29, RUsed = 30, RLobby = 31;
        public const int MaxMembers = 2;                   // a field team (Team Up)
        public const int MaxPeople = 4;                    // people in one battle (a raid; the game's battle network has room for 4)
        public const int MaxFoes = 12;
        const byte NoSlot = 255;                           // (MpSession: a slot is a client's number while that is free, so it can pass the number of players)
        const int MaxFrame = 8 + MaxFoes * 3 + 8 + MpTeamData.MaxSpec;
        public const float AskWait = 12f;                  // (the prompt shows AskShown: the answer needs time to arrive)
        public const float AskShown = 10f;
        public const float SetupWait = 45f;
        public const float Reach = 20f;                    // world units between the leader and who is asked
        public const float RaidWait = 30f, RaidSetupWait = 75f;     // (the leader goes through the tear meanwhile)
        public const float RaidReach = 40f;
        const int RaidsPerMinute = 4;                      // a leader's; the others get a row on their screen each time
        const float MinOfferGap = 2f;
        const int OffersPerMinute = 12, SmallPerMinute = 120, StrikesToDrop = 20;

        public enum FightKind : byte { Wild = 1, Trainer = 2, Raid = 3 }
        public enum Answer : byte { No = 0, Yes = 1, Busy = 2, NoScenes = 3 }
        public enum Why : byte { NobodyJoined = 1, Cancelled = 2, Gone = 3, Timeout = 4, Lacks = 5, Different = 6, Invalid = 7, NoScenes = 8, Full = 9 }
        /// <summary>(raid) What the leader hears of the lobby: somebody joined, cannot (no raid scenes), stepped back.</summary>
        public enum Lobby : byte { Joined = 1, NoScenes = 2, Left = 3 }
        public enum Change : byte { Formed = 1, Left = 2, Gone = 3 }

        static float AskWaitOf(FightKind kind) => kind == FightKind.Raid ? RaidWait : AskWait;
        static float SetupWaitOf(FightKind kind) => kind == FightKind.Raid ? RaidSetupWait : SetupWait;

        static void Log(string s) { UnityEngine.Debug.Log("[MpTeam] " + s); }

        static NetworkManager nm;
        static bool hosting, attached;

        internal static void Attach(NetworkManager manager, bool host)
        {
            Reset();
            nm = manager; hosting = host; attached = true;
            MpTeamField.Install();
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
                catch (Exception e) { Log("frame handling: " + e.GetType().Name + " " + e.Message); if (hosting) Strike(sender, "a frame that threw"); }
            });
        }

        internal static void Reset()
        {
            var f = Current;
            Current = null;
            members.Clear();
            teams.Clear(); fights.Clear(); rates.Clear();
            attached = false; hosting = false; nm = null;
            if (f != null) MpTeamField.OnStopped(f, Why.Gone);
        }

        // ------------------------------------------------------------------ this player

        /// <summary>One battle as this player's game knows it.</summary>
        public sealed class Fight
        {
            public uint Id;
            public FightKind Kind;
            public bool Leader;                                       // this player met the foes
            public byte LeaderSlot;
            public readonly List<(ushort species, byte level)> Foes = new List<(ushort, byte)>();     // (for the prompt)
            public ushort Trainer1, Trainer2;                          // (a raid: the boss's form; how hard + 2 when everybody near is asked)
            public NatDex.RaidTable.Difficulty Difficulty => (NatDex.RaidTable.Difficulty)(Trainer2 & 1);
            public Pml.PokePara.PokemonParam Own;                      // (raid) the one Pokemon this player brings
            public int Joined = 1;                                     // (raid, the leader) people in the lobby
            public int Nobody = -1;                                    // (raid, the leader) nobody was asked: 0 nobody near, 1 they are busy, 2 asked too often
            public float At;
            public string Code;                                        // the private room
            public readonly List<byte> People = new List<byte>();      // slots, the leader first; the index is the person's number
            public int Me = -1;
            public MpTeamSide[] Sides;
            public MpTeamSpec Spec;
            public bool Go, LoadedSent, Began;
            public bool Complete { get { if (Spec == null || Sides == null) return false; foreach (var s in Sides) if (s == null) return false; return true; } }
        }

        static readonly List<byte> members = new List<byte>();
        /// <summary>The slots in this player's team, this player's too; empty: no team.</summary>
        public static IReadOnlyList<byte> Members => members;
        public static bool InTeam => members.Count > 1;
        /// <summary>This player's slot in the session.</summary>
        public static byte Me => MpSession.Current != null ? MpSession.Current.OwnSlot : testMe;
        static byte testMe;
        public static Fight Current { get; private set; }

        public static bool With(byte slot) => slot != Me && members.Contains(slot);

        public static void Leave() { if (InTeam) ToHost(new MpWriter(1).U8(TLeave)); }

        /// <summary>The leader: these foes are ahead - who joins?</summary>
        public static bool Offer(FightKind kind, List<(ushort species, byte level)> foes, ushort trainer1, ushort trainer2) => Offer(kind, foes, trainer1, trainer2, null, out _);

        /// <summary>The leader of a raid: who comes along? f stays readable when the answer is there at once.</summary>
        public static bool OfferRaid(ushort species, byte form, NatDex.RaidTable.Difficulty how, bool near, Pml.PokePara.PokemonParam own, out Fight f) =>
            Offer(FightKind.Raid, new List<(ushort, byte)> { (species, (byte)NatDex.RaidTable.Of(how).Level) }, form, (ushort)((int)how | (near ? 2 : 0)), own, out f);

        static bool Offer(FightKind kind, List<(ushort species, byte level)> foes, ushort trainer1, ushort trainer2, Pml.PokePara.PokemonParam own, out Fight f)
        {
            f = null;
            if (!attached || (!InTeam && kind != FightKind.Raid) || Current != null || foes.Count < 1 || foes.Count > MaxFoes) return false;
            f = new Fight { Own = own, Kind = kind, Leader = true, LeaderSlot = Me, Trainer1 = trainer1, Trainer2 = trainer2, At = Time.realtimeSinceStartup };
            f.Foes.AddRange(foes);
            Current = f;
            var w = new MpWriter(MaxFrame).U8(TOffer).U8((byte)kind);
            Summary(w, f);
            if (!ToHost(w.Bytes16(MpTeamData.Write(MpTeamData.Mine(own))))) { if (Current == f) Current = null; return false; }
            return true;
        }

        static void Summary(MpWriter w, Fight f)
        {
            w.U16(f.Trainer1).U16(f.Trainer2).U8(f.Foes.Count);
            foreach (var (species, level) in f.Foes) w.U16(species).U8(level);
        }

        static bool Summary(MpReader r, FightKind kind, List<(ushort, byte)> foes, out ushort t1, out ushort t2)
        {
            t1 = t2 = 0;
            if (!r.U16(out t1) || !r.U16(out t2) || !r.U8(out var n) || n < 1 || n > MaxFoes) return false;
            if (kind == FightKind.Raid ? t1 > 255 || t2 > 3 || n != 1 : kind == FightKind.Trainer ? !MpTeamField.Shareable(t1) || !MpTeamField.Shareable(t2) : t1 != 0 || t2 != 0) return false;
            for (int i = 0; i < n; i++)
            {
                if (!r.U16(out var species) || !r.U8(out var level) || species == 0 || species > 4095 || level < 1 || level > 100) return false;
                if (kind == FightKind.Raid && level != NatDex.RaidTable.Of((NatDex.RaidTable.Difficulty)(t2 & 1)).Level) return false;
                foes.Add((species, level));
            }
            return true;
        }

        /// <summary>An answer to being asked. Yes sends this player's side.</summary>
        public static void Reply(Fight f, Answer a)
        {
            if (f == null || f != Current || f.Leader || f.Code != null) return;
            if (a != Answer.Yes) Current = null;
            var w = new MpWriter(MaxFrame).U8(TAnswer).U32(f.Id).U8((byte)a);
            if (a == Answer.Yes) w.Bytes16(MpTeamData.Write(MpTeamData.Mine(f.Own)));
            ToHost(w);
        }

        public static void SendSpec(Fight f, MpTeamSpec spec)
        {
            if (f != Current || !f.Leader) return;
            ToHost(new MpWriter(MaxFrame).U8(TSpec).U32(f.Id).Bytes16(MpTeamData.Write(spec)));
        }

        /// <summary>(raid) The leader waits for nobody else.</summary>
        public static void Begin(Fight f) { if (f == Current && f.Leader && f.Code == null && f.Id != 0) ToHost(new MpWriter(8).U8(TBegin).U32(f.Id)); }

        public static void Ready(Fight f) { if (f == Current && f.Leader) ToHost(new MpWriter(8).U8(TReady).U32(f.Id)); }

        public static void Loaded(Fight f)
        {
            if (f != Current || f.LoadedSent) return;
            f.LoadedSent = true;
            ToHost(new MpWriter(MaxFrame).U8(TLoaded).U32(f.Id).Bytes16(MpTeamRules.Write(MpTeamData.Sums(f.Sides, f.Spec))));
        }

        /// <summary>Leaves the fight before it began (after that the battle's own ways out).</summary>
        public static void Stop(Why why)
        {
            var f = Current;
            if (f == null) return;
            Current = null;
            ToHost(new MpWriter(8).U8(TStop).U32(f.Id).U8((byte)why));
        }

        /// <summary>(in the battle) This player's Pokemon learnt moves: the leader's machine, which works the battle out, has to know them.</summary>
        public static void Learnt(byte member, ushort[] moves)
        {
            var f = Current;
            if (f == null || !f.Began || f.Leader || moves == null || moves.Length != 4) return;
            var w = new MpWriter(16).U8(TLearnt).U32(f.Id).U8(member);
            foreach (ushort m in moves) w.U16(m);
            ToHost(w, true);
        }

        /// <summary>(the leader's machine, in the battle) That person's item was used up.</summary>
        public static void Used(int person, ushort item)
        {
            var f = Current;
            if (f == null || !f.Began || !f.Leader || person < 0 || person >= f.People.Count) return;
            ToHost(new MpWriter(16).U8(TUsed).U32(f.Id).U8(f.People[person]).U16(item), true);
        }

        public static void Done()
        {
            var f = Current;
            Current = null;
            if (f != null && attached) ToHost(new MpWriter(8).U8(TDone).U32(f.Id));
        }

        // (in-battle frames go the same way as the battle's own commands, so they arrive in the order they were sent)
        static bool ToHost(MpWriter w, bool inOrder = false)
        {
            var bytes = w.ToArray();
            if (hosting) { HostReceive(NetworkManager.ServerClientId, bytes); return true; }
            if (nm == null || !nm.IsConnectedClient) return false;
            return SendBytes(NetworkManager.ServerClientId, bytes, inOrder);
        }

        static bool SendBytes(ulong to, byte[] bytes, bool inOrder)
        {
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, to, fw, inOrder ? NetworkDelivery.ReliableSequenced : NetworkDelivery.ReliableFragmentedSequenced);
                }
                return true;
            }
            catch (Exception e) { Log("send to " + to + ": " + e.GetType().Name); return false; }
        }

        internal static void PlayerReceive(byte[] d)      // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t)) return;
            if (t == RTeam) { ReadTeam(r); return; }
            if (!r.U32(out var id)) return;
            var f = Current;
            if (t == RAsk) { ReadAsk(r, id); return; }
            if (t == RWait)
            {
                if (!r.U8(out var asked) || !r.U8(out var busy) || busy > 2 || !r.End() || f == null || !f.Leader || f.Id != 0) return;
                if (asked == 0) { Current = null; f.Nobody = busy; MpTeamField.OnNobody(f, busy == 1); return; }
                f.Id = id;
                return;
            }
            if (f == null || id == 0 || f.Id != id) return;
            switch (t)
            {
                case RLobby:
                {
                    if (!r.U8(out var what) || !Enum.IsDefined(typeof(Lobby), what) || !r.U8(out var slot) || slot == NoSlot || !r.U8(out var joined) || joined < 1 || joined > MaxPeople
                        || !r.End() || !f.Leader || f.Kind != FightKind.Raid || f.Code != null) return;
                    f.Joined = joined;
                    MpRaidLobby.OnLobby((Lobby)what, slot);
                    break;
                }
                case RStart:
                {
                    if (f.Code != null || !r.Bytes(MpDeal.CodeLength, MpDeal.CodeLength, out var code) || !r.U8(out var n) || n < 2 || n > MaxPeople) return;
                    var people = new List<byte>();
                    for (int i = 0; i < n; i++) { if (!r.U8(out var s) || s == NoSlot || people.Contains(s)) return; people.Add(s); }
                    foreach (byte c in code) if (c < '0' || c > '9') return;
                    if (!r.End() || people[0] != f.LeaderSlot || !people.Contains(Me)) return;
                    f.People.AddRange(people);
                    f.Me = people.IndexOf(Me);
                    f.Sides = new MpTeamSide[n];
                    f.Sides[f.Me] = MpTeamData.Mine(f.Own);
                    f.Code = System.Text.Encoding.ASCII.GetString(code);
                    f.At = Time.realtimeSinceStartup;
                    Log("fight " + id + ": " + n + " people, this player is number " + f.Me);
                    MpTeamField.OnStart(f);
                    break;
                }
                case RSide:
                {
                    if (!r.U8(out var slot) || !r.Bytes16(MpTeamData.MaxSide, out var bytes) || !r.End() || f.Sides == null || f.Began) return;
                    int i = f.People.IndexOf(slot);
                    if (i < 0 || i == f.Me || f.Sides[i] != null) return;
                    if (!MpTeamData.Read(bytes, out MpTeamSide side, out var why, out var lack)) { Log("a side refused: " + why); End(f, Why.Invalid); return; }
                    if (lack != MpLack.None) { Log("a side with something this game lacks: " + lack); End(f, Why.Lacks); return; }
                    if (f.Kind == FightKind.Raid && !MpTeamData.ForRaid(side)) { Log("a side that is not one of a raid"); End(f, Why.Invalid); return; }
                    f.Sides[i] = side;
                    break;
                }
                case RSpec:
                {
                    if (!r.Bytes16(MpTeamData.MaxSpec, out var bytes) || !r.End() || f.Sides == null || f.Leader || f.Spec != null || f.Began) return;
                    if (!MpTeamData.Read(bytes, out MpTeamSpec spec, out var why, out var lack) || spec.Kind != f.Kind) { Log("the foes refused: " + why); End(f, Why.Invalid); return; }
                    if (lack != MpLack.None) { Log("a foe this game lacks: " + lack); End(f, Why.Lacks); return; }
                    if (f.Kind == FightKind.Raid)
                    {
                        if (!MpTeamData.Fits(spec.Raid, f)) { Log("a raid that does not fit its people"); End(f, Why.Invalid); return; }
                        if (spec.Differs) { Log("this game makes another boss of it"); End(f, Why.Different); return; }
                    }
                    f.Spec = spec;
                    break;
                }
                case RGo: if (r.End() && f.Code != null && !f.Leader && !f.Go) { f.Go = true; MpTeamBattle.OnGo(f); } break;
                case RBegin: if (r.End() && f.LoadedSent && !f.Began) { f.Began = true; Log("fight " + id + " begins"); MpTeamBattle.OnBegin(f); } break;
                case RStop:
                {
                    if (!r.U8(out var why) || !r.End() || f.Began) return;
                    Current = null;
                    var w = Enum.IsDefined(typeof(Why), why) ? (Why)why : Why.Cancelled;
                    Log("fight " + id + " stopped: " + w);
                    MpTeamField.OnStopped(f, w);
                    break;
                }
                case RLearnt:
                {
                    if (!r.U8(out var slot) || !r.U8(out var member) || member >= 6) return;
                    var moves = new ushort[4];
                    for (int i = 0; i < 4; i++) if (!r.U16(out moves[i])) return;
                    int p = f.People.IndexOf(slot);
                    if (r.End() && f.Leader && f.Began && p > 0) MpTeamBattle.OnLearnt(p, member, moves);
                    break;
                }
                case RUsed:
                    if (r.U16(out var item) && r.End() && f.Began && !f.Leader) MpTeamBattle.OnUsed(item);
                    break;
            }
        }

        // (this player's own checks failed: the fight ends for everybody)
        static void End(Fight f, Why why) { Stop(why); MpTeamField.OnStopped(f, why); }

        static void ReadTeam(MpReader r)
        {
            if (!r.U8(out var change) || !r.U8(out var who) || !r.U8(out var me) || !r.U8(out var n) || n > MaxPeople || !Enum.IsDefined(typeof(Change), change)) return;
            var list = new List<byte>();
            for (int i = 0; i < n; i++) { if (!r.U8(out var s) || s == NoSlot || list.Contains(s)) return; list.Add(s); }
            if (!r.End() || (n > 0 && !list.Contains(me))) return;
            var before = new List<byte>(members);
            members.Clear(); members.AddRange(list);
            Log("team: " + (n == 0 ? "none" : string.Join(", ", list)) + " (" + (Change)change + " #" + who + ")");
            MpTeamField.OnTeam((Change)change, who, before);
        }

        static void ReadAsk(MpReader r, uint id)
        {
            if (!r.U8(out var leader) || !r.U8(out var kind) || !Enum.IsDefined(typeof(FightKind), kind) || id == 0) return;
            if ((FightKind)kind == FightKind.Raid ? leader == Me || leader == NoSlot : !With(leader)) return;
            var f = new Fight { Id = id, Kind = (FightKind)kind, LeaderSlot = leader, At = Time.realtimeSinceStartup };
            if (!Summary(r, f.Kind, f.Foes, out f.Trainer1, out f.Trainer2) || !r.End()) return;
            if (Current != null)
            {
                // (both met something at the same moment: each fights their own alone - nobody's encounter is dropped, it may be a rare one)
                if (Current.Code != null || !Current.Leader || Me < leader || f.Kind == FightKind.Raid || Current.Kind == FightKind.Raid) { ToHost(new MpWriter(8).U8(TAnswer).U32(id).U8((byte)Answer.Busy)); return; }
                var mine = Current;
                Stop(Why.Cancelled);
                MpTeamField.OnStopped(mine, Why.NobodyJoined);
                ToHost(new MpWriter(8).U8(TAnswer).U32(id).U8((byte)Answer.Busy));
                return;
            }
            Current = f;
            Log("asked by #" + leader + " (fight " + id + ")");
            MpTeamField.OnAsked(f);
        }

        /// <summary>Every frame (MpSession): the host's waits; and this player's own, should the host's answer be lost.</summary>
        public static void Tick()
        {
            if (hosting) HostTick();
            var f = Current;
            if (f != null && !f.Began && Time.realtimeSinceStartup - f.At > (f.Code == null ? AskWaitOf(f.Kind) : SetupWaitOf(f.Kind)) + 5f)
            {
                Log("no word from the host");
                Stop(Why.Timeout);
                MpTeamField.OnStopped(f, Why.Timeout);
            }
        }

        // ------------------------------------------------------------------ host

        enum Phase { Asking, Setup, Playing }

        sealed class Person { public ulong Client; public bool Answered, In, Loaded, Done, Tera, TeraFiles; public byte[] Side; public MpTeamRules.List Sums; }

        sealed class HostFight
        {
            public uint Id;
            public FightKind Kind;
            public Phase Phase;
            public string Code;
            public float At;
            public bool HasSpec, IsReady;
            public readonly List<Person> People = new List<Person>();           // [0]: the leader
            public Person Of(ulong c) { foreach (var p in People) if (p.Client == c) return p; return null; }
        }

        sealed class Rate { public float LastOffer = -100f, Window; public int Offers, Raids, Small, Strikes; }

        static readonly List<List<ulong>> teams = new List<List<ulong>>();
        static readonly Dictionary<uint, HostFight> fights = new Dictionary<uint, HostFight>();
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static byte Slot(ulong client) => MpSession.SlotOfClient(client);
        static Rate RateOf(ulong c) { if (!rates.TryGetValue(c, out var r)) rates[c] = r = new Rate(); return r; }
        static List<ulong> TeamOf(ulong c) { foreach (var t in teams) if (t.Contains(c)) return t; return null; }
        static HostFight FightOf(ulong c) { foreach (var f in fights.Values) { var p = f.Of(c); if (p != null && !p.Done) return f; } return null; }

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            var r = RateOf(client);
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 5 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes < StrikesToDrop) return;
            Log("member " + client + " dropped: too many refused team frames");
            try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
        }

        /// <summary>(MpDeal, host) May these two team up? Not when one is in another team or the team is full.</summary>
        internal static bool HostMayTeam(ulong a, ulong b)
        {
            var x = TeamOf(a); var y = TeamOf(b);
            if (y != null) return false;
            return x == null || x.Count < MaxMembers;
        }

        /// <summary>(MpDeal, host) Both agreed.</summary>
        internal static void HostForm(ulong a, ulong b)
        {
            if (!HostMayTeam(a, b)) return;
            var t = TeamOf(a);
            if (t == null) teams.Add(t = new List<ulong> { a });
            t.Add(b);
            Tell(t, Change.Formed, b);
        }

        static void Tell(List<ulong> team, Change change, ulong who)
        {
            foreach (var c in team)
            {
                var w = new MpWriter(16).U8(RTeam).U8((byte)change).U8(Slot(who)).U8(Slot(c)).U8(team.Count);
                foreach (var m in team) w.U8(Slot(m));
                Send(c, w);
            }
        }

        static void HostLeave(ulong client, Change change)
        {
            var t = TeamOf(client);
            if (t == null) return;
            t.Remove(client);
            if (change == Change.Left) Send(client, new MpWriter(8).U8(RTeam).U8((byte)change).U8(Slot(client)).U8(Slot(client)).U8(0));
            if (t.Count > 1) { Tell(t, change, client); return; }
            teams.Remove(t);
            foreach (var c in t) Send(c, new MpWriter(8).U8(RTeam).U8((byte)change).U8(Slot(client)).U8(Slot(c)).U8(0));
        }

        static void HostStop(HostFight f, Why why, ulong except = ulong.MaxValue)
        {
            fights.Remove(f.Id);
            Log("fight " + f.Id + " stopped: " + why);
            foreach (var p in f.People) if (p.Client != except && !(p.Answered && !p.In)) Send(p.Client, new MpWriter(8).U8(RStop).U32(f.Id).U8((byte)why));
        }

        static void HostTick()
        {
            if (fights.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            List<HostFight> late = null;
            foreach (var f in fights.Values)
                if (f.Phase != Phase.Playing && now - f.At > (f.Phase == Phase.Asking ? AskWaitOf(f.Kind) : SetupWaitOf(f.Kind))) (late ??= new List<HostFight>()).Add(f);
            if (late != null) foreach (var f in late) { if (f.Phase == Phase.Asking) CloseAsking(f); else HostStop(f, Why.Timeout); }
        }

        static List<ulong> Everybody()
        {
            var all = new List<ulong>();
            if (MpSession.Current != null) foreach (var m in MpSession.Current.Members) all.Add(m.ClientId);
            return all;
        }

        static int InCount(HostFight f) { int n = 0; foreach (var p in f.People) if (p.In) n++; return n; }

        // Who comes to a raid, for the leader's row and by name.
        static void TellLobby(HostFight f, Lobby what, ulong who) =>
            Send(f.People[0].Client, new MpWriter(16).U8(RLobby).U32(f.Id).U8((byte)what).U8(Slot(who)).U8(InCount(f)));

        // Somebody who was asked, or had said yes, does not come.
        static void StepBack(HostFight f, Person who)
        {
            bool was = who.In;
            who.Answered = true; who.In = false;
            if (was && f.Kind == FightKind.Raid) TellLobby(f, Lobby.Left, who.Client);
            if (f.People.TrueForAll(p => p.Answered)) CloseAsking(f);
        }

        // The answers are in, or the time is up: whoever said yes is in.
        static void CloseAsking(HostFight f)
        {
            foreach (var p in f.People)
                if (!p.In && !p.Answered) Send(p.Client, new MpWriter(8).U8(RStop).U32(f.Id).U8((byte)(InCount(f) == MaxPeople ? Why.Full : Why.Timeout)));
            f.People.RemoveAll(p => !p.In);
            if (f.People.Count < 2) { HostStop(f, Why.NobodyJoined); return; }
            f.Phase = Phase.Setup;
            f.At = Time.realtimeSinceStartup;
            // (this machine's own player last: what they answer at once must not reach the others before the list does)
            var order = new List<Person>(f.People);
            order.Sort((x, y) => (x.Client == NetworkManager.ServerClientId).CompareTo(y.Client == NetworkManager.ServerClientId));
            foreach (var p in order)
            {
                var w = new MpWriter(32).U8(RStart).U32(f.Id).Raw(System.Text.Encoding.ASCII.GetBytes(f.Code)).U8(f.People.Count);
                foreach (var q in f.People) w.U8(Slot(q.Client));
                Send(p.Client, w);
            }
            // (the sides after everybody has the list; a member that stops the fight on the way has removed it)
            foreach (var p in f.People.ToArray())
                foreach (var q in f.People.ToArray())
                    if (p != q && fights.ContainsKey(f.Id)) Send(p.Client, new MpWriter(MaxFrame).U8(RSide).U32(f.Id).U8(Slot(q.Client)).Bytes16(q.Side));
        }

        static bool SideOk(ulong client, byte[] bytes, FightKind kind, out MpTeamSide side)
        {
            if (MpTeamData.Read(bytes, out side, out var why, out _))                            // (what this host's game lacks is for the others to say)
            {
                if (kind != FightKind.Raid || side.Party.Count == 1) return true;
                why = side.Party.Count + " Pokemon in a raid";
            }
            Strike(client, "a side refused (" + why + ")");
            return false;
        }

        internal static void HostReceive(ulong client, byte[] d)      // (internal: MpSelfTest)
        {
            var s = MpSession.Current;
            if (s == null || s.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            HostHandle(client, d);
        }

        static void HostHandle(ulong client, byte[] d)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t)) { Strike(client, "empty"); return; }
            float now = Time.realtimeSinceStartup;
            var rt = RateOf(client);
            if (now - rt.Window >= 60f) { rt.Window = now; rt.Offers = 0; rt.Raids = 0; rt.Small = 0; }
            if (t == TLeave) { if (!r.End() || ++rt.Small > SmallPerMinute) { Strike(client, "bad leave"); return; } HostLeave(client, Change.Left); return; }
            if (t == TOffer) { HostOffer(client, r, rt, now); return; }
            if (t < TAnswer || t > TBegin || !r.U32(out var id)) { Strike(client, "unknown frame type " + t); return; }
            fights.TryGetValue(id, out var f);
            var me = f?.Of(client);
            if (++rt.Small > SmallPerMinute) { Strike(client, "frames too fast"); return; }
            switch (t)
            {
                case TAnswer:
                {
                    byte[] side = null;
                    if (!r.U8(out var a) || a > (byte)Answer.NoScenes || (a == (byte)Answer.Yes && !r.Bytes16(MpTeamData.MaxSide, out side)) || !r.End()) { Strike(client, "bad answer"); return; }
                    if (me == null || f.Phase != Phase.Asking || me.Answered || me == f.People[0]) return;      // (late)
                    me.Answered = true;
                    bool raid = f.Kind == FightKind.Raid, scenes = a != (byte)Answer.NoScenes;
                    if (a == (byte)Answer.Yes && SideOk(client, side, f.Kind, out var read))
                    {
                        // (nobody is in a raid without its scenes, whatever their game says else)
                        scenes = !raid || read.Scenes;
                        if (!scenes) Send(client, new MpWriter(8).U8(RStop).U32(id).U8((byte)Why.NoScenes));
                        else { me.In = true; me.Side = side; me.Tera = read.Tera != 0; me.TeraFiles = read.TeraFiles; }
                    }
                    if (raid && (me.In || !scenes)) TellLobby(f, me.In ? Lobby.Joined : Lobby.NoScenes, client);
                    if (raid && InCount(f) == MaxPeople || f.People.TrueForAll(p => p.Answered)) CloseAsking(f);
                    break;
                }
                case TBegin:
                {
                    if (!r.End()) { Strike(client, "bad begin"); return; }
                    if (me == null || me != f.People[0] || f.Kind != FightKind.Raid || f.Phase != Phase.Asking) return;
                    CloseAsking(f);
                    break;
                }
                case TSpec:
                {
                    if (!r.Bytes16(MpTeamData.MaxSpec, out var bytes) || !r.End()) { Strike(client, "bad foes"); return; }
                    if (me == null || me != f.People[0] || f.Phase != Phase.Setup || f.HasSpec) return;
                    if (!MpTeamData.Read(bytes, out MpTeamSpec spec, out var why, out _) || spec.Kind != f.Kind) { Strike(client, "foes refused (" + why + ")"); HostStop(f, Why.Invalid); return; }
                    if (f.Kind == FightKind.Raid && !MpTeamData.Fits(spec.Raid, f.People.Count, f.People.Exists(p => p.Tera) && f.People.TrueForAll(p => p.TeraFiles)))
                        { Strike(client, "a raid that does not fit its people"); HostStop(f, Why.Invalid); return; }
                    f.HasSpec = true;
                    foreach (var p in f.People.ToArray()) if (p != me) Send(p.Client, new MpWriter(MaxFrame).U8(RSpec).U32(id).Bytes16(bytes));
                    break;
                }
                case TReady:
                    if (!r.End()) { Strike(client, "bad ready"); return; }
                    if (me == null || me != f.People[0] || f.Phase != Phase.Setup || f.IsReady) return;
                    f.IsReady = true;
                    foreach (var p in f.People.ToArray()) if (p != me) Send(p.Client, new MpWriter(8).U8(RGo).U32(id));
                    break;
                case TLoaded:
                {
                    if (!r.Bytes16(MpTeamRules.MaxFrame, out var bytes) || !r.End() || !MpTeamRules.Read(bytes, out var sums, out _) || sums == null) { Strike(client, "bad sums"); return; }
                    if (me == null || f.Phase != Phase.Setup || me.Loaded) return;
                    me.Loaded = true; me.Sums = sums;
                    if (!f.People.TrueForAll(p => p.Loaded)) return;
                    foreach (var p in f.People)
                        if (p.Sums.Tag != f.People[0].Sums.Tag || p.Sums.General != f.People[0].Sums.General || MpTeamRules.Compare(p.Sums, f.People[0].Sums).Count > 0) { HostStop(f, Why.Different); return; }
                    f.Phase = Phase.Playing;
                    Log("fight " + id + " begins with " + f.People.Count);
                    foreach (var p in f.People.ToArray()) Send(p.Client, new MpWriter(8).U8(RBegin).U32(id));
                    break;
                }
                case TStop:
                {
                    if (!r.U8(out var why) || !Enum.IsDefined(typeof(Why), why) || !r.End()) { Strike(client, "bad stop"); return; }
                    if (id == 0) { f = FightOf(client); me = f?.Of(client); }                     // (a leader stops before it knows the number)
                    if (me == null || f.Phase == Phase.Playing) return;
                    if (f.Phase == Phase.Asking && me != f.People[0])
                    {
                        StepBack(f, me);
                        return;
                    }
                    HostStop(f, (Why)why, client);
                    break;
                }
                case TLearnt:
                {
                    if (!r.U8(out var member) || member >= 6 || !r.Bytes(8, 8, out var moves) || !r.End()) { Strike(client, "bad learnt"); return; }
                    if (me == null || me == f.People[0] || f.Phase != Phase.Playing) return;
                    Send(f.People[0].Client, new MpWriter(16).U8(RLearnt).U32(id).U8(Slot(client)).U8(member).Raw(moves), true);
                    break;
                }
                case TUsed:
                {
                    if (!r.U8(out var to) || !r.U16(out var item) || !r.End()) { Strike(client, "bad used"); return; }
                    if (me == null || me != f.People[0] || f.Phase != Phase.Playing) return;
                    foreach (var p in f.People.ToArray()) if (p != me && Slot(p.Client) == to && !p.Done) Send(p.Client, new MpWriter(8).U8(RUsed).U32(id).U16(item), true);
                    break;
                }
                case TDone:
                    if (!r.End()) { Strike(client, "bad done"); return; }
                    if (me == null || f.Phase != Phase.Playing) return;
                    me.Done = true;
                    if (f.People.TrueForAll(p => p.Done)) fights.Remove(id);
                    break;
            }
        }

        static void HostOffer(ulong client, MpReader r, Rate rt, float now)
        {
            var foes = new List<(ushort, byte)>();
            if (!r.U8(out var kind) || !Enum.IsDefined(typeof(FightKind), kind) || !Summary(r, (FightKind)kind, foes, out var t1, out var t2)
                || !r.Bytes16(MpTeamData.MaxSide, out var side) || !r.End()) { Strike(client, "bad offer"); return; }
            bool raid = (FightKind)kind == FightKind.Raid, everybody = raid && (t2 & 2) != 0;
            void Nobody(bool busy, bool often = false) => Send(client, new MpWriter(8).U8(RWait).U32(0).U8(0).U8(often ? 2 : busy ? 1 : 0));
            if (raid && ++rt.Raids > RaidsPerMinute) { Nobody(false, true); return; }
            if (now - rt.LastOffer < MinOfferGap || ++rt.Offers > OffersPerMinute) { Nobody(false); return; }       // (no fault: encounters can come quickly)
            rt.LastOffer = now;
            if (!SideOk(client, side, (FightKind)kind, out var own)) { Nobody(false); return; }
            if (raid && !own.Scenes) { Nobody(false); return; }              // (its own game does not let it come this far)
            var team = everybody ? Everybody() : TeamOf(client);
            if (team == null || FightOf(client) != null) { Nobody(false); return; }
            var f = new HostFight { Kind = (FightKind)kind, At = now, Code = NewCode() };
            f.People.Add(new Person { Client = client, Answered = true, In = true, Side = side, Tera = own.Tera != 0, TeraFiles = own.TeraFiles });
            bool busyNear = false;
            foreach (var c in team)
            {
                if (c == client || !MpWorld.HostNear(client, c, raid ? RaidReach : Reach)) continue;
                if (FightOf(c) is { } other && !(other.Phase == Phase.Asking && other.People[0].Client == c) || MpWorld.HostBusy(c)) { busyNear = true; continue; }
                if (raid || f.People.Count < MaxMembers) f.People.Add(new Person { Client = c });
            }
            if (f.People.Count < 2) { Nobody(busyNear); return; }
            f.Id = NewId();
            fights[f.Id] = f;
            Log("fight " + f.Id + ": #" + Slot(client) + " asks " + (f.People.Count - 1));
            Send(client, new MpWriter(8).U8(RWait).U32(f.Id).U8(f.People.Count - 1).U8(0));
            foreach (var p in f.People.ToArray())
            {
                if (p.Client == client) continue;
                var w = new MpWriter(64).U8(RAsk).U32(f.Id).U8(Slot(client)).U8(kind).U16(t1).U16(t2).U8(foes.Count);
                foreach (var (species, level) in foes) w.U16(species).U8(level);
                Send(p.Client, w);
            }
        }

        static string NewCode()
        {
            var c = new char[MpDeal.CodeLength];
            var b = new byte[1];
            using (var rng = RandomNumberGenerator.Create())
                for (int i = 0; i < c.Length;) { rng.GetBytes(b); if (b[0] < 250) c[i++] = (char)('0' + b[0] % 10); }
            return new string(c);
        }

        static uint NewId()
        {
            var b = new byte[4];
            using (var rng = RandomNumberGenerator.Create())
                while (true) { rng.GetBytes(b); uint id = BitConverter.ToUInt32(b, 0); if (id != 0 && !fights.ContainsKey(id)) return id; }
        }

        /// <summary>(MpSession, host) A member left the session.</summary>
        internal static void ClientGone(ulong client)
        {
            if (!hosting) return;
            rates.Remove(client);
            var f = FightOf(client);
            if (f != null)
            {
                var me = f.Of(client);
                if (f.Phase == Phase.Playing) { me.Done = true; if (f.People.TrueForAll(p => p.Done)) fights.Remove(f.Id); }
                else if (f.Phase == Phase.Asking && me != f.People[0]) StepBack(f, me);
                else HostStop(f, Why.Gone, client);
            }
            HostLeave(client, Change.Gone);
        }

        static void Send(ulong client, MpWriter w, bool inOrder = false)
        {
            var bytes = w.ToArray();
            if (client == NetworkManager.ServerClientId) { PlayerReceive(bytes); return; }      // (the host plays too)
            if (nm != null) SendBytes(client, bytes, inOrder);
        }

        // (MpSelfTest, outside a session only: a fight between two members who are nobody, and this player as one of its people)
        internal static uint TestFight(ulong leader, ulong other, int phase, byte[] side, FightKind kind = FightKind.Wild)
        {
            var f = new HostFight { Id = NewId(), Kind = kind, Phase = (Phase)phase, At = Time.realtimeSinceStartup, Code = NewCode() };
            f.People.Add(new Person { Client = leader, Answered = true, In = true, Side = side });
            f.People.Add(new Person { Client = other, Answered = phase > 0, In = phase > 0, Side = side });
            fights[f.Id] = f;
            return f.Id;
        }
        internal static void TestHost(ulong client, byte[] d) => HostHandle(client, d);
        internal static int TestStrikes(ulong client) => RateOf(client).Strikes;
        internal static void TestRates() => rates.Clear();
        internal static Fight TestHere(bool leader, bool started, FightKind kind = FightKind.Wild)
        {
            members.Clear(); members.Add(0); members.Add(1); testMe = 0;
            Current = new Fight { Id = 7, Kind = kind, Leader = leader, LeaderSlot = (byte)(leader ? 0 : 1), At = Time.realtimeSinceStartup };
            if (started) { Current.Code = "0000"; Current.People.Add(Current.LeaderSlot); Current.People.Add((byte)(leader ? 1 : 0)); Current.Me = leader ? 0 : 1; Current.Sides = new MpTeamSide[2]; }
            return Current;
        }

        internal static int HostFights => fights.Count;
        internal static int HostTeams => teams.Count;
        public static string Describe() => "team " + (InTeam ? string.Join(",", members) : "none") + (Current == null ? "" : " fight " + Current.Id + (Current.Leader ? " (leader)" : "")
            + (Current.Began ? " began" : Current.Code != null ? " setup" : " asking")) + " " + MpTeamField.Describe() + " " + MpTeamBattle.Describe();
    }
}
#endif
