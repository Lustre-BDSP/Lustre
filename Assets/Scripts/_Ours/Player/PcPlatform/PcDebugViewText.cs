#if !SWITCH
// PC platform layer: the texts of the game's debug view table (Pml.DebugViewTable: item, Pokemon, battle-message, ability and move
// names), written at the first start from the user's OWN global-metadata.dat.
//
// The clean-room Pml.DebugViewTable (edit layer) fills its six arrays from PcPlatform.PcDebugViewTableData (the
// edit layer's patch assembly), which reads the file this writes: <data>/code/debugview_table.txt. The texts are game data, so they
// are in neither the repository nor the player: the edit layer bundle carries only dvt_literals.txt - per array, runs of indices
// into the metadata's string literal table (tools/editlayer/dvt) and the SHA-256 of the metadata they are for. Another metadata
// (another edition / version): no file, and the table's arrays hold "" (the debug view shows empty names).
// File: `array <k> <count>` then one element per line, escaped (\\ \n \r). The same for the single texts clean-room code reads
// (PcGameText.Lit): WriteLiterals -> <data>/code/game_texts.txt.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static class PcDebugViewText
    {
        public const string FileName = "debugview_table.txt";
        public const string LiteralsFileName = "game_texts.txt";

        /// <summary>The name of the per-index text hashes beside the list (tools/editlayer/gametext/literals.py HASHES).</summary>
        public const string LiteralHashesFileName = "game_literals_sha256.txt";

        /// <summary>The single game texts clean-room code reads through PcGameText.Lit(index) (tools/editlayer/gametext/game_literals.txt:
        /// `metadata <sha256>` then one string literal index per line) from the user's metadata into <paramref name="outFile"/>:
        /// `<index> <tab> <escaped text>` per line. The indices are the listed metadata's (Brilliant Diamond's); another edition's
        /// metadata (Shining Pearl) is matched through each text's SHA-256 (game_literals_sha256.txt beside the list: `<index>
        /// <tab> <sha256 of the UTF-8>`), and the file keeps the listed index, which is what the code calls Lit with (the rule of
        /// literals.py write_texts). False (and no file) when a listed text is not in the user's metadata.</summary>
        public static bool WriteLiterals(string metadataPath, string listFile, string outFile, Action<string> log)
        {
            try
            {
                if (File.Exists(outFile)) File.Delete(outFile);
                var lines = File.ReadAllLines(listFile);
                if (lines.Length == 0 || !lines[0].StartsWith("metadata ", StringComparison.Ordinal))
                { log?.Invoke("game texts: " + listFile + " is not a game text list - left empty"); return false; }
                bool same = lines[0] == "metadata " + PcGenerate.Sha256(metadataPath);
                var md = File.ReadAllBytes(metadataPath);
                if (BitConverter.ToUInt32(md, 0) != 0xFAB11BAF || BitConverter.ToInt32(md, 4) != 24) return false;
                int table = BitConverter.ToInt32(md, 8), literals = BitConverter.ToInt32(md, 12) / 8, data = BitConverter.ToInt32(md, 16);
                string Text(int i) => Encoding.UTF8.GetString(md, data + BitConverter.ToInt32(md, table + 8 * i + 4), BitConverter.ToInt32(md, table + 8 * i));
                var hashOf = new Dictionary<int, string>();                   // listed index -> its text's hash (another edition)
                Dictionary<string, int> byHash = null;
                if (!same)
                {
                    // another edition: the same texts at other indices, found by their hashes
                    string hashes = Path.Combine(Path.GetDirectoryName(listFile), LiteralHashesFileName);
                    if (!File.Exists(hashes))
                    { log?.Invoke("game texts: the list is for another game version and has no " + LiteralHashesFileName + " - left empty"); return false; }
                    foreach (var row in File.ReadAllLines(hashes))
                    {
                        int tab = row.IndexOf('\t');
                        if (tab > 0) hashOf[int.Parse(row.Substring(0, tab))] = row.Substring(tab + 1).Trim();   // (texts alike keep every index)
                    }
                    byHash = new Dictionary<string, int>();
                    using var sha = System.Security.Cryptography.SHA256.Create();
                    for (int i = 0; i < literals; i++)
                    {
                        int length = BitConverter.ToInt32(md, table + 8 * i), at = BitConverter.ToInt32(md, table + 8 * i + 4);
                        string h = Convert.ToHexString(sha.ComputeHash(md, data + at, length)).ToLowerInvariant();
                        if (!byHash.ContainsKey(h)) byHash[h] = i;                // (the first index wins, as in literals.py)
                    }
                }
                var sb = new StringBuilder();
                int n = 0;
                for (int k = 1; k < lines.Length; k++)
                {
                    if (lines[k].Length == 0) continue;
                    int i = int.Parse(lines[k]), mine = i;
                    if (!same)
                    {
                        if (!hashOf.TryGetValue(i, out var h) || !byHash.TryGetValue(h, out mine))
                        { log?.Invoke("game texts: listed text " + i + " is not in your metadata - left empty"); return false; }
                    }
                    else if (i < 0 || i >= literals) { log?.Invoke("game texts: literal " + i + " outside the metadata"); return false; }
                    sb.Append(i).Append('\t').Append(Text(mine).Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r")).Append('\n');
                    n++;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(outFile));
                File.WriteAllText(outFile + ".part", sb.ToString());
                File.Move(outFile + ".part", outFile, true);
                log?.Invoke("game texts: " + n + " from your metadata" + (same ? "" : " (another edition: matched by their SHA-256)") + " -> " + outFile);
                return true;
            }
            catch (Exception e)
            {
                log?.Invoke("game texts: " + e.GetType().Name + ": " + e.Message + " - left empty");
                return false;
            }
        }

        /// <summary>Writes <paramref name="outFile"/> from the metadata by the list in <paramref name="literalsFile"/>; false (and no
        /// file) when the list is for another metadata or does not fit it.</summary>
        public static bool Write(string metadataPath, string literalsFile, string outFile, Action<string> log)
        {
            try
            {
                if (File.Exists(outFile)) File.Delete(outFile);
                var md = File.ReadAllBytes(metadataPath);
                string want = null; int[] sizes = null;
                var arrays = new List<List<(int First, int Count)>>();
                foreach (var raw in File.ReadAllLines(literalsFile))
                {
                    var f = raw.Trim().Split(' ');
                    if (f.Length == 0 || f[0].Length == 0 || f[0] == "#") continue;
                    if (f[0] == "metadata") want = f[1];
                    else if (f[0] == "sizes") sizes = Array.ConvertAll(f[1..], int.Parse);
                    else if (f[0] == "array") arrays.Add(new List<(int, int)>());
                    else arrays[^1].Add((int.Parse(f[0]), int.Parse(f[1])));
                }
                if (want != PcGenerate.Sha256(metadataPath)) { log?.Invoke("debug view texts: the list is for another game version - left empty"); return false; }
                if (BitConverter.ToUInt32(md, 0) != 0xFAB11BAF || BitConverter.ToInt32(md, 4) != 24) { log?.Invoke("debug view texts: not an IL2CPP v24 metadata"); return false; }
                int table = BitConverter.ToInt32(md, 8), tableSize = BitConverter.ToInt32(md, 12), data = BitConverter.ToInt32(md, 16);
                int literals = tableSize / 8;
                string Literal(int i)
                {
                    if (i < 0 || i >= literals) throw new IndexOutOfRangeException("literal " + i);
                    int length = BitConverter.ToInt32(md, table + 8 * i), at = BitConverter.ToInt32(md, table + 8 * i + 4);
                    return Encoding.UTF8.GetString(md, data + at, length);
                }
                var sb = new StringBuilder();
                for (int k = 0; k < arrays.Count; k++)
                {
                    int count = 0;
                    foreach (var r in arrays[k]) count += r.Count;
                    if (sizes == null || k >= sizes.Length || count != sizes[k]) { log?.Invoke("debug view texts: the list's array " + k + " has " + count + " elements"); return false; }
                    sb.Append("array ").Append(k).Append(' ').Append(count).Append('\n');
                    foreach (var r in arrays[k])
                        for (int j = 0; j < r.Count; j++)
                            sb.Append(Literal(r.First + j).Replace("\\", "\\\\").Replace("\n", "\\n").Replace("\r", "\\r")).Append('\n');
                }
                Directory.CreateDirectory(Path.GetDirectoryName(outFile));
                File.WriteAllText(outFile + ".part", sb.ToString());
                File.Move(outFile + ".part", outFile, true);
                log?.Invoke("debug view texts: " + arrays.Count + " tables from your metadata -> " + outFile);
                return true;
            }
            catch (Exception e)
            {
                log?.Invoke("debug view texts: " + e.GetType().Name + ": " + e.Message + " - left empty");
                return false;
            }
        }
    }
}
#endif
