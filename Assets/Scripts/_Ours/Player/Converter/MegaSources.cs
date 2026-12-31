// PC platform layer: import form rules from the player's own games.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class MegaRule
    {
        public int Species, From, To, Item, Move;
        public bool Primal, Ultra;
        public int[] Values;
        // The same title's base stats of the form it changes from (HP Atk Def SpA SpD Spe), when known: the Mega keeps the
        // official difference to it on top of the destination's balanced base.
        public int[] Base;
        // Z-A's per-form transformation scenes (megaevo_data fields 4 and 5): the Full demo and the Short demo, read from
        // the user's dump. Null for the other titles' rules.
        public string Demo, DemoShort;
        public string Kind => Primal ? "primal" : Ultra ? "ultra" : "mega";
    }

    internal static class MegaSources
    {
        internal static List<MegaRule> UltraBurst(byte[] row)
        {
            // The dedicated crystal is stored beside the special move pair.
            // The move requirement belongs to the attack, never the burst.
            if (row.Length!=84 || BitConverter.ToUInt16(row,76)!=923 || row[0]==0 || row[24]==0)
                throw new InvalidDataException("Invalid Ultra Necrozma personal record");
            var result=new List<MegaRule>();
            for (int fusion=1;fusion<=2;fusion++)
                result.Add(new MegaRule {
                    Species=800, From=fusion, To=3, Ultra=true, Item=BitConverter.ToUInt16(row,76),
                    Values=new int[]{row[6],row[7],row[24],row[25],row[26],row[0],row[1],row[2],
                        row[4],row[5],row[3],BitConverter.ToUInt16(row,36),BitConverter.ToUInt16(row,38)}
                });
            return result;
        }

        /// <summary>Z-A's rules. A form its tables do not have (a game before its update) is left out alone, told once: the first
        /// caller only reads, the Mega import says it.</summary>
        public static List<MegaRule> FromZA(TrinityArchive archive, Action<string> say = null)
        {
            var personal = new TrinityTable(archive.Read("avalon/data/personal_array.bin"));
            var changes = new TrinityTable(archive.Read("world/exl/pokemon/megaevo_data/megaevo_data.bin"));
            var forms = new Dictionary<(int, int), TrinityTable>();
            for (int i = 0, n = personal.Count(0); i < n; i++)
            {
                var row = personal.Child(0, i);
                if (row.U16(0) != 0) forms[(row.U16(0), row.U16(0, 2))] = row;
            }
            var result = new List<MegaRule>();
            var lacking = new List<string>();
            void Add(int species, int from, int to, int item, bool primal, string demo = null, string demoShort = null)
            {
                // Internal species IDs diverge from national numbers after Hisui. A row the game does not use has no number, or its
                // mark (field 1) is off.
                if (!forms.TryGetValue((species, to), out var r) || r.U16(0, 4) == 0 || r.U8(1) == 0) { lacking.Add($"{species}/{to}"); return; }
                int national = r.U16(0, 4);
                if (to <= 0 || to > 63 || from > 63 || (item == 0 && national != 384))
                    throw new InvalidDataException("Unexpected transformation rule");
                result.Add(new MegaRule {
                    Species = national, From = from, To = to, Item = item, Move = item == 0 ? 620 : 0, Primal = primal, Demo = demo, DemoShort = demoShort,
                    Values = new[] { r.U8(3), r.U8(4), r.U16(5), r.U16(6), r.U16(7),
                        r.U8(20), r.U8(20, 1), r.U8(20, 2), r.U8(20, 3), r.U8(20, 4), r.U8(20, 5),
                        r.U16(0, 8), r.U16(0, 10) },
                    Base = forms.TryGetValue((species, from), out var b) ? Enumerable.Range(0, 6).Select(j => (int)b.U8(20, j)).ToArray() : null
                });
            }
            for (int i = 0, n = changes.Count(0); i < n; i++)
            {
                var r = changes.Child(0, i);
                Add(r.U16(0), r.U16(2), r.U16(3), r.U16(1), false, r.Text(4), r.Text(5));
            }
            Add(382, 0, 1, 535, true);
            Add(383, 0, 1, 534, true);
            if (lacking.Count > 0 && say != null)
                say("Legends Z-A has no values for these Mega forms (its own species numbers): " + string.Join(", ", lacking));
            return result;
        }

        // Let's Go has no held-item mechanic. Map its forms to the three classic
        // stone ranges in the destination game. X and Y have distinct slots.
        static int ClassicStone(int species, int form)
        {
            if (species == 384 && form == 1) return 0;
            if (form == 2 && species == 6) return 678;
            if (form == 2 && species == 150) return 663;
            if (form != 1) throw new InvalidDataException("Unknown classic form");
            return species switch {
                94 => 656, 282 => 657, 181 => 658, 3 => 659, 6 => 660, 9 => 661, 150 => 662,
                257 => 664, 308 => 665, 229 => 666, 306 => 667, 354 => 668, 248 => 669,
                212 => 670, 127 => 671, 142 => 672, 448 => 673, 460 => 674, 115 => 675,
                130 => 676, 359 => 677, 65 => 679, 214 => 680, 303 => 681, 310 => 682,
                445 => 683, 380 => 684, 381 => 685, 260 => 752, 254 => 753, 302 => 754,
                334 => 755, 475 => 756, 531 => 757, 376 => 758, 319 => 759, 80 => 760,
                208 => 761, 18 => 762, 362 => 763, 719 => 764, 323 => 767, 428 => 768,
                373 => 769, 15 => 770, _ => throw new InvalidDataException("Unknown classic stone")
            };
        }

        // The rules of the supplied titles, in order of preference: a transformation (species and form) one title has
        // comes from the first that has it.
        public static List<MegaRule> Merge(params List<MegaRule>[] titles)
        {
            var result = new List<MegaRule>();
            var have = new HashSet<(int, int)>();
            foreach (var title in titles)
            {
                if (title == null) continue;
                foreach (var rule in title)
                    if (!have.Contains((rule.Species, rule.To))) result.Add(rule);
                foreach (var rule in title) have.Add((rule.Species, rule.To));
            }
            return result;
        }

        public static List<MegaRule> FromLetsGo(string bin)
        {
            string root = Path.Combine(bin, "pokelib");
            var data = File.ReadAllBytes(Path.Combine(root, "personal/personal_total.bin"));
            const int stride = 0x54;
            var result = new List<MegaRule>();
            for (int s = 1; s < data.Length / stride; s++)
            {
                string file = Path.Combine(root, $"mega_evolution/mega_{s:D3}.bin");
                if (!File.Exists(file)) continue;
                byte[] rules = File.ReadAllBytes(file);
                if (rules.Length != 16) throw new InvalidDataException(file);
                for (int p = 0; p < rules.Length; p += 8)
                {
                    int form = BitConverter.ToUInt16(rules, p);
                    if (form == 0) continue;
                    int method = BitConverter.ToUInt16(rules, p + 2);
                    int offset = (BitConverter.ToUInt16(data, stride * s + 28) + form - 1) * stride;
                    var r = data.AsSpan(offset, stride);
                    var b = data.AsSpan(stride * s, stride);
                    int stone = ClassicStone(s, form);
                    if ((method == 2) != (stone == 0)) throw new InvalidDataException(file);
                    result.Add(new MegaRule {
                        Species = s, To = form, Item = stone,
                        // The move method carries no argument in Let's Go. Rayquaza needs Dragon Ascent.
                        Move = method == 2 ? 620 : 0,
                        Values = new int[] { r[6], r[7], r[24], r[25], r[26], r[0], r[1], r[2], r[4], r[5], r[3],
                            BitConverter.ToUInt16(r.Slice(36)), BitConverter.ToUInt16(r.Slice(38)) },
                        Base = new int[] { b[0], b[1], b[2], b[4], b[5], b[3] }
                    });
                }
            }
            if (result.Count == 0) throw new InvalidDataException("No Let's Go transformations found");
            return result;
        }
    }
}
