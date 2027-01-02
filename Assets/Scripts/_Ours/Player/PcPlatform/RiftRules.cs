// PC platform layer: the rules of the distortion rifts (numbers and texts: RiftTable) - the day's set, where and what opens, how it is kept
// in the save's side file. Pure C#: no Unity, no game types, so it is checked outside the game (tools/tests/RiftChecks.cs).
using System;
using System.Collections.Generic;

namespace PcPlatform
{
    /// <summary>One tear. Its Pokemon is settled when it opens in the world, so neither reloading nor walking away rolls it again.</summary>
    public sealed class Rift
    {
        public int Zone, X, Y;          // the cell in front of which nothing stands (RiftSpots)
        public int Species, Form, IVs;
        public bool Legend, Open;
        public bool Same(Rift o) => o != null && o.Zone == Zone && o.X == X && o.Y == Y && o.Species == Species && o.Form == Form && o.IVs == IVs && o.Legend == Legend;
    }

    public readonly struct RiftSpot
    {
        public readonly int Zone, X, Y;
        public RiftSpot(int zone, int x, int y) { Zone = zone; X = x; Y = y; }
    }

    public sealed class RiftSet
    {
        public int Day;                 // of the last roll; 0 none yet
        public readonly List<Rift> Rifts = new();
        /// <summary>Species that have given their form items.</summary>
        public readonly SortedSet<int> Given = new();

        /// <summary>What can be behind a tear: (species, form).</summary>
        public sealed class Pool
        {
            public IReadOnlyList<(int species, int form)> Legends, Paradox = Array.Empty<(int, int)>(), Strong;
            /// <summary>The player has caught this species (for RiftTable.UncaughtFirst); null: not asked.</summary>
            public Func<int, bool> Caught;
            public bool UncaughtFirst = RiftTable.UncaughtFirst;
            /// <summary>A Pokemon that can be behind a tear.</summary>
            public bool Has(int species, int form)
            {
                foreach (var list in new[] { Legends, Paradox, Strong }) foreach (var p in list) if (p.species == species && p.form == form) return true;
                return false;
            }
        }

        /// <summary>The set for this day. A new day replaces the closed tears; open ones stay and count. A clock put back changes nothing but
        /// the day it counts from. True when something changed.</summary>
        public bool Update(int day, int count, IReadOnlyList<RiftSpot> spots, Pool pool, Random random)
        {
            bool changed = false;
            if (day != Day)
            {
                if (day > Day) Rifts.RemoveAll(r => !r.Open);
                Day = day;
                changed = true;
            }
            // (the option was turned down: closed ones go, open ones stay)
            for (int i = Rifts.Count - 1; i >= 0 && Rifts.Count > count; i--)
                if (!Rifts[i].Open) { Rifts.RemoveAt(i); changed = true; }
            while (Rifts.Count < count && Add(null, spots, pool, random)) changed = true;
            return changed;
        }

        /// <summary>This tear is gone; another one opens elsewhere.</summary>
        public void Replace(Rift rift, int count, IReadOnlyList<RiftSpot> spots, Pool pool, Random random)
        {
            Rifts.Remove(rift);
            if (Rifts.Count < count) Add(rift, spots, pool, random);
        }

        // One tear per zone, and among the free zones one of those farthest from the other tears.
        bool Add(Rift gone, IReadOnlyList<RiftSpot> spots, Pool pool, Random random)
        {
            var near = new List<(double far, int zone)>();
            var zones = new Dictionary<int, List<RiftSpot>>();
            foreach (var s in spots)
            {
                if (gone != null && gone.Zone == s.Zone || Rifts.Exists(r => r.Zone == s.Zone)) continue;
                if (!zones.TryGetValue(s.Zone, out var list)) zones.Add(s.Zone, list = new List<RiftSpot>());
                list.Add(s);
            }
            if (zones.Count == 0) return false;
            foreach (var z in zones)
            {
                double far = double.MaxValue;
                foreach (var r in Rifts)
                {
                    double dx = z.Value[0].X - r.X, dy = z.Value[0].Y - r.Y;
                    far = Math.Min(far, dx * dx + dy * dy);
                }
                near.Add((far, z.Key));
            }
            near.Sort((a, b) => a.far != b.far ? b.far.CompareTo(a.far) : a.zone.CompareTo(b.zone));
            int among = Rifts.Count == 0 ? near.Count : Math.Max(1, (near.Count + 2) / 3);
            var cells = zones[near[random.Next(among)].zone];
            var spot = cells[random.Next(cells.Count)];
            var rift = new Rift { Zone = spot.Zone, X = spot.X, Y = spot.Y };
            if (!Fill(rift, pool, random)) return false;
            Rifts.Add(rift);
            return true;
        }

        // The Pokemon behind it: not one that is behind another tear already, as long as there are others.
        bool Fill(Rift rift, Pool pool, Random random)
        {
            rift.Legend = pool.Legends.Count > 0 && (pool.Strong.Count == 0 || random.Next(100) < RiftTable.LegendPercent);
            bool paradox = !rift.Legend && pool.Paradox.Count > 0 && (pool.Strong.Count == 0 || random.Next(100) < RiftTable.ParadoxPercent);
            var from = rift.Legend ? pool.Legends : paradox ? pool.Paradox : pool.Strong;
            if (from.Count == 0) return false;
            if ((rift.Legend || paradox) && pool.UncaughtFirst && pool.Caught != null)
            {
                var missing = new List<(int, int)>();
                foreach (var one in from) if (!pool.Caught(one.species) && !Rifts.Exists(r => r.Species == one.species)) missing.Add(one);
                if (missing.Count > 0) from = missing;
            }
            for (int i = 0; i < 20; i++)
            {
                (rift.Species, rift.Form) = from[random.Next(from.Count)];
                if (!Rifts.Exists(r => r.Species == rift.Species)) break;
            }
            rift.IVs = rift.Legend ? RiftTable.LegendIVs : 4 + Weighted(RiftTable.StrongIVWeights, random);
            return true;
        }

        static int Weighted(int[] weights, Random random)
        {
            int sum = 0;
            foreach (int w in weights) sum += w;
            int roll = random.Next(sum);
            for (int i = 0; i < weights.Length; i++)
                if ((roll -= weights[i]) < 0) return i;
            return 0;
        }

        // ---- the side file: "RIFT", u16 version, u16 length of what follows, i32 day, u8 tears, u8 0, u16 givers; a tear: u16 zone, i16 x,
        // i16 y, u16 species, u8 form, u8 IVs, u8 flags (1 legendary, 2 open), u8 0; a giver: u16 species. Everything little-endian.

        public const int Mark = 0x54464952, Version = 1;
        const int Head = 8, Fixed = 8, Size = 12;
        public bool Empty => Day == 0 && Rifts.Count == 0 && Given.Count == 0;

        public void Write(List<byte> to)
        {
            void Short(int v) { to.Add((byte)v); to.Add((byte)(v >> 8)); }
            Short(Mark & 0xffff); Short(Mark >> 16);
            Short(Version); Short(Fixed + Rifts.Count * Size + Given.Count * 2);
            Short(Day & 0xffff); Short(Day >> 16);
            to.Add((byte)Rifts.Count); to.Add(0); Short(Given.Count);
            foreach (var r in Rifts)
            {
                Short(r.Zone); Short(r.X); Short(r.Y); Short(r.Species);
                to.Add((byte)r.Form); to.Add((byte)r.IVs); to.Add((byte)((r.Legend ? 1 : 0) | (r.Open ? 2 : 0))); to.Add(0);
            }
            foreach (int s in Given) Short(s);
        }

        /// <summary>The section found in the file from there on (it follows sections of other lengths), or an empty set.</summary>
        public static RiftSet Read(byte[] file, int from, int end)
        {
            var set = new RiftSet();
            if (file == null) return set;
            end = Math.Min(end, file.Length);
            int Short(int at) => file[at] | file[at + 1] << 8;
            for (int o = Math.Max(0, from); o + Head + Fixed <= end; o++)
            {
                if ((Short(o) | Short(o + 2) << 16) != Mark || Short(o + 4) != Version) continue;
                int length = Short(o + 6), tears = file[o + 12], givers = Short(o + 14);
                if (length != Fixed + tears * Size + givers * 2 || o + Head + length > end) continue;
                set.Day = Short(o + 8) | Short(o + 10) << 16;
                int p = o + Head + Fixed;
                for (int i = 0; i < tears; i++, p += Size)
                    set.Rifts.Add(new Rift { Zone = Short(p), X = (short)Short(p + 2), Y = (short)Short(p + 4), Species = Short(p + 6), Form = file[p + 8],
                        IVs = file[p + 9], Legend = (file[p + 10] & 1) != 0, Open = (file[p + 10] & 2) != 0 });
                for (int i = 0; i < givers; i++, p += 2) set.Given.Add(Short(p));
                break;
            }
            return set;
        }

        /// <summary>Drops tears that cannot be shown: at a place that is no longer in the list, or with a Pokemon this import does not have.</summary>
        public bool Check(IReadOnlyList<RiftSpot> spots, Func<int, int, bool> exists)
        {
            int before = Rifts.Count;
            Rifts.RemoveAll(r =>
            {
                foreach (var s in spots) if (s.Zone == r.Zone && s.X == r.X && s.Y == r.Y) return !exists(r.Species, r.Form);
                return true;
            });
            return Rifts.Count != before;
        }
    }

    public static class RiftRules
    {
        static readonly Dictionary<int, RiftTable.Legend> legends = ByNumber(RiftTable.Legends);
        static Dictionary<int, RiftTable.Legend> ByNumber(RiftTable.Legend[] list)
        {
            var all = new Dictionary<int, RiftTable.Legend>();
            foreach (var l in list) all.Add(l.Species, l);
            return all;
        }

        public static RiftTable.Legend Legend(int species) => legends.TryGetValue(species, out var l) ? l : null;
        public static bool Paradox(int species) => Array.IndexOf(RiftTable.Paradox, species) >= 0;
        /// <summary>Its tear stays open after the encounter, which can be had again and again; a strong Pokemon's closes.</summary>
        public static bool Stays(Rift r) => r.Legend || Paradox(r.Species);

        /// <summary>What the player senses at this tear: one line, always the same for this tear.</summary>
        public static string Hint(Rift r)
        {
            if (Legend(r.Species)?.Lines is { } own) return own[Pick(r, own.Length)];
            if (Paradox(r.Species)) return RiftTable.ParadoxLines[Pick(r, RiftTable.ParadoxLines.Length)];
            return RiftTable.StrongLines[Math.Max(0, Math.Min(RiftTable.StrongLines.Length - 1, r.IVs - 4))];
        }
        static int Pick(Rift r, int count)
        {
            uint h = 2166136261;
            foreach (int v in new[] { r.Zone, r.X, r.Y, r.Species }) h = (h ^ (uint)v) * 16777619;
            return (int)((h ^ h >> 15) % (uint)count);
        }
        public static int Level(Rift r) => r.Legend ? RiftTable.LegendLevel : RiftTable.StrongLevel;

        /// <summary>The pool from the game's tables. exists(species, form): it is in the import; evolves(species): it still can; legendary(species);
        /// total(species, form): its base stats added up.</summary>
        public static RiftSet.Pool Pool(int last, Func<int, int, bool> exists, Func<int, bool> evolves, Func<int, bool> legendary, Func<int, int, int> total)
        {
            var all = new List<(int, int)>();
            foreach (var l in RiftTable.Legends) if (exists(l.Species, l.Form)) all.Add((l.Species, l.Form));
            var other = new List<(int, int)>();
            foreach (int s in RiftTable.Paradox) if (exists(s, 0)) other.Add((s, 0));
            var strong = new List<(int, int)>();
            bool Fits(int s, int f) => !legendary(s) && Legend(s) == null && !Paradox(s) && !RiftTable.NotStrong.Contains(s) && exists(s, f) && total(s, f) >= RiftTable.StrongMinTotal;
            for (int s = 1; s <= last; s++) if (Fits(s, 0) && !evolves(s)) strong.Add((s, 0));
            foreach (var (s, f) in RiftTable.RegionalForms) if (Fits(s, f)) strong.Add((s, f));
            return new RiftSet.Pool { Legends = all, Paradox = other, Strong = strong };
        }
    }
}
