#if !SWITCH
// Multiplayer stage 4: invites and deals between two players in the overworld - the network half (MpTalk asks and answers in
// the field, MpTrade drives the trade). docs/MULTIPLAYER_SECURITY.md "Stage 4 design".
//
// The session host is the coordinator (rule 4): a player only REQUESTS (invite, answer, offer, agree, confirm, cancel); the
// host checks each against the deal's state and the sender's role, and tells both players the outcome. A deal:
//   Invited  - the host checked the invite (both members, not the same, neither in a deal, standing close in one zone, the
//              invite rate) and asked the other player; it waits AnswerWait seconds.
//   Open     - the other said yes: both open their box. Offers (a Pokemon's 328-byte core data) are checked by the host with the
//              game's own code (MpPeerData; a bad one cancels the deal and strikes the sender) and passed on; the receiver checks
//              again. "Choose again" by either clears both offers. Agree = "trade these two" (the hashes of both offers - a stale
//              agree, sent while the other was choosing again, matches nothing and is ignored); both agreed -> RAgreed. Confirm =
//              the last OK; both confirmed -> Committed, RCommit to both at once, and the deal is remembered (its id and the two
//              players' identities) for the session, so a player whose RCommit was lost can ask again (TAsk).
//   Any cancel, a timeout, or a member leaving before Committed cancels the deal for both (RCancel + reason); after Committed
//   nothing can cancel it.
// Atomicity (rule 5): each player journals before it confirms (MpTrade) and applies only on RCommit; a disconnect before the
// host's decision leaves both saves as they were. The one window left is RCommit lost on the way to one player: that player
// keeps their own Pokemon (never loses one) and asks the host again when it rejoins the same session.
// Limits: frames <= MaxFrame, invites MinInviteGap apart and InviteBurst per InviteWindow, one deal per player, timeouts on
// every wait; a broken frame is struck (StrikesToDrop disconnects). Exceptions stop at the dispatch. Logs name slots and deal
// ids, never a Pokemon's data.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpDeal
    {
        const string Msg = "udpr.deal";
        const byte TInvite = 1, TAnswer = 2, TCancel = 3, TOffer = 4, TReselect = 5, TAgree = 6, TConfirm = 7, TDone = 8, TAsk = 9, TReady = 10, TLacks = 21, TSums = 23;
        const byte RInvite = 11, RStart = 12, RCancel = 13, ROffer = 14, RReselect = 15, RAgreed = 16, RCommit = 17, ROutcome = 18, RAsked = 19, RGo = 20, RLacks = 22, RSums = 24;
        public const int CoreBytes = 328;                   // (Pml.PokePara.CoreParam.DATASIZE)
        public const int HashBytes = 32;
        const int MaxFrame = 1 + 4 + 2 + 4 + 2 + CoreBytes + 8;
        public const float AnswerWait = 60f;               // an invite unanswered this long is cancelled
        public const float StepWait = 90f;                 // agreed / confirmed by one, waiting for the other
        public const float IdleWait = 600f;                // an open deal with no message from either this long
        const float MinInviteGap = 2f;
        const int InviteBurst = 5;
        const float InviteWindow = 60f;
        const int AsksPerMinute = 6;
        const int MaxOffers = 200;                         // per deal (both players): offers, their sums and "not in my game"
        const int StrikesToDrop = 20;
        public const float Reach = 6f;                     // world units between the two players for an invite (talk distance + lag)

        public enum Kind : byte { Trade = 1, Battle = 2, Team = 3 }
        public enum Reason : byte { Declined = 1, Busy = 2, Far = 3, Timeout = 4, Gone = 5, Cancelled = 6, Invalid = 7, Refused = 8, Unsupported = 9, Teamed = 10 }

        static void Log(string s) { UnityEngine.Debug.Log("[MpDeal] " + s); }
        static byte Slot(ulong client) => MpSession.SlotOfClient(client);

        static NetworkManager nm;
        static bool hosting, attached;

        /// <summary>The kinds this build can start (a Battle invite is refused as Unsupported until it is built).</summary>
        public static bool Supported(Kind k) => k == Kind.Trade || k == Kind.Battle || k == Kind.Team;
        /// <summary>A battle's rule (BattleModeID + 1: the game's own Single / Double; Multi needs four players).</summary>
        public enum Mode : byte { None = 0, Single = 1, Double = 2 }
        static bool ModeOk(Kind k, byte m) => k == Kind.Battle ? m == (byte)Mode.Single || m == (byte)Mode.Double : m == 0;
        public const int CodeLength = 8;                   // a battle's private room code: 8 digits made by the host (as a Link Code)
        static bool CodeOk(string c) { if (c == null || c.Length != CodeLength) return false; foreach (char ch in c) if (ch < '0' || ch > '9') return false; return true; }

        public static string ReasonText(Reason r, string name)
        {
            switch (r)
            {
                case Reason.Declined: return MpTalkWords.W("{0} declined.", name);
                case Reason.Busy: return MpTalkWords.W("{0} is busy right now.", name);
                case Reason.Far: return MpTalkWords.W("You need to be standing next to {0}.", name);
                case Reason.Timeout: return MpTalkWords.NoAnswer(name);
                case Reason.Gone: return MpTalkWords.W("{0} left.", name);
                case Reason.Cancelled: return MpTalkWords.W("{0} cancelled.", name);
                case Reason.Invalid: return MpTalkWords.W("The other Pokémon could not be accepted. The trade was cancelled.");
                case Reason.Refused: return MpTalkWords.W("Please wait a moment before asking again.");
                case Reason.Unsupported: return MpTalkWords.W("That is not available yet.");
                case Reason.Teamed: return MpTalkWords.W("{0} cannot join your team: one of you is in a team already.", name);
                default: return MpTalkWords.W("Cancelled.");
            }
        }

        public static string KindText(Kind k) => k == Kind.Battle ? "battle" : k == Kind.Team ? "team up" : "trade";

        // ------------------------------------------------------------------ attach / detach (MpSession)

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

        /// <summary>(MpSession) The session ended: a deal in progress is cancelled locally.</summary>
        internal static void Reset()
        {
            if (Current != null) { var c = Current; Current = null; Cancelled?.Invoke(c, Reason.Gone); }
            invites.Clear();
            deals.Clear(); committed.Clear(); rates.Clear();
            attached = false; hosting = false; nm = null;
        }

        // ------------------------------------------------------------------ this player

        /// <summary>This player's side of a deal.</summary>
        public sealed class Deal
        {
            public uint Id;
            public Kind Kind;
            public byte Other;              // the other player's slot
            public bool Inviter;
            public bool Started;            // the other said yes (RStart)
            public Mode Mode;               // (battles)
            public string Code;             // (battles) the private room's code, from the host
            public bool Go;                 // (battles, the invited) the inviter's room is up: join it
            public float At;
            public ushort Round;            // "choose again"s so far (both players'): an offer from an older round is stale
            public bool MyKeyStone;         // (battles) this player had the Mega table's Key Stone when it invited / said yes (sent then)
            public bool OtherKeyStone;      // (battles) the other player's, as the host passed it on (RStart)
            public bool MyZRing, OtherZRing;    // (battles) the same for the Z-Power Ring
        }

        /// <summary>An invite to this player, waiting for an answer.</summary>
        public sealed class Invitation
        {
            public uint Id;
            public Kind Kind;
            public Mode Mode;
            public byte From;
            public float At;
        }

        /// <summary>This player's deal: one at a time (asked, or started).</summary>
        public static Deal Current { get; private set; }
        static readonly List<Invitation> invites = new List<Invitation>();
        public static IReadOnlyList<Invitation> Invites => invites;
        public static bool Busy => Current != null;

        public static event Action<Invitation> Invited;               // someone asks this player
        public static event Action<Invitation> InviteGone;            // ... and stopped asking (cancelled / timed out)
        public static event Action<Deal> Started;
        public static event Action<Deal, Reason> Cancelled;
        public static event Action<Deal, uint, byte[]> Offered;   // the other's offer (trainer id, core) - checked by the host
        /// <summary>(trades) The other's game lacks something of this player's offer: both are choosing again.</summary>
        public static event Action<Deal, MpLack> OfferLacks;
        /// <summary>(trades) The other game's sums for a pair of offers: the pair's tag, this player's offer, theirs.</summary>
        public static event Action<Deal, uint, MpPokeSums, MpPokeSums> SumsReceived;
        public static event Action<Deal> Reselected;
        public static event Action<Deal> Agreed;
        public static event Action<Deal> Committed;
        public static event Action<Deal> GoJoin;                  // (battles, the invited) the inviter's room is up
        public static event Action<uint, bool> Outcome;           // the answer to Ask (a journaled deal)

        /// <summary>Asks another player (by slot) for a deal. False when not sent.</summary>
        public static bool Invite(Kind kind, byte other, Mode mode = Mode.None)
        {
            if (!attached || Current != null) return false;
            // (set first: the host's own invite is answered inside ToHost - RAsked / RCancel arrive before it returns)
            if (!ModeOk(kind, (byte)mode)) return false;
            // (the Key Stone and the Z-Power Ring go with a battle invite / yes, and the host passes them to the other player: both battle
            // servers decide a Mega or Z request by the same two answers, Mega.MegaBattle.TrainerMay)
            byte gear = kind == Kind.Battle ? Gear() : (byte)0;
            var d = new Deal { Id = 0, Kind = kind, Other = other, Inviter = true, Mode = mode, At = Time.realtimeSinceStartup,
                MyKeyStone = (gear & 1) != 0, MyZRing = (gear & 2) != 0 };
            Current = d;
            if (!ToHost(new MpWriter(5).U8(TInvite).U8((byte)kind).U8(other).U8((byte)mode).U8(gear))) { if (Current == d) Current = null; return false; }
            if (Current != d) return false;                                          // (refused at once by this host)
            Log("invited #" + other + " to " + KindText(kind));
            return true;
        }

        /// <summary>A battle's gear byte: bit 0 the Mega table's Key Stone in this player's bag, bit 1 its Z-Power Ring (protocol 8).</summary>
        static byte Gear() => (byte)((global::Mega.MegaTable.PlayerHasKeyStone() ? 1 : 0) | (global::Mega.MegaTable.PlayerHasZRing() ? 2 : 0));

        /// <summary>Answers an invite.</summary>
        public static void Answer(Invitation inv, bool yes)
        {
            invites.Remove(inv);
            if (!attached) return;
            if (yes && Current != null) yes = false;              // (already in a deal: a yes would be refused)
            byte gear = yes && inv.Kind == Kind.Battle ? Gear() : (byte)0;
            if (yes) Current = new Deal { Id = inv.Id, Kind = inv.Kind, Other = inv.From, Inviter = false, Mode = inv.Mode, At = Time.realtimeSinceStartup,
                MyKeyStone = (gear & 1) != 0, MyZRing = (gear & 2) != 0 };
            ToHost(new MpWriter(8).U8(TAnswer).U32(inv.Id).U8(yes ? 1 : 0).U8(gear));
            Log((yes ? "accepted" : "declined") + " deal " + inv.Id);
        }

        /// <summary>Leaves the current deal (an invite not answered yet, or a deal in progress before both confirmed).</summary>
        public static void Cancel()
        {
            var c = Current;
            if (c == null) return;
            Current = null;
            if (attached) ToHost(new MpWriter(8).U8(TCancel).U32(c.Id).U8(0));
            Log("left deal " + c.Id);
        }

        public static bool Offer(uint trainerId, byte[] core)
        {
            var c = Current;
            if (c == null || !c.Started || core == null || core.Length != CoreBytes) return false;
            return ToHost(new MpWriter(MaxFrame).U8(TOffer).U32(c.Id).U16(c.Round).U32(trainerId).Bytes16(core));
        }

        public static void Reselect()
        {
            var c = Current;
            if (c == null || !c.Started) return;
            c.Round++;
            ToHost(new MpWriter(8).U8(TReselect).U32(c.Id));
        }

        /// <summary>(trades) This game does not have all of the other's offer: the other is told; Reselect follows.</summary>
        public static void Lacks(MpLack what)
        {
            var c = Current;
            if (c == null || !c.Started || what == MpLack.None) return;
            ToHost(new MpWriter(16).U8(TLacks).U32(c.Id).U16(c.Round).U8((byte)what));
        }

        /// <summary>(trades) This game's sums for both offers, for the line about different values.</summary>
        public static void Sums(uint pair, in MpPokeSums mine, in MpPokeSums theirs)
        {
            var c = Current;
            if (c == null || !c.Started) return;
            var w = new MpWriter(64).U8(TSums).U32(c.Id).U16(c.Round).U32(pair);
            mine.Write(w); theirs.Write(w);
            ToHost(w);
        }

        public static void Agree(byte[] mineHash, byte[] theirsHash)
        {
            var c = Current;
            if (c == null || !c.Started || mineHash?.Length != HashBytes || theirsHash?.Length != HashBytes) return;
            ToHost(new MpWriter(80).U8(TAgree).U32(c.Id).Raw(mineHash).Raw(theirsHash));
        }

        /// <summary>(battles, the inviter) This player's private room is up: the host tells the other to join it.</summary>
        public static void Ready() { var c = Current; if (c != null && c.Started && c.Inviter && c.Kind == Kind.Battle) ToHost(new MpWriter(8).U8(TReady).U32(c.Id)); }

        public static void Confirm() { var c = Current; if (c != null && c.Started) ToHost(new MpWriter(8).U8(TConfirm).U32(c.Id)); }

        /// <summary>The deal is over on this side (applied and saved, or ended).</summary>
        public static void Done()
        {
            var c = Current;
            Current = null;
            if (c != null && attached) ToHost(new MpWriter(8).U8(TDone).U32(c.Id));
        }

        /// <summary>Asks the host whether a journaled deal was committed (Outcome answers).</summary>
        public static bool Ask(uint id) => attached && id != 0 && ToHost(new MpWriter(8).U8(TAsk).U32(id));

        public static byte[] Hash(byte[] core) { using (var h = SHA256.Create()) return h.ComputeHash(core); }

        static bool ToHost(MpWriter w)
        {
            var bytes = w.ToArray();
            if (hosting) { HostReceive(NetworkManager.ServerClientId, bytes); return true; }
            if (nm == null || !nm.IsConnectedClient) return false;
            try
            {
                using (var fw = new FastBufferWriter(bytes.Length, Allocator.Temp))
                {
                    fw.WriteBytesSafe(bytes);
                    nm.CustomMessagingManager.SendNamedMessage(Msg, NetworkManager.ServerClientId, fw, NetworkDelivery.ReliableSequenced);
                }
                return true;
            }
            catch (Exception e) { Log("send: " + e.GetType().Name); return false; }
        }

        /// <summary>Every frame (FieldManager): an invite to this player that the host no longer holds is dropped after a while
        /// (the host's RCancel normally says so first).</summary>
        public static void Tick()
        {
            if (hosting) HostTick();
            float now = Time.realtimeSinceStartup;
            for (int i = invites.Count - 1; i >= 0; i--)
                if (now - invites[i].At > AnswerWait + 5f) { var inv = invites[i]; invites.RemoveAt(i); InviteGone?.Invoke(inv); }
        }

        // ------------------------------------------------------------------ players (from the host only)

        internal static void PlayerReceive(byte[] d)      // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t) || !r.U32(out var id)) return;
            var c = Current;
            switch (t)
            {
                case RInvite:
                {
                    if (!r.U8(out var kind) || !r.U8(out var from) || !r.U8(out var mode) || !r.End() || id == 0 || !Enum.IsDefined(typeof(Kind), kind) || !ModeOk((Kind)kind, mode)) return;
                    if (MpWorld.NameOf(from) == null || invites.Count >= 4) return;
                    foreach (var x in invites) if (x.Id == id) return;
                    var inv = new Invitation { Id = id, Kind = (Kind)kind, Mode = (Mode)mode, From = from, At = Time.realtimeSinceStartup };
                    invites.Add(inv);
                    Log("#" + from + " invites to " + KindText(inv.Kind) + " (deal " + id + ")");
                    Invited?.Invoke(inv);
                    break;
                }
                case RAsked:
                {
                    if (!r.End() || c == null || !c.Inviter || c.Started || c.Id != 0 || id == 0) return;
                    c.Id = id;
                    break;
                }
                case RStart:
                {
                    if (!r.U8(out var kind) || !r.U8(out var other) || !r.U8(out var mode) || !r.Bytes8(CodeLength, out var codeBytes) || !r.U8(out var otherKey) || otherKey > 3 || !r.End()) return;
                    if (c == null || c.Other != other || (byte)c.Kind != kind || (byte)c.Mode != mode || c.Started) return;
                    string code = System.Text.Encoding.ASCII.GetString(codeBytes);
                    if (c.Kind == Kind.Battle ? !CodeOk(code) : codeBytes.Length != 0) return;
                    c.Code = c.Kind == Kind.Battle ? code : null;
                    if (c.Inviter && c.Id == 0) c.Id = id;
                    if (c.Id != id) return;
                    c.OtherKeyStone = c.Kind == Kind.Battle && (otherKey & 1) != 0;
                    c.OtherZRing = c.Kind == Kind.Battle && (otherKey & 2) != 0;
                    c.Started = true; c.At = Time.realtimeSinceStartup;
                    Log("deal " + id + " started with #" + other);
                    if (c.Kind == Kind.Team) Current = null;               // (that was all of it: MpTeam has the rest)
                    Started?.Invoke(c);
                    break;
                }
                case RCancel:
                {
                    if (!r.U8(out var reason) || !r.End()) return;
                    for (int i = invites.Count - 1; i >= 0; i--)
                        if (invites[i].Id == id) { var inv = invites[i]; invites.RemoveAt(i); InviteGone?.Invoke(inv); }
                    // (an invite the host refused at once is not numbered: its RCancel carries 0)
                    if (c != null && (id != 0 ? c.Id == id : c.Inviter && !c.Started && c.Id == 0))
                    {
                        Current = null;
                        var why = Enum.IsDefined(typeof(Reason), reason) ? (Reason)reason : Reason.Cancelled;
                        Log("deal " + id + " cancelled: " + why);
                        Cancelled?.Invoke(c, why);
                    }
                    break;
                }
                case ROffer:
                {
                    if (!r.U16(out var round) || !r.U32(out var trainer) || !r.Bytes16(CoreBytes, out var core) || !r.End() || core.Length != CoreBytes) return;
                    if (c == null || !c.Started || c.Id != id || round != c.Round) return;     // (stale: sent before a "choose again")
                    Offered?.Invoke(c, trainer, core);
                    break;
                }
                case RGo:
                    if (r.End() && c != null && c.Started && c.Id == id && c.Kind == Kind.Battle && !c.Inviter && !c.Go) { c.Go = true; GoJoin?.Invoke(c); }
                    break;
                case RLacks:
                    if (r.U16(out var lr) && r.U8(out var lack) && r.End() && lack is > 0 and <= (byte)MpLack.Ball && c != null && c.Started && c.Id == id && c.Kind == Kind.Trade && lr == c.Round)
                        OfferLacks?.Invoke(c, (MpLack)lack);
                    break;
                case RSums:
                {
                    if (!r.U16(out var sr) || !r.U32(out var pair) || !MpPokeSums.Read(r, out var theirOwn) || !MpPokeSums.Read(r, out var mineThere) || !r.End()) return;
                    if (c != null && c.Started && c.Id == id && c.Kind == Kind.Trade && sr == c.Round) SumsReceived?.Invoke(c, pair, mineThere, theirOwn);
                    break;
                }
                case RReselect: if (r.End() && c != null && c.Started && c.Id == id) { c.Round++; Reselected?.Invoke(c); } break;
                case RAgreed: if (r.End() && c != null && c.Started && c.Id == id) Agreed?.Invoke(c); break;
                case RCommit: if (r.End() && c != null && c.Started && c.Id == id) { Log("deal " + id + " committed"); Committed?.Invoke(c); } break;
                case ROutcome:
                {
                    if (!r.U8(out var yes) || !r.End()) return;
                    Outcome?.Invoke(id, yes == 1);
                    break;
                }
            }
        }

        // ------------------------------------------------------------------ host

        enum Phase { Invited, Open, Committed, Playing }      // (Playing: a battle under way in its room - no timeouts; the room
                                                              //  and the battle's own checks handle a player going)

        sealed class HostDeal
        {
            public uint Id;
            public Kind Kind;
            public ulong A, B;                       // inviter, invited
            public Phase Phase;
            public float Created, Last, StepAt;
            public byte[] OfferA, OfferB, HashA, HashB;
            public uint TrainerA, TrainerB;
            public bool AgreedA, AgreedB, ConfirmedA, ConfirmedB;
            public int Offers;
            public ushort Round;
            public byte Mode;
            public byte KeyA, KeyB;                  // (battles) each player's gear byte (bit 0 Key Stone, bit 1 Z-Power Ring) as it said (TInvite / TAnswer), passed to the other
            public string Code;
            public bool Has(ulong c) => c == A || c == B;
            public ulong Other(ulong c) => c == A ? B : A;
        }

        sealed class Rate { public float LastInvite = -100f, WindowStart, AskWindow; public int Invites, Asks, Strikes; }

        static readonly Dictionary<uint, HostDeal> deals = new Dictionary<uint, HostDeal>();
        static readonly Dictionary<uint, (string a, string b)> committed = new Dictionary<uint, (string, string)>();
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();
        const int MaxCommittedKept = 512;

        static Rate RateOf(ulong c) { if (!rates.TryGetValue(c, out var r)) rates[c] = r = new Rate(); return r; }

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own frame refused: " + why); return; }
            var r = RateOf(client);
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 5 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes >= StrikesToDrop)
            {
                Log("member " + client + " dropped: too many refused deal frames");
                try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
            }
        }

        static HostDeal DealOf(ulong client)
        {
            foreach (var d in deals.Values) if (d.Has(client)) return d;
            return null;
        }

        static string NewCode()
        {
            var c = new char[CodeLength];
            var b = new byte[1];
            using (var rng = RandomNumberGenerator.Create())
                for (int i = 0; i < CodeLength;)
                {
                    rng.GetBytes(b);
                    if (b[0] >= 250) continue;                                    // (no modulo bias)
                    c[i++] = (char)('0' + b[0] % 10);
                }
            return new string(c);
        }

        static uint NewId()
        {
            var b = new byte[4];
            using (var rng = RandomNumberGenerator.Create())
                for (int i = 0; i < 8; i++)
                {
                    rng.GetBytes(b);
                    uint id = BitConverter.ToUInt32(b, 0);
                    if (id != 0 && !deals.ContainsKey(id) && !committed.ContainsKey(id)) return id;
                }
            return 0;
        }

        static void CancelDeal(HostDeal d, Reason toA, Reason toB, string why)
        {
            deals.Remove(d.Id);
            Log("deal " + d.Id + " cancelled: " + why);
            Send(d.A, new MpWriter(8).U8(RCancel).U32(d.Id).U8((byte)toA));
            Send(d.B, new MpWriter(8).U8(RCancel).U32(d.Id).U8((byte)toB));
        }

        static void HostTick()
        {
            if (deals.Count == 0) return;
            float now = Time.realtimeSinceStartup;
            List<HostDeal> late = null;
            foreach (var d in deals.Values)
            {
                if (d.Phase == Phase.Committed || d.Phase == Phase.Playing) continue;
                bool over = d.Phase == Phase.Invited ? now - d.Created > AnswerWait
                    : now - d.Last > IdleWait || (d.StepAt > 0f && now - d.StepAt > StepWait);
                if (over) (late ?? (late = new List<HostDeal>())).Add(d);
            }
            if (late != null) foreach (var d in late) CancelDeal(d, Reason.Timeout, Reason.Timeout, "timed out");
            // (committed deals are forgotten once both said Done - or when the session ends)
        }

        static string IdentityOf(ulong client)
        {
            var s = MpSession.Current;
            return s?.MemberIdentity(client);
        }

        static void HostReceive(ulong client, byte[] d)
        {
            var s = MpSession.Current;
            if (s == null || s.MemberName(client) == null) { Strike(client, "not a member yet"); return; }
            var r = new MpReader(d);
            if (!r.U8(out var t)) { Strike(client, "empty"); return; }
            float now = Time.realtimeSinceStartup;
            switch (t)
            {
                case TInvite:
                {
                    if (!r.U8(out var kind) || !r.U8(out var toSlot) || !r.U8(out var mode) || !r.U8(out var keyA) || keyA > 3 || !r.End() || !Enum.IsDefined(typeof(Kind), kind) || !ModeOk((Kind)kind, mode))
                    { Strike(client, "bad invite"); return; }
                    var rt = RateOf(client);
                    if (now - rt.WindowStart >= InviteWindow) { rt.WindowStart = now; rt.Invites = 0; }
                    if (now - rt.LastInvite < MinInviteGap || rt.Invites >= InviteBurst)
                    { Strike(client, "invites too fast"); Send(client, new MpWriter(8).U8(RCancel).U32(0).U8((byte)Reason.Refused)); return; }
                    rt.LastInvite = now; rt.Invites++;
                    ulong to = ulong.MaxValue;
                    foreach (var m in s.Members) if (MpSession.SlotOf(m) == toSlot) { to = m.ClientId; break; }
                    Reason no = 0;
                    if (to == ulong.MaxValue || to == client) no = Reason.Gone;
                    else if (!Supported((Kind)kind)) no = Reason.Unsupported;
                    else if (DealOf(client) != null || DealOf(to) != null) no = Reason.Busy;
                    else if ((Kind)kind == Kind.Team) { if (!MpTeam.HostMayTeam(client, to)) no = Reason.Teamed; }      // (from anywhere)
                    else if (!MpWorld.HostNear(client, to, Reach)) no = Reason.Far;
                    if (no != 0) { Log("invite from #" + Slot(client) + " refused: " + no); Send(client, new MpWriter(8).U8(RCancel).U32(0).U8((byte)no)); return; }
                    uint id = NewId();
                    if (id == 0) { Send(client, new MpWriter(8).U8(RCancel).U32(0).U8((byte)Reason.Busy)); return; }
                    deals[id] = new HostDeal { Id = id, Kind = (Kind)kind, A = client, B = to, Phase = Phase.Invited, Created = now, Last = now, Mode = mode, KeyA = keyA,
                        Code = (Kind)kind == Kind.Battle ? NewCode() : "" };
                    Log("deal " + id + ": #" + Slot(client) + " invites #" + Slot(to) + " to " + KindText((Kind)kind));
                    Send(client, new MpWriter(8).U8(RAsked).U32(id));
                    Send(to, new MpWriter(8).U8(RInvite).U32(id).U8(kind).U8(Slot(client)).U8(mode));
                    break;
                }
                case TAnswer:
                {
                    if (!r.U32(out var id) || !r.U8(out var yes) || !r.U8(out var keyB) || !r.End() || yes > 1 || keyB > 3) { Strike(client, "bad answer"); return; }
                    if (!deals.TryGetValue(id, out var dl) || dl.B != client || dl.Phase != Phase.Invited) return;   // (late: it timed out)
                    if (yes == 0) { CancelDeal(dl, Reason.Declined, Reason.Cancelled, "declined"); return; }
                    if (DealOf(client) != dl) { CancelDeal(dl, Reason.Busy, Reason.Cancelled, "busy"); return; }
                    if (dl.Kind == Kind.Team && !MpTeam.HostMayTeam(dl.A, dl.B)) { CancelDeal(dl, Reason.Teamed, Reason.Teamed, "in a team already"); return; }
                    dl.Phase = Phase.Open; dl.Last = now; dl.StepAt = 0f; dl.KeyB = keyB;
                    Log("deal " + id + " open");
                    // (a battle's room code goes to the two players only; nobody else can find or join that room)
                    var code = System.Text.Encoding.ASCII.GetBytes(dl.Code ?? "");
                    // (each gets the OTHER player's Key Stone and Z-Power Ring, as that player said it - from that player's own connection)
                    Send(dl.A, new MpWriter(25).U8(RStart).U32(id).U8((byte)dl.Kind).U8(Slot(dl.B)).U8(dl.Mode).Bytes8(code).U8(dl.KeyB));
                    Send(dl.B, new MpWriter(25).U8(RStart).U32(id).U8((byte)dl.Kind).U8(Slot(dl.A)).U8(dl.Mode).Bytes8(code).U8(dl.KeyA));
                    if (dl.Kind == Kind.Team) { deals.Remove(id); MpTeam.HostForm(dl.A, dl.B); }
                    break;
                }
                case TCancel:
                {
                    if (!r.U32(out var id) || !r.U8(out _) || !r.End()) { Strike(client, "bad cancel"); return; }
                    var dl = id != 0 && deals.TryGetValue(id, out var x) ? x : DealOf(client);          // (an inviter cancels before it knows the id)
                    if (dl == null || !dl.Has(client) || dl.Phase == Phase.Committed) return;
                    if (dl.Phase == Phase.Playing)
                    {
                        // (a battle left on one side: the other is told; the room drop ends its battle by the game's own rules)
                        if (client == dl.A) dl.ConfirmedA = false; else dl.ConfirmedB = false;
                        if (!dl.ConfirmedA && !dl.ConfirmedB) deals.Remove(dl.Id);
                        Send(dl.Other(client), new MpWriter(8).U8(RCancel).U32(dl.Id).U8((byte)Reason.Cancelled));
                        return;
                    }
                    deals.Remove(dl.Id);
                    Log("deal " + dl.Id + " cancelled by #" + Slot(client));
                    Send(dl.Other(client), new MpWriter(8).U8(RCancel).U32(dl.Id).U8((byte)Reason.Cancelled));
                    break;
                }
                case TOffer:
                {
                    if (!r.U32(out var id) || !r.U16(out var round) || !r.U32(out var trainer) || !r.Bytes16(CoreBytes, out var core) || !r.End() || core.Length != CoreBytes)
                    { Strike(client, "bad offer"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open || dl.Kind != Kind.Trade) return;
                    if (round != dl.Round) return;                                   // (sent before a "choose again" reached it: stale)
                    if (dl.ConfirmedA || dl.ConfirmedB) return;                      // (past the last OK: the pair is fixed)
                    bool a = client == dl.A;
                    // (a new offer replaces the sender's last one - "choose again" crosses offers in flight; bounded per deal)
                    if (++dl.Offers > MaxOffers) { Strike(client, "too many offers"); CancelDeal(dl, Reason.Cancelled, Reason.Cancelled, "too many offers"); return; }
                    // (sound data of a Pokemon this host's game lacks is no fault and may be fine for the other player, who answers for their game)
                    if (!MpPeerData.Traded(core, out var why, out _, out _))
                    {
                        Strike(client, "an offer refused (" + why + ")");
                        CancelDeal(dl, a ? Reason.Cancelled : Reason.Invalid, a ? Reason.Invalid : Reason.Cancelled, "invalid offer");
                        return;
                    }
                    if (a) { dl.OfferA = core; dl.HashA = Hash(core); dl.TrainerA = trainer; } else { dl.OfferB = core; dl.HashB = Hash(core); dl.TrainerB = trainer; }
                    dl.AgreedA = dl.AgreedB = dl.ConfirmedA = dl.ConfirmedB = false;
                    dl.Last = now; dl.StepAt = 0f;
                    Send(dl.Other(client), new MpWriter(MaxFrame).U8(ROffer).U32(id).U16(dl.Round).U32(trainer).Bytes16(core));
                    break;
                }
                case TLacks:
                {
                    if (!r.U32(out var id) || !r.U16(out var round) || !r.U8(out var what) || !r.End() || what == 0 || what > (byte)MpLack.Ball) { Strike(client, "bad lacks"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open || dl.Kind != Kind.Trade || round != dl.Round) return;
                    if (++dl.Offers > MaxOffers) { Strike(client, "too many offers"); CancelDeal(dl, Reason.Cancelled, Reason.Cancelled, "too many offers"); return; }
                    dl.Last = now;
                    Send(dl.Other(client), new MpWriter(16).U8(RLacks).U32(id).U16(dl.Round).U8(what));
                    break;
                }
                case TSums:
                {
                    if (!r.U32(out var id) || !r.U16(out var round) || !r.U32(out var pair) || !MpPokeSums.Read(r, out var own) || !MpPokeSums.Read(r, out var other) || !r.End())
                    { Strike(client, "bad sums"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open || dl.Kind != Kind.Trade || round != dl.Round) return;
                    if (++dl.Offers > MaxOffers) { Strike(client, "too many offers"); CancelDeal(dl, Reason.Cancelled, Reason.Cancelled, "too many offers"); return; }
                    dl.Last = now;
                    var sw = new MpWriter(64).U8(RSums).U32(id).U16(dl.Round).U32(pair);
                    own.Write(sw); other.Write(sw);
                    Send(dl.Other(client), sw);
                    break;
                }
                case TReselect:
                {
                    if (!r.U32(out var id) || !r.End()) { Strike(client, "bad reselect"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open) return;
                    if (dl.ConfirmedA || dl.ConfirmedB) return;                     // (past the last OK: no going back)
                    dl.OfferA = dl.OfferB = dl.HashA = dl.HashB = null;
                    dl.AgreedA = dl.AgreedB = false;
                    dl.Round++;
                    dl.Last = now; dl.StepAt = 0f;
                    Send(dl.Other(client), new MpWriter(8).U8(RReselect).U32(id));
                    break;
                }
                case TAgree:
                {
                    if (!r.U32(out var id) || !r.Bytes(HashBytes, HashBytes, out var mine) || !r.Bytes(HashBytes, HashBytes, out var theirs) || !r.End())
                    { Strike(client, "bad agree"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open || dl.OfferA == null || dl.OfferB == null) return;
                    bool a = client == dl.A;
                    if (!MpProtocol.FixedTimeEquals(mine, a ? dl.HashA : dl.HashB) || !MpProtocol.FixedTimeEquals(theirs, a ? dl.HashB : dl.HashA)) return;   // (stale)
                    if (a) dl.AgreedA = true; else dl.AgreedB = true;
                    dl.Last = now; dl.StepAt = now;
                    if (dl.AgreedA && dl.AgreedB)
                    {
                        dl.StepAt = now;
                        Send(dl.A, new MpWriter(8).U8(RAgreed).U32(id));
                        Send(dl.B, new MpWriter(8).U8(RAgreed).U32(id));
                    }
                    break;
                }
                case TConfirm:
                {
                    if (!r.U32(out var id) || !r.End()) { Strike(client, "bad confirm"); return; }
                    if (!deals.TryGetValue(id, out var dl) || !dl.Has(client) || dl.Phase != Phase.Open || !dl.AgreedA || !dl.AgreedB) return;
                    if (client == dl.A) dl.ConfirmedA = true; else dl.ConfirmedB = true;
                    dl.Last = now; dl.StepAt = now;
                    if (!dl.ConfirmedA || !dl.ConfirmedB) return;
                    dl.Phase = Phase.Committed;
                    if (committed.Count >= MaxCommittedKept) committed.Clear();
                    committed[id] = (IdentityOf(dl.A), IdentityOf(dl.B));
                    Log("deal " + id + " committed");
                    Send(dl.A, new MpWriter(8).U8(RCommit).U32(id));
                    Send(dl.B, new MpWriter(8).U8(RCommit).U32(id));
                    break;
                }
                case TReady:
                {
                    if (!r.U32(out var id) || !r.End()) { Strike(client, "bad ready"); return; }
                    if (!deals.TryGetValue(id, out var dl) || dl.A != client || dl.Kind != Kind.Battle || dl.Phase != Phase.Open) return;
                    dl.Phase = Phase.Playing;
                    dl.ConfirmedA = dl.ConfirmedB = true;                         // (reused as "not done yet", as a committed trade)
                    Log("deal " + id + ": the battle room is up");
                    Send(dl.B, new MpWriter(8).U8(RGo).U32(id));
                    break;
                }
                case TDone:
                {
                    if (!r.U32(out var id) || !r.End()) { Strike(client, "bad done"); return; }
                    if (deals.TryGetValue(id, out var dl) && dl.Has(client) && (dl.Phase == Phase.Committed || dl.Phase == Phase.Playing))
                    {
                        if (client == dl.A) dl.ConfirmedA = false; else dl.ConfirmedB = false;    // (reused as "not done yet")
                        if (!dl.ConfirmedA && !dl.ConfirmedB) deals.Remove(id);
                    }
                    break;
                }
                case TAsk:
                {
                    if (!r.U32(out var id) || !r.End()) { Strike(client, "bad ask"); return; }
                    var rt = RateOf(client);
                    if (now - rt.AskWindow >= 60f) { rt.AskWindow = now; rt.Asks = 0; }
                    if (++rt.Asks > AsksPerMinute) { Strike(client, "asks too fast"); return; }
                    string me = IdentityOf(client);
                    bool yes = me != null && committed.TryGetValue(id, out var who) && (who.a == me || who.b == me);
                    Send(client, new MpWriter(8).U8(ROutcome).U32(id).U8(yes ? 1 : 0));
                    break;
                }
                default:
                    Strike(client, "unknown frame type " + t);
                    break;
            }
        }

        /// <summary>(MpSession, host) A member left: its deal (not yet committed) is cancelled for the other.</summary>
        internal static void ClientGone(ulong client)
        {
            if (!hosting) return;
            rates.Remove(client);
            var dl = DealOf(client);
            if (dl == null) return;
            if (dl.Phase == Phase.Committed || dl.Phase == Phase.Playing)
            {
                if (client == dl.A) dl.ConfirmedA = false; else dl.ConfirmedB = false;
                if (!dl.ConfirmedA && !dl.ConfirmedB) deals.Remove(dl.Id);
                return;
            }
            deals.Remove(dl.Id);
            Log("deal " + dl.Id + " cancelled: #" + Slot(client) + " left");
            Send(dl.Other(client), new MpWriter(8).U8(RCancel).U32(dl.Id).U8((byte)Reason.Gone));
        }

        static void Send(ulong client, MpWriter w)
        {
            var bytes = w.ToArray();
            if (client == NetworkManager.ServerClientId) { PlayerReceive(bytes); return; }      // (the host plays too)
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

        // ------------------------------------------------------------------ self-test hooks (MpSelfTest)

        internal static void TestHostReceive(ulong client, byte[] d) => HostReceive(client, d);
        internal static int HostDeals => deals.Count;
    }
}
#endif
