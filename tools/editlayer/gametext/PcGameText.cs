// PcPlatform.PcGameText (edit layer, compiled into the patch assembly): the game's own texts the edit layer's code uses (label
// keys, asset paths, menu labels, log lines), by their index in the game's string literal table. gametext/literals.py turned each
// such literal of the edit layer's code into Lit(<index>) (gametext/literals.py) - the repository holds the indices only
// (gametext/game_literals.txt, with the metadata's SHA-256). The player's first start wrote the texts from the user's own
// global-metadata.dat into <data>/code/game_texts.txt (Lustre.Player PcDebugViewText.WriteLiterals); in the Editor, setup's
// editor_mode stage wrote them into <project>/SetupWork/generated-editor/game_texts.txt. This reads that file once. A missing
// file is an error (every text reads as ""); so is a missing text.
namespace PcPlatform
{
    public static class PcGameText
    {
        static global::System.Collections.Generic.Dictionary<int, string> s_texts;
        static readonly global::System.Collections.Generic.HashSet<int> s_reported = new global::System.Collections.Generic.HashSet<int>();

        public static string Lit(int index)
        {
            var texts = s_texts ?? Load();
            if (texts.TryGetValue(index, out var s)) return s;
            if (texts.Count > 0 && s_reported.Add(index))
                global::UnityEngine.Debug.LogError("[PcGameText] text " + index + " is not in the game texts file");
            return "";
        }

        static global::System.Collections.Generic.Dictionary<int, string> Load()
        {
            var d = new global::System.Collections.Generic.Dictionary<int, string>();
            try
            {
                var path = global::UnityEngine.Application.isEditor
                    ? global::System.IO.Path.Combine(global::System.IO.Path.GetDirectoryName(global::UnityEngine.Application.dataPath),
                                                     "SetupWork", "generated-editor", PcDebugViewText.LiteralsFileName)
                    : global::System.IO.Path.Combine(PcGameAssembly.CodeDir, PcDebugViewText.LiteralsFileName);
                if (!global::PcConvert.PackFiles.Exists(path))
                {
                    global::UnityEngine.Debug.LogError("[PcGameText] no " + path + " - the game's texts read as \"\" (Editor: run setup's "
                                                       + "editor_mode stage again; player: start it once with --prepare)");
                    return s_texts = d;
                }
                foreach (var line in global::PcConvert.PackFiles.ReadAllLines(path))
                {
                    int tab = line.IndexOf('\t');
                    if (tab > 0) d[int.Parse(line.Substring(0, tab))] = Unescape(line.Substring(tab + 1));
                }
                s_texts = d;                 // kept once read (or found missing); a failed read is tried again on the next call
            }
            catch (global::System.Exception e) { global::UnityEngine.Debug.LogWarning("[PcGameText] " + e.Message); }
            return d;
        }

        static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new global::System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length) { char n = s[++i]; sb.Append(n == 'n' ? '\n' : n == 'r' ? '\r' : n); }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
