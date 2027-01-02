// PC platform layer: Scarlet and Violet's Tera Shards: their names and texts in every language and their pictures, as files of their own beside the
// National Dex. Nothing of the item table is written: the game side (NatDex.TeraShards) makes the rows, so a National Dex gets the shards as an addition.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    internal static class TeraShards
    {
        /// <summary>In the National Dex's folder: a line for each text, "language, table, item, text", with \n for a new line.</summary>
        internal const string Texts = "tera_shards.tsv";
        internal const int Normal = 1862, Fairy = 1879, Stellar = 2549;
        internal static IEnumerable<int> Items => Enumerable.Range(Normal, Fairy - Normal + 1).Append(Stellar);

        /// <summary>dir: the National Dex's folder. False: this game has no shards, and nothing is written. One without the Stellar shard (from before the
        /// expansion) gives the eighteen.</summary>
        internal static bool Write(TrinityArchive violet, string dir, Action<string> say)
        {
            var text = new StringBuilder();
            var named = new Dictionary<int, int>();
            string[] tables = MegaMessages.ExtraTables.Where(t => t.StartsWith("item", StringComparison.Ordinal)).ToArray();
            foreach (var (source, language) in MegaMessages.Languages)
                foreach (string table in tables)
                {
                    var lines = NatDexLabels.Lines(violet, "message/dat/" + source + "/common/" + table, null);
                    foreach (int item in Items)
                    {
                        string line = lines.TryGetValue((item, -1), out var raw) ? Plain(raw, source == "JPN") : "";
                        if (line.Length == 0) continue;
                        text.Append(language).Append('\t').Append(table).Append('\t').Append(item).Append('\t').Append(line.Replace("\n", "\\n")).Append('\n');
                        if (table == "itemname") named[item] = named.GetValueOrDefault(item) + 1;
                    }
                }
            // (a nameless item stops the game at the Bag)
            var whole = Items.Where(i => named.GetValueOrDefault(i) == MegaMessages.Languages.Length).ToHashSet();
            if (!Enumerable.Range(Normal, Fairy - Normal + 1).All(whole.Contains)) { SourceFiles.Skipped(say, "No Tera Shards: these files of Scarlet/Violet do not name them."); return false; }
            string icons = Path.Combine(dir, "icons");
            Directory.CreateDirectory(icons);
            int drawn = 0;
            foreach (int item in whole)
            {
                string key = $"appli/tex/icon_item/item_{item:D4}/item_{item:D4}.bntx";
                if (!violet.Has(key) || NatDexItems.Picture("icons of Tera Shards", "Scarlet/Violet: " + key, () => violet.Read(key), say) is not { } image) continue;
                NatDexItems.Png(Path.Combine(icons, $"item_{MegaItems.Picture + item}.png"), image);
                drawn++;
            }
            File.WriteAllText(Path.Combine(dir, Texts), string.Concat(text.ToString().Split('\n').Where(l => l.Length > 0 && whole.Contains(int.Parse(l.Split('\t')[2]))).Select(l => l + "\n")));
            say?.Invoke($"Tera Shards from Scarlet/Violet: {whole.Count}, {drawn} pictures.");
            return true;
        }

        // A line as plain text: what the game takes in as words and line breaks.
        static string Plain(ushort[] line, bool kana)
        {
            var all = new StringBuilder();
            foreach (Row word in (List<object>)MegaMessages.ConvertLine(line, "", 0, new Row(), 1, plain: true, kana: kana)["wordDataArray"])
            {
                all.Append((string)word["str"]);
                if ((int)word["eventID"] == 1) all.Append('\n');
            }
            return all.ToString().Trim();
        }
    }
}
