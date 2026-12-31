// PC platform layer: build a local Luminescent overlay from the player's dumps.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal static class MegaImport
    {
        const string Assets = "romfs/Data/StreamingAssets";
        static readonly string[] Fields = { "type1", "type2", "tokusei1", "tokusei2", "tokusei3",
            "basic_hp", "basic_atk", "basic_def", "basic_spatk", "basic_spdef", "basic_agi", "height", "weight" };
        internal static readonly (string table, string rows)[] Aligned = {
            ("PersonalTable","Personal"), ("AddPersonalTable","AddPersonal"), ("WazaOboeTable","WazaOboe"),
            ("TamagoWazaTable","Data"), ("EvolveTable","Evolve")
        };

        // The original mod remains untouched. Rebuild only bundles containing an edited object.
        internal static void Rewrite(string original, string destination, string relative, IEnumerable<string> names,
            Action<Dictionary<string, Row>> update) => Open(original, destination, relative, names, update);

        /// <summary>The same tables, only read.</summary>
        internal static void Read(string original, string relative, IEnumerable<string> names, Action<Dictionary<string, Row>> read) =>
            Open(original, null, relative, names, read);

        static void Open(string original, string destination, string relative, IEnumerable<string> names, Action<Dictionary<string, Row>> update)
        {
            string path = Path.Combine(Assets, "AssetAssistant", relative);
            var bundle = UnityFs.Read(File.ReadAllBytes(Path.Combine(original, path)));
            var needed = new HashSet<string>(names);
            var rows = new Dictionary<string, Row>();
            var objects = new Dictionary<string, SerializedObject>();
            var files = new Dictionary<ArchiveEntry, SerializedFile>();
            foreach (var entry in bundle.Entries)
            {
                if (entry.IsStream || !SerializedFile.LooksSerialized(entry.Data)) continue;
                var file = SerializedFile.Read(entry.Data, entry.Name);
                foreach (var o in file.Objects.Values)
                {
                    if (o.ClassId != 114 || o.Type.Tree == null) continue;
                    var row = TypeValue.ReadObject(o);
                    if (!row.TryGetValue("m_Name", out var name) || !needed.Contains(name as string)) continue;
                    rows.Add((string)name, row);
                    objects.Add((string)name, o);
                    files[entry] = file;
                }
            }
            if (rows.Count != needed.Count)
                throw new InvalidDataException(relative + " missing " + string.Join(", ", needed.Except(rows.Keys)));
            update(rows);
            if (destination == null) return;
            foreach (var pair in objects)
            {
                var o = pair.Value;
                o.Data = TypeValue.WriteObject(rows[pair.Key], o.Type.Tree, o.File.BigEndianData);
            }
            foreach (var pair in files) pair.Key.Data = pair.Value.Write();
            string output = Path.Combine(destination, path);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            File.WriteAllBytes(output, bundle.Write());
        }

        static int Number(Row row, string key) => Convert.ToInt32(row[key]);

        // Assign the audited dormant slots in a fixed order, independent of which
        // species the player installed. Do not reuse a slot an updated mod activated.
        static int Slot(int item)
        {
            int index = item switch { >= 2559 and <= 2587 => item - 2559, >= 2635 and <= 2650 => item - 2635 + 29, _ => -1 };
            if (index < 0) return item;
            if (index < 5) return 867 + index;
            if (index < 8) return 897 + index - 5;
            if (index < 24) return 1058 + index - 8;
            return new[] {114,120,129,130,131,132,133,622,837,838,839,840,848,859,1078,1079,1082,1083,1101,1102,1268}[index - 24];
        }

        internal static void ApplyForms(Dictionary<string, Row> data, List<MegaRule> rules, List<UltraEffects.Signature> signatures=null, bool typeCrystals=false,
            List<string> log=null, MegaItems items=null)
        {
            var tables = Aligned.Select(t => (List<object>)data[t.table][t.rows]).ToArray();
            var personal = tables[0];
            if (tables.Any(t => t.Count != personal.Count)) throw new InvalidDataException("Unaligned form tables");
            foreach (var group in rules.GroupBy(r => r.Species).OrderBy(g => g.Key))
            {
                int species = group.Key;
                var first = (Row)personal[species];
                if (Number(first, "monsno") != species) throw new InvalidDataException("Missing base species " + species);
                int count = Number(first, "form_max"), block = Number(first, "form_index");
                int required = group.Max(r => r.To) + 1;
                if (required > count || block == 0)
                {
                    int start = personal.Count;
                    int size = Math.Max(count, required);
                    for (int form = 1; form < size; form++)
                    {
                        bool existing = block != 0 && form < count;
                        int source = existing ? block + form - 1 : species;
                        foreach (var table in tables)
                        {
                            // Only scalar fields change. Nested move lists remain immutable.
                            var row = new Row((Row)table[source]);
                            if (row.ContainsKey("id")) row["id"] = table.Count;
                            if (row.ContainsKey("formno")) row["formno"] = form;
                            if (row.ContainsKey("formNo")) row["formNo"] = form;
                            if (table == personal)
                            {
                                row["form_index"] = start;
                                row["form_max"] = size;
                                if (!existing) row["valid_flag"] = 0;
                            }
                            table.Add(row);
                        }
                        if (existing) ((Row)personal[source])["valid_flag"] = 0;
                    }
                    first["form_index"] = block = start;
                    first["form_max"] = size;
                }
                // Each transformation follows its balanced base form: the base's stats as this import leaves them
                // plus the official difference between the transformation and its base in the title it came from, 1-255.
                // Types and abilities stay the official ones. Read before any form row of the species is written.
                var balanced = group.Select(rule => Balanced(rule, first, rule.From == 0 ? first : (Row)personal[block + rule.From - 1], log)).ToList();
                foreach (var (rule, values) in group.Zip(balanced))
                {
                    var row = (Row)personal[block + rule.To - 1];
                    if (Number(row, "monsno") != species) throw new InvalidDataException("Wrong form block for " + species);
                    for (int i = 0; i < Fields.Length; i++) row[Fields[i]] = values[i];
                    // (Meowstic's second Mega Evolution is the female's, as the form it starts from is)
                    if (rule.From > 0 && ((Row)personal[block + rule.From - 1]).TryGetValue("sex", out var sex) && Convert.ToInt32(sex) == 254)
                        row["sex"] = sex;
                    row["valid_flag"] = 1;
                }
            }
            (items ?? new MegaItems(rules, signatures, typeCrystals)).Apply((List<object>)data["ItemTable"]["Item"], Slot);
        }

        static int[] Balanced(MegaRule rule, Row species, Row basis, List<string> log)
        {
            // A species the destination only holds a placeholder row for (gra_no not its own number) keeps the official values.
            if (rule.Base == null || Number(species, "gra_no") != rule.Species || Number(basis, "monsno") != rule.Species) return rule.Values;
            var now = new[] { "basic_hp", "basic_atk", "basic_def", "basic_spatk", "basic_spdef", "basic_agi" }.Select(k => Number(basis, k)).ToArray();
            if (now.SequenceEqual(rule.Base)) return rule.Values;
            var values = (int[])rule.Values.Clone();
            for (int j = 0; j < 6; j++) values[5 + j] = Math.Clamp(now[j] + rule.Values[5 + j] - rule.Base[j], 1, 255);
            log?.Add($"{rule.Kind} {rule.Species}/{rule.To}: base {string.Join(" ", rule.Base)} -> {string.Join(" ", now)}, stats "
                + $"{string.Join(" ", rule.Values.Skip(5).Take(6))} -> {string.Join(" ", values.Skip(5).Take(6))}");
            return values;
        }

        /// <summary>Prefix of the balanced-base comments in mega_table.tsv.</summary>
        internal const string BalanceLog = "Balance: ";

        internal static void Catalog(Row table, List<MegaRule> rules)
        {
            var catalog = (List<object>)table["Catalog"];
            var walking = (List<object>)table["Trearuki"];
            if (catalog.Count != walking.Count) throw new InvalidDataException("Unaligned model catalog");
            var pairs = catalog.Cast<Row>().Select((r,i) => (row:r, walk:walking[i])).ToDictionary(x => Number(x.row,"UniqueID"));
            foreach (var r in rules)
            for (int sex = 0; sex <= 2; sex++)
            for (int shiny = 0; shiny <= 1; shiny++)
            {
                int basis = r.Species * 10000 + 10 * sex + shiny;
                int uid = basis + r.To * 100;
                // A sex that only the form it comes from has (a female Meowstic is form 1) has its row there.
                if (!pairs.TryGetValue(basis, out var source) && !pairs.TryGetValue(basis + r.From * 100, out source)) continue;
                // A missing model uses its own base species until the shared model import succeeds.
                pairs[uid] = (new Row(source.row) { ["UniqueID"] = uid, ["FormNo"] = r.To }, source.walk);
            }
            var sorted = pairs.OrderBy(p => p.Key).Select(p => p.Value).ToArray();
            table["Catalog"] = sorted.Select(x => (object)x.row).ToList();
            table["Trearuki"] = sorted.Select(x => x.walk).ToList();
        }

        static void PrepareModels(TrinityArchive archive, IEnumerable<MegaRule> rules, string output, Func<bool> cancelled,
            IReadOnlyDictionary<(int, int), string> folders, Action<string> say, ImportSteps steps)
        {
            var written = new HashSet<string>(StringComparer.Ordinal);
            var directory = Path.Combine(output, "Models");
            string presentation = Path.Combine(output,"Presentation");
            Directory.CreateDirectory(presentation);
            Directory.CreateDirectory(directory);
            var list = rules.ToList();
            int at = 0;
            foreach (var rule in list)
            {
                NatDexImport.Progress?.Did("Mega", at++, list.Count);
                if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                string key = steps == null ? Model(rule) : steps.Do($"Mega {rule.Species} {rule.From} {rule.To}", () => Model(rule));
                if (key.Length > 0) written.Add(key);
            }

            // the model that is there now ("": none)
            string Model(MegaRule rule)
            {
                // (a Z-A dump without its expansion lacks some of the models that the 3DS games' and Let's Go's rules ask for)
                if (!folders.TryGetValue((rule.Species, rule.To), out string key))
                {
                    SourceFiles.Skipped(say, $"Legends Z-A has no model of the Mega or Primal {SourceFiles.Mon(rule.Species,rule.To)}. It keeps its ordinary look.");
                    return "";
                }
                try
                {
                    if (folders.TryGetValue((rule.Species,rule.From),out string actor))
                    {
                        string cfg = $"ik_pokemon/data/{actor.Substring(0,6)}/{actor}/{actor}.trpokecfg";
                        if (archive.Has(cfg))
                        {
                            var original=archive.Read(cfg);
                            using var profile=new BinaryWriter(File.Create(Path.Combine(presentation,
                                TrinityPresentation.SizeFile(rule.Species,rule.To))));
                            profile.Write((byte)TrinityTimeline.ActorSize(original));
                            string target=$"ik_pokemon/data/{key.Substring(0,6)}/{key}/{key}.trpokecfg";
                            if (!rule.Primal && archive.Has(target))
                            {
                                profile.Write(TrinityTimeline.StageSize(original));
                                profile.Write(TrinityTimeline.StageSize(archive.Read(target)));
                            }
                        }
                    }
                    // Form pairs and several visual variants can share a single model.
                    if (!written.Contains(key))
                    {
                        using var model = new MemoryStream();
                        TrinityBattleModel.Prepare(archive, key, model, ("za",rule.Species,rule.To));
                        File.WriteAllBytes(Path.Combine(directory, key + ".lmodel"), model.ToArray());
                    }
                    File.WriteAllText(Path.Combine(directory, $"{rule.Species}_{rule.To}.ref"), key);
                    return key;
                }
                // (the rule stays: a link battle needs the same ones on both sides. The Pokemon keeps its look)
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e))
                { SourceFiles.Left(say, $"the Mega or Primal model of {SourceFiles.Mon(rule.Species,rule.To)}", e); }
                return written.Contains(key) ? key : "";
            }
        }

        internal static List<MegaRule> PrepareBurst(string source,string assets)
        {
            var rules=new List<MegaRule>();
            if (string.IsNullOrEmpty(source) || !File.Exists(Path.Combine(assets,"NatDex/Models/800_0.ref"))) return rules;
            bool directory=Directory.Exists(source);
            if (directory ? !File.Exists(Path.Combine(source,"a/0/1/7")) ||
                !File.Exists(Path.Combine(source,"a/0/9/4")) : UltraEffects.IsArchive(source)) return rules;
            foreach (var rule in MegaSources.UltraBurst(UltraEffects.UltraPersonal(source)))
                if (File.Exists(Path.Combine(assets,$"NatDex/Models/800_{rule.From}.ref"))) rules.Add(rule);
            if (rules.Count==0) return rules;

            using var archive=new AlolaArchive(source,true);
            if (archive.UltraModel==0 || !archive.Models.TryGetValue((800,0),out string basis))
                throw new InvalidDataException("Missing Ultra Necrozma model");
            using var model=new MemoryStream();
            TrinityBattleModel.Prepare(archive,archive.UltraModel,model,int.Parse(basis),("usum",800,3));
            foreach (bool shiny in new[]{false,true})
            {
                model.Position=0;
                _=new TrinityBattleModel(model,shiny,0);
            }
            string folder=Path.Combine(assets,"Mega/Models");
            Directory.CreateDirectory(folder);
            const string key="pm0800_03_00";
            File.WriteAllBytes(Path.Combine(folder,key+".lmodel"),model.ToArray());
            File.WriteAllText(Path.Combine(folder,"800_3.ref"),key);
            return rules;
        }

        /// <summary>Prefix of the Z-Move step comments in mega_table.tsv (the import report repeats them).</summary>
        internal const string ZLog = "Z: ";

        static readonly (string destination, string file, string stem)[] FormTexts = {
            ("ss_zkn_form", "zkn_form", "ZKN_FORM"), ("ss_zkn_height", "zkn_height", "ZKN_HEIGHT"), ("ss_zkn_weight", "zkn_weight", "ZKN_WEIGHT"),
            // (Z-A has one entry per form, Brilliant Diamond and Shining Pearl one each)
            ("dp_pokedex_diamond", "zukan_comment_A", "DP_pokedex_diamond"), ("dp_pokedex_pearl", "zukan_comment_A", "DP_pokedex_pearl")
        };

        // The dex's texts (ZKN_FORM_<species>_<form>: the name, height, weight and entry) for each Mega, Primal or Ultra form that has
        // none yet (the new Z-A Megas: Mega Raichu X, Mega Clefable and the rest), from Z-A, whose form numbers are the table's.
        static void FormNames(string tables, string output, TrinityArchive archive, List<MegaRule> rules)
        {
            const string relative = "Message/common_msbt";
            string source = File.Exists(Path.Combine(tables, Assets, "AssetAssistant", relative)) ? tables : null;
            if (source == null) return;
            var names = (from l in MegaMessages.Languages from t in FormTexts select l.destination + "_" + t.destination).ToList();
            var numbers = archive.NationalNumbers();
            Rewrite(source, output, relative, names, data =>
            {
                foreach (var lang in MegaMessages.Languages)
                foreach (var (destination, file, stem) in FormTexts)
                {
                    var rows = (List<object>)data[lang.destination + "_" + destination]["labelDataArray"];
                    var have = rows.Cast<Row>().Select(r => (string)r["labelName"]).ToHashSet();
                    // (a line that is only the marker 0xBDFF is a label without a text)
                    var text = NatDexLabels.Lines(archive, "ik_message/dat/" + lang.source + "/common/" + file, numbers)
                        .Where(l => l.Value.Length > 0 && !(l.Value.Length > 2 && l.Value[0] == 16 && l.Value[2] == 0xbdff)).ToDictionary(l => l.Key, l => l.Value);
                    double width = MegaMessages.AverageWidth(rows.Cast<Row>());
                    foreach (var (species, form, item) in rules.Select(r => (r.Species, r.To, r.Item)).Distinct().OrderBy(k => k))
                    {
                        string label = stem + "_" + species.ToString("D3") + "_" + form.ToString("D3");
                        // (one line for both Mega Meowstic, under the male's number)
                        if (!text.TryGetValue((species, form), out var line) && !(item != 0 && rules.Find(r => r.Species == species && r.Item == item
                            && text.ContainsKey((species, r.To))) is { } same && text.TryGetValue((species, same.To), out line))) continue;
                        if (have.Contains(label))
                        {
                            // Luminescent's Mega forms have the ordinary form's height, weight and entry, and two of the new ones another
                            // name. (A Primal one keeps its name: Z-A calls both Primal Reversion.)
                            if (form > 0 && !(stem == "ZKN_FORM" && rules.Any(r => r.Species == species && r.To == form && r.Primal)))
                                NatDexLabels.Replace(rows, stem, true, new Dictionary<(int, int), ushort[]> { [(species, form)] = line }, new[] { (species, form) }, width, lang.source == "JPN");
                            continue;
                        }
                        rows.Add(MegaMessages.ConvertLine(line, label, rows.Count, (Row)rows[^1], width, plain: true, kana: lang.source == "JPN"));
                        have.Add(label);
                    }
                }
            });
        }

        public static int Build(string lumi, string za, string letsGo, string output, IKrakenDecoder decoder, string nationalTables, string ultra, Func<bool> cancelled,
            Action<string> say = null, string shield = null, ImportSteps made = null)
        {
            void Step(string name, Action make) { if (made == null) make(); else made.Do(name, () => { make(); return null; }); }
            // No one title is required: each transformation comes from the first supplied title that has it, Z-A, Ultra Sun,
            // then Let's Go.
            var bin = string.IsNullOrEmpty(letsGo) ? null : Path.Combine(letsGo, "romfs/bin");
            using var archive = string.IsNullOrEmpty(za) ? null : new TrinityArchive(Path.Combine(za, "romfs/arc"), decoder);
            var rules = MegaSources.Merge(archive == null ? null : MegaSources.FromZA(archive, say), UltraEffects.UltraMega(ultra),
                bin == null ? null : MegaSources.FromLetsGo(bin));
            var ordinary=rules.ToList();
            var signatures=UltraEffects.ReadSignatures(ultra);
            var status=new List<(int move,int effect)>();
            var steps=new UltraEffects.ZSteps();
            var powers=signatures.Count>0 ? UltraEffects.ReadZPowers(ultra,status,steps) : null;
            if (powers?.Count>0)
            {
                // The move powers as this import leaves them (the National Dex stage's table when it wrote one).
                var now=new Dictionary<int,int>();
                foreach (var row in NatDexEncounters.Read(nationalTables ?? lumi,"Pml/personal_masterdatas"))
                    if (row.TryGetValue("Waza",out var waza))
                        foreach (Row move in (List<object>)waza) now[Number(move,"wazaNo")]=Number(move,"power");
                powers=UltraEffects.Rebase(powers,steps,id=>now.GetValueOrDefault(id));
            }
            rules.AddRange(PrepareBurst(ultra,Path.Combine(output,Assets)));
            var stones = rules.Select(r => r.Item).Distinct().Where(i => Slot(i) != i).ToDictionary(i => i, Slot);
            var items = new MegaItems(rules, signatures, powers?.Count>0);
            items.Pictures(archive, ultra, shield, bin, Path.Combine(output, Assets, "NatDex", "icons"), Slot, say);
            var balance = new List<string>();
            Rewrite(nationalTables ?? lumi, output, "Pml/personal_masterdatas", Aligned.Select(t => t.table).Append("ItemTable"),
                data => ApplyForms(data, rules, signatures, powers?.Count>0, balance, items));
            // Lustre extension (mega.znew): which multi-hit rule each later move takes, for the import log (read only).
            if (powers!=null)
                foreach (var table in NatDexEncounters.Read(nationalTables ?? lumi,"Pml/personal_masterdatas"))
                    if (table.TryGetValue("Waza",out var waza))
                        steps.LogMultiHit(((List<object>)waza).Cast<Row>().Select(w => (Number(w,"wazaNo"),Number(w,"damageType"),
                            Number(w,"power"),Number(w,"hitCountMin"),Number(w,"hitCountMax"))));
            Rewrite(nationalTables ?? lumi, output, "Dpr/masterdatas", new[] { "PokemonInfo" }, data => Catalog(data["PokemonInfo"], rules));
            foreach (var lang in MegaMessages.Languages)
            {
                string prefix = lang.destination + "_ss_";
                var names = new List<string> { prefix + "btl_set", prefix + "bag_pocket" };
                if (archive != null) names.AddRange(MegaMessages.ExtraTables.Select(t => prefix + t));
                string relative = "Message/" + lang.destination;
                string messages = nationalTables != null && File.Exists(Path.Combine(nationalTables,Assets,"AssetAssistant",relative))
                    ? nationalTables : lumi;
                var widths = MegaMessages.NameWidths(lang.destination, nationalTables, lumi);
                Rewrite(messages, output, relative, names, data =>
                {
                    var battle = (List<object>)data[prefix + "btl_set"]["labelDataArray"];
                    int before = battle.Count;
                    MegaMessages.Append(data[prefix + "btl_set"], bin, lang.source, ultra, archive);
                    if (archive != null) MegaMessages.AddZA(data, prefix, archive, lang.source, stones);
                    items.PocketNames((List<object>)data[prefix + "bag_pocket"]["labelDataArray"], archive, ultra, lang.source);
                    MegaMessages.FitRows(battle, lang.source, widths, battle.Skip(before).Cast<Row>().Where(row =>
                        row["styleInfo"] is Row look && Number(look, "controlID") == 1).Select(row => (string)row["labelName"]).ToHashSet());
                });
            }
            if (archive != null) FormNames(nationalTables ?? lumi, output, archive, rules);
            string dir = Path.Combine(output, Assets, "Mega");
            Directory.CreateDirectory(dir);
            if (archive != null)
            {
                var folders = TrinityModel.Catalog(archive);
                PrepareModels(archive, ordinary, dir, cancelled, folders, say, made);
                Step("Mega scene", () =>
                {
                    try { TrinityPresentation.Prepare(archive, ordinary, Path.Combine(dir, "Presentation"), say); }
                    catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e))
                    {
                        SourceFiles.Left(say, "the Mega Evolution scene", e);
                        if (Directory.Exists(Path.Combine(dir, "Presentation"))) Directory.Delete(Path.Combine(dir, "Presentation"), true);
                    }
                });
                Step("Mega panels", () => TrinityPresentation.CompilePanels?.Invoke(Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders"),
                    Path.Combine(dir,"Models")));
                if (TrinityPresentation.CompileParticles!=null)
                    Step("shaders of the Mega scene", () => MoveBundleUpgrade.CompileParticles(Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders"),
                        Path.Combine(dir,"Presentation")));
            }
            if (!string.IsNullOrEmpty(ultra)) Step("weather and Z-Moves", () =>
            {
                string weather=Path.Combine(dir,"Weather");
                try { UltraEffects.Prepare(ultra,weather,rules.Any(r=>r.Ultra)); }
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e))
                {
                    SourceFiles.Left(say, "Primal weather and Z-Move scenes", e);
                    if (Directory.Exists(weather)) Directory.Delete(weather, true);
                }
                if (rules.Any(r=>r.Ultra))
                    TrinityPresentation.CompileParticles?.Invoke(Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders"),Path.Combine(dir,"Models"));
                if (File.Exists(Path.Combine(weather,"bond.bin")))
                    if (TrinityPresentation.CompileParticles!=null)
                        MoveBundleUpgrade.CompileParticles(Path.Combine(lumi,Assets,"AssetAssistant","Dpr","shaders"),weather);
            });
            using var writer = File.CreateText(Path.Combine(dir, "mega_table.tsv"));
            writer.WriteLine("kind\tspecies\tfrom_form\tto_form\titem\tmove");
            writer.WriteLine($"keystone\t0\t0\t0\t{MegaItems.MegaRing}\t0");
            items.Write(writer);
            foreach (var note in balance)
                writer.WriteLine("# " + BalanceLog + note);
            foreach (var r in rules.OrderBy(r => r.Species).ThenBy(r => r.To).ThenBy(r => r.From))
                writer.WriteLine($"{r.Kind}\t{r.Species}\t{r.From}\t{r.To}\t{Slot(r.Item)}\t{r.Move}");
            // Optional seventh field stores the signature move result. The
            // battle hash covers these rows alongside every transformation.
            foreach (var z in signatures)
                writer.WriteLine($"signature\t{z.Species}\t{z.Form}\t0\t{z.Item}\t{z.Move}\t{z.Result}");
            if (powers!=null)
                foreach (var z in powers)
                    writer.WriteLine($"zpower\t0\t0\t0\t0\t{z.move}\t{z.result}\t{z.power}");
            foreach (var z in status)
                writer.WriteLine($"zstatus\t0\t0\t0\t0\t{z.move}\t{z.effect}");
            if (powers!=null) WriteZSteps(writer,steps);
            return rules.Count;
        }

        /// <summary>Lustre extension (option mega.znew): Ultra Sun's base power -> Z power steps and the groups with one answer, for
        /// the moves it has no row for. The comments are the import's log of how they were derived.</summary>
        internal static void WriteZSteps(TextWriter writer,UltraEffects.ZSteps steps)
        {
            foreach (var note in steps.Log)
                writer.WriteLine("# "+ZLog+note);
            foreach (var step in steps.Steps)
                writer.WriteLine($"zstep\t0\t0\t0\t0\t{step.power}\t{step.z}");
            foreach (var hits in steps.Hits)
                writer.WriteLine($"zhits\t0\t0\t0\t0\t{hits.power}\t{hits.min}\t{hits.max}\t{hits.z}");
            foreach (var later in steps.Variable)
                writer.WriteLine($"zvar\t0\t0\t0\t0\t{later.move}\t{later.z}");
        }
    }
}
