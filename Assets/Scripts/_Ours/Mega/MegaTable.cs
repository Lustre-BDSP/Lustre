#if !SWITCH
// Mega Evolution (Luminescent mode): the table of battle-only form changes a held item or a move triggers.
// Our own (2026-12-12). The importer writes the table into the National Dex data mod as Mega/mega_table.tsv, from the player's
// own dumps (Legends: Z-A's Mega table, or Let's Go's / Ultra Sun's for players without Z-A): numbers only, one row per change.
//
//   kind  species  from_form  to_form  item  move
//   mega  6        0          1        660   0        (Charizardite X; a Mega Stone held by that species)
//   mega  384      0          1        0     620      (Rayquaza: knows Dragon Ascent, holds no Z-Crystal)
//   ultra 800      1          3        923   0        (Ultra Burst: Necrozma forms 1 and 2 holding Ultranecrozium Z)
//   primal 382     0          1        535   0        (Primal Reversion: the orb, on switching in - no gimmick slot)
//   keystone 0     0          0        <n>   0        (the trainer's Key Stone item, the player needs it in the bag; named in
//                                                      the "reacting to" message)
//   zring  0      0          0        <n>   0        (the Z-Power Ring: Z-Moves and Ultra Burst need it in the bag; a table from
//                                                      before this row leaves them with the Key Stone)
//   crystal 0     0          0        <n>   0        (a Z-Crystal the data has: GimmickBag gives and sorts them)
//
// Z-Moves (from Ultra Sun): zpower <move> <Z-Move> <power>, zstatus <move> <effect>; for the Lustre extension (option mega.znew),
// derived at import from those rows: zstep <base power> <Z power> (the steps), zhits <power per hit> <fewest> <most> <Z power>,
// zvar <later move> <Z power> (the first five fields 0 as above, the "# Z: " comments the import's log).
//
// Lines starting with # are comments. Without the file every lookup answers "no" and Mega Evolution stays off.
using System;
using System.Collections.Generic;
using System.IO;

namespace Mega
{
    public static class MegaTable
    {
        public const string File = "Mega/mega_table.tsv";
        public const int DRAGON_ASCENT = 620;

        public enum Kind : byte { Mega, Ultra, Primal, KeyStone, Signature, ZRing, Crystal }

        public struct Row
        {
            public Kind kind;
            public int species, fromForm, toForm, item, move, result;
        }

        static readonly SortedDictionary<int,int> statusEffects=new();
        static readonly SortedDictionary<int,(int result,int power)> powers=new();
        // Lustre extension (option mega.znew), derived at import from Ultra Sun's rows: base power -> Z power steps, multi-hit
        // groups (power per hit, fewest and most hits) and later variable-power moves with one group value.
        static readonly List<(int power,int z)> steps=new();
        static readonly SortedDictionary<(int power,int min,int max),int> hitGroups=new();
        static readonly SortedDictionary<int,int> variable=new();
        static List<Row> s_rows;
        static string s_loadedFrom;

        /// <summary>The rows (loaded once from the top data mod that has the file; empty without it).</summary>
        public static List<Row> Rows
        {
            get
            {
                string path = PcPlatform.PcMods.ModFilePath(File);
                if (s_rows != null && s_loadedFrom == path)
                    return s_rows;
                s_rows = Load(path);
                s_loadedFrom = path;
                return s_rows;
            }
        }

        public static bool Present => Rows.Count > 0;

        /// <summary>The player has the table's Key Stone in the bag (true when the table names none).</summary>
        public static bool PlayerHasKeyStone()
        {
            int keyStone = KeyStoneItem;
            if (keyStone == 0)
                return true;
            try { return Dpr.Battle.Logic.ItemData.HaveItem((ushort)keyStone); }
            catch (Exception) { return false; }
        }

        /// <summary>The same for the Z-Power Ring (no such row: false, MegaBattle.TrainerMayZ then asks for the Key Stone).</summary>
        public static bool PlayerHasZRing()
        {
            int ring = ZRingItem;
            if (ring == 0)
                return false;
            try { return Dpr.Battle.Logic.ItemData.HaveItem((ushort)ring); }
            catch (Exception) { return false; }
        }

        /// <summary>12 hex digits of the rows' hash (the rows as read, so comments and spacing don't count), for link play: both
        /// players' battle servers read their own table, so the session must check they are the same (MpContent).</summary>
        public static string Hash
        {
            get
            {
                var sb = new System.Text.StringBuilder();
                foreach (var r in Rows)
                {
                    sb.Append((int)r.kind).Append(',').Append(r.species).Append(',').Append(r.fromForm).Append(',').Append(r.toForm)
                      .Append(',').Append(r.item).Append(',').Append(r.move);
                    if (r.kind==Kind.Signature) sb.Append(',').Append(r.result);
                    sb.Append(';');
                }
                foreach (var pair in powers)
                    sb.Append("z,").Append(pair.Key).Append(',').Append(pair.Value.result)
                        .Append(',').Append(pair.Value.power).Append(';');
                foreach (var pair in statusEffects)
                    sb.Append("zs,").Append(pair.Key).Append(',').Append(pair.Value).Append(';');
                foreach (var step in steps)
                    sb.Append("zt,").Append(step.power).Append(',').Append(step.z).Append(';');
                foreach (var pair in hitGroups)
                    sb.Append("zh,").Append(pair.Key.power).Append(',').Append(pair.Key.min).Append(',').Append(pair.Key.max)
                        .Append(',').Append(pair.Value).Append(';');
                foreach (var pair in variable)
                    sb.Append("zv,").Append(pair.Key).Append(',').Append(pair.Value).Append(';');
                using (var sha = System.Security.Cryptography.SHA256.Create())
                {
                    var h = sha.ComputeHash(System.Text.Encoding.UTF8.GetBytes(sb.ToString()));
                    return BitConverter.ToString(h, 0, 6).Replace("-", "").ToLowerInvariant();
                }
            }
        }

        /// <summary>The Key Stone item (0: the table names none - then nobody needs one).</summary>
        public static int KeyStoneItem => FirstItem(Kind.KeyStone);

        /// <summary>The Z-Power Ring (0: a table from before that row).</summary>
        public static int ZRingItem => FirstItem(Kind.ZRing);

        static int FirstItem(Kind kind)
        {
            foreach (var r in Rows)
                if (r.kind == kind)
                    return r.item;
            return 0;
        }

        /// <summary>The Mega Stones and then the Primal orbs, each once, in the table's order.</summary>
        public static List<int> Stones()
        {
            var items = new List<int>();
            foreach (var kind in new[] { Kind.Mega, Kind.Primal })
                foreach (var r in Rows)
                    if (r.kind == kind && r.item != 0 && !IsCrystal(r.item) && !items.Contains(r.item))
                        items.Add(r.item);
            return items;
        }

        /// <summary>The Z-Crystals the table knows, each once: its crystal rows, else (a table from before them) every number a
        /// crystal has - the caller looks which of them the item table really has.</summary>
        public static List<int> Crystals()
        {
            var items = new List<int>();
            foreach (var r in Rows)
                if (r.kind == Kind.Crystal && !items.Contains(r.item))
                    items.Add(r.item);
            if (items.Count == 0 && Present)
                for (int item = 776; item <= 926; item++)      // (the held ones; their key item twins lie elsewhere)
                    if (IsCrystal(item))
                        items.Add(item);
            return items;
        }

        static List<Row> Load(string path)
        {
            var rows = new List<Row>();
            powers.Clear(); statusEffects.Clear(); steps.Clear(); hitGroups.Clear(); variable.Clear();
            if (path == null || !PcConvert.PackFiles.Exists(path))
                return rows;
            try
            {
                foreach (var raw in PcConvert.PackFiles.ReadAllLines(path))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line[0] == '#' || line.StartsWith("kind", StringComparison.Ordinal))
                        continue;
                    var f = line.Split('\t');
                    if (f.Length < 6)
                        continue;
                    if (f[0]=="zstatus")
                    {
                        if (f.Length==7 && int.TryParse(f[5],out int id) && id is >0 and <=728 &&
                            int.TryParse(f[6],out int effect) && effect is >=0 and <=30)
                            statusEffects[id]=effect;
                        continue;
                    }
                    if (f[0]=="zpower")
                    {
                        if (f.Length==8 && int.TryParse(f[5],out int source) && source is >0 and <=728 &&
                            int.TryParse(f[6],out int target) && target is >=622 and <=657 &&
                            int.TryParse(f[7],out int power) && power is >0 and <=255)
                            powers[source]=(target,power);
                        continue;
                    }
                    if (f[0]=="zstep")
                    {
                        if (f.Length==7 && int.TryParse(f[5],out int basis) && basis is >1 and <=255 &&
                            int.TryParse(f[6],out int power) && power is >0 and <=255)
                            steps.Add((basis,power));
                        continue;
                    }
                    if (f[0]=="zhits")
                    {
                        if (f.Length==9 && int.TryParse(f[5],out int basis) && basis is >1 and <=255 &&
                            int.TryParse(f[6],out int fewest) && fewest is >=1 and <=15 &&
                            int.TryParse(f[7],out int most) && most>=fewest && most<=15 &&
                            int.TryParse(f[8],out int power) && power is >0 and <=255)
                            hitGroups[(basis,fewest,most)]=power;
                        continue;
                    }
                    if (f[0]=="zvar")
                    {
                        if (f.Length==7 && int.TryParse(f[5],out int id) && id is >728 and <=65535 &&
                            int.TryParse(f[6],out int power) && power is >0 and <=255)
                            variable[id]=power;
                        continue;
                    }
                    Kind k;
                    switch (f[0])
                    {
                        case "mega": k = Kind.Mega; break;
                        case "ultra": k = Kind.Ultra; break;
                        case "primal": k = Kind.Primal; break;
                        case "keystone": k = Kind.KeyStone; break;
                        case "signature": k = Kind.Signature; break;
                        case "zring": k = Kind.ZRing; break;
                        case "crystal": k = Kind.Crystal; break;
                        default: continue;
                    }
                    // one bad row is skipped (logged), not the whole table: numbers in range, and a gimmick row needs its item or move
                    // (a row with neither matched any held item)
                    if (!int.TryParse(f[1], out int sp) || !int.TryParse(f[2], out int f0) || !int.TryParse(f[3], out int f1)
                        || !int.TryParse(f[4], out int it) || !int.TryParse(f[5], out int mv)
                        || sp < 0 || sp > 2047 || f0 < 0 || f0 > 63 || f1 < 0 || f1 > 63 || it < 0 || it > 65535 || mv < 0 || mv > 65535
                        || (k == Kind.Mega || k == Kind.Ultra || k == Kind.Primal) && it == 0 && mv == 0
                        || (k == Kind.ZRing || k == Kind.Crystal) && it == 0)
                    {
                        UnityEngine.Debug.LogWarning("[Mega] table " + path + ": row skipped: " + line);
                        continue;
                    }
                    int result=0;
                    if (k==Kind.Signature && (f.Length!=7 || !int.TryParse(f[6],out result) ||
                        !IsSignatureCrystal(it) || f1!=0 || sp==0 || mv==0 || mv>728 ||
                        result==mv || result is not (658 or >=695 and <=703 or 719 or >=723 and <=728))) continue;
                    rows.Add(new Row { kind = k, species = sp, fromForm = f0, toForm = f1, item = it, move = mv, result=result });
                }
                steps.Sort();
                UnityEngine.Debug.Log("[Mega] table: " + rows.Count + " rows from " + path);
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("[Mega] table " + path + " could not be read: " + e.Message);
                rows.Clear();
                powers.Clear(); statusEffects.Clear(); steps.Clear(); hitGroups.Clear(); variable.Clear();
            }
            return rows;
        }

        /// <summary>The Mega / Ultra Burst row a Pokémon in this form, holding this item, matches (knowsMove: it knows the row's
        /// move, for Rayquaza). Primal rows are not gimmicks and never match here.</summary>
        public static bool FindGimmick(int species, int form, int item, Func<int, bool> knowsMove, out Row row)
        {
            foreach (var r in Rows)
            {
                if ((r.kind != Kind.Mega && r.kind != Kind.Ultra) || r.species != species || r.fromForm != form)
                    continue;
                if (r.item==0 && r.move==DRAGON_ASCENT && IsCrystal(item)) continue;
                if (r.item != 0 && r.item != item)
                    continue;
                if (r.move != 0 && (knowsMove == null || !knowsMove(r.move)))
                    continue;
                row = r;
                return true;
            }
            row = default;
            return false;
        }

        /// <summary>The Primal row for this species and held orb (from form 0 only).</summary>
        public static bool FindPrimal(int species, int form, int item, out Row row)
        {
            foreach (var r in Rows)
                if (r.kind == Kind.Primal && r.species == species && r.fromForm == form && r.item == item)
                {
                    row = r;
                    return true;
                }
            row = default;
            return false;
        }

        /// <summary>The form is a Mega / Ultra Burst / Primal form (the target of a row).</summary>
        public static bool IsGimmickForm(int species, int form, bool withPrimal = false)
        {
            foreach (var r in Rows)
                if ((r.kind == Kind.Mega || r.kind == Kind.Ultra || r.kind == Kind.Primal) && r.species == species && r.toForm == form && (withPrimal || r.kind != Kind.Primal))
                    return true;
            return false;
        }

        internal static bool IsZStatus(int move)
        {
            _=Rows;
            return statusEffects.ContainsKey(move);
        }

        internal static int ZStatus(int move)
        {
            _=Rows;
            return statusEffects.TryGetValue(move,out int effect) ? effect : 0;
        }

        internal static (int result,int power) ZPower(int move)
        {
            _=Rows;
            return powers.TryGetValue(move,out var match) ? match : default;
        }

        /// <summary>Lustre extension: the Z power Ultra Sun's steps give a one-hit move of this fixed base power (the highest step
        /// at or below it, the lowest below the first); 0 without imported steps.</summary>
        internal static int ZStep(int basePower)
        {
            _=Rows;
            int z=0;
            foreach (var step in steps)
            {
                if (z!=0 && step.power>basePower) break;
                z=step.z;
            }
            return z;
        }

        /// <summary>Lustre extension: the one Z power Ultra Sun gives multi-hit moves of this power per hit and hit counts; 0: it
        /// has none, or its moves disagree.</summary>
        internal static int ZHits(int power,int fewest,int most)
        {
            _=Rows;
            return hitGroups.TryGetValue((power,fewest,most),out int z) ? z : 0;
        }

        /// <summary>Lustre extension: a later variable-power move's Z power from its Gen 7 group; 0: none.</summary>
        internal static int ZVariable(int move)
        {
            _=Rows;
            return variable.TryGetValue(move,out int z) ? z : 0;
        }

        static bool IsSignatureCrystal(int item) =>
            item is 794 or >=798 and <=806 or 836 or >=921 and <=926;

        /// <summary>A Mega Stone, Primal orb or Z-Crystal (any table row's item, or a crystal).</summary>
        public static bool IsGimmickItem(int item)
        {
            if (item == 0) return false;
            if (IsCrystal(item)) return true;
            foreach (var r in Rows)
                if (r.item == item && (r.kind == Kind.Mega || r.kind == Kind.Ultra || r.kind == Kind.Primal)) return true;
            return false;
        }

        public static bool IsCrystal(int item) => item is >=776 and <=793 || IsSignatureCrystal(item);

        /// <summary>The item can never be taken from or given to this species (Knock Off, Trick, Thief, Bestow, Fling, Sticky Hold,
        /// Pickpocket): its own Mega Stone or any held Z-Crystal. The orbs are already
        /// protected by the game.</summary>
        public static bool IsBoundItem(int species, int item)
        {
            if (item == 0)
                return false;
            if (IsCrystal(item)) return true;
            foreach (var r in Rows)
                if ((r.kind == Kind.Mega || r.kind == Kind.Ultra) && r.species == species && r.item == item)
                    return true;
            return false;
        }
    }
}
#endif
