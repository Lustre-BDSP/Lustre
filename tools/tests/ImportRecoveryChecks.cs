// A damaged file of a game costs what needs it and nothing more, and an automatic update never replaces a layer with a poorer one. The files
// here are made up.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PcConvert;

static class ImportRecoveryChecks
{
    // one table of the games' tables format: null a field that is not there, else a byte, an int, a float, a text, a table or a list of tables
    sealed class T { internal object[] F; internal T(params object[] f) { F = f; } }

    static byte[] Bytes(T root)
    {
        var b = new List<byte>(new byte[4]);
        void Patch(int at, int value) { for (int i = 0; i < 4; i++) b[at + i] = (byte)(value >> 8 * i); }
        void Int(int value) => b.AddRange(BitConverter.GetBytes(value));
        int Write(object o)
        {
            while (b.Count % 4 != 0) b.Add(0);
            int start = b.Count;
            if (o is string s) { Int(Encoding.UTF8.GetByteCount(s)); b.AddRange(Encoding.UTF8.GetBytes(s)); b.Add(0); return start; }
            if (o is T[] list)
            {
                Int(list.Length);
                foreach (var _ in list) Int(0);
                for (int i = 0; i < list.Length; i++) Patch(start + 4 + 4 * i, Write(list[i]) - (start + 4 + 4 * i));
                return start;
            }
            var f = ((T)o).F;
            int size = (4 + 2 * f.Length + 3) / 4 * 4, table = start + size;
            b.AddRange(BitConverter.GetBytes((ushort)(4 + 2 * f.Length)));
            b.AddRange(BitConverter.GetBytes((ushort)(4 + 4 * f.Length)));
            for (int i = 0; i < f.Length; i++) b.AddRange(BitConverter.GetBytes((ushort)(f[i] == null ? 0 : 4 + 4 * i)));
            while (b.Count < table) b.Add(0);
            Int(size);
            foreach (var x in f) Int(x is int n ? n : x is byte v ? v : x is float r ? BitConverter.SingleToInt32Bits(r) : 0);
            for (int i = 0; i < f.Length; i++) if (f[i] is string or T or T[]) Patch(table + 4 + 4 * i, Write(f[i]) - (table + 4 + 4 * i));
            return table;
        }
        Patch(0, Write(root));
        return b.ToArray();
    }

    static TrinityTimeline.Cue Light(string key, int start, int end, float? from, float to)
    {
        var p = new List<T> { new T("Name", null, new T("Global")), new T("AttributeName", null, new T(key)), new T("ChangeBeginParameter", null, new T((byte)(from == null ? 0 : 1))),
            new T("ChangeEndParameter", null, new T((byte)1)), new T("BeginParamater", null, new T(from ?? 0f)), new T("EndParamater", null, new T(to)) };
        return new TrinityTimeline.Cue(0, -1, new TrinityTable(Bytes(new T("ligth", "Light/SetDirectApplierFloat", start, end, null, null, null, null, null, p.ToArray()))));
    }

    static void Fails<E>(Action a, string what) where E : Exception
    {
        try { a(); } catch (E e) when (e.GetType() == typeof(E)) { return; }
        throw new Exception("Import recovery: " + what);
    }
    static void Is(bool ok, string what) { if (!ok) throw new Exception("Import recovery: " + what); }

    internal static void Run()
    {
        // a record that is missing or doubled is a fault of the file, which a part of the import does without
        var records = new[] { 1, 2, 2 };
        Is(records.Only(r => r == 1) == 1 && records.Foremost(r => r == 2) == 2 && new[] { 7 }.Only() == 7, "the record");
        Fails<InvalidDataException>(() => records.Only(r => r == 2), "a doubled record");
        Fails<InvalidDataException>(() => records.Only(r => r == 3), "a missing record");
        Fails<InvalidDataException>(() => records.Foremost(r => r == 3), "a missing first record");
        Fails<InvalidDataException>(() => new TeraFaintActions(new TrinityTimeline(100)), "a faint timeline without its records");

        // sizes that a file only claims
        static byte[] Motion(int frames) => Bytes(new T(new T(null, frames, 30)));
        Is(new TrinityMotion(Motion(216000)).Frames == 216000, "a long motion");
        Fails<InvalidDataException>(() => new TrinityMotion(Motion(int.MaxValue)), "a motion of two billion frames");
        Fails<ConvertException>(() => Lz4.Decode(new byte[] { 0x10, 1 }, 0, 2, 0x7ffffff0), "two bytes that promise two gigabytes");
        Is(Lz4.Decode(new byte[] { 0x10, 9 }, 0, 2, 1)[0] == 9 && Lz4.Decode(Array.Empty<byte>(), 0, 0, 0).Length == 0, "a small block");
        var nso = new byte[0x101];
        BitConverter.GetBytes(0x304F534E).CopyTo(nso, 0);
        BitConverter.GetBytes(1).CopyTo(nso, 0x0C);
        BitConverter.GetBytes(0x100).CopyTo(nso, 0x10);
        BitConverter.GetBytes(0x7ffffff0).CopyTo(nso, 0x18);
        BitConverter.GetBytes(1).CopyTo(nso, 0x60);
        Fails<InvalidDataException>(() => NsoImage.Read(nso), "a program that promises two gigabytes");

        // a move keys the colour fringes and the blur's centre on the light record alone: no other profile is needed
        var post = new SvScreenPost(new[] { Light("PfxChromaticAberrationEnable", 10, 11, null, 1), Light("PfxChromaticAberrationIntensity", 10, 12, null, 20),
            Light("PfxChromaticAberrationEnable", 11, 30, 1, 1), Light("PfxRadialBlurEnable", 40, 50, 1, 1), Light("PfxRadialBlurPositionX", 40, 42, .7f, .7f),
            Light("PfxRadialBlurPositionY", 40, 42, .3f, .3f) });
        SvScreenPost.Frame At(int frame) => post.Sample(frame, (.5f, .5f));
        Is(post.Active && post.HasAberration && post.HasBlur, "the light record's effects");
        Is(!At(9).Aberration && At(12).Aberration && At(12).AberrationIntensity == 20 && At(29).Aberration && !At(30).Aberration, "colour fringes");
        Is(!At(39).Blur && At(45).Blur && At(45).CentreX == .7f && Math.Abs(At(45).CentreY - .7f) < 1e-6f, "the blur's centre");

        string root = Path.Combine(Path.GetTempPath(), "lustre-recovery-" + Guid.NewGuid().ToString("N"));
        try
        {
            SourceFiles.Use((Path.Combine(root, "swsh"), "Sword/Shield"));
            // a picture: told and done without, unless the drive ended it
            var told = new List<string>();
            Is(NatDexItems.Picture("icons", "X: a.bntx", () => new byte[300], told.Add) == null, "a damaged picture");
            Is(told.Count == 1 && told[0] == "Left out: icons (X: a.bntx is empty, cut short or damaged).", "a damaged picture's line: " + string.Join("|", told));
            Fails<IOException>(() => NatDexItems.Picture("icons", "X", () => throw new IOException("x", 5), told.Add), "a failing drive under a picture");
            // values without their move lists
            string personal = Path.Combine(root, "swsh/romfs/bin/pml/personal");
            Directory.CreateDirectory(personal);
            File.WriteAllBytes(Path.Combine(personal, "personal_total.bin"), new byte[0xB0 * 899]);
            Exception gap = null;
            try { OfficialRow.Shield(Path.Combine(root, "swsh")); } catch (Exception e) { gap = e; }
            // A Sword/Shield from before its expansion: the rows behind the last species are forms, not the species of that number.
            string early = Path.Combine(root, "swsh_early"), pml = Path.Combine(early, "romfs/bin/pml");
            Directory.CreateDirectory(Path.Combine(pml, "personal"));
            Directory.CreateDirectory(Path.Combine(pml, "waza_oboe"));
            var species = new byte[900 * 0xB0];
            for (int i = 1; i < 900; i++) { species[i * 0xB0] = 50; species[i * 0xB0 + 0x20] = 1; species[i * 0xB0 + 0x21] = 0x40; }
            species[26 * 0xB0 + 0x20] = 2;
            BitConverter.GetBytes((ushort)891).CopyTo(species, 26 * 0xB0 + 0x1E);
            File.WriteAllBytes(Path.Combine(pml, "personal/personal_total.bin"), species);
            File.WriteAllBytes(Path.Combine(pml, "waza_oboe/wazaoboe_total.bin"), Enumerable.Repeat((byte)255, 900 * 4).ToArray());
            var known = OfficialRow.Shield(early);
            if (!known.ContainsKey((26, 1)) || !known.ContainsKey((890, 0)) || known.Keys.Any(k => k.species > 890)) throw new Exception("Rows of forms were read as species");
            var older = NatDexContents.Of(new[] { null, null, early, null, null }, new Kraken());
            if (older.Count != 1 || older[0].Slot != 2 || older[0].English != "Pokémon of The Isle of Armor and The Crown Tundra") throw new Exception("A copy without its update was not named");
            Is(gap != null && SourceFiles.IsFile(gap), "no move lists: " + gap);
            Is(SourceFiles.Why(gap) == "Sword/Shield: romfs/bin/pml/waza_oboe/wazaoboe_total.bin is missing", "the missing move lists' line: " + SourceFiles.Why(gap));

            // an update nobody watches: only one that loses nothing the installed layer has
            SourceFiles.Skipped(told.Add, "Violet 906/0 skipped (No textured parts)");
            Is(told[^1].StartsWith("Violet 906/0") && string.Join("|", SourceFiles.Gone()) == "Violet 906/0 skipped (No textured parts)|icons (X: a.bntx is empty, cut short or damaged)", "what is gone: " + string.Join("|", SourceFiles.Gone()));
            string installed = Path.Combine(root, "installed"), output = Path.Combine(root, "output");
            void Layer(string assets, params string[] left)
            {
                string dir = Path.Combine(assets, "NatDex"), file = Path.Combine(dir, NatDexImport.LeftFile);
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "natdex.json"), "{\"format\":1,\"output\":" + NatDexImport.OutputVersion + ",\"gen9\":false}");
                if (left.Length > 0) File.WriteAllLines(file, left); else if (File.Exists(file)) File.Delete(file);
            }
            string made = Path.Combine(output, NatDexImport.Assets);
            Layer(installed);
            Layer(made);
            NatDexImport.ValidateReplacement(installed, output, true);
            Layer(made, "No. 906 (damaged)");
            Fails<InvalidDataException>(() => NatDexImport.ValidateReplacement(installed, output, true), "an update that loses a model");
            NatDexImport.ValidateReplacement(installed, output);
            NatDexImport.ValidateReplacement(null, output, true);
            Layer(installed, "No. 906 (damaged)");
            NatDexImport.ValidateReplacement(installed, output, true);
            Layer(made, "No. 906 (damaged)", "cries (missing)");
            Fails<InvalidDataException>(() => NatDexImport.ValidateReplacement(installed, output, true), "an update that loses more than the installed layer did");
        }
        finally
        {
            SourceFiles.Use();
            if (Directory.Exists(root)) Directory.Delete(root, true);
        }
        Is(SourceFiles.Gone().Count == 0, "a new import starts empty");
    }
}
