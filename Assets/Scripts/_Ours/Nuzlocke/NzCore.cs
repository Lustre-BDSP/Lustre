#if !SWITCH
// Nuzlocke mode: settings, run state and the per-Pokemon mark.
// Backported from uDPRE 0.5.15 (namespace Nuzlocke of its player): NzConfig (Load, Apply, Set),
// NzRun (ApplyLoaded, BuildSaveFile, Crc32, Reset), NzMark (Set ...),
// reproduced as read from that build.
//
// The settings file is Lustre_Data/StreamingAssets/uDPRE/nuzlocke.txt (key=value lines; uDPRE's converter writes it, the keys and
// values are listed in tools/uDPRE/converter/udpre/nuzlocke.py). The game reads it once, at the first use.
// The run is kept next to the save as SaveData.bin.nuzlocke: one record a line, fields split by TAB, an "end <crc32>" footer, and a
// "save <crc32> <length>" line pairing it with the save it was written with (a run file of another save is dropped).
// A Pokemon's Nuzlocke state (dead, unusable, retired) is kept in its Palma field: 0x4E5A0000 | MarkReason ("NZ" + reason).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Pml.PokePara;
using UnityEngine;

namespace Nuzlocke
{
    public enum Permadeath { Box = 0, Release = 1 }
    public enum AreaMode { Place = 0, Zone = 1 }
    public enum KindRule { Area = 0, Free = 1, Banned = 2, Own = 3 }
    public enum NicknameRule { Always = 0, Ask = 1, Off = 2 }
    public enum DupesRule { Off = 0, Species = 1, Line = 2 }
    public enum WhiteoutRule { End = 0, Continue = 1 }
    public enum BattleItems { Any = 0, NoHealing = 1, OneHealing = 2, BallsOnly = 3 }
    public enum PcRule { Any = 0, Once = 1, None = 2 }
    public enum StabRule { Any = 0, NoStab = 1, OnlyStab = 2 }
    public enum StageRule { Any = 0, Single = 1, Nfe = 2, SingleOrNfe = 3 }
    public enum DualRule { Any = 0, Banned = 1, Only = 2 }
    public enum UgRule { Area = 0, Hideaway = 1, Free = 2, Banned = 3 }
    public enum ObtainKind { Capture = 0, Gift = 1, GiftEgg = 2, BredEgg = 3, Hatch = 4, Starter = 5, Trade = 6, MysteryGift = 7 }
    public enum EncKind { None = 0, Walk = 1, Water = 2, Rod = 3, Honey = 4, Static = 5, Roamer = 6, Underground = 7 }
    public enum MarkReason { None = 0, Dead = 1, Unusable = 2, RetiredStarter = 3, Retired = 4 }
    public enum RunState { None = 0, Active = 1, Lost = 2, Won = 3 }

    public static class NzConfig
    {
        public const string RelativePath = "uDPRE/nuzlocke.txt";
        static bool _loaded;
        public static bool Enabled;
        public static Permadeath Death = Permadeath.Box;
        public static bool GraveyardBox = true;
        public static bool FirstEncounter = true;
        public static AreaMode Areas = AreaMode.Place;
        public static UgRule Underground = UgRule.Area;
        public static bool SeparateMethods;
        public static KindRule Honey = KindRule.Area;
        public static KindRule Statics = KindRule.Area;
        public static KindRule Roamers = KindRule.Area;
        public static NicknameRule Nickname = NicknameRule.Always;
        public static DupesRule Dupes = DupesRule.Line;
        public static bool DupesDead = true;
        public static bool ShinyClause = true;
        public static KindRule Gifts = KindRule.Area;
        public static KindRule Trades = KindRule.Own;            // Own here = "follow the gift rule"
        public static HashSet<int> FreeSpecies = new HashSet<int>();
        public static bool EscapeRetry;
        public static bool Deathless;
        public static WhiteoutRule Whiteout = WhiteoutRule.End;
        public static int Revives;
        public static int Sacrifice;
        public static BattleItems Items = BattleItems.Any;
        public static bool LevelCap;
        public static int CapOffset;
        public static bool CapBossExceed = true;
        public static bool CapBoxOver;
        public static bool SetMode;
        public static PcRule PokeCenter = PcRule.Any;
        public static bool TeamSize;
        public static bool GymLock;
        public static bool ShopHealing = true;
        public static HashSet<int> BannedSpecies = new HashSet<int>();
        public static bool RetireStarter;
        public static HashSet<int> BannedMoves = new HashSet<int>();
        public static bool TmsBanned;
        public static bool TmReusable;
        public static bool HeldItemsBanned;
        public static int MaxPower;
        public static StabRule Stab = StabRule.Any;
        public static bool SuperEffective = true;
        public static StageRule Stages = StageRule.Any;
        public static HashSet<int> TypesBanned = new HashSet<int>();
        public static HashSet<int> TypesOnly = new HashSet<int>();
        public static DualRule DualTypes = DualRule.Any;
        public static bool UniqueTypes;
        public static bool BoxRetire;
        public static bool EncounterOrder;
        public static bool PerfectIvs;
        public static bool MasterBalls;
        public static HashSet<int> Colors = new HashSet<int>();
        public static HashSet<int> Generations = new HashSet<int>();
        public static bool StarterByTid;

        public static bool On { get { Load(); return Enabled; } }

        public static void Load()
        {
            if (_loaded)
                return;
            _loaded = true;
            string path = Path.Combine(Application.streamingAssetsPath, RelativePath);
            if (File.Exists(path))
            {
                // (an unreadable file must not stop the game's options below; Lustre, the uDPRE build lets the exception through)
                try
                {
                    foreach (var w in Apply(File.ReadAllLines(path)))
                        Log("nuzlocke.txt: " + w);
                }
                catch (Exception e)
                {
                    Log("nuzlocke.txt: not read: " + e.Message);
                }
            }
            // the game's options (the start menu's Options page) over the file: its main rules, per game;
            // their defaults are this class's, the rest of the rules stay the file's
            foreach (var d in PcPlatform.PcGameOptions.Defs)
                if (d.Key.StartsWith("nz.", StringComparison.Ordinal))
                    Set(d.Key.Substring(3), PcPlatform.PcGameOptions.Get(d.Key));
            Log((Enabled ? "on" : "off") + " (" + (File.Exists(path) ? path + " and " : "") + "the game's options)");
        }

        /// <summary>The rules again (an option changed in the start menu).</summary>
        public static void Reload()
        {
            _loaded = false;
        }

        // -> the lines it ignored (warnings)
        public static List<string> Apply(IEnumerable<string> lines)
        {
            _loaded = true;
            var warnings = new List<string>();
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#')
                    continue;
                int eq = line.IndexOf('=');
                if (eq <= 0)
                {
                    warnings.Add("ignored line \"" + raw + "\"");
                    continue;
                }
                string key = line.Substring(0, eq).Trim().ToLowerInvariant();
                string v = line.Substring(eq + 1).Trim().ToLowerInvariant();
                if (!Set(key, v))
                    warnings.Add("unknown key \"" + key + "\"");
            }
            return warnings;
        }

        public static void Log(string text)
        {
            UnityEngine.Debug.Log("[Nuzlocke] " + text);
        }

        public static bool Set(string key, string v)
        {
            switch (key)
            {
                case "enabled": Enabled = Bool(v); return true;
                case "permadeath": Death = v == "release" ? Permadeath.Release : Permadeath.Box; return true;
                case "graveyard_box": GraveyardBox = Bool(v); return true;
                case "first_encounter": FirstEncounter = Bool(v); return true;
                case "area_mode": Areas = v == "zone" ? AreaMode.Zone : AreaMode.Place; return true;
                case "underground":
                    Underground = v == "hideaway" ? UgRule.Hideaway : v == "free" ? UgRule.Free : v == "banned" ? UgRule.Banned : UgRule.Area;
                    return true;
                case "methods": SeparateMethods = v == "separate"; return true;
                case "honey": Honey = Kind(v); return true;
                case "static": Statics = Kind(v); return true;
                case "roamers": Roamers = Kind(v); return true;
                case "nickname": Nickname = v == "off" ? NicknameRule.Off : v == "ask" ? NicknameRule.Ask : NicknameRule.Always; return true;
                case "dupes": Dupes = v == "off" ? DupesRule.Off : v == "species" ? DupesRule.Species : DupesRule.Line; return true;
                case "dupes_dead": DupesDead = Bool(v); return true;
                case "shiny_clause": ShinyClause = Bool(v); return true;
                case "gifts": Gifts = Kind(v); return true;
                case "trades": Trades = v == "gifts" ? KindRule.Own : Kind(v); return true;
                case "free_species": Numbers(v, FreeSpecies); return true;
                case "escape_retry": EscapeRetry = Bool(v); return true;
                case "deathless": Deathless = Bool(v); return true;
                case "whiteout": Whiteout = v == "continue" ? WhiteoutRule.Continue : WhiteoutRule.End; return true;
                case "revives": Revives = Int(v, 0, 99); return true;
                case "sacrifice": Sacrifice = Int(v, 0, 6); return true;
                case "battle_items":
                    Items = v == "no_healing" ? BattleItems.NoHealing : v == "one_healing" ? BattleItems.OneHealing
                        : v == "balls_only" ? BattleItems.BallsOnly : BattleItems.Any;
                    return true;
                case "level_cap": LevelCap = v == "hard" || v == "1"; return true;
                case "cap_offset": CapOffset = Int(v, 0, 99); return true;
                case "cap_boss_exceed": CapBossExceed = Bool(v); return true;
                case "cap_box_over": CapBoxOver = Bool(v); return true;
                case "set_mode": SetMode = Bool(v); return true;
                case "pokecenter": PokeCenter = v == "once" ? PcRule.Once : v == "none" ? PcRule.None : PcRule.Any; return true;
                case "team_size": TeamSize = Bool(v); return true;
                case "gym_lock": GymLock = Bool(v); return true;
                case "shop_healing": ShopHealing = Bool(v); return true;
                case "banned_species": Numbers(v, BannedSpecies); return true;
                case "starter": RetireStarter = v == "retire"; return true;
                case "banned_moves": Numbers(v, BannedMoves); return true;
                case "tms": TmsBanned = v == "banned"; return true;
                case "tm_reusable": TmReusable = Bool(v); return true;
                case "held_items": HeldItemsBanned = v == "banned"; return true;
                case "max_power": MaxPower = Int(v, 0, 999); return true;
                case "stab": Stab = v == "no_stab" ? StabRule.NoStab : v == "only_stab" ? StabRule.OnlyStab : StabRule.Any; return true;
                case "super_effective": SuperEffective = Bool(v); return true;
                case "stages":
                    Stages = v == "single" ? StageRule.Single : v == "nfe" ? StageRule.Nfe : v == "single_or_nfe" ? StageRule.SingleOrNfe
                        : StageRule.Any;
                    return true;
                case "types_banned": Numbers(v, TypesBanned); return true;
                case "types_only": Numbers(v, TypesOnly); return true;
                case "dual_types": DualTypes = v == "banned" ? DualRule.Banned : v == "only" ? DualRule.Only : DualRule.Any; return true;
                case "unique_types": UniqueTypes = Bool(v); return true;
                case "box_retire": BoxRetire = Bool(v); return true;
                case "encounter_order": EncounterOrder = Bool(v); return true;
                case "perfect_ivs": PerfectIvs = Bool(v); return true;
                case "master_balls": MasterBalls = Bool(v); return true;
                case "colors": Numbers(v, Colors); return true;
                case "generations": Numbers(v, Generations); return true;
                case "starter_by_tid": StarterByTid = Bool(v); return true;
            }
            return false;
        }

        public static bool Bool(string v)
        {
            return v == "1" || v == "on" || v == "yes" || v == "true";
        }

        public static KindRule Kind(string v)
        {
            if (v == "free") return KindRule.Free;
            if (v == "banned") return KindRule.Banned;
            return v == "own" ? KindRule.Own : KindRule.Area;
        }

        public static int Int(string v, int min, int max)
        {
            int n;
            if (!int.TryParse(v, out n) || n < min)
                return min;
            return n > max ? max : n;
        }

        static readonly char[] NumberSeparators = { ',', ' ', ';' };

        public static void Numbers(string v, HashSet<int> set)
        {
            set.Clear();
            foreach (var part in v.Split(NumberSeparators, StringSplitOptions.RemoveEmptyEntries))
            {
                int n;
                if (int.TryParse(part, out n))
                    set.Add(n);
            }
        }
    }

    public class NzArea
    {
        public string Key;
        public string Status;      // "caught" | "used"
        public int MonsNo;
        public int Form;
        public string Result;
        public string Name;
    }

    public class NzDeath
    {
        public int MonsNo;
        public int Form;
        public int Level;
        public string Nick;
        public string Place;
        public string Cause;
        public ulong Id;           // NzRun.Identity of the dead Pokemon
    }

    public static class NzRun
    {
        public const string FileSuffix = ".nuzlocke";
        public static RunState State;
        public static int StartBadges;
        public static int RevivesUsed;
        public static int RevivesEarned;
        public static int Sacrificed;
        public static int LastCap = -1;
        public static bool FirstCatchDone;
        public static bool StartedAfterClear;
        public static int Graveyard = -1;
        public static ulong Starter;
        public static List<NzArea> Areas = new List<NzArea>();
        public static HashSet<int> Owned = new HashSet<int>();
        public static List<NzDeath> Deaths = new List<NzDeath>();
        public static HashSet<int> PcUsed = new HashSet<int>();
        public static List<ulong> Order = new List<ulong>();
        public static List<ulong> NeedNickname = new List<ulong>();
        public static List<string> Messages = new List<string>();
        static uint[] _crcTable;
        // The run file's version. Something new goes into a line with a new first word: a Lustre that does not know it writes it back as it
        // was. A change to a line that is there raises the version: an older Lustre then neither uses the file nor writes over it.
        const int Version = 1;
        static readonly List<string> Others = new List<string>();        // lines a newer Lustre added, as read
        static bool newer;                                               // the loaded save's file is a newer Lustre's: it stays as it is

        public static bool Active { get { return NzConfig.On && State == RunState.Active; } }

        public static int RevivesLeft { get { return Math.Max(0, NzConfig.Revives + (RevivesEarned - RevivesUsed)); } }

        public static void Reset()
        {
            State = RunState.None;
            Sacrificed = 0;
            RevivesEarned = 0;
            RevivesUsed = 0;
            StartBadges = 0;
            LastCap = -1;
            FirstCatchDone = false;
            StartedAfterClear = false;
            Graveyard = -1;
            NzField.ResetState();
            Starter = 0;
            Areas.Clear();
            Owned.Clear();
            Deaths.Clear();
            PcUsed.Clear();
            Order.Clear();
            NeedNickname.Clear();
            Messages.Clear();
            Others.Clear();
            newer = false;
        }

        public static NzArea Area(string key, bool create)
        {
            foreach (var a in Areas)
                if (a.Key == key)
                    return a;
            if (!create)
                return null;
            var area = new NzArea { Key = key };
            Areas.Add(area);
            return area;
        }

        // (personal random << 32) | ID: tells one Pokemon from another across boxes, trades and saves
        public static ulong Identity(CoreParam pp)
        {
            return ((ulong)pp.GetPersonalRnd() << 32) | pp.GetID();
        }

        public static void Say(string text)
        {
            if (!string.IsNullOrEmpty(text))
                Messages.Add(text);
        }

        /// <summary>A run file of a newer Lustre, which this one cannot read.</summary>
        public static bool Newer(byte[] file)
        {
            if (file == null) return false;
            string first = Encoding.UTF8.GetString(file, 0, Math.Min(file.Length, 32)).Split('\n')[0];
            return first.StartsWith("NZLK\t", StringComparison.Ordinal) && P(first.Substring(5).Split('\t')[0]) > Version;
        }

        // the run file to write next to the save (null: Nuzlocke is off and no run exists, or the file there is a newer Lustre's)
        public static byte[] BuildSaveFile(byte[] save)
        {
            if (newer || State == RunState.None && !NzConfig.On && Others.Count == 0)
                return null;
            var sb = new StringBuilder();
            Line(sb, new[] { "NZLK", N(Version) });
            if (save != null)
                Line(sb, new[] { "save", Crc32(save, save.Length).ToString("x8", CultureInfo.InvariantCulture),
                    save.Length.ToString(CultureInfo.InvariantCulture) });
            Line(sb, new[] { "state", State.ToString().ToLowerInvariant() });
            Line(sb, new[] { "info", N(StartBadges), N(RevivesUsed), N(RevivesEarned), N(Sacrificed), N(LastCap),
                FirstCatchDone ? "1" : "0", StartedAfterClear ? "1" : "0", N(Graveyard) });
            if (Starter != 0)
                Line(sb, new[] { "starter", Hex((uint)(Starter >> 32)), Hex((uint)Starter) });
            foreach (var a in Areas)
                Line(sb, new[] { "area", a.Key, a.Status, N(a.MonsNo), N(a.Form), a.Result, a.Name, NzRules.SpeciesName(a.MonsNo) });
            foreach (var m in Owned)
                Line(sb, new[] { "owned", N(m) });
            foreach (var d in Deaths)
                Line(sb, new[] { "death", N(d.MonsNo), N(d.Form), N(d.Level), d.Nick, d.Place, d.Cause, NzRules.SpeciesName(d.MonsNo),
                    Hex((uint)(d.Id >> 32)) + Hex((uint)d.Id) });
            foreach (var p in PcUsed)
                Line(sb, new[] { "pc", N(p) });
            foreach (var o in Order)
                Line(sb, new[] { "order", Hex((uint)(o >> 32)), Hex((uint)o) });
            foreach (var n in NeedNickname)
                Line(sb, new[] { "nick", Hex((uint)(n >> 32)), Hex((uint)n) });
            foreach (var m in Messages)
                Line(sb, new[] { "msg", m });
            foreach (var line in Others)
                sb.Append(line).Append('\n');
            byte[] body = Encoding.UTF8.GetBytes(sb.ToString());
            byte[] end = Encoding.UTF8.GetBytes("end\t" + Hex(Crc32(body, body.Length)) + "\n");
            var file = new byte[body.Length + end.Length];
            Buffer.BlockCopy(body, 0, file, 0, body.Length);
            Buffer.BlockCopy(end, 0, file, body.Length, end.Length);
            return file;
        }

        // reads the run file loaded with the save (null / damaged / another save's: the run is reset)
        // (a record with too few fields - a hand-edited file that still passes the checksum - must not interrupt the save load that
        // called this: the run is reset instead; Lustre, the uDPRE build lets the exception through)
        public static void ApplyLoaded(byte[] file, uint saveCrc, int saveLength)
        {
            try
            {
                ParseLoaded(file, saveCrc, saveLength);
            }
            catch (Exception e)
            {
                Reset();
                NzConfig.Log("the run file is damaged - a new run starts: " + e.Message);
            }
        }

        static void ParseLoaded(byte[] file, uint saveCrc, int saveLength)
        {
            Reset();
            if (file == null)
                return;
            if (Newer(file))
            {
                NzConfig.Log("the run file is a newer Lustre's - not read, left as it is");
                newer = true;
                return;
            }
            string text = Encoding.UTF8.GetString(file);
            int end = text.LastIndexOf("end\t", StringComparison.Ordinal);
            if (end < 0 || !text.StartsWith("NZLK\t", StringComparison.Ordinal))
                return;
            byte[] body = Encoding.UTF8.GetBytes(text.Substring(0, end));
            string[] foot = text.Substring(end).Trim().Split('\t');
            if (foot.Length < 2 || foot[1] != Hex(Crc32(body, body.Length)))
                return;
            bool paired = false;
            foreach (var line in text.Substring(0, end).Split('\n'))
            {
                if (line.Length == 0)
                    continue;
                string[] f = line.Split('\t');
                switch (f[0])
                {
                    case "save":
                        paired = f.Length > 2 && f[1] == Hex(saveCrc) && P(f[2]) == saveLength;
                        break;
                    case "state":
                        State = f[1] == "active" ? RunState.Active : f[1] == "lost" ? RunState.Lost : f[1] == "won" ? RunState.Won : RunState.None;
                        break;
                    case "info":
                        StartBadges = P(f[1]);
                        RevivesUsed = P(f[2]);
                        RevivesEarned = P(f[3]);
                        Sacrificed = P(f[4]);
                        LastCap = P(f[5]);
                        FirstCatchDone = f[6] == "1";
                        StartedAfterClear = f.Length >= 8 && f[7] == "1";
                        Graveyard = f.Length >= 9 ? P(f[8]) : -1;
                        break;
                    case "starter":
                        Starter = Id(f[1], f[2]);
                        break;
                    case "area":
                        Areas.Add(new NzArea { Key = f[1], Status = f[2], MonsNo = P(f[3]), Form = P(f[4]), Result = f[5], Name = f[6] });
                        break;
                    case "owned":
                        Owned.Add(P(f[1]));
                        break;
                    case "death":
                        Deaths.Add(new NzDeath
                        {
                            MonsNo = P(f[1]), Form = P(f[2]), Level = P(f[3]), Nick = f[4], Place = f[5], Cause = f[6],
                            Id = f.Length >= 9 && f[8].Length == 16 ? Id(f[8].Substring(0, 8), f[8].Substring(8)) : 0
                        });
                        break;
                    case "pc":
                        PcUsed.Add(P(f[1]));
                        break;
                    case "order":
                        Order.Add(Id(f[1], f[2]));
                        break;
                    case "nick":
                        NeedNickname.Add(Id(f[1], f[2]));
                        break;
                    case "msg":
                        Messages.Add(f[1]);
                        break;
                    case "NZLK":
                        break;
                    default:
                        Others.Add(line);
                        break;
                }
            }
            if (!paired)
            {
                NzConfig.Log("the run file belongs to another save - a new run starts");
                Reset();
            }
        }

        public static void Line(StringBuilder sb, string[] fields)
        {
            for (int i = 0; i < fields.Length; i++)
            {
                if (i > 0)
                    sb.Append('\t');
                sb.Append(Clean(fields[i]));
            }
            sb.Append('\n');
        }

        public static string Clean(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "";
            return s.Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ');
        }

        public static string N(int v)
        {
            return v.ToString(CultureInfo.InvariantCulture);
        }

        public static string Hex(uint v)
        {
            return v.ToString("x8", CultureInfo.InvariantCulture);
        }

        public static int P(string s)
        {
            int v;
            return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        public static ulong Id(string rnd, string id)
        {
            uint hi, lo;
            uint.TryParse(rnd, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out hi);
            uint.TryParse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out lo);
            return ((ulong)hi << 32) | lo;
        }

        public static uint Crc32(byte[] bytes, int length)
        {
            if (_crcTable == null)
            {
                var t = new uint[256];
                for (uint i = 0; i < 256; i++)
                {
                    uint c = i;
                    for (int k = 0; k < 8; k++)
                        c = (c & 1) != 0 ? (c >> 1) ^ 0xEDB88320u : c >> 1;
                    t[i] = c;
                }
                _crcTable = t;
            }
            uint crc = 0xFFFFFFFFu;
            int n = Math.Min(length, bytes.Length);
            for (int i = 0; i < n; i++)
                crc = (crc >> 8) ^ _crcTable[(bytes[i] ^ crc) & 0xFF];
            return ~crc;
        }
    }

    public static class NzMark
    {
        public const uint Magic = 0x4E5A0000;

        public static MarkReason Reason(CoreParam pp)
        {
            if (pp == null || pp.IsNull())
                return MarkReason.None;
            uint v = pp.GetPalma();
            return (v & 0xFFFF0000) == Magic ? (MarkReason)(v & 0xFFFF) : MarkReason.None;
        }

        public static bool IsMarked(CoreParam pp) { return Reason(pp) != MarkReason.None; }

        public static bool IsDead(CoreParam pp) { return Reason(pp) == MarkReason.Dead; }

        public static void Set(CoreParam pp, MarkReason r) { pp.SetPalma((uint)r | Magic); }

        public static void Clear(CoreParam pp) { pp.SetPalma(0); }

        // a dead Pokemon keeps 0 HP (no healing, Pokemon Center included) while a run is active
        public static bool KeepFainted(CoreParam pp) { return NzRun.Active && IsDead(pp); }

        public static string Why(CoreParam pp)
        {
            switch (Reason(pp))
            {
                case MarkReason.Dead: return "it is dead";
                case MarkReason.Unusable: return "your rules do not allow it";
                case MarkReason.RetiredStarter: return "it retired as your starter";
                case MarkReason.Retired: return "it was boxed (box rule)";
            }
            return "";
        }
    }
}
#endif
