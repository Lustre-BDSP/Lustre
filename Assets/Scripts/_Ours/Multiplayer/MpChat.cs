#if !SWITCH
// Multiplayer stage 3: chat and the session feed - the network half (MpChatBox draws it).
//
// A line goes to the host (TLine), which cleans it again (MpText.Clean: length, control / format characters), rate-limits it
// (MinGap between lines, BurstLines per BurstWindow; more are dropped and struck, StrikesToDrop disconnects) and relays it with
// the sender's slot to everyone (RLine). Players clean it once more and drop lines of players they muted (session-local,
// by slot). Text is inert everywhere (docs/MULTIPLAYER_SECURITY.md rule 6: shown with rich text off); no chat contents in any
// log (rule 7) - a line is logged by sender and length only. The feed: session events (joined, left) are local; game events
// of other players (MpChat.Event kinds) travel the same way as a kind + a number, checked by the host and the player.
using System;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Udpr.Multiplayer
{
    public static class MpChat
    {
        const string Msg = "udpr.chat";
        const byte TLine = 1, TEvent = 2;
        const byte RLine = 11, REvent = 12;
        public const int MaxChars = 60;
        const int MaxBytes = 240;                      // (60 UTF-16 units are at most 180 UTF-8 bytes; the reader allows 240)
        const int MaxFrame = 2 + 1 + MaxBytes;
        const float MinGap = 1f;
        const int BurstLines = 5;
        const float BurstWindow = 10f;
        const int StrikesToDrop = 20;

        /// <summary>Feed events of other players (a kind + a number: the species for Caught / Evolved / Hatched).</summary>
        public enum EventKind : byte { Caught = 1, Evolved = 2, Hatched = 3 }

        public enum LineKind { Chat, Joined, Left, Event, Mine, Notice }

        public struct Line
        {
            public LineKind Kind;
            public byte From;                          // the sender's slot (Chat / Event)
            public string Name;                        // cleaned
            public string Text;                        // cleaned
            public float At;                           // realtimeSinceStartup
        }

        const int Keep = 50;
        static readonly List<Line> lines = new List<Line>();
        public static IReadOnlyList<Line> Lines => lines;
        public static event Action Added;
        static readonly HashSet<byte> muted = new HashSet<byte>();

        static NetworkManager nm;
        static bool hosting, attached;

        sealed class Rate { public float Last = -100f; public float WindowStart; public int InWindow, Strikes; }
        static readonly Dictionary<ulong, Rate> rates = new Dictionary<ulong, Rate>();

        static void Log(string s) { UnityEngine.Debug.Log("[MpChat] " + s); }
        static byte Slot(ulong client) => MpSession.SlotOfClient(client);

        // ------------------------------------------------------------------ mute (session-local)

        public static bool IsMuted(byte slot) => muted.Contains(slot);
        public static void SetMuted(byte slot, bool on)
        {
            if (on) muted.Add(slot); else muted.Remove(slot);
            Log((on ? "muted " : "unmuted ") + "#" + slot);
        }

        /// <summary>(MpSession) A player left: its mute goes with it, as its slot may be given to the next member.</summary>
        internal static void Forget(byte slot) { if (muted.Remove(slot)) Log("unmuted #" + slot + " (left)"); }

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

        internal static void Reset()
        {
            attached = false; hosting = false; nm = null;
            rates.Clear(); muted.Clear();
            mine.Last = -100f; mine.WindowStart = 0f; mine.InWindow = 0;
        }

        /// <summary>(MpChatBox) What was said after a session is over too.</summary>
        internal static void Clear() => lines.Clear();

        /// <summary>(MpSession) Clears the box too (the session ended).</summary>
        internal static void Ended()
        {
            Reset();
            lines.Clear();
            Added?.Invoke();
        }

        // ------------------------------------------------------------------ this player

        static readonly Rate mine = new Rate();

        /// <summary>Says a line (the chat box's keyboard). False when nothing was sent. The host's rate is kept here too, so a
        /// line it would drop is not shown as said ("force": PcTest's chatraw, to test the host's own limit).</summary>
        public static bool Say(string text, bool force = false)
        {
            if (!attached) return false;
            string clean = MpText.Clean(text, MaxChars);
            if (string.IsNullOrWhiteSpace(clean)) return false;
            // (the host's own line goes through the host's check like anyone's - its answer says whether the line was said; a joiner's
            // is counted here, the host counts it again)
            if (!force && !hosting && !AllowRate(mine)) { Add(new Line { Kind = LineKind.Notice, Text = PcPlatform.PcStartMenuWords.W("Slow down: one line a second, five every ten seconds.") }); return false; }
            var w = new MpWriter(MaxFrame).U8(TLine).Utf8(clean, MaxBytes);
            if (!ToHost(w))
            {
                if (hosting && !force) Add(new Line { Kind = LineKind.Notice, Text = PcPlatform.PcStartMenuWords.W("Slow down: one line a second, five every ten seconds.") });
                return false;
            }
            Add(new Line { Kind = LineKind.Mine, Name = MyName(), Text = clean });
            return true;
        }

        /// <summary>A game event of this player for the others' feed.</summary>
        public static void Tell(EventKind kind, int number)
        {
            if (!attached || number < 0 || number > 0xFFFF) return;
            ToHost(new MpWriter(8).U8(TEvent).U8((byte)kind).U16(number));
        }

        static string MyName()
        {
            var s = MpSession.Current;
            if (s == null) return "";
            foreach (var m in s.Members) if (s.IsMe(m)) return m.Name;
            return "";
        }

        static bool ToHost(MpWriter w)
        {
            var bytes = w.ToArray();
            if (hosting) return HostReceive(NetworkManager.ServerClientId, bytes);        // (accepted or not)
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

        // ------------------------------------------------------------------ session events (MpSession)

        internal static void Joined(string cleanedName) => Add(new Line { Kind = LineKind.Joined, Name = cleanedName });
        internal static void Left(string cleanedName) => Add(new Line { Kind = LineKind.Left, Name = cleanedName });
        /// <summary>A line for this player only (our own text, never another player's).</summary>
        internal static void Notice(string text) => Add(new Line { Kind = LineKind.Notice, Text = text });

        static void Add(Line l)
        {
            l.At = Time.realtimeSinceStartup;
            lines.Add(l);
            if (lines.Count > Keep) lines.RemoveAt(0);
            Added?.Invoke();
        }

        // ------------------------------------------------------------------ host

        static void Strike(ulong client, string why)
        {
            if (client == NetworkManager.ServerClientId) { Log("own line refused: " + why); return; }
            if (!rates.TryGetValue(client, out var r)) rates[client] = r = new Rate();
            r.Strikes++;
            if (r.Strikes == 1 || r.Strikes % 5 == 0) Log("member " + client + ": " + why + " (" + r.Strikes + ")");
            if (r.Strikes >= StrikesToDrop)
            {
                Log("member " + client + " dropped: too many refused chat frames");
                try { nm?.DisconnectClient(client, "refused"); } catch (Exception) { }
            }
        }

        /// <summary>The line rate: MinGap apart, at most BurstLines per BurstWindow.</summary>
        static bool Allow(ulong client)
        {
            if (!rates.TryGetValue(client, out var r)) rates[client] = r = new Rate { WindowStart = Time.realtimeSinceStartup };
            return AllowRate(r);
        }

        static bool AllowRate(Rate r)
        {
            float now = Time.realtimeSinceStartup;
            if (now - r.Last < MinGap && MpSession.Behind <= 0f) return false;
            if (now - r.WindowStart >= BurstWindow) { r.WindowStart = now; r.InWindow = 0; }
            if (r.InWindow >= BurstLines) return false;
            r.Last = now; r.InWindow++;
            return true;
        }

        /// <summary>True when the frame was accepted and passed on.</summary>
        static bool HostReceive(ulong client, byte[] d)
        {
            if (MpSession.Current == null || MpSession.Current.MemberName(client) == null) { Strike(client, "not a member yet"); return false; }
            var r = new MpReader(d);
            if (!r.U8(out var t)) { Strike(client, "empty"); return false; }
            switch (t)
            {
                case TLine:
                {
                    if (!r.Utf8(MaxBytes, out var text) || !r.End()) { Strike(client, "bad line"); return false; }
                    string clean = MpText.Clean(text, MaxChars);
                    if (string.IsNullOrWhiteSpace(clean)) return false;
                    if (!Allow(client)) { Strike(client, "lines too fast"); return false; }
                    Log("line from #" + Slot(client) + " (" + clean.Length + " chars)");
                    var w = new MpWriter(MaxFrame).U8(RLine).U8(Slot(client)).Utf8(clean, MaxBytes);
                    foreach (var c in Clients()) if (c != client) Send(c, w);
                    return true;
                }
                case TEvent:
                {
                    if (!r.U8(out var kind) || !r.U16(out var number) || !r.End() || !EventOk(kind, number)) { Strike(client, "bad event"); return false; }
                    if (!Allow(client)) return false;                           // (events share the line rate; quietly dropped)
                    var w = new MpWriter(8).U8(REvent).U8(Slot(client)).U8(kind).U16(number);
                    foreach (var c in Clients()) if (c != client) Send(c, w);
                    return true;
                }
                default:
                    Strike(client, "unknown frame type " + t);
                    return false;
            }
        }

        public static bool EventOk(byte kind, int number)
        {
            if (kind < (byte)EventKind.Caught || kind > (byte)EventKind.Hatched) return false;
            return number >= 1 && number <= AnySpecies;        // (one this player's import lacks shows its number)
        }

        const int AnySpecies = 4095;

        static IEnumerable<ulong> Clients()
        {
            if (nm == null) yield break;
            foreach (var c in nm.ConnectedClientsIds) yield return c;
        }

        static void Send(ulong client, MpWriter w)
        {
            var bytes = w.ToArray();
            if (client == NetworkManager.ServerClientId) { PlayerReceive(bytes); return; }      // (the host plays too)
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

        // ------------------------------------------------------------------ players (from the host only)

        internal static void PlayerReceive(byte[] d)      // (internal: MpSelfTest feeds it junk)
        {
            var r = new MpReader(d);
            if (!r.U8(out var t) || !r.U8(out var from)) return;
            string name = MpWorld.NameOf(from);
            switch (t)
            {
                case RLine:
                {
                    if (!r.Utf8(MaxBytes, out var text) || !r.End()) return;
                    if (name == null || muted.Contains(from)) return;
                    string clean = MpText.Clean(text, MaxChars);
                    if (string.IsNullOrWhiteSpace(clean)) return;
                    Add(new Line { Kind = LineKind.Chat, From = from, Name = name, Text = clean });
                    break;
                }
                case REvent:
                {
                    if (!r.U8(out var kind) || !r.U16(out var number) || !r.End() || !EventOk(kind, number)) return;
                    if (name == null || muted.Contains(from)) return;
                    Add(new Line { Kind = LineKind.Event, From = from, Name = name, Text = EventText((EventKind)kind, name, number) });
                    break;
                }
            }
        }

        internal static string EventText(EventKind kind, string name, int species)
        {
            string mon = SpeciesName(species);
            switch (kind)
            {
                case EventKind.Caught: return PcPlatform.PcStartMenuWords.W("{0} caught {1}!", name, mon);
                case EventKind.Evolved: return PcPlatform.PcStartMenuWords.W("{0}'s Pokémon evolved into {1}!", name, mon);
                case EventKind.Hatched: return PcPlatform.PcStartMenuWords.W("{0} hatched {1} from an Egg!", name, mon);
                default: return "";
            }
        }

        static string SpeciesName(int species)
        {
            try
            {
                var s = global::Pml.Personal.PersonalSystem.GetMonsName((global::Pml.MonsNo)species);
                if (!string.IsNullOrEmpty(s)) return MpText.Clean(s, 24);
            }
            catch (Exception) { }
            return "#" + species;
        }
    }
}
#endif
