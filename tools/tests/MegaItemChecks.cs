// The Bag's Mega Stones, Z-Crystals and rings (MegaItems): what is in which pocket, the rows for the game, and the picture formats; and how the
// battle symbols (GimmickIcons) are put together. On made-up tables and pixels.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using PcConvert;
using Row = System.Collections.Generic.Dictionary<string,object>;

static class MegaItemChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("Bag items: " + what); }

    // ringed: the item table of NatDexChecks after a run with every type crystal and Pikanium Z.
    internal static void Run(List<object> ringed)
    {
        foreach (int ring in new[] { MegaItems.MegaRing, MegaItems.ZPowerRing })
            Expect(NatDexTables.N((Row)ringed[ring], "fld_pocket") == 8 && Convert.ToUInt32(((Row)ringed[ring])["flags0"]) >> 31 == 0, "ring " + ring);
        Table();
        Icons();
        Archives();
        Layouts();
        Symbols();
    }

    static void Table()
    {
        List<object> Items() => Enumerable.Range(0, 934).Select(i => (object)new Row { ["no"] = i, ["iconid"] = i is >= 921 and <= 926 ? i + 39 : i, ["price"] = 7,
            ["type"] = i is 428 or 696 or 933 ? 9 : 3, ["flags0"] = 0x80000040u, ["fld_pocket"] = 9, ["battle_func"] = 4, ["sort"] = 255 }).ToList();
        var rules = new List<MegaRule> {
            new MegaRule { Species = 383, To = 1, Item = 534, Primal = true }, new MegaRule { Species = 800, From = 1, To = 3, Item = 923, Ultra = true },
            new MegaRule { Species = 800, From = 2, To = 3, Item = 923, Ultra = true }, new MegaRule { Species = 94, To = 1, Item = 656 },
            new MegaRule { Species = 6, To = 2, Item = 678 }, new MegaRule { Species = 6, To = 1, Item = 660 }, new MegaRule { Species = 384, To = 1, Move = 620 },
            new MegaRule { Species = 26, To = 2, Item = 2559 } };
        var items = new MegaItems(rules, new List<UltraEffects.Signature> { new(800, 3, 923, 1, 2), new(25, 0, 794, 1, 2) }, true);
        Expect(items.Stones.SequenceEqual(new[] { 660, 678, 2559, 656, 534 }), "stones by species, orbs last, once each: " + string.Join(",", items.Stones));
        Expect(items.Crystals.SequenceEqual(Enumerable.Range(776, 19).Append(923)), "crystals: " + string.Join(",", items.Crystals));
        var table = Items();
        items.Pictured.UnionWith(new[] { 656, 2559 });
        items.Apply(table, i => i == 2559 ? 867 : i);
        int N(int i, string key) => NatDexTables.N((Row)table[i], key);
        foreach (int i in new[] { 534, 656, 660, 678, 867 })
            Expect(N(i, "fld_pocket") == 10 && N(i, "price") == 0 && N(i, "type") == 3 && Convert.ToUInt32(((Row)table[i])["flags0"]) == 0x40, "stone " + i);
        foreach (int i in items.Crystals) Expect(N(i, "fld_pocket") == 11 && N(i, "sort") == items.Crystals.IndexOf(i) + 1, "crystal " + i);
        Expect(N(807, "fld_pocket") == 9 && Convert.ToUInt32(((Row)table[807])["flags0"]) >> 31 == 1, "the key item of a crystal stays off");
        Expect(N(656, "iconid") == 10656 && N(867, "iconid") == 12559 && N(867, "no") == 867, "imported pictures");
        Expect(N(660, "iconid") == 660 && N(776, "iconid") == 807 && N(794, "iconid") == 825 && N(923, "iconid") == 923 && N(696, "iconid") == 696 &&
            N(933, "iconid") == 933, "the game's own");
        var text = new StringWriter { NewLine = "\n" };
        items.Write(text);
        var lines = text.ToString().TrimEnd('\n').Split('\n');
        Expect(lines[0] == "zring\t0\t0\t0\t933\t0" && lines.Length == 21 && lines[20] == "crystal\t0\t0\t0\t923\t0", "rows for the game");

        // Without Ultra Sun there are no crystals, no ring for them and no rows.
        var plain = new MegaItems(rules.Where(r => !r.Ultra && r.Item != 2559), null, false);
        table = Items();
        plain.Apply(table, i => i);
        text = new StringWriter();
        plain.Write(text);
        Expect(plain.Crystals.Count == 0 && text.ToString() == "" && N(933, "fld_pocket") == 9 && N(696, "fld_pocket") == 8, "without Ultra Sun");
    }

    static void Icons()
    {
        var crystals = Enumerable.Range(776, 19).Concat(Enumerable.Range(798, 9)).Append(836).Concat(Enumerable.Range(921, 6)).ToList();
        var drawings = Enumerable.Range(807, 28).Append(836).Concat(Enumerable.Range(921, 3)).Concat(Enumerable.Range(930, 3));
        Expect(crystals.Select(MegaItems.Drawing).SequenceEqual(drawings), "the crystals' drawings in the atlas");
        try { MegaItems.Drawing(795); Expect(false, "a Bottle Cap as a crystal"); } catch (InvalidDataException) { }
        var known = Enumerable.Range(1, 1000).Where(i => MegaItems.UltraIcon(i) >= 0).ToList();
        Expect(known.Select(MegaItems.UltraIcon).Distinct().Count() == known.Count && known.All(i => MegaItems.UltraIcon(i) < 769), "one picture each");
        // The picture as the 3DS keeps it: a red pixel top left on the screen, blue top right, the rest clear with colour bits set.
        var file = new byte[2048 + 40];
        for (int i = 0; i < 1024; i++) file[2 * i + 1] = 0x40;
        void Set(int column, int row, ushort value)
        {
            // on the console x runs down the screen from its bottom and y along it
            int x = 31 - row, y = column, m = 0;
            for (int b = 0; b < 3; b++) m |= (x >> b & 1) << 2 * b | (y >> b & 1) << 2 * b + 1;
            BitConverter.GetBytes(value).CopyTo(file, 2 * ((y / 8 * 4 + x / 8) * 64 + m));
        }
        Set(0, 0, 0xf801);
        Set(31, 0, 0x003f);
        Encoding.ASCII.GetBytes("FLIM").CopyTo(file, 2048);
        file[2048 + 28] = file[2048 + 30] = 32; file[2048 + 34] = 7; file[2048 + 35] = 4;
        var image = MegaItems.Enlarge(MegaItems.Flim(file), 2);
        uint At(int x, int y) => BitConverter.ToUInt32(image.Pixels, 4 * (y * 64 + x));
        Expect(image.Width == 64 && image.Height == 64 && image.Pixels.Length == 64 * 64 * 4, "twice the size");
        Expect(At(0, 0) == 0xff0000ff && At(1, 1) == 0xff0000ff && At(63, 0) == 0xffff0000 && At(2, 0) == 0 && At(0, 2) == 0 && At(63, 63) == 0, "the right way up");
        file[2048 + 34] = 11;
        try { MegaItems.Flim(file); Expect(false, "another format accepted"); } catch (InvalidDataException) { }
    }

    // A layout picture of the 3DS: its data and the 40 bytes behind it.
    static byte[] Picture(int width, int height, int format, int turn, byte[] data)
    {
        var file = new byte[data.Length + 40];
        data.CopyTo(file, 0);
        Encoding.ASCII.GetBytes("FLIM").CopyTo(file, data.Length);
        BitConverter.GetBytes((ushort)width).CopyTo(file, data.Length + 28);
        BitConverter.GetBytes((ushort)height).CopyTo(file, data.Length + 30);
        file[data.Length + 34] = (byte)format; file[data.Length + 35] = (byte)turn;
        return file;
    }

    static void Layouts()
    {
        uint At(TrinityTexture image, int x, int y) => BitConverter.ToUInt32(image.Pixels, 4 * (y * image.Width + x));
        // 12 wide and 6 high, stored 8 across (the height) and 16 down (the width). Stored pixel 1 is one step across: with a quarter turn that is
        // one line above the bottom of the 8, so two lines of the picture are cut off; without, the second line. Pixel 66 is a step down in the second tile.
        var data = new byte[128];
        data[7] = 0xa5;     // across 3, down 1
        data[66] = 0xff;    // across 0, down 9
        var turned = MegaItems.Flim(Picture(12, 6, 2, 4, data));
        Expect(turned.Width == 12 && turned.Height == 6 && At(turned, 1, 4) == 0x55aaaaaa && At(turned, 9, 5) == 0 && turned.Pixels.Count(b => b != 0) == 4,
            "brightness and transparency, turned");
        var mirrored = MegaItems.Flim(Picture(12, 6, 2, 8, data));
        Expect(At(mirrored, 1, 3) == 0x55aaaaaa && At(mirrored, 9, 0) == 0xffffffff, "brightness and transparency, over the diagonal");
        data = new byte[32];
        data[1] = 0x70;     // pixel 3: across 1, down 1
        Expect(At(MegaItems.Flim(Picture(8, 8, 13, 8, data)), 1, 1) == 0x77ffffff, "transparency alone");
        // ETC1: the second block (across 4 to 7) red without a change of brightness but the smallest, see-through but for its first column's second pixel.
        data = new byte[64];
        data[16] = 0xf0;
        data[16 + 15] = 0xf8;
        var etc = MegaItems.Flim(Picture(8, 8, 11, 8, data));
        uint red = At(etc, 1, 4);
        Expect(red >> 24 == 255 && (red & 0xff) > 250 && (red >> 8 & 0xffff) == 0x0202 && etc.Pixels.Where((_, i) => i % 4 == 3).Count(a => a != 0) == 1,
            "ETC1 with transparency " + red.ToString("x8"));
        foreach (var wrong in new[] { Picture(8, 8, 13, 5, new byte[32]), Picture(8, 8, 13, 8, new byte[64]), Picture(0, 8, 13, 8, new byte[32]) })
            try { MegaItems.Flim(wrong); Expect(false, "a wrong picture accepted"); } catch (InvalidDataException) { }
    }

    static void Symbols()
    {
        TrinityTexture Make(int width, int height, params uint[] pixels) => new(width, height, pixels.SelectMany(BitConverter.GetBytes).ToArray());
        uint At(TrinityTexture image, int x, int y) => BitConverter.ToUInt32(image.Pixels, 4 * (y * image.Width + x));
        var part = Make(2, 1, 0xff000001, 0xff000002);
        var half = GimmickIcons.Mirror(part, false);
        var whole = GimmickIcons.Mirror(Make(1, 2, 0xff000001, 0xff000002), true);
        Expect(half.Width == 4 && half.Height == 1 && At(half, 1, 0) == 0xff000002 && At(half, 2, 0) == 0xff000002 && At(half, 3, 0) == 0xff000001, "a half");
        Expect(whole.Width == 2 && whole.Height == 4 && At(whole, 1, 1) == 0xff000002 && At(whole, 0, 2) == 0xff000002 && At(whole, 1, 3) == 0xff000001, "a quarter");
        var tinted = GimmickIcons.Tinted(Make(2, 1, 0xff0080ff, 0xff000000), 160, 255);
        Expect(At(tinted, 0, 0) == 0x80ffffff && At(tinted, 1, 0) == 0, "between two greys");
        // both states of a symbol are cut to what is seen in either, on a square with an edge of one pixel
        var lit = new uint[64]; var unlit = new uint[64];
        lit[3 * 8 + 2] = 0xff0000ff; unlit[3 * 8 + 5] = 0xffff0000; unlit[0] = 0x02ffffff;
        var cut = GimmickIcons.Trim(Make(8, 8, lit), Make(8, 8, unlit));
        Expect(cut.All(c => c.Width == 6 && c.Height == 6) && At(cut[0], 1, 2) == 0xff0000ff && At(cut[1], 4, 2) == 0xffff0000 && At(cut[0], 4, 2) == 0, "cut alike");
        try { GimmickIcons.Trim(Make(2, 2, 0, 0, 0, 0)); Expect(false, "an empty symbol"); } catch (InvalidDataException) { }
        // the strip's middle lies on the shape's, its colours change half as fast
        var strip = GimmickIcons.Coloured(Make(1, 4, 0xffffffff, 0x80ffffff, 0, 0xffffffff), Make(1, 4, 0xff000000, 0xff000064, 0xff0000c8, 0xff0000ff), 0, 255);
        Expect((At(strip, 0, 0) & 0xff) == 75 && At(strip, 0, 1) >> 24 == 0x80 && (At(strip, 0, 1) & 0xff) == 125 && At(strip, 0, 2) == 0, "a strip of colours");
        var button = Make(4, 4, Enumerable.Repeat(0xff112233u, 16).ToArray());
        var emblem = GimmickIcons.Emblem(button, Make(2, 2, 0xffffffff, 0xffffffff, 0xffffffff, 0xffffffff), 1, 1, 1);
        Expect(At(emblem, 2, 0) == 0xff112233 && At(emblem, 3, 1) == 0xff112233 && emblem.Pixels.Where((_, i) => i % 4 == 3).Count(a => a != 0) == 4, "cut out of its button");
    }

    static void Archives()
    {
        // A texture file of two pictures, 32 by 32 in five bits a colour (tiles of 64 bytes by eight rows: 32 pixels of a row are 64 bytes).
        var bntx = new byte[0x2000];
        void Put(int at, long value, int size) => Buffer.BlockCopy(BitConverter.GetBytes(value), 0, bntx, at, size);
        for (int i = 0; i < 2; i++)
        {
            int header = 0x100 + 0x100 * i, name = 0x20 + 0x20 * i, mips = 0x60 + 8 * i, data = 0x800 + 0x800 * i;
            Encoding.ASCII.GetBytes("BRTI").CopyTo(bntx, header);
            Put(header + 28, 0x501, 4); Put(header + 36, 32, 4); Put(header + 40, 32, 4); Put(header + 52, 2, 4); Put(header + 80, 0x800, 4);
            Put(header + 96, name, 8); Put(header + 112, mips, 8); Put(mips, data, 8);
            string label = i == 0 ? "item_0656^j" : "item_0660^j";
            Put(name, label.Length, 2);
            Encoding.ASCII.GetBytes(label).CopyTo(bntx, name + 2);
            for (int p = 0; p < 0x800; p += 2) Put(data + p, i == 0 ? 0x801f : 0x7c00, 2);
        }
        // in an archive of one file
        const string member = "timg/__Combined.bntx";
        var sarc = new byte[0x80 + bntx.Length];
        Encoding.ASCII.GetBytes("SARC").CopyTo(sarc, 0);
        BitConverter.GetBytes(0x80).CopyTo(sarc, 12);
        sarc[26] = 1; sarc[32 + 7] = 1;
        BitConverter.GetBytes(bntx.Length).CopyTo(sarc, 32 + 12);
        Encoding.ASCII.GetBytes(member).CopyTo(sarc, 56);
        bntx.CopyTo(sarc, 0x80);
        var drawings = MegaItems.Combined(MegaItems.Member(sarc, member));
        Expect(drawings.Count == 2 && drawings["item_0656"]().Pixels.Take(4).SequenceEqual(new byte[] { 255, 0, 0, 255 }) &&
            drawings["item_0660"]().Pixels.Take(4).SequenceEqual(new byte[] { 0, 0, 255, 0 }), "a file of many pictures");
        try { MegaItems.Member(sarc, "timg/other"); Expect(false, "a missing member"); } catch (InvalidDataException) { }
    }
}
