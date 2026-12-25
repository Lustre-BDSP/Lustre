// PcPlatform.PcDebugViewTableData (edit layer, compiled into the patch assembly): what the clean-room Pml.DebugViewTable's static
// constructor fills its six name arrays from (clean-room batch 9; the contract: every element filled, never null, index order).
// The texts are game data: Lustre.Player's PcDebugViewText wrote them at the first start from the user's own global-metadata.dat
// into <data>/code/debugview_table.txt; this reads that file. No file, a missing section or an array of another size: "" everywhere
// (the debug view shows empty names) - Generated says which.
namespace PcPlatform
{
    public static class PcDebugViewTableData
    {
        public static bool Generated { get; private set; }

        public static void Fill(string[] itemNames, string[] monsNames, string[] strSetArr, string[] strStdArr, string[] tokuseiNames, string[] wazaNames)
        {
            var arrays = new[] { itemNames, monsNames, strSetArr, strStdArr, tokuseiNames, wazaNames };
            foreach (var a in arrays)
                for (int i = 0; i < a.Length; i++) a[i] = "";
            try
            {
                var path = global::System.IO.Path.Combine(PcGameAssembly.CodeDir, PcDebugViewText.FileName);
                if (!global::PcConvert.PackFiles.Exists(path)) return;
                var lines = global::PcConvert.PackFiles.ReadAllLines(path);
                // the whole file is checked before any name is copied: a bad section leaves every array ""
                var parsed = new string[arrays.Length][];
                int at = 0;
                while (at < lines.Length)
                {
                    var head = lines[at++].Split(' ');
                    int k = int.Parse(head[1]), count = int.Parse(head[2]);
                    if (k < 0 || k >= arrays.Length || count != arrays[k].Length || at + count > lines.Length || parsed[k] != null) return;
                    parsed[k] = new string[count];
                    for (int i = 0; i < count; i++) parsed[k][i] = Unescape(lines[at + i]);
                    at += count;
                }
                if (global::System.Array.IndexOf(parsed, null) >= 0) return;
                for (int k = 0; k < arrays.Length; k++) global::System.Array.Copy(parsed[k], arrays[k], arrays[k].Length);
                Generated = true;
            }
            catch (global::System.Exception e) { global::UnityEngine.Debug.LogWarning("[PcDebugViewTableData] " + e.Message); }
        }

        static string Unescape(string s)
        {
            if (s.IndexOf('\\') < 0) return s;
            var sb = new global::System.Text.StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\' && i + 1 < s.Length)
                {
                    char n = s[++i];
                    sb.Append(n == 'n' ? '\n' : n == 'r' ? '\r' : n);
                }
                else sb.Append(c);
            }
            return sb.ToString();
        }
    }
}
