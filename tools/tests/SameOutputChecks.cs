// The shader converter's identity (Player/Converter/IShaderRewriter.cs) and its keyword unions, driven by tools/tests/test_shader_same_output.py, which
// puts ShaderRewriters' and Unions' own text in place of the two marks.
using System; using System.Collections.Generic; using System.Linq; using System.Reflection; using System.Runtime.CompilerServices; using System.Threading; using System.Threading.Tasks;
public class SerializedFile { }
public interface IShaderRewriter { int Apply(SerializedFile file, string container, Dictionary<string, int> stats); }
class Writer : IShaderRewriter { public int Apply(SerializedFile file, string container, Dictionary<string, int> stats) => 0; }
//SHADER_REWRITERS
static class Program
{
    static string Key(IEnumerable<string> keywords) => string.Join(" ", keywords.OrderBy(k => k, StringComparer.Ordinal));
//UNIONS

    // the rule as it was first written: slow, and plain to read
    static List<HashSet<string>> Plain(List<HashSet<string>> vsets, List<HashSet<string>> fsets)
    {
        var together = new HashSet<string>(StringComparer.Ordinal);
        foreach (var k in vsets.Concat(fsets)) foreach (var x in k) foreach (var y in k) together.Add(x + "\n" + y);
        var vseen = new HashSet<string>(vsets.SelectMany(k => k)); var fseen = new HashSet<string>(fsets.SelectMany(k => k));
        bool Group(string x, string y) => !together.Contains(x + "\n" + y) && (vseen.Contains(x) && vseen.Contains(y) || fseen.Contains(x) && fseen.Contains(y));
        var listed = new HashSet<string>(vsets.Concat(fsets).Select(Key)); var result = new List<HashSet<string>>();
        foreach (var v in vsets)
            foreach (var f in fsets)
            {
                var u = new HashSet<string>(v); u.UnionWith(f);
                if (u.Count == v.Count || u.Count == f.Count || listed.Contains(Key(u)) || u.Any(x => u.Any(y => Group(x, y)))) continue;
                if (vsets.Any(x => x.Count > v.Count && x.IsSubsetOf(u)) || fsets.Any(x => x.Count > f.Count && x.IsSubsetOf(u))) continue;
                listed.Add(Key(u)); result.Add(u);
            }
        return result;
    }

    static int Main()
    {
        ShaderRewriters.Default = () => new Writer(); ShaderRewriters.DefaultIdentity = "now";
        if (!ShaderRewriters.Current("now") || ShaderRewriters.Current("before") || ShaderRewriters.Current(null)) { Console.WriteLine("without a list"); return 1; }
        ShaderRewriters.SameOutput = new[] { "before" };
        if (!ShaderRewriters.Current("now") || !ShaderRewriters.Current("before") || ShaderRewriters.Current("older") || ShaderRewriters.Current(null)) { Console.WriteLine("with a list"); return 1; }
        int made = 0;
        for (int seed = 0; seed < 400; seed++)
        {
            var r = new Random(seed); int words = r.Next(1, seed % 9 == 0 ? 140 : 9);
            List<HashSet<string>> Sets() => Enumerable.Range(0, r.Next(0, 14)).Select(_ => new HashSet<string>(Enumerable.Range(0, r.Next(0, 5)).Select(_ => "K" + r.Next(words)))).GroupBy(Key).Select(g => g.First()).ToList();
            List<HashSet<string>> v = Sets(), f = Sets(); var plain = Plain(v, f).Select(Key).ToList();
            if (!plain.SequenceEqual(Unions(v, f).Select(Key))) { Console.WriteLine("unions of seed " + seed); return 1; }
            made += plain.Count;
        }
        Console.WriteLine(made > 500 ? "ok" : "only " + made + " unions tried");
        return 0;
    }
}
