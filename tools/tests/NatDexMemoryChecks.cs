// The remembered National Dex dump folders and the layer's output stamp (PcNatDexSources, NatDexImport.OutputVersion) on
// authored folders: identity (title id / image size / folder check), the saved entry format, and the start plan. No game data.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcPlatform;
using Sources = PcPlatform.PcNatDexSources;

namespace PcPlatform { static class PcFrameRate { public static string SettingsPath; } }

public static class NatDexMemoryChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception(what); }

    static void Npdm(string folder, ulong tid)
    {
        Directory.CreateDirectory(Path.Combine(folder, "exefs"));
        var b = new byte[0x200];
        System.Text.Encoding.ASCII.GetBytes("META").CopyTo(b, 0);
        BitConverter.GetBytes(0x100).CopyTo(b, 0x70);
        System.Text.Encoding.ASCII.GetBytes("ACI0").CopyTo(b, 0x100);
        BitConverter.GetBytes(tid).CopyTo(b, 0x110);
        File.WriteAllBytes(Path.Combine(folder, "exefs", "main.npdm"), b);
    }

    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "lustre_natdex_memory_" + Guid.NewGuid().ToString("N"));
        try
        {
            Expect(!Sources.TrySpecies("3,x,7", out var invalid) && invalid == null &&
                   !Sources.TrySpecies("1,1026", out _) && Sources.TrySpecies("1,1,1025", out var valid) &&
                   valid.SetEquals(new[] {1, 1025}), "species selection is all or nothing");
            // the installed layer: a finished data file of the kind, or a mod folder; never one still being made
            PcConvert.DataPlaces.Data = Path.Combine(root, "data"); PcConvert.DataPlaces.Mods = Path.Combine(root, "mods"); PcConvert.DataPlaces.Cache = Path.Combine(root, "cache");
            string dataFile = PcConvert.DataPlaces.DataFile("National Dex");
            using (var file = PcConvert.PackFile.Write(dataFile))
            {
                file.Put("NatDex/natdex.json", new byte[] { 1 });
                file.Put("Lustre/mod.json", new byte[] { 1 });
                file.SetFact(PcConvert.DataPlaces.Kind, PcConvert.DataPlaces.KindMod);
                file.Commit();
            }
            Expect(Sources.InstalledLayer() == null, "never load an unfinished layer");
            PcConvert.PackFiles.Close(dataFile);
            using (var file = PcConvert.PackFile.Write(dataFile)) { file.SetFact(PcConvert.DataPlaces.Ready, "1"); file.Commit(); }
            Expect(Sources.InstalledLayer() == dataFile, "the finished data file is the layer");
            PcConvert.PackFiles.Close(dataFile);
            File.Delete(dataFile);
            string loose = Path.Combine(root, "mods", "National Dex");
            Directory.CreateDirectory(Path.Combine(loose, "NatDex"));
            File.WriteAllText(Path.Combine(loose, "NatDex", "natdex.json"), "{}");
            Expect(Sources.InstalledLayer() == null, "a folder without a manifest is no mod");
            Directory.CreateDirectory(Path.Combine(loose, "Lustre"));
            File.WriteAllText(Path.Combine(loose, "Lustre", "mod.json"), "{}");
            Expect(Sources.InstalledLayer() == loose, "a mod folder can be the layer too");
            string settings = PcFrameRate.SettingsPath = Path.Combine(root, "settings.ini");
            File.WriteAllLines(settings, new[] { "other=1", "old=1", "NEW = stale", "new=duplicate" });
            // another program holds the file for a moment (a virus scanner on Windows): a few tries, then the change is refused and nothing is left
            { var rename = PcMove.Rename; int tries = 0; string before = File.ReadAllText(PcFrameRate.SettingsPath);
              PcMove.Rename = (a, b) => { if (tries++ < 3) throw new UnauthorizedAccessException("held"); rename(a, b); };
              Expect(PcSettingsIni.Replace(Array.Empty<string>(), null, "held=1") && tries == 4 && PcSettingsIni.Get("held") == "1" && !PcSettingsIni.NotSaved, "a file held for a moment is written");
              PcMove.Rename = (a, b) => throw new IOException("held");
              Expect(!PcSettingsIni.Replace(Array.Empty<string>(), null, "held=2") && PcSettingsIni.Get("held") == "1" && PcSettingsIni.NotSaved, "a file held for good is reported and stays as it was");
              Expect(Directory.GetFiles(Path.GetDirectoryName(PcFrameRate.SettingsPath), "*.new").Length == 0, "no half file is left");
              PcMove.Rename = rename; PcSettingsIni.NotSaved = false; File.WriteAllText(PcFrameRate.SettingsPath, before); }
            Expect(PcSettingsIni.Replace(new[] { "old" }, null, "new=updated") &&
                   File.ReadAllLines(settings).SequenceEqual(new[] { "other=1", "new=updated" }), "atomic settings update");
            PcFrameRate.SettingsPath = root;
            Expect(!PcSettingsIni.Replace(new[] { "old" }, null, "new=2"), "publish failure reported");
            string lumi = Path.Combine(root, "lumi"), la = Path.Combine(root, "arceus"), image = Path.Combine(root, "us.ncch");
            Directory.CreateDirectory(Path.Combine(lumi, "romfs/Data/StreamingAssets/AssetAssistant/Pml"));
            File.WriteAllText(Path.Combine(lumi, "romfs/Data/StreamingAssets/AssetAssistant/Pml/personal_masterdatas"), "");
            Directory.CreateDirectory(Path.Combine(la, "romfs/bin/archive/pokemon"));
            Npdm(la, 0x01001F5010DFA000UL);
            File.WriteAllBytes(image, new byte[100]);

            // what a folder is: the title id of its main.npdm, an image's size, else the folder check alone
            Expect(Sources.ProgramId(Path.Combine(la, "exefs", "main.npdm")) == "01001F5010DFA000", "program id");
            Expect(Sources.ProgramId(image) == null, "not an NPDM");
            Expect(Sources.Usable(3, Path.Combine(la, "romfs")) == Path.GetFullPath(la), "romfs picked: its parent is the dump");
            Expect(Sources.Usable(3, lumi) == null && Sources.Usable(0, la) == null, "another game's folder is not usable");
            Expect(Sources.Usable(6, image) == Path.GetFullPath(image) && Sources.Usable(3, image) == null, "a 3DS image for 3DS slots only");
            Expect(Sources.Identity(3, la) == "tid:01001F5010DFA000" && Sources.Identity(6, image) == "size:100" &&
                   Sources.Identity(0, lumi) == "folder", "identities");

            // the saved entry: one settings line, identity first
            Expect(Sources.Encode("tid:1", "/a|b") == "tid:1|/a|b" && Sources.Decode("tid:1|/a|b", out var id, out var p) &&
                   id == "tid:1" && p == "/a|b", "entry round trip (a bar in the path)");
            Expect(Sources.Encode("folder", "a\nb") == null && !Sources.Decode("folder|", out _, out _) && !Sources.Decode(null, out _, out _),
                   "entries that cannot be one line");

            // Luminescent without a folder of the player's: what the installed mod keeps, else the folder it was imported from
            string mod = Path.Combine(root, "Luminescent"), kept = Path.Combine(mod, "originals"), keptAssets = Path.Combine(kept, "romfs/Data/StreamingAssets/AssetAssistant");
            void Put(string file) { Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllText(file, file); }
            Put(Path.Combine(mod, "AssetAssistant/UIs/textures_mass/texturemass"));
            Put(Path.Combine(mod, "Audio/GeneratedSoundBanks/Windows/Delphis_Main.bnk"));
            foreach (string bundle in PcConvert.LumiOriginals.Bundles.Skip(1)) Put(Path.Combine(keptAssets, bundle));
            Expect(PcConvert.LumiOriginals.Of(mod) == null, "originals that lack a file are not used");
            Put(Path.Combine(keptAssets, PcConvert.LumiOriginals.Bundles[0]));
            Expect(PcConvert.LumiOriginals.Of(mod) == kept && Sources.Usable(0, kept) == Path.GetFullPath(kept), "the kept originals are a Luminescent source");
            // (a path is the same with either separator: Windows mixes them)
            bool Looks(string at, string path, string file) => Path.GetFullPath(PcConvert.LumiOriginals.Look(at, path)) == Path.GetFullPath(file);
            Expect(Looks(kept, "AssetAssistant/UIs/textures_mass/texturemass", Path.Combine(mod, "AssetAssistant/UIs/textures_mass/texturemass")) &&
                   Looks(kept, "Audio/GeneratedSoundBanks/Switch/Delphis_Main.bnk", Path.Combine(mod, "Audio/GeneratedSoundBanks/Windows/Delphis_Main.bnk")) &&
                   Looks(lumi, "AssetAssistant/x", Path.Combine(lumi, "romfs/Data/StreamingAssets", "AssetAssistant/x")), "what is not kept twice");
            Expect(Sources.Luminescent(kept, lumi) == kept && Sources.Luminescent(null, lumi) == Path.GetFullPath(lumi), "the originals first, then the folder");
            Expect(Sources.Luminescent(null, image) == null && Sources.Luminescent(null, Path.Combine(root, "gone.zip")) == null && Sources.Luminescent(null, null) == null,
                   "an archive or nothing: Luminescent has to be selected");

            // no path of a source in what is logged or shown, an exception's text included
            var slots = new string[Sources.Titles.Length];
            slots[0] = lumi; slots[3] = la + Path.DirectorySeparatorChar;
            string told = Sources.Redact("Skipping (Could not find file '" + Path.Combine(la, "romfs", "bin") + "'.) in " + lumi, slots);
            Expect(!told.Contains(root) && told.Contains("<Legends Arceus dump>") && told.EndsWith("<Luminescent dump>"), "paths redacted: " + told);
            Expect(Sources.Redact("Prepared 25 models.", slots) == "Prepared 25 models.", "a message without a path stays");

            // an automatic update stops at a source it cannot open; an import the user started goes on without it
            string broken = Path.Combine(root, "broken");
            Directory.CreateDirectory(Path.Combine(broken, "romfs", "arc"));
            var lines = new List<string>();
            int Import(bool complete) => PcConvert.NatDexImport.Build(lumi, broken, null, Path.Combine(root, "made"), null, lines.Add, complete: complete);
            Expect(Import(false) == 0 && lines.Any(l => l == "Left out: the whole of Scarlet/Violet (Scarlet/Violet: romfs/arc/data.trpfd is missing)."), "a broken source is named and skipped");
            try { Import(true); throw new Exception("An automatic update went on without a source"); }
            catch (InvalidDataException e) { Expect(e.Message.Contains("Scarlet/Violet"), "the source that stopped it: " + e.Message); }

            // the output stamp: no layer 0, unstamped 1, stamped its number
            string layer = Path.Combine(root, "mods", "lustre-national-dex");
            Expect(PcConvert.NatDexImport.LayerVersion(layer) == 0, "no layer");
            Directory.CreateDirectory(Path.Combine(layer, "NatDex"));
            File.WriteAllText(Path.Combine(layer, "NatDex", "natdex.json"), "{\"format\":1,\"mod\":\"National Dex\",\"species\":2}");
            Expect(PcConvert.NatDexImport.LayerVersion(layer) == 1, "an unstamped layer");
            File.WriteAllText(Path.Combine(layer, "NatDex", "natdex.json"),
                "{\"format\":1,\"output\":" + PcConvert.NatDexImport.OutputVersion + ",\"mod\":\"National Dex\"}");
            Expect(PcConvert.NatDexImport.LayerVersion(layer) == PcConvert.NatDexImport.OutputVersion, "a stamped layer");
            // The change to Sun/Moon and Ultra Sun/Moon models asks only layers that have one for a new import.
            {
                const int handheld = PcConvert.NatDexImport.HandheldSurfaces;
                string models = Path.Combine(layer, "NatDex", "Models");
                Directory.CreateDirectory(models);
                void Model(string name, int kind)
                {
                    using var file = File.Create(Path.Combine(models, name));
                    using var zip = new System.IO.Compression.DeflateStream(file, System.IO.Compression.CompressionLevel.Fastest);
                    zip.Write(BitConverter.GetBytes(kind), 0, 4);
                }
                Model("pm0906_00_00.lmodel", 5);
                bool last = PcConvert.NatDexImport.OutputChanges.All(c => c.version <= handheld);
                Expect(PcConvert.NatDexImport.CountedVersion(layer, handheld - 1) ==
                       (last ? PcConvert.NatDexImport.OutputVersion : handheld - 1), "a layer without handheld models is current");
                Expect(PcConvert.NatDexImport.CountedVersion(layer, 1) == 1 && PcConvert.NatDexImport.CountedVersion(layer, 0) == 0,
                       "a layer that lacks other changes is not");
                Expect(PcConvert.NatDexImport.StaleSince(1, layer)?.Contains("Ultra Sun") != true, "nor does it name them");
                Model("pm0722_00_00.lmodel", 3);
                Expect(PcConvert.NatDexImport.CountedVersion(layer, handheld - 1) == handheld - 1 &&
                       PcConvert.NatDexImport.StaleSince(handheld - 1).Contains("Ultra Sun"), "a layer with one is imported again");
                Directory.Delete(models, true);
                // Neither does the change to females whose males it has not.
                const int females = PcConvert.NatDexImport.FemaleLooks;
                Directory.CreateDirectory(models);
                File.WriteAllText(Path.Combine(models, "906_0.ref"), "pm0906_00_00");
                bool newest = PcConvert.NatDexImport.OutputChanges.All(c => c.version <= females);
                Expect(PcConvert.NatDexImport.CountedVersion(layer, females - 1) == (newest ? PcConvert.NatDexImport.OutputVersion : females - 1) &&
                       PcConvert.NatDexImport.StaleSince(1, layer)?.Contains("Pyroar") != true, "a layer without Pyroar needs no female one");
                File.WriteAllText(Path.Combine(models, "668_0.ref"), "pm0668_00_00");
                Expect(PcConvert.NatDexImport.CountedVersion(layer, females - 1) == females - 1 &&
                       PcConvert.NatDexImport.StaleSince(females - 1, layer).Contains("Pyroar"), "a layer with Pyroar is imported again");
                Directory.Delete(models, true);
                // Nor the change to eyes whose shape is a lid picture, without a model from Scarlet/Violet or Legends Z-A.
                const int eyes = PcConvert.NatDexImport.EyeShapes;
                Directory.CreateDirectory(models);
                newest = PcConvert.NatDexImport.OutputChanges.All(c => c.version <= eyes);
                Model("pm0656_00_00.lmodel", 3);
                Model("pm0870_00_00.lmodel", 5);
                Expect(PcConvert.NatDexImport.CountedVersion(layer, eyes - 1) == (newest ? PcConvert.NatDexImport.OutputVersion : eyes - 1),
                       "a layer without such eyes is current");
                Model("pm0658_00_00.lmodel", 5);
                Expect(PcConvert.NatDexImport.CountedVersion(layer, eyes - 1) == eyes - 1 &&
                       PcConvert.NatDexImport.StaleSince(eyes - 1, layer).Contains("Greninja"), "a layer with Greninja is imported again");
                Directory.Delete(models, true);
            }
            // Lay: the new files and the version go into the layer, everything else stays
            foreach (bool single in new[] { false, true })
            {
                string made = Path.Combine(root, "made" + single), into = Path.Combine(root, "into" + single + (single ? PcConvert.PackFile.Extension : ""));
                Directory.CreateDirectory(Path.Combine(made, "NatDex", "Moves", "9001"));
                File.WriteAllText(Path.Combine(made, "NatDex", "Moves", "9001", "a.trtml"), "new");
                if (single)
                {
                    var pack = PcConvert.PackFiles.MountForWriting(into);
                    pack.Put("NatDex/natdex.json", System.Text.Encoding.UTF8.GetBytes("{\"format\":1,\"output\":57,\"gen9\":true}"));
                    pack.Put("NatDex/old.bin", new byte[] { 7 });
                    pack.Commit();
                    PcConvert.PackFiles.Close(into);
                }
                else
                {
                    Directory.CreateDirectory(Path.Combine(into, "NatDex"));
                    File.WriteAllText(Path.Combine(into, "NatDex", "natdex.json"), "{\"format\":1,\"output\":57,\"gen9\":true}");
                    File.WriteAllBytes(Path.Combine(into, "NatDex", "old.bin"), new byte[] { 7 });
                }
                Expect(PcConvert.NatDexImport.OnlyAdds(into, 57) && !PcConvert.NatDexImport.OnlyAdds(into, 56) && !PcConvert.NatDexImport.OnlyAdds(into, PcConvert.NatDexImport.OutputVersion),
                       "57 lacks only additions, 56 more than that");
                if (single)                 // (kept while the game had the layer open, laid at the next start; never into another layer)
                {
                    string toLay = Path.Combine(root, "kept"), stamp = Path.Combine(into, "NatDex", "natdex.json"), was = PcConvert.PackFiles.ReadAllText(stamp);
                    void Stamp(string text) { PcConvert.PackFiles.MountForWriting(into); PcConvert.PackFiles.WriteAllText(stamp, text); PcConvert.PackFiles.Mount(into).Commit(); PcConvert.PackFiles.Close(into); }
                    void Keep()
                    {
                        string copy = Path.Combine(root, "copy", "NatDex", "Moves", "9001");
                        Directory.CreateDirectory(copy);
                        File.Copy(Path.Combine(made, "NatDex", "Moves", "9001", "a.trtml"), Path.Combine(copy, "a.trtml"));
                        PcConvert.NatDexImport.KeepToLay(Path.Combine(root, "copy"), toLay, into);
                    }
                    Keep();
                    Expect(!Directory.Exists(Path.Combine(root, "copy")) && PcConvert.NatDexImport.LayerVersion(into) == 57, "kept: the layer is as it was");
                    Stamp(was.Replace("true", "false"));
                    Expect(!PcConvert.NatDexImport.LayKept(toLay, into) && !Directory.Exists(toLay) && PcConvert.NatDexImport.LayerVersion(into) == 57, "another layer by now: thrown away");
                    Stamp(was);
                    Keep();
                    File.Delete(Path.Combine(toLay, "for.txt"));
                    Expect(!PcConvert.NatDexImport.LayKept(toLay, into) && !Directory.Exists(toLay), "one that was not finished counts for nothing");
                    Keep();
                    Expect(!PcConvert.NatDexImport.LayKept(toLay, null) && !Directory.Exists(toLay), "no National Dex any more");
                    Keep();
                    Expect(PcConvert.NatDexImport.LayKept(toLay, into) && !Directory.Exists(toLay), "laid at the next start");
                }
                else PcConvert.NatDexImport.Lay(made, into);
                Expect(PcConvert.NatDexImport.LayerVersion(into) == PcConvert.NatDexImport.OutputVersion, "the layer has the new version");
                Expect(PcConvert.PackFiles.ReadAllText(Path.Combine(into, "NatDex", "Moves", "9001", "a.trtml")) == "new" &&
                       PcConvert.PackFiles.ReadAllBytes(Path.Combine(into, "NatDex", "old.bin"))[0] == 7, "the new file is there and the old one still");
                PcConvert.PackFiles.Close(into);
            }

            Expect(PcConvert.NatDexImport.OutputVersion >= 2 && PcConvert.NatDexImport.StaleSince(PcConvert.NatDexImport.OutputVersion) == null,
                   "a current layer is not stale");
            Expect(PcConvert.NatDexImport.OutputChanges.All(c => c.version >= 2 && c.version <= PcConvert.NatDexImport.OutputVersion),
                   "every change belongs to a version this player writes");
            string stale = PcConvert.NatDexImport.StaleSince(1);
            Expect(stale.Contains("Legends Arceus ranged-attack clips") && stale.Contains("Z-Move") && stale.Contains("Shed Tail") &&
                   stale.Contains("Dynamax leftovers") && stale.Contains(" and "), "what an unstamped layer lacks: " + stale);
            Expect(PcConvert.NatDexImport.StaleSince(2) is string two && two.Contains("Terastal crystal placement table") &&
                   !two.Contains("Shed Tail"), "a version 2 layer lacks only the later changes");

            Expect(PcConvert.NatDexImport.StaleSince(10)?.Contains("Light That Burns the Sky") == true,
                   "a version 10 layer needs the gesture soundtrack");

            // the start plan
            int now = PcConvert.NatDexImport.OutputVersion;
            var ini = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            string Get(string k) => ini.TryGetValue(k, out var v) ? v : null;
            void Save(int slot, string path) { string u = Sources.Usable(slot, path); ini[Sources.SettingKey(slot)] = Sources.Encode(Sources.Identity(slot, u), u); }
            Sources.Plan Plan(int installed = 1, bool automatic = true) => Sources.Assess(installed, now, PcConvert.NatDexImport.StaleSince(installed), Get, automatic);

            Expect(Plan().What == Sources.Action.Notice, "nothing saved: the notice");
            Save(0, lumi); Save(3, la); Save(6, image);
            Expect(Plan(0).What == Sources.Action.Nothing && Plan(now).What == Sources.Action.Nothing, "no layer / a current layer: nothing");
            var rebuild = Plan();
            Expect(rebuild.What == Sources.Action.Rebuild && rebuild.Paths[0] == Path.GetFullPath(lumi) && rebuild.Paths[3] == Path.GetFullPath(la) &&
                   rebuild.Paths[6] == Path.GetFullPath(image) && rebuild.Paths.Count(x => x != null) == 3, "all saved folders match: rebuild");
            Expect(rebuild.Log.Count == 3 && rebuild.Log.All(l => l.EndsWith("present, matches") && !l.Contains(root)), "log names no path");
            Expect(Plan(automatic: false).What == Sources.Action.Notice, "no automatic update (phones): the notice");
            PcFrameRate.SettingsPath = settings;
            Expect(Sources.BeginUpdate(), "persist the attempt before automatic conversion");
            ini[Sources.FailedKey] = PcSettingsIni.Get(Sources.FailedKey);
            Expect(ini[Sources.FailedKey] == now.ToString(), "interrupted automatic update cannot loop");
            Expect(Plan().What == Sources.Action.Notice && Plan().Message.Contains("did not finish"), "failed for this version: the notice");
            ini[Sources.FailedKey] = (now - 1).ToString();
            Expect(Plan().What == Sources.Action.Rebuild, "failed for an older version: rebuild");
            // a Scarlet/Violet layer from before the curl-noise table: rebuilding without that dump would stamp it current
            // without the table, so ask for the dump; nothing saved: the notice names it
            Expect(PcConvert.NatDexImport.StaleSince(PcConvert.NatDexImport.CurlTableSince - 1).Contains("Curl-noise particle table"),
                   "the stale notice names the curl table");
            int beforeCurl = PcConvert.NatDexImport.CurlTableSince - 1;
            var curl = Sources.Assess(beforeCurl, now, PcConvert.NatDexImport.StaleSince(beforeCurl), Get, true, curlFromDump: true);
            Expect(curl.What == Sources.Action.Ask && curl.Asked.SequenceEqual(new[] { 1 }) && curl.Paths[0] != null &&
                   curl.Message.Contains("select your Scarlet / Violet dump") && curl.Message.Contains("no saved folder") &&
                   curl.Message.Contains("curl-noise particle table") && curl.Log.Any(l => l.StartsWith("Scarlet / Violet: needed")),
                   "curl table, no Violet saved: ask for it: " + curl.Message);
            Expect(Sources.Assess(beforeCurl, now, PcConvert.NatDexImport.StaleSince(beforeCurl), Get, true).What == Sources.Action.Rebuild,
                   "a layer without Scarlet/Violet effects: rebuild as before");
            string sv = Path.Combine(root, "sv");
            Directory.CreateDirectory(Path.Combine(sv, "romfs", "arc"));
            Npdm(sv, 0x01008F6008C5E000UL);
            Save(1, sv);
            curl = Sources.Assess(beforeCurl, now, PcConvert.NatDexImport.StaleSince(beforeCurl), Get, true, curlFromDump: true);
            Expect(curl.What != Sources.Action.Rebuild, "metadata alone cannot supply the curl table");

            // only new files of Scarlet/Violet are missing (OnlyAdds): no other game is looked at
            Sources.Plan Added(bool automatic = true) => Sources.Assess(now - 1, now, "the scenes", Get, automatic, false, null, true);
            string arceus = ini[Sources.SettingKey(3)];
            ini[Sources.SettingKey(3)] = "x|" + Path.Combine(root, "gone");
            Expect(Added().What == Sources.Action.Rebuild && Added().Adds && Added().Asked.Count == 0, "an addition: only Scarlet/Violet's folder counts");
            Expect(Added(false).What == Sources.Action.Notice, "an addition on a phone waits for the player");
            ini[Sources.FailedKey] = now.ToString();
            Expect(Added().What == Sources.Action.Notice && Added().Message.Contains("could not be added"), "an addition that failed: the notice");
            ini[Sources.FailedKey] = (now - 1).ToString();
            string violet = ini[Sources.SettingKey(1)];
            ini.Remove(Sources.SettingKey(1));
            Expect(Added().What == Sources.Action.Ask && Added().Asked.SequenceEqual(new[] { 1 }), "an addition without its folder asks for that one alone");
            ini[Sources.SettingKey(1)] = violet; ini[Sources.SettingKey(3)] = arceus;
            File.WriteAllText(Path.Combine(sv, "exefs", "main"), "fixture");
            curl = Sources.Assess(beforeCurl, now, PcConvert.NatDexImport.StaleSince(beforeCurl), Get, true, curlFromDump: true);
            Expect(curl.What == Sources.Action.Rebuild && curl.Paths[1] != null, "Violet saved and matching: rebuild with it: " + curl.What);
            ini.Remove(Sources.SettingKey(1));
            ini[Sources.RememberKey] = "0";
            curl = Sources.Assess(beforeCurl, now, PcConvert.NatDexImport.StaleSince(beforeCurl), Get, true, curlFromDump: true);
            Expect(curl.What == Sources.Action.Notice && curl.Message.Contains("curl-noise particle table") && curl.Asked.Count == 0,
                   "remembering off: the notice names the table");
            ini.Remove(Sources.RememberKey);
            // NeedsCurlTable: stamped before 4, built with Scarlet/Violet, no table file
            string old3 = Path.Combine(root, "old3");
            Directory.CreateDirectory(Path.Combine(old3, "NatDex"));
            File.WriteAllText(Path.Combine(old3, "NatDex", "natdex.json"), "{\"format\":1,\"output\":3,\"gen9\":true}");
            Expect(PcConvert.NatDexImport.NeedsCurlTable(old3, 3) && !PcConvert.NatDexImport.NeedsCurlTable(old3, PcConvert.NatDexImport.CurlTableSince) &&
                   !PcConvert.NatDexImport.NeedsCurlTable(null, 0), "an old Scarlet/Violet layer needs the table");
            string output = Path.Combine(root, "output");
            string generated = Path.Combine(output, PcConvert.NatDexImport.Assets, "NatDex");
            Directory.CreateDirectory(Path.Combine(generated, "Effects"));
            string manifest = Path.Combine(generated, "natdex.json");
            File.WriteAllText(manifest, "{\"gen9\":true}");
            try
            {
                PcConvert.NatDexImport.ValidateReplacement(old3, output);
                throw new Exception("Missing generated table accepted");
            }
            catch (InvalidDataException) { }
            string table = Path.Combine(generated, "Effects", "curl_noise.bin");
            File.WriteAllText(table, "fixture");
            PcConvert.NatDexImport.ValidateReplacement(old3, output);
            File.Delete(table);
            File.WriteAllText(manifest, "{\"gen9\":false}");
            PcConvert.NatDexImport.ValidateReplacement(old3, output);
            File.WriteAllText(Path.Combine(old3, "NatDex", "natdex.json"), "{\"format\":1,\"output\":3,\"gen9\":false}");
            Expect(!PcConvert.NatDexImport.NeedsCurlTable(old3, 3), "a layer without gen 9 does not");
            ini[Sources.RememberKey] = "0";
            Expect(Plan().What == Sources.Action.Notice && Plan().Log.Count == 0, "remembering off: the saved folders are not used");
            ini.Remove(Sources.RememberKey);

            // a renamed dump folder: asked for again, naming what is out of date and which dump
            Directory.Move(la, la + "-moved");
            var ask = Plan();
            Expect(ask.What == Sources.Action.Ask && ask.Asked.SequenceEqual(new[] { 3 }) && ask.Paths[0] != null && ask.Paths[3] == null,
                   "a missing folder: ask for it");
            Expect(ask.Message.StartsWith("National Dex: ") && ask.Message.Contains("Legends Arceus ranged-attack clips") &&
                   ask.Message.Contains("select your Legends Arceus dump") && !ask.Message.Contains(root), "the ask names the import and the dump: " + ask.Message);
            Expect(ask.Log.Contains("Legends Arceus: saved folder missing"), "missing in the log");
            Directory.Move(la + "-moved", la);
            Npdm(la, 0x0100F43008C44000UL);                 // (another title in the same folder)
            File.WriteAllBytes(image, new byte[101]);       // (another image under the same name)
            ask = Plan();
            Expect(ask.What == Sources.Action.Ask && ask.Asked.SequenceEqual(new[] { 3, 6 }) &&
                   ask.Message.Contains("Legends Arceus and Ultra Sun / Moon dumps"), "changed folders: ask for both: " + ask.Message);
            ini.Remove(Sources.SettingKey(3)); ini.Remove(Sources.SettingKey(6));
            Expect(Plan().What == Sources.Action.Notice, "Luminescent alone saved: the notice");
            // the installed mod's originals: nothing is saved for Luminescent, and it is never asked for
            Sources.Plan Own(bool curl = false) => Sources.Assess(1, now, PcConvert.NatDexImport.StaleSince(1), Get, true, curl, kept);
            ini[Sources.SettingKey(0)] = "folder|" + Path.Combine(root, "gone");
            Expect(Own().What == Sources.Action.Notice && Own(true).What == Sources.Action.Notice, "no game saved: the notice");
            Save(3, la);
            Expect(Own().What == Sources.Action.Rebuild && Own().Paths[0] == kept && Own().Paths[3] != null, "a game saved: rebuild from the originals");
            Expect(Plan().What == Sources.Action.Ask && Plan().Asked.SequenceEqual(new[] { 0 }), "without them: the missing folder is asked for");
            ini.Remove(Sources.SettingKey(0));
            Expect(Own().What == Sources.Action.Rebuild && Plan().What == Sources.Action.Notice, "nothing saved for Luminescent");
            ini.Remove(Sources.SettingKey(3)); Save(0, lumi);

            // no start menu: the ask / notice on the pre-game screen, once per output version
            var notice = Plan();
            Expect(Sources.NoticeBeforeGame(notice, now, false, false, null), "menu off: the notice before the game");
            Expect(!Sources.NoticeBeforeGame(notice, now, true, false, null), "menu on: the menu shows it");
            Expect(!Sources.NoticeBeforeGame(notice, now, false, true, null), "the menu's relaunch: shown already");
            Expect(!Sources.NoticeBeforeGame(notice, now, false, false, now.ToString()), "once per version");
            Expect(Sources.NoticeBeforeGame(notice, now, false, false, (now - 1).ToString()), "again for a newer version");
            Expect(!Sources.NoticeBeforeGame(rebuild, now, false, false, null) && !Sources.NoticeBeforeGame(Plan(now), now, false, false, null),
                   "rebuild / current: no notice");
            Expect(Sources.AllKeys.Count() == Sources.Titles.Length + 1 && Sources.AllKeys.All(k => k.StartsWith("natdex_")), "the keys Forget removes");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
        Console.Write("ok");
    }
}
