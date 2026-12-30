// NupFile on packages made by test_nup.py: NupChecks <package>. Reads every file of the mounted package three ways and writes them out as "name TAB content in hex",
// or prints what the player reads when it cannot be used.
using System;
using System.IO;
using System.Linq;
using PcConvert;

static class NupChecks
{
    static int Main(string[] args)
    {
        string path = args[0], root = Path.Combine(Path.GetFullPath(path), "content");       // (as PcPrepare.Open makes it: the copy is known by its full path)
        if (!NupFile.Is(path)) { Console.WriteLine("not taken for one"); return 3; }
        var said = new StringWriter();
        try
        {
            var nup = new NupFile(() => File.OpenRead(path));
            using (nup.Mount(root))
            {
                if (!MountedCopy.Find(root + "/romfs/x", out var copy, out var rel) || rel != "romfs/x" || MountedCopy.Find(path, out _, out _) || MountedCopy.Find(root + "s", out _, out _)) return 4;
                var names = copy.List("", true);
                if (!names.SequenceEqual(nup.Names) || copy.Size != nup.Size || copy.Count != names.Count) return 5;
                said.WriteLine(string.Join(" ", copy.List("", false, true)));
                foreach (string name in names)
                {
                    // (as a stream first: damage has to be seen there too)
                    byte[] part = new byte[(int)Math.Min(5, copy.Length(name))], whole;
                    var piecewise = new MemoryStream();
                    using (var s = copy.Open(name))
                    {
                        s.CopyTo(piecewise);
                        // (back and forward again, as a reader of a bundle's directory does)
                        s.Seek(-part.Length, SeekOrigin.End);
                        for (int n = 0, got; n < part.Length && (got = s.Read(part, n, part.Length - n)) > 0; n += got) { }
                        whole = copy.Bytes(name);
                        if (!whole.AsSpan(whole.Length - part.Length).SequenceEqual(part) || s.Length != whole.Length) return 6;
                    }
                    if (!whole.AsSpan().SequenceEqual(piecewise.ToArray())) return 7;
                    said.WriteLine(name + "\t" + Convert.ToHexString(whole));
                }
            }
            Console.Write(said);
            return MountedCopy.Find(root, out _, out _) ? 8 : 0;
        }
        catch (BadCopyException e) { Console.WriteLine(e.Message); return 2; }
    }
}
