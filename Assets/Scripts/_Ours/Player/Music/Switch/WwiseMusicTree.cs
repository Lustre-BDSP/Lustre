// Music of the Switch games: from a bank's nodes to pieces of music. Owned code; nothing of UnityEngine.
//
// A piece is what one playlist (or a segment or sound played by itself) sounds like. All playlists an event can lead to are taken, whatever the states; a playlist that only repeats
// what a longer one has (the same tune without its intro, the same tune in another place) goes into that one. Where a segment holds several versions of itself - tracks that switch
// with a state (day and night, outdoors and indoors), or layers of which each state mutes the others - the version of the states that lead here is taken, else the first; the other
// switched versions become pieces of their own when they bring sound that is not in the first.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcMusic
{
    /// <summary>A stretch of a sound on a segment. Times in ms.</summary>
    internal sealed class ScoreClip
    {
        internal uint Media;
        internal double Start, From, Length;
        /// <summary>How long the sound is: a clip longer than its sound repeats it.</summary>
        internal double Whole;
        internal float Volume;                              // dB
        internal List<(int kind, (float time, float value, int curve)[] points)> Curves;
    }

    internal sealed class ScorePart
    {
        internal double Entry, Exit;
        internal readonly List<ScoreClip> Clips = new List<ScoreClip>();
    }

    internal sealed class Piece
    {
        internal uint Node;
        /// <summary>Which of the node's versions (0 the normal one).</summary>
        internal int Version;
        internal readonly List<ScorePart> Parts = new List<ScorePart>();
        /// <summary>The parts in the order they are played; after the last it goes on at LoopFrom (-1: it ends).</summary>
        internal readonly List<int> Order = new List<int>();
        internal int LoopFrom = -1;
        internal double Speed = 1;
        /// <summary>The names' numbers: events that play it itself; events, states and values on the ways to it. The merged ones' come after its own.</summary>
        internal readonly List<HashSet<uint>> Ways = new List<HashSet<uint>>();
        internal readonly HashSet<uint> Direct = new HashSet<uint>();
        internal bool Reached;

        /// <summary>ms of one time through; at an end what rings on counts too.</summary>
        internal double Length
        {
            get
            {
                double t = 0, end = 0;
                foreach (int i in Order)
                {
                    foreach (var c in Parts[i].Clips) end = Math.Max(end, t + c.Start + c.Length - Parts[i].Entry);
                    t += Parts[i].Exit - Parts[i].Entry;
                }
                return (LoopFrom < 0 ? Math.Max(t, end) : t) / Speed;
            }
        }
    }

    internal sealed class WwiseMusicTree
    {
        const int LongestOrder = 4096, Deepest = 64, MostWays = 4000;
        const int MostWaySteps = 1_000_000, MostPlaySteps = 100_000;    // through all switches, and through one playlist (the games: 4827 and 36)
        const float Muted = -60f;
        readonly Dictionary<uint, WwiseNode> nodes;
        /// <summary>Who sets this value of this group, and who plays this node.</summary>
        readonly Dictionary<(uint, uint), List<uint>> setBy = new Dictionary<(uint, uint), List<uint>>();
        readonly Dictionary<uint, List<WwiseNode>> playedBy = new Dictionary<uint, List<WwiseNode>>();
        readonly Dictionary<uint, List<(HashSet<uint> names, Dictionary<uint, uint> states)>> ways = new Dictionary<uint, List<(HashSet<uint>, Dictionary<uint, uint>)>>();

        /// <summary>What the events that play the node being gone through set.</summary>
        readonly HashSet<(uint, uint)> playersSet = new HashSet<(uint, uint)>();
        /// <summary>The switches the way being gone leads through, and how many of their outcomes were looked at in all.</summary>
        readonly HashSet<uint> under = new HashSet<uint>();
        int waySteps;

        internal WwiseMusicTree(Dictionary<uint, WwiseNode> nodes) { this.nodes = nodes; }

        /// <summary>All pieces, those of the same sound put together, the silent ones left out. In the order of their nodes' numbers.</summary>
        internal List<Piece> Pieces()
        {
            foreach (var n in nodes.Values)
            {
                if (n.Type != WwiseMusicBank.EventType) continue;
                foreach (uint a in n.Children)
                {
                    if (!nodes.TryGetValue(a, out var action) || action.Type != WwiseMusicBank.ActionType) continue;
                    if (action.Action >> 8 is 0x12 or 0x19) Put(setBy, (action.Group, action.Value), n.Id);
                    else if (action.Action >> 8 == 0x04) Put(playedBy, action.Target, n);
                }
            }
            var targets = new List<uint>(playedBy.Keys);
            targets.Sort();
            foreach (uint t in targets)
            {
                playersSet.Clear();
                foreach (var e in playedBy[t]) foreach (var (group, value) in Settings(e)) playersSet.Add((group, value));
                foreach (var e in playedBy[t]) Way(t, new HashSet<uint> { e.Id }, Settings(e), 0);
            }

            var all = new List<Piece>();
            var ids = new List<uint>(nodes.Keys);
            ids.Sort();
            foreach (uint id in ids)
            {
                var n = nodes[id];
                bool played = ways.ContainsKey(id);
                if (n.Type is not (WwiseMusicBank.PlaylistType or WwiseMusicBank.SegmentType or WwiseMusicBank.SoundType) || !played && n.Type != WwiseMusicBank.PlaylistType) continue;
                Versions(n, all);
            }
            return Merge(all);
        }

        static void Put<K, V>(Dictionary<K, List<V>> d, K key, V value)
        {
            if (!d.TryGetValue(key, out var l)) d.Add(key, l = new List<V>());
            if (!l.Contains(value)) l.Add(value);
        }

        Dictionary<uint, uint> Settings(WwiseNode e)
        {
            var s = new Dictionary<uint, uint>();
            foreach (uint a in e.Children)
                if (nodes.TryGetValue(a, out var action) && action.Type == WwiseMusicBank.ActionType && action.Action >> 8 is 0x12 or 0x19) s[action.Group] = action.Value;
            return s;
        }

        // Every way down from a node that an event plays.
        void Way(uint id, HashSet<uint> names, Dictionary<uint, uint> states, int depth)
        {
            if (depth > Deepest || !nodes.TryGetValue(id, out var n)) return;
            if (n.Type != WwiseMusicBank.SwitchType)
            {
                if (!ways.TryGetValue(id, out var l)) ways.Add(id, l = new List<(HashSet<uint>, Dictionary<uint, uint>)>());
                if (l.Count < MostWays) l.Add((names, states));
                return;
            }
            under.Add(id);
            foreach (var (values, child) in n.Outcomes)
            {
                if (++waySteps > MostWaySteps) throw new InvalidDataException("The sound bank is damaged (a music switch).");
                if (child == 0 || under.Contains(child)) continue;      // (a ring leads nowhere new)
                var more = new HashSet<uint>(names);
                var set = new Dictionary<uint, uint>(states);
                bool other = false;
                for (int i = 0; i < values.Length; i++)
                {
                    if (values[i] == 0) continue;
                    // (what the event itself sets decides, when others that play the same node set another value: "Route 1" is not the music of "Route 3". But a battle that sets
                    // "beginning" also has what comes after it.)
                    if (states.TryGetValue(n.Groups[i], out uint own) && own != values[i] && Leads(n, i, own) && (values[i] == 0 || playersSet.Contains((n.Groups[i], values[i])))) other = true;
                    set[n.Groups[i]] = values[i];
                    more.Add(values[i]);
                    if (setBy.TryGetValue((n.Groups[i], values[i]), out var by)) foreach (uint e in by) more.Add(e);
                }
                if (!other) Way(child, more, set, depth + 1);
            }
            under.Remove(id);
        }

        static bool Leads(WwiseNode n, int group, uint value)
        {
            foreach (var (values, child) in n.Outcomes) if (values[group] == value && child != 0) return true;
            return false;
        }

        // ------------------------------------------------ one node: its piece, and the pieces of its other versions

        void Versions(WwiseNode n, List<Piece> all)
        {
            var order = new List<uint>();
            int loop = -1;
            if (n.Type == WwiseMusicBank.PlaylistType) loop = new Player(n).Unroll(order); else order.Add(n.Id);
            if (order.Count == 0) return;
            ways.TryGetValue(n.Id, out var here);
            var states = here != null ? Plainest(here) : new Dictionary<uint, uint>();

            // the groups its tracks switch with, and their values
            var groups = new List<(uint group, List<uint> values)>();
            foreach (uint s in new HashSet<uint>(order))
                if (nodes.TryGetValue(s, out var segment) && segment.Type == WwiseMusicBank.SegmentType)
                    foreach (uint t in segment.Children)
                        if (nodes.TryGetValue(t, out var track) && track.SwitchValues != null)
                        {
                            int i = groups.FindIndex(g => g.group == track.SwitchGroup);
                            if (i < 0) { i = groups.Count; groups.Add((track.SwitchGroup, new List<uint>())); }
                            foreach (uint v in track.SwitchValues) if (!groups[i].values.Contains(v)) groups[i].values.Add(v);
                        }
            var chosen = new Dictionary<uint, uint>(states);
            foreach (var (group, values) in groups) if (!chosen.TryGetValue(group, out uint v) || !values.Contains(v)) chosen[group] = Usual(order, group, values);

            var plain = Build(n, order, loop, chosen);
            plain.Reached = here != null;
            if (here != null)
                foreach (var (names, _) in here) plain.Ways.Add(names);
            if (playedBy.TryGetValue(n.Id, out var by)) foreach (var e in by) plain.Direct.Add(e.Id);
            all.Add(plain);
            int version = 0;
            foreach (var (group, values) in groups)
                foreach (uint v in values)
                {
                    if (v == chosen[group]) continue;
                    var other = Build(n, order, loop, new Dictionary<uint, uint>(chosen) { [group] = v });
                    other.Version = ++version;
                    other.Reached = plain.Reached;
                    var names = new HashSet<uint> { v };
                    if (setBy.TryGetValue((group, v), out var set)) foreach (uint e in set) names.Add(e);
                    foreach (var w in plain.Ways) { var both = new HashSet<uint>(w); both.UnionWith(names); other.Ways.Add(both); }
                    if (other.Ways.Count == 0) other.Ways.Add(names);
                    other.Direct.UnionWith(plain.Direct);
                    all.Add(other);
                }
        }

        static readonly uint[] Preferred = Array.ConvertAll(new[] { "normal", "main", "off", "vs_off", "day", "out" }, WwiseMusicBank.Hash);

        // Of all ways here the one with the most ordinary states: "normal" ones first, then the fewest conditions.
        static Dictionary<uint, uint> Plainest(List<(HashSet<uint> names, Dictionary<uint, uint> states)> list)
        {
            Dictionary<uint, uint> best = null;
            int score = int.MinValue;
            foreach (var (_, states) in list)
            {
                int s = -states.Count;
                foreach (uint v in states.Values) if (v == Preferred[0]) s += 100;
                if (s > score) { score = s; best = states; }
            }
            return best;
        }

        uint Usual(List<uint> order, uint group, List<uint> values)
        {
            foreach (uint p in Preferred) if (values.Contains(p)) return p;
            // the default most of its tracks agree on
            var votes = new Dictionary<uint, int>();
            foreach (uint s in order)
                if (nodes.TryGetValue(s, out var segment))
                    foreach (uint t in segment.Children)
                        if (nodes.TryGetValue(t, out var track) && track.SwitchValues != null && track.SwitchGroup == group && values.Contains(track.SwitchDefault))
                            votes[track.SwitchDefault] = votes.TryGetValue(track.SwitchDefault, out int k) ? k + 1 : 1;
            uint best = values[0];
            foreach (uint v in values) if (votes.TryGetValue(v, out int a) && (!votes.TryGetValue(best, out int b) || a > b)) best = v;
            return best;
        }

        // The order of a playlist's segments.
        sealed class Player
        {
            readonly (uint segment, int children, int order, int loop)[] list;
            readonly int[] turn;
            readonly int[][] kids;
            int loopFrom = -1, steps;

            internal Player(WwiseNode n)
            {
                list = n.Playlist;
                turn = new int[list.Length];
                kids = new int[list.Length][];
            }

            internal int Unroll(List<uint> into)
            {
                if (list.Length == 0) return -1;
                // The items are written group by group: a group's direct members come first, then the members of each of those that is a group. All five games keep to depth first.
                int next = 0;
                Read(ref next, 0);
                if (next != list.Length) throw new InvalidDataException("The sound bank is damaged (a playlist).");
                Play(0, into);
                return loopFrom;
            }

            void Read(ref int next, int depth)
            {
                int me = next++;
                if (me >= list.Length || depth > Deepest) throw new InvalidDataException("The sound bank is damaged (a playlist).");
                kids[me] = new int[list[me].children];
                for (int i = 0; i < kids[me].Length; i++) { kids[me][i] = next; Read(ref next, depth + 1); }
            }

            // Items that take one member at a time need as many rounds as they have members until all were heard.
            int Rounds(int item)
            {
                int most = list[item].order is 1 or 3 ? Math.Max(1, kids[item].Length) : 1;
                foreach (int k in kids[item]) most = Math.Max(most, Rounds(k));
                return Math.Min(most, 16);
            }

            // False: it plays for ever, nothing comes after.
            bool Play(int item, List<uint> into)
            {
                var (segment, _, order, loop) = list[item];
                bool ever = loop == 0;
                int times = ever ? Rounds(item) : Math.Clamp(loop, 1, 64);
                int from = into.Count;
                for (int t = 0; t < times && into.Count < LongestOrder; t++)
                {
                    if (++steps > MostPlaySteps) throw new InvalidDataException("The sound bank is damaged (a playlist).");
                    if (kids[item].Length == 0) { if (segment != 0) into.Add(segment); }
                    else if (order is 1 or 3)
                    {
                        if (!Play(kids[item][turn[item]++ % kids[item].Length], into)) return false;
                    }
                    else
                        foreach (int k in kids[item]) if (!Play(k, into)) return false;
                }
                if (!ever) return true;
                if (into.Count > from) loopFrom = from;
                return false;
            }
        }

        Piece Build(WwiseNode n, List<uint> order, int loop, Dictionary<uint, uint> states)
        {
            var piece = new Piece { Node = n.Id, LoopFrom = loop, Speed = n.Speed };
            var made = new Dictionary<uint, int>();
            foreach (uint id in order)
            {
                if (!made.TryGetValue(id, out int at))
                {
                    if (!nodes.TryGetValue(id, out var segment)) continue;
                    at = piece.Parts.Count;
                    made.Add(id, at);
                    piece.Parts.Add(segment.Type == WwiseMusicBank.SoundType ? Sound(segment, states) : Segment(segment, segment == n ? 0 : Loudness(n, states), states));
                    if (order.Count == 1 && segment.Type == WwiseMusicBank.SoundType && segment.Loop == 0) piece.LoopFrom = 0;
                    if (segment != n && segment.Speed != 1f) piece.Speed = segment.Speed;
                }
                piece.Order.Add(at);
            }
            // (a loop that lost its segments ends)
            if (piece.LoopFrom >= piece.Order.Count) piece.LoopFrom = -1;
            return piece;
        }

        ScorePart Sound(WwiseNode n, Dictionary<uint, uint> states)
        {
            var part = new ScorePart { Exit = -1 };                                         // (as long as its sound: known when that is read)
            part.Clips.Add(new ScoreClip { Media = n.Clips[0][0].Media, Length = -1, Whole = -1, Volume = n.Volume });
            return part;
        }

        ScorePart Segment(WwiseNode segment, float above, Dictionary<uint, uint> states)
        {
            var part = new ScorePart { Entry = segment.Entry, Exit = Math.Max(segment.Exit, segment.Entry) };
            var tracks = new List<WwiseNode>();
            foreach (uint t in segment.Children) if (nodes.TryGetValue(t, out var track) && track.Type == WwiseMusicBank.TrackType) tracks.Add(track);
            var layers = Layers(tracks, states);
            foreach (var track in tracks)
            {
                float volume = above + segment.Volume + track.Volume + StatesOf(track, layers) + StatesOf(segment, layers);
                if (volume <= Muted) continue;
                var clips = track.Clips[0];
                if (track.SwitchValues != null)
                {
                    states.TryGetValue(track.SwitchGroup, out uint value);
                    int list = Array.IndexOf(track.SwitchValues, value);
                    if (list < 0 || list >= track.Clips.Length) continue;
                    clips = track.Clips[list];
                }
                foreach (var c in clips)
                {
                    double start = c.PlayAt + c.TrimStart, end = c.PlayAt + c.Length + c.TrimEnd, from = c.TrimStart;
                    if (start < 0) { from -= start; start = 0; }
                    end = Math.Min(end, segment.Duration);
                    if (c.Length <= 0 || end - start < 0.5) continue;
                    if (from < 0) from = from > -0.5 ? 0 : from % c.Length + c.Length;       // (stretched to the left: the sound repeats)
                    if (from >= c.Length) from %= c.Length;
                    part.Clips.Add(new ScoreClip { Media = c.Media, Start = start, From = from, Length = end - start, Whole = c.Length, Volume = volume, Curves = c.Curves });
                }
            }
            return part;
        }

        // Layers of which every state mutes some: without a state they would all be heard at once. Then a value that leaves something is taken: the one of the way here, else the one that
        // leaves the most.
        Dictionary<uint, uint> Layers(List<WwiseNode> tracks, Dictionary<uint, uint> states)
        {
            Dictionary<uint, uint> result = states;
            var groups = new HashSet<uint>();
            foreach (var t in tracks) foreach (var (g, _) in t.States) groups.Add(g);
            foreach (uint g in groups)
            {
                if (states.ContainsKey(g)) continue;
                var values = new List<uint>();
                int muting = 0;
                foreach (var t in tracks)
                {
                    bool mutes = false;
                    foreach (var (group, list) in t.States)
                        if (group == g) foreach (var (v, s) in list) { if (!values.Contains(v)) values.Add(v); mutes |= nodes.TryGetValue(s, out var state) && state.StateVolume <= Muted; }
                    if (mutes) muting++;
                }
                if (muting < 2 || values.Count < 2) continue;
                uint best = 0;
                int most = 0;
                values.Sort();
                foreach (uint v in values)
                {
                    int heard = 0;
                    var trial = new Dictionary<uint, uint> { [g] = v };
                    foreach (var t in tracks) if (StatesOf(t, trial) > Muted) heard++;
                    if (heard > most || heard == most && v == Preferred[0]) { most = heard; best = v; }
                }
                if (most == 0 || most == tracks.Count) continue;
                if (result == states) result = new Dictionary<uint, uint>(states);
                result[g] = best;
            }
            return result;
        }

        float StatesOf(WwiseNode n, Dictionary<uint, uint> states)
        {
            float sum = 0;
            foreach (var (group, list) in n.States)
                if (states.TryGetValue(group, out uint value))
                    foreach (var (v, state) in list) if (v == value && nodes.TryGetValue(state, out var s)) sum += s.StateVolume;
            return sum;
        }

        // (the whole branch above a playlist only makes the piece louder or softer: the gain of the track levels that. Only its own volume is kept, so that numbers stay small)
        static float Loudness(WwiseNode n, Dictionary<uint, uint> states) => Math.Clamp(n.Volume, -24f, 12f);

        // ------------------------------------------------ the same sound twice

        /// <summary>Which stretches of which sounds a piece has, in ms.</summary>
        static Dictionary<uint, List<(double from, double to)>> Stretches(Piece p)
        {
            var d = new Dictionary<uint, List<(double from, double to)>>();
            foreach (var part in p.Parts)
                foreach (var c in part.Clips)
                {
                    if (!d.TryGetValue(c.Media, out var l)) d.Add(c.Media, l = new List<(double, double)>());
                    if (c.Length < 0) l.Add((0, double.MaxValue));
                    else if (c.From + c.Length > c.Whole + 1) l.Add((0, c.Whole));
                    else l.Add((c.From, c.From + c.Length));
                }
            foreach (var l in d.Values)
            {
                l.Sort((a, b) => a.from.CompareTo(b.from));
                int n = 0;
                for (int i = 0; i < l.Count; i++)
                    if (n > 0 && l[i].from <= l[n - 1].to) l[n - 1] = (l[n - 1].from, Math.Max(l[n - 1].to, l[i].to)); else l[n++] = l[i];
                l.RemoveRange(n, l.Count - n);
            }
            return d;
        }

        static double Sum(Dictionary<uint, List<(double from, double to)>> d)
        {
            double t = 0;
            foreach (var l in d.Values) foreach (var (a, b) in l) t += Math.Min(b, 86_400_000) - a;
            return t;
        }

        static double Shared(Dictionary<uint, List<(double from, double to)>> a, Dictionary<uint, List<(double from, double to)>> b)
        {
            double t = 0;
            foreach (var (media, x) in a)
                if (b.TryGetValue(media, out var y))
                    for (int i = 0, j = 0; i < x.Count && j < y.Count;)
                    {
                        t += Math.Max(0, Math.Min(Math.Min(x[i].to, y[j].to), 86_400_000) - Math.Max(x[i].from, y[j].from));
                        if (x[i].to < y[j].to) i++; else j++;
                    }
            return t;
        }

        static List<Piece> Merge(List<Piece> all)
        {
            var known = new List<(Piece piece, Dictionary<uint, List<(double from, double to)>> has, double sum)>();
            foreach (var p in all) { var has = Stretches(p); double sum = Sum(has); if (sum > 0) known.Add((p, has, sum)); }
            // the fullest first; of equal ones the normal version, one that events reach, the one that goes on for ever
            known.Sort((a, b) =>
            {
                if (Math.Abs(a.sum - b.sum) > 1) return b.sum.CompareTo(a.sum);
                int c = a.piece.Version.CompareTo(b.piece.Version);
                if (c == 0) c = b.piece.Reached.CompareTo(a.piece.Reached);
                if (c == 0) c = (b.piece.LoopFrom >= 0).CompareTo(a.piece.LoopFrom >= 0);
                return c != 0 ? c : a.piece.Node.CompareTo(b.piece.Node);
            });
            var kept = new List<(Piece piece, Dictionary<uint, List<(double from, double to)>> has, double sum)>();
            foreach (var one in known)
            {
                Piece into = null;
                foreach (var k in kept)
                    if (k.piece.Speed == one.piece.Speed && Shared(one.has, k.has) >= 0.9 * one.sum) { into = k.piece; break; }
                if (into == null) { kept.Add(one); continue; }
                into.Ways.AddRange(one.piece.Ways);
                into.Direct.UnionWith(one.piece.Direct);
                into.Reached |= one.piece.Reached;
            }
            var result = kept.ConvertAll(k => k.piece);
            result.Sort((a, b) => a.Node != b.Node ? a.Node.CompareTo(b.Node) : a.Version.CompareTo(b.Version));
            return result;
        }
    }
}
