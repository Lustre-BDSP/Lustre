// PC platform layer: Ultra Sun and Let's Go battle messages to Lustre's label and tag layout.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal static class MegaMessages
    {
        public static readonly (string source, string destination)[] Languages = {
            ("JPN","jpn"), ("JPN_KANJI","jpn_kanji"), ("English","english"), ("French","french"),
            ("Italian","italian"), ("German","german"), ("Spanish","spanish"), ("Korean","korean"),
            ("Simp_Chinese","simp_chinese"), ("Trad_Chinese","trad_chinese")
        };
        // BDSP's battle text also lacks Illusion_Break (BTL_STRID_SET 646-649; BDSP has no Zoroark, so its own break path and
        // the Z-Move's, as Ultra Sun shows it, read a missing label): imported like the Mega lines.
        // The Z-Power lines (ZenryokuPower, AuraEffect_*, AuraReqWaza_*) are not in BDSP's battle text; BDSP keeps only their
        // label names (BTL_STRID_SET 1688-1843), each with base/_Y/_E/_T like the Mega lines.
        static readonly string[] Families = { "MegaEvoStart", "MegaEvo", "MegaRayquazaEvoStart", "MegaRayquazaEvo",
            "UltraBurstStart", "UltraBurst", "AlphaForm", "OmegaForm", "ZenryokuPower", "AuraEffect", "AuraReqWaza", "Illusion_Break" };
        static bool HasPartnerLine(int family) => family is < 6 or > 7;
        const string Prefix = "BTL_STRID_SET_";

        // Ultra Sun's battle set messages (common message file 15) number the Z-Power lines as Let's Go does: 39 groups from
        // line 1680, each base/_Y/_E and a Totem line BDSP has no use for. BDSP's ids for these labels are 8 higher.
        const int UltraBattleFile = 15, ZFirst = 1680;
        static readonly string[] ZGroups = ZGroupNames().ToArray();
        static IEnumerable<string> ZGroupNames()
        {
            yield return "ZenryokuPower";
            yield return "AuraEffect_None";
            yield return "AuraEffect_Rankup_Critical";
            string[] levels = { "Rankup", "RankupLv2", "RankupLv3" };
            foreach (string level in levels)
            foreach (string stat in new[] { "ATK", "DEF", "SPATK", "SPDEF", "AGI", "HIT", "AVOID" })
                yield return "AuraEffect_" + level + "_" + stat;
            foreach (string level in levels) yield return "AuraEffect_" + level + "_Multi5";
            foreach (string effect in new[] { "RankRecover", "HPRecover", "FriendHPRecover", "FriendHPRecover_Receive", "Konoyubitomare" })
                yield return "AuraEffect_" + effect;
            foreach (string move in new[] { "Yubiwohuru", "Oumugaesi", "Sizennotikara", "Nekonote", "Sakidori", "Negoto", "Manekko" })
                yield return "AuraReqWaza_" + move;
        }

        // Ultra Sun numbers its battle lines as Let's Go does: the label and line of each Mega, Primal, Ultra Burst and Z-Power
        // line it has (its fourth line of a group, for a Totem, is left out).
        static IEnumerable<(string name, int line)> UltraLines()
        {
            string[] ends = { "", "_Y", "_E" };
            foreach (var (family, first) in new[] { ("MegaEvoStart", 1564), ("MegaEvo", 1568), ("MegaRayquazaEvoStart", 1672),
                ("MegaRayquazaEvo", 1676), ("UltraBurstStart", 1942), ("UltraBurst", 1946) })
                for (int v = 0; v < ends.Length; v++) yield return (family + ends[v], first + v);
            for (int v = 0; v < ends.Length; v++) yield return ("AlphaForm" + ends[v] + "_00", 1666 + v);
            for (int v = 0; v < ends.Length; v++) yield return ("OmegaForm" + ends[v] + "_01", 1669 + v);
            for (int v = 0; v < ends.Length; v++) yield return ("Illusion_Break" + ends[v], 638 + v);
            for (int g = 0; g < ZGroups.Length; g++)
            for (int v = 0; v < ends.Length; v++) yield return (ZGroups[g] + ends[v], ZFirst + 4 * g + v);
        }

        // Ultra Sun's lines for a language, null when it lacks the language.
        static List<(string name, ushort[] line)> ReadUltra(string ultra, string language)
        {
            int index = Array.FindIndex(Languages, l => l.source == language);
            byte[] data = string.IsNullOrEmpty(ultra) || index < 0 ? null : UltraEffects.UltraText(ultra, index, UltraBattleFile);
            if (data == null) return null;
            if (data.Length < 16 || BitConverter.ToUInt16(data, 2) < 1950)
                throw new InvalidDataException("Ultra Sun battle messages lack the Mega and Z-Power lines for " + language);
            var lines = new List<(string, ushort[])>();
            foreach (var (name, i) in UltraLines())
            {
                var line = FromUltra(Decode(data, i));
                // Every one of these lines names the Pokemon; anything else means another layout.
                if (!Codes(line).Contains(0x102))
                    throw new InvalidDataException("Unexpected Ultra Sun battle message layout for " + language);
                lines.Add((name, line));
            }
            return lines;
        }

        // The variable codes of a decoded line.
        static IEnumerable<int> Codes(ushort[] line)
        {
            for (int i = 0; i < line.Length && line[i] != 0; i++)
                if (line[i] == 16 && i + 2 < line.Length)
                {
                    yield return line[i + 2];
                    i += 1 + line[i + 1];
                }
        }

        // 3DS text uses private characters where Let's Go uses Unicode (the narrow no-break space of French punctuation).
        static ushort[] FromUltra(ushort[] line)
        {
            for (int i = 0; i < line.Length && line[i] != 0; i++)
            {
                if (line[i] == 16) { if (i + 1 < line.Length) i += 1 + line[i + 1]; continue; }
                line[i] = line[i] switch { 0xe07f => 0x202f, 0xe08d => 0x2026, 0xe08e => 0x2642, 0xe08f => 0x2640, _ => line[i] };
            }
            return line;
        }

        // The Mega, Primal, Ultra Burst and Z-Power lines of a labelled message file (Let's Go, Z-A), the Totem lines left out.
        static List<(string name, ushort[] line)> ReadLabelled(byte[] table, byte[] data, string language)
        {
            using var labels = new BinaryReader(new MemoryStream(table));
            int count = BitConverter.ToUInt16(data, 2);
            // The label table may have one trailing sentinel with no message.
            string magic = Encoding.ASCII.GetString(labels.ReadBytes(4));
            int labelCount = labels.ReadInt32();
            if (magic != "AHTB" || (labelCount != count && labelCount != count + 1))
                throw new InvalidDataException("Mismatched message and label counts for " + language);
            var lines = new List<(string, ushort[])>();
            for (int i = 0; i < count; i++)
            {
                labels.ReadUInt64();
                string name = Encoding.UTF8.GetString(labels.ReadBytes(labels.ReadUInt16())).TrimEnd((char)0);
                if (!name.StartsWith(Prefix, StringComparison.Ordinal) || name.EndsWith("_N", StringComparison.Ordinal)) continue;
                string suffix = name.Substring(Prefix.Length);
                if (Family(suffix) >= 0) lines.Add((suffix, Decode(data, i)));
            }
            return lines;
        }

        static int Family(string suffix) =>
            Array.FindIndex(Families, f => suffix == f || suffix.StartsWith(f + "_", StringComparison.Ordinal));

        // Converted rows in source order. A partner trainer has its own variant in BDSP only (and in Z-A): where the source has
        // none, it is a copy of the base line. Departure: BDSP's own partner lines name the partner ("<trainer>'s <Pokemon>",
        // Kizunahenge_T); a copy does not. Z-A's own partner lines are used where Z-A is supplied (Append), except the Mega
        // start, whose Z-A line names the held stone as argument 2, which BDSP's start line is not given.
        static List<(string name, Row row, bool copy)> ToRows(List<(string name, ushort[] line)> lines, Row template, double width, string language)
        {
            if (lines == null) return null;
            int grammar = GrammarGroup(language);
            bool kana = language == "JPN";
            var own = new HashSet<string>(lines.Select(l => l.name));
            var rows = new List<(string, Row, bool)>();
            foreach (var (name, line) in lines)
            {
                rows.Add((name, ConvertLine(line, Prefix + name, 0, template, width, grammar: grammar, kana: kana), false));
                if (HasPartnerLine(Family(name)) && !name.EndsWith("_Y", StringComparison.Ordinal) &&
                    !name.EndsWith("_E", StringComparison.Ordinal) && !name.EndsWith("_T", StringComparison.Ordinal) && !own.Contains(name + "_T"))
                    rows.Add((name + "_T", ConvertLine(line, Prefix + name + "_T", 0, template, width, grammar: grammar, kana: kana), true));
            }
            return rows;
        }

        internal static ushort[] Decode(byte[] data, int i)
        {
            if ((uint)i >= BitConverter.ToUInt16(data, 2)) throw new InvalidDataException("Missing message " + i);
            int section = BitConverter.ToInt32(data, 12);
            int ptr = checked(section + 4 + 8 * i);
            int pos = checked(section + BitConverter.ToInt32(data, ptr));
            var line = new ushort[BitConverter.ToUInt16(data, ptr + 4)];
            ushort mask = unchecked((ushort)(0x7c89 + i * 0x2983));
            for (int j = 0; j < line.Length; j++)
            {
                line[j] = (ushort)(BitConverter.ToUInt16(data, checked(pos + 2 * j)) ^ mask);
                mask = unchecked((ushort)((mask << 3) | (mask >> 13)));
            }
            return line;
        }

        // BDSP's grammar group of a language: its article tags and its plural forms (0x11xx) belong to it.
        internal static int GrammarGroup(string language) => language switch {
            "English" => 0x13, "French" => 0x14, "Italian" => 0x15, "German" => 0x16, "Spanish" => 0x17, "Korean" => 0x19, _ => 0 };

        // Gen 7 / Switch text variables to BDSP tags. A variable's argument is remapped to the one the battle code passes
        // (argument, by default: the trainer 10, the Pokemon 0, the held Mega Stone 2, any other name 1). Grammar variables
        // become BDSP's grammar tags, as in its own labels (checked against Ultra Sun's lines of the same labels):
        // 0x1002 forces grammar form 3 on the next name and its article; an article 0x13xx-0x18xx is tag (low byte + 3) of
        // that group, its parameter the argument of the name it precedes; a Korean particle 0x19xx keeps its kind as the
        // parameter; a plural form 0x11xx (with the language's group) carries its singular and plural endings as tag words.
        // Line control, for a line that is not plain: a break is a new row of the window, 0xBE00 before it makes it a scrolled one
        // (a third row would lie outside the two-row window), 0xBE01 a new page, 0xBE02 a pause. 0xBD06 marks a line whose rows the
        // game joins again as far as the names leave room: BDSP's battle_oneline style (controlID 1), which takes the breaks as
        // places where the line may break. kana: a furigana mark (0xFF01) puts the reading in place of the kanji after it, for BDSP's
        // kana language; elsewhere the kanji stay and the reading is dropped.
        internal static Row ConvertLine(ushort[] line, string name, int index, Row template, double width, bool commander = false,
            bool plain = false, Func<int, int, int> argument = null, int grammar = 0, bool kana = false)
        {
            int nextBreak = 1;
            bool joined = false;
            var words = new List<object>();
            var tags = new List<object>();
            var text = new StringBuilder();
            void Word(int slot, string str) => words.Add(new Row {
                ["patternID"] = slot < 0 ? 0 : 5, ["eventID"] = 0, ["tagIndex"] = slot,
                ["tagValue"] = 0f, ["str"] = str, ["strWidth"] = slot < 0 ? Math.Round(width * str.Length, 3) : -1
            });
            void Flush()
            {
                if (text.Length == 0) return;
                var pieces = text.ToString().Split('\n');
                text.Clear();
                for (int i = 0; i < pieces.Length; i++)
                {
                    if (i != 0 && words.Count > 0)
                    {
                        // BDSP never breaks on a tag word: a break right after a tag ends an empty text word.
                        if ((int)((Row)words[words.Count - 1])["patternID"] == 5) Word(-1, "");
                        var last = (Row)words[words.Count - 1];
                        last["eventID"] = nextBreak;
                        nextBreak = 1;
                        if ((int)last["patternID"] == 0) last["patternID"] = 7;
                    }
                    if (pieces[i].Length > 0 || i != 0) Word(-1, pieces[i]);
                }
            }
            // The trainer is encoded as battler argument 0 plus 10. Tag words hold the slot in the tag array, distinct from the
            // argument index. 0x107 is a move name (AuraReqWaza_*: the move a calling move turned into a Z-Move). In the Mega
            // start lines of Ultra Sun and Z-A the held stone is slot 2, the Key Stone slot 3 (Let's Go: slot 1).
            int Arg(int code, int operand) => argument?.Invoke(code, operand) ?? code switch {
                0x100 => 10, 0x102 => commander ? operand : 0, 0x109 or 0x10a when operand == 2 => 2,
                0x101 or 0x107 or 0x109 or 0x10a or 0x10b => 1, _ => -1 };
            // The variable a grammar tag refers to, by its slot.
            var slots = new Dictionary<int, int>();
            for (int i = 0; i < line.Length && line[i] != 0; i++)
                if (line[i] == 16 && i + 2 < line.Length)
                {
                    if (line[i + 2] < 0x1000 && line[i + 1] > 1 && i + 3 < line.Length) slots.TryAdd(line[i + 3], line[i + 2]);
                    i += 1 + line[i + 1];
                }
            int Add(Row tag)
            {
                tags.Add(tag);
                return tags.Count - 1;
            }
            Row Tag(int arg, int group, int id, int pattern, int article, int parameter, int form, List<object> forms = null) => new Row {
                ["tagIndex"] = arg, ["groupID"] = group, ["tagID"] = id, ["tagPatternID"] = pattern, ["forceArticle"] = article,
                ["tagParameter"] = parameter, ["tagWordArray"] = forms ?? new List<object>(), ["forceGrmID"] = form };
            int pendingForm = 0;
            for (int i = 0; i < line.Length && line[i] != 0;)
            {
                int c = line[i++];
                if (c != 16) { text.Append((char)c); continue; }
                Flush();
                if (i >= line.Length || line[i] == 0 || i + 1 + line[i] > line.Length)
                    throw new InvalidDataException("Invalid text variable in " + name);
                int count = line[i];
                int code = line[i + 1];
                int operand = count > 1 ? line[i + 2] : 0;
                int extra = count > 2 ? line[i + 3] : 0;
                i += 1 + count;
                if (code == 0xff01 && kana && count == 3 + operand + extra)
                {
                    // {kanji length, reading length, the kanji, the reading} and then the kanji again as text
                    for (int k = 0; k < extra; k++) text.Append((char)line[i - extra + k]);
                    for (int k = 0; k < operand && i < line.Length && line[i] != 0 && line[i] != 16; k++) i++;
                    continue;
                }
                if (plain) continue;
                if (code is 0xbe00 or 0xbe01)
                {
                    if (i < line.Length && line[i] == '\n') nextBreak = code == 0xbe00 ? 4 : 3;
                    continue;
                }
                if (code == 0xbe02 && words.Count > 0)
                {
                    if ((int)((Row)words[words.Count - 1])["patternID"] == 5) Word(-1, "");
                    var paused = (Row)words[words.Count - 1];
                    paused["patternID"] = 7; paused["eventID"] = 2; paused["tagValue"] = operand / 100f;
                    continue;
                }
                if (code == 0xbd06) { joined = true; continue; }
                int group = code >> 8;
                if (code == 0x1002) { pendingForm = 3; continue; }
                if (group is >= 0x13 and <= 0x18)
                {
                    // An article: BDSP forces it for a person's or Pokemon's name in French, always in Italian, for the
                    // Spanish contracted form (6), never in English.
                    if (!slots.TryGetValue(operand, out int named) || Arg(named, operand) < 0) continue;
                    bool force = group switch { 0x14 => named is 0x100 or 0x102, 0x15 => true, 0x17 => (code & 255) == 6, _ => false };
                    // (BDSP folds the French plural definite article 0x1403 into 0x1401's tag.)
                    int article = code == 0x1403 ? 4 : (code & 255) + 3;
                    Word(Add(Tag(-1, group, article, 5, force ? 1 : 0, Arg(named, operand), pendingForm)), "");
                    continue;
                }
                if (group == 0x19)
                {
                    Word(Add(Tag(-1, group, code & 255, 5, 0, operand, 0)), "");
                    continue;
                }
                if (group == 0x11 && grammar != 0)
                {
                    // The endings follow in the text, their lengths two to a parameter, low byte first: singular and plural, or (0x1102)
                    // masculine and feminine singular, then plural.
                    int at = i;
                    var endings = new List<object>();
                    foreach (int n in Enumerable.Range(0, 2 * (count - 2)).Select(k => line[i - count + 2 + k / 2] >> (k % 2 * 8) & 255).ToArray())
                    {
                        var ending = new StringBuilder();
                        for (int k = 0; k < n; k++)
                        {
                            if (at >= line.Length || line[at] == 0 || line[at] == 16)
                                throw new InvalidDataException("Invalid plural form in " + name);
                            ending.Append((char)line[at++]);
                        }
                        endings.Add(ending.ToString());
                    }
                    if (!slots.TryGetValue(operand, out int counted) || Arg(counted, operand) < 0) continue;
                    i = at;
                    Word(Add(Tag(-1, grammar, code & 255, 5, 0, Arg(counted, operand), 0, endings)), "");
                    continue;
                }
                int arg = Arg(code, operand);
                if (arg < 0) continue;
                int id = code & 255, form = pendingForm;
                pendingForm = 0;
                int slot = tags.FindIndex(t => (int)((Row)t)["tagIndex"] == arg && (int)((Row)t)["tagID"] == id &&
                    (int)((Row)t)["groupID"] == 1 && (int)((Row)t)["forceGrmID"] == form);
                if (slot < 0) slot = Add(Tag(arg, 1, id, 0, 0, 0, form));
                Word(slot, "");
            }
            Flush();
            if (words.Count == 0) Word(-1, "");
            ((Row)words[words.Count - 1])["eventID"] = 7;
            var row = new Row(template) { ["labelIndex"] = index, ["arrayIndex"] = index, ["labelName"] = name,
                ["wordDataArray"] = words, ["tagDataArray"] = tags };
            if (!plain && template.TryGetValue("styleInfo", out var look) && look is Row style)
                row["styleInfo"] = new Row(style) { ["controlID"] = joined ? 1 : 0 };
            return row;
        }

        // ---- two rows a page ----
        // BDSP's message window shows two rows. None of its own lines has a third without scrolling, and a row of theirs, its names at their
        // longest, stays within 960 units. Newer games break English, French, Italian and Spanish lines anywhere, down to one word a row,
        // and join them again on screen (0xBD06). Such a line, and any imported one with a third row, is filled again to BDSP's width with
        // the longest names in it; what does not fit two rows scrolls. It keeps the battle_oneline style, so with shorter names the window
        // still joins its rows. Lines without spaces between words (Japanese, Chinese) and Korean and German ones keep their authors'
        // breaks: a third row scrolls there too, as BDSP's two-trainer lines do.
        internal const double RowWidth = 960;
        static readonly HashSet<string> Refilled = new HashSet<string> { "English", "French", "Italian", "Spanish" };

        /// <summary>The widest name of each kind in a language's own tables, by tag id: trainers and Pokemon (the longest species), abilities,
        /// moves, items. roots: the data folders, the first that has a bundle counts.</summary>
        internal static Dictionary<int, double> NameWidths(string destination, params string[] roots)
        {
            var widths = new Dictionary<int, double>();
            string prefix = destination + "_ss_";
            void Measure(string bundle, params string[] tables)
            {
                string root = roots.First(r => r != null && File.Exists(Path.Combine(r, "romfs/Data/StreamingAssets/AssetAssistant/Message", bundle)));
                MegaImport.Read(root, "Message/" + bundle, tables.Select(t => prefix + t), data =>
                {
                    foreach (string table in tables)
                    {
                        var rows = ((List<object>)data[prefix + table]["labelDataArray"]).Cast<Row>().ToList();
                        double letter = AverageWidth(rows);
                        // (a dummy row carries a width that is not its text's: no name is wider than its letters by much)
                        double widest = rows.Max(row => ((List<object>)row["wordDataArray"]).Cast<Row>().Sum(w =>
                            Math.Min(Math.Max(0, Convert.ToDouble(w["strWidth"])), 1.3 * letter * ((string)w["str"]).Length)));
                        foreach (int id in table switch { "monsname" => new[] { 0, 1, 2, 12 }, "tokusei" => new[] { 6 }, "wazaname" => new[] { 7 }, _ => new[] { 9, 10 } })
                            widths[id] = widest;
                    }
                });
            }
            Measure("common_msbt", "monsname");
            Measure(destination, "wazaname", "itemname", "tokusei");
            return widths;
        }

        static double WordWidth(Row row, Row word, Dictionary<int, double> names, double letter)
        {
            int slot = Convert.ToInt32(word["tagIndex"]);
            if (slot < 0) return Math.Max(0, Convert.ToDouble(word["strWidth"]));
            var tag = (Row)((List<object>)row["tagDataArray"])[slot];
            if (Convert.ToInt32(tag["groupID"]) == 1) return names.GetValueOrDefault(Convert.ToInt32(tag["tagID"]), names[2]);
            var endings = ((List<object>)tag["tagWordArray"]).Cast<string>().ToList();     // (an article: up to four letters)
            return letter * (endings.Count > 0 ? endings.Max(e => e.Length) : 4);
        }

        /// <summary>The most rows any page of a line has: a break of its own (1) adds one, a page (3) starts again, a scrolled row (4) takes the
        /// place of one.</summary>
        internal static int Rows(Row row)
        {
            int rows = 1, most = 1;
            foreach (Row word in (List<object>)row["wordDataArray"])
            {
                int e = Convert.ToInt32(word["eventID"]);
                rows = e == 1 ? rows + 1 : e == 3 ? 1 : rows;
                most = Math.Max(most, rows);
            }
            return most;
        }

        /// <summary>Every line of a table that has a third row, and the lines `soft` names, filled again (see above).</summary>
        internal static void FitRows(List<object> table, string language, Dictionary<int, double> names, ISet<string> soft = null)
        {
            double letter = AverageWidth(table.Cast<Row>());
            foreach (Row row in table)
            {
                if (Rows(row) <= 2 && soft?.Contains((string)row["labelName"]) != true) continue;
                if (Refilled.Contains(language)) Refill(row, names, letter);
                int breaks = 0;
                foreach (Row word in (List<object>)row["wordDataArray"])
                {
                    int e = Convert.ToInt32(word["eventID"]);
                    if (e == 3) breaks = 0;
                    else if (e == 1 && ++breaks > 1) word["eventID"] = 4;
                }
            }
        }

        static void Refill(Row row, Dictionary<int, double> names, double letter)
        {
            var words = ((List<object>)row["wordDataArray"]).Cast<Row>().ToList();
            if (words.Any(w => Convert.ToInt32(w["eventID"]) is not (0 or 1 or 4 or 7))) return;      // (pages and pauses are the author's)
            // the line as one row, cut at its spaces into pieces that stay whole: a name, its article and the letters that touch them
            var pieces = new List<List<Row>> { new List<Row>() };
            bool Mark(Row word, string marks) => Convert.ToInt32(word["tagIndex"]) < 0 && ((string)word["str"]) is { Length: > 0 } str && str.All(marks.Contains);
            Row Text(string str) => new Row { ["patternID"] = 0, ["eventID"] = 0, ["tagIndex"] = -1, ["tagValue"] = 0f, ["str"] = str,
                ["strWidth"] = Math.Round(letter * str.Length, 3) };
            foreach (var word in words)
            {
                bool broken = Convert.ToInt32(word["eventID"]) is 1 or 4;
                if (Convert.ToInt32(word["tagIndex"]) >= 0) pieces[pieces.Count - 1].Add(new Row(word) { ["eventID"] = 0, ["patternID"] = 5 });
                else
                {
                    var parts = ((string)word["str"] + (broken ? " " : "")).Split(' ');
                    for (int i = 0; i < parts.Length; i++)
                    {
                        if (i > 0) pieces.Add(new List<Row>());
                        if (parts[i].Length > 0) pieces[pieces.Count - 1].Add(Text(parts[i]));
                    }
                }
            }
            pieces.RemoveAll(p => p.Count == 0);
            // (French writes a space before ! ? : ; and inside its quotes: the mark stays on the row of its word)
            for (int i = pieces.Count - 1; i > 0; i--)
                if (Mark(pieces[i][0], "!?:;»") || Mark(pieces[i - 1][pieces[i - 1].Count - 1], "«"))
                {
                    pieces[i - 1].Add(Text(" "));
                    pieces[i - 1].AddRange(pieces[i]);
                    pieces.RemoveAt(i);
                }
            var filled = new List<Row>();
            double used = 0;
            int rows = 1;
            foreach (var piece in pieces)
            {
                double width = piece.Sum(w => WordWidth(row, w, names, letter));
                if (filled.Count > 0)
                {
                    if (used + letter + width > RowWidth)
                    {
                        if (Convert.ToInt32(filled[filled.Count - 1]["tagIndex"]) >= 0) filled.Add(Text(""));
                        filled[filled.Count - 1]["eventID"] = rows++ == 1 ? 1 : 4;
                        filled[filled.Count - 1]["patternID"] = 7;
                        used = 0;
                    }
                    else { filled.Add(Text(" ")); used += letter; }
                }
                filled.AddRange(piece);
                used += width;
            }
            // neighbouring texts of a row as one word again
            var joined = new List<object>();
            foreach (var word in filled)
            {
                var last = joined.Count > 0 ? (Row)joined[joined.Count - 1] : null;
                if (last != null && Convert.ToInt32(last["tagIndex"]) < 0 && Convert.ToInt32(last["eventID"]) == 0 && Convert.ToInt32(word["tagIndex"]) < 0)
                {
                    var both = Text((string)last["str"] + (string)word["str"]);
                    both["eventID"] = word["eventID"];
                    both["patternID"] = word["patternID"];
                    joined[joined.Count - 1] = both;
                }
                else joined.Add(word);
            }
            ((Row)joined[joined.Count - 1])["eventID"] = 7;
            row["wordDataArray"] = joined;
            if (row.TryGetValue("styleInfo", out var look) && look is Row style) row["styleInfo"] = new Row(style) { ["controlID"] = 1 };
        }

        internal static double AverageWidth(IEnumerable<Row> entries)
        {
            double sum = 0;
            long chars = 0;
            foreach (Row entry in entries)
            foreach (Row word in (List<object>)entry["wordDataArray"])
            {
                string s = (string)word["str"];
                double width = Convert.ToDouble(word["strWidth"]);
                if (s.Length == 0 || width <= 0) continue;
                sum += width;
                chars += s.Length;
            }
            return sum / Math.Max(1, chars);
        }

        public static readonly string[] ExtraTables = { "itemname", "itemname_acc", "itemname_plural",
            "itemname_plural_classified", "itemname_acc_classified", "itemname_classified", "iteminfo", "tokusei", "tokuseiinfo" };

        public static void AddZA(Dictionary<string, Row> data, string prefix, TrinityArchive archive,
            string language, Dictionary<int,int> stones)
        {
            string folder = "ik_message/dat/" + language + "/common/";
            foreach (string table in ExtraTables)
            {
                if (!data.TryGetValue(prefix + table, out var target)) continue;
                var labels = (List<object>)target["labelDataArray"];
                double width = AverageWidth(labels.Cast<Row>());
                var bytes = archive.Read(folder + table + ".dat");
                if (table.StartsWith("item", StringComparison.Ordinal))
                {
                    foreach (var pair in stones)
                    {
                        if (pair.Key >= BitConverter.ToUInt16(bytes, 2)) continue;       // (a game from before this stone)
                        var template = (Row)labels[pair.Value];
                        labels[pair.Value] = ConvertLine(Decode(bytes, pair.Key), (string)template["labelName"],
                            pair.Value, template, width, plain: true);
                    }
                }
                else
                {
                    // Positional lookup requires filling the gap up to the last imported ability.
                    while (labels.Count <= 295)
                    {
                        int id = labels.Count;
                        // (an older game's table can end before; none of its Pokemon has such an ability)
                        labels.Add(ConvertLine(id < BitConverter.ToUInt16(bytes, 2) ? Decode(bytes, id) : Array.Empty<ushort>(), table.ToUpperInvariant() + "_" + id.ToString("D3"),
                            id, (Row)labels[id - 1], width, plain: true));
                    }
                }
            }
            var battle = (List<object>)data[prefix + "btl_set"]["labelDataArray"];
            var lines = archive.Read(folder + "btl_set.dat");
            // Commander's lines by their labels (BTL_STRID_SET_ShireiTou and its _Y/_E/_T forms), not by their place in the file
            var index = LabelIndex(archive.Read(folder + "btl_set.tbl"), lines, language);
            double per = AverageWidth(battle.Cast<Row>());
            string[] endings = { "", "_Y", "_E", "_T" };
            for (int i = 0; i < endings.Length; i++)
            {
                string name = Prefix + "ShireiTou" + endings[i];
                if (!index.TryGetValue(name, out int at)) continue;
                var line = Decode(lines, at);
                if (i == 0) TatsugiriFirst(line);
                if (!battle.Cast<Row>().Any(row => (string)row["labelName"] == name))
                    battle.Add(ConvertLine(line, name, battle.Count, (Row)battle[battle.Count - 1], per, commander: true,
                        grammar: GrammarGroup(language), kana: language == "JPN"));
            }
        }

        // The battle names Tatsugiri first, then the Pokemon that swallows it. Z-A's line for one's own side has them the other way round in
        // every language but English, so it would say that Tatsugiri swallowed the other (its other three variants, and Violet, do not).
        internal static void TatsugiriFirst(ushort[] line)
        {
            var at = new List<int>();
            bool? turned = null;
            for (int i = 0; i < line.Length && line[i] != 0; i++)
                if (line[i] == 16 && i + 2 < line.Length)
                {
                    int code = line[i + 2];
                    if (line[i + 1] > 1 && i + 3 < line.Length && (code == 0x102 || code >> 8 is >= 0x13 and <= 0x19))
                    {
                        at.Add(i + 3);
                        if (code == 0x102) turned ??= line[i + 3] == 1;
                    }
                    i += 1 + line[i + 1];
                }
            if (turned == true)
                foreach (int i in at) if (line[i] < 2) line[i] ^= 1;
        }

        // A labelled message file's label table (AHTB, as ReadLabelled reads it): each label's message index.
        static Dictionary<string, int> LabelIndex(byte[] table, byte[] data, string language)
        {
            using var labels = new BinaryReader(new MemoryStream(table));
            int count = BitConverter.ToUInt16(data, 2);
            string magic = Encoding.ASCII.GetString(labels.ReadBytes(4));
            int labelCount = labels.ReadInt32();
            if (magic != "AHTB" || (labelCount != count && labelCount != count + 1))
                throw new InvalidDataException("Mismatched message and label counts for " + language);
            var index = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < count; i++)
            {
                labels.ReadUInt64();
                index.TryAdd(Encoding.UTF8.GetString(labels.ReadBytes(labels.ReadUInt16())).TrimEnd((char)0), i);
            }
            return index;
        }

        // Each line from the first supplied title that has it: Ultra Sun, Let's Go, then Z-A; a partner line Z-A has of its
        // own comes before a copy of another title's base line. The Mega start lines are the exception: Let's Go's come first,
        // because they name no held stone, as the battle code's arguments (Ultra Sun's and Z-A's name it, argument 2).
        public static void Append(Row table, string bin, string language, string ultra = null, TrinityArchive za = null)
        {
            var labels = (List<object>)table["labelDataArray"];
            var entries = labels.Cast<Row>();
            var have = new HashSet<string>(entries.Select(e => (string)e["labelName"]));
            var template = entries.First(e => (string)e["labelName"] == Prefix + "Kizunahenge");
            double width = AverageWidth(entries);
            string stem = string.IsNullOrEmpty(bin) ? null : Path.Combine(bin, "message", language, "common", "btl_set");
            string zaStem = "ik_message/dat/" + language + "/common/btl_set";
            var fromUltra = ToRows(ReadUltra(ultra, language), template, width, language);
            var fromLetsGo = stem == null ? null : ToRows(ReadLabelled(File.ReadAllBytes(stem + ".tbl"),
                File.ReadAllBytes(stem + ".dat"), language), template, width, language);
            var fromZA = za == null || !za.Has(zaStem + ".tbl") ? null : ToRows(ReadLabelled(za.Read(zaStem + ".tbl"),
                za.Read(zaStem + ".dat"), language), template, width, language);
            var sources = new[] { fromUltra, fromLetsGo, fromZA }.Where(x => x != null).ToArray();
            foreach (string name in sources.SelectMany(x => x.Select(r => r.name)).Distinct().ToList())
            {
                if (have.Contains(Prefix + name)) continue;
                bool start = name == "MegaEvoStart" || name.StartsWith("MegaEvoStart_", StringComparison.Ordinal);
                var found = (start && fromLetsGo != null ? new[] { fromLetsGo }.Concat(sources) : sources)
                    .SelectMany(x => x).Where(r => r.name == name).ToList();
                var row = (start && fromLetsGo != null || found.All(r => r.copy) ? found[0] : found.First(r => !r.copy)).row;
                row["labelIndex"] = row["arrayIndex"] = labels.Count;
                labels.Add(row);
                have.Add(Prefix + name);
            }
        }
    }
}
