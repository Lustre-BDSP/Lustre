// The Kraken decoder as the import calls it: Lustre's own library (native/kraken) in this process, on the made-up blocks of native/kraken/test. A block it refuses is
// an ordinary "cannot be read"; without the library the import stops, naming the file. test_player_environment.py puts the library beside this program.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using PcConvert;

static class KrakenChecks
{
    internal static void Run()
    {
        void Expect(bool ok, string what) { if (!ok) throw new Exception("Kraken: " + what); }
        Exception Fails(Action a) { try { a(); return null; } catch (Exception e) { return e; } }
        string cases = Path.Combine(AppContext.BaseDirectory, "made_blocks.test");
        if (!File.Exists(cases)) return;
        var kraken = new Kraken();

        bool there = false;
        NativeLibrary.SetDllImportResolver(typeof(Kraken).Assembly, (name, _, _) => name != "lustre_kraken" ? IntPtr.Zero : there ? IntPtr.Zero : throw new DllNotFoundException(name));
        foreach (var use in new Action[] { kraken.Require, () => kraken.Decode(new byte[] { 0x8c, 6, 7, 0xff, 0xff, 0x5a }, 1000) })
            Expect(Fails(use) is KrakenMissingException { Message: var gone } e && gone.Contains("lustre_kraken.") && gone.EndsWith("Nothing was changed.") && SourceFiles.Stops(e), "missing");
        there = true;
        kraken.Require();

        int done = 0, refused = 0;
        var good = new List<(byte[] Block, byte[] Made)>();
        using (var f = new BinaryReader(File.OpenRead(cases)))
            for (f.BaseStream.Position = 5; f.BaseStream.Position < f.BaseStream.Length;)
            {
                int named = f.ReadInt32(), length = f.ReadInt32();
                uint size = f.ReadUInt32();
                string name = Encoding.UTF8.GetString(f.ReadBytes(named));
                bool bad = size == uint.MaxValue;
                if (bad) size = f.ReadUInt32();
                byte[] block = f.ReadBytes(length), made = bad ? null : f.ReadBytes((int)size);
                // (a stored block has a way of its own, and the archive asks for no size over 256 MB: neither comes here)
                if (size == 0 || size > 268435456 || !TrinityArchive.IsKrakenBlock(block, (int)size)) { if (block.Length > 1 && bad) Expect(Fails(() => kraken.Decode(block, (int)Math.Min(size, int.MaxValue))) is InvalidDataException, name); continue; }
                if (bad) { Expect(Fails(() => kraken.Decode(block, (int)size)) is InvalidDataException, name + ": has to be refused"); refused++; }
                else { Expect(kraken.Decode(block, (int)size).AsSpan().SequenceEqual(made), name); good.Add((block, made)); done++; }
            }
        Expect(done > 20 && refused > 40, "too few cases (" + done + ", " + refused + ")");
        Expect(Fails(() => kraken.Decode(new byte[] { 1, 2, 3 }, 3)) is InvalidDataException, "no Kraken block");
        var right = new bool[400];
        Parallel.For(0, right.Length, i => { var (block, made) = good[i % good.Count]; right[i] = kraken.Decode(block, made.Length).AsSpan().SequenceEqual(made); });
        Expect(right.All(x => x), "several threads");
    }
}
