// Records made up here. No player data, Unity or game code.
using System;
using System.Collections.Generic;
using NatDex;

static class TeraTypeChecks
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("Tera type: " + what); }

    public static void Run()
    {
        FourBytes();
        Records();
        Defaults();
        Wild();
    }

    static void Wild()
    {
        // an attack stops at a quarter; below it, or on it, something is always left and nothing is given back
        for (int max = 1; max <= 714; max++)
            for (int hp = 1; hp <= max; hp++)
            {
                int line = TeraWildRules.Line(max);
                foreach (int hit in new[] { 0, 1, hp - 1, hp, 60000 })
                {
                    int left = hp - TeraWildRules.Held(hp, max, hit);
                    Check(left > 0 && left <= hp && (hp < line || left >= line) && left >= Math.Min(hp, hp - hit), "held at a quarter");
                    if (hp - hit >= Math.Max(1, line)) Check(left == hp - hit, "a lighter hit as it is");
                }
            }
        var day = new DateTime(2027, 1, 1);
        int same = 0, places = 200, days = 365;
        var all = new int[18];
        for (int p = 0; p < places; p++)
        {
            string place = "PLACE_" + p;
            for (int d = 0; d < days; d++)
            {
                int type = TeraWildRules.TypeOf(place, day.AddDays(d));
                Check(TeraBattle.Standard(type) && type == TeraWildRules.TypeOf(place, day.AddDays(d).AddHours(23.99)), "one type all day");
                all[type]++;
                if (type == TeraWildRules.TypeOf(place, day.AddDays(d + 1))) same++;
                if (type == TeraWildRules.TypeOf("PLACE_" + (p + 1), day.AddDays(d))) same++;
            }
        }
        foreach (int n in all) Check(Math.Abs(n - places * days / 18) < 250, "each type as often: " + string.Join(" ", all));
        Check(Math.Abs(same - 2 * places * days / 18) < 400, "neither the next day nor the next place follows from this one: " + same);
        Check(TeraWildRules.TypeOf(null, day) == TeraWildRules.TypeOf("", day), "a place without a name");
        Check(TeraWildRules.Line(200) == 50 && TeraWildRules.Line(3) == 1 && TeraWildRules.Line(1) == 1, "the line");
        Check(TeraWildRules.Shards(3) == 5 && TeraWildRules.Shards(TeraBattle.Stellar) == 10, "the shards");
    }

    static IEnumerable<int> Types() { for (int t = 0; t < 18; t++) yield return t; yield return TeraBattle.Stellar; }

    static void FourBytes()
    {
        Check(TeraTypeRecord.Read(0, 0, 0, 0) is { State: TeraTypeRecord.State.Empty, MayWrite: true, Type: -1 }, "four zeros are nothing");
        Check(TeraTypeRecord.Read(255, 255, 255, 255).State == TeraTypeRecord.State.Foreign, "four full bytes are not ours");
        var four = new byte[4];
        var seen = new HashSet<int>();
        foreach (int type in Types())
            foreach (int first in Types())
            {
                TeraTypeRecord.Write(four, type, first);
                Check(TeraTypeRecord.Read(four[0], four[1], four[2], four[3]) is { State: TeraTypeRecord.State.Stored } e && e.Type == type && e.First == first, "there and back");
                Check(seen.Add(four[0] << 24 | four[1] << 16 | four[2] << 8 | four[3]), "each pair has its own bytes");
                for (int at = 0; at < 4; at++)
                    for (int wrong = 0; wrong < 256; wrong++)
                    {
                        if (wrong == four[at]) continue;
                        var b = (byte[])four.Clone();
                        b[at] = (byte)wrong;
                        var read = TeraTypeRecord.Read(b[0], b[1], b[2], b[3]);
                        Check(read.State == TeraTypeRecord.State.Foreign && read.Type == -1 && !read.MayWrite, "one wrong byte");
                    }
            }
        // every four bytes that count as ours: version 1 and a type we know, or a later version
        int stored = 0;
        for (int a = 0; a < 256; a++)
            for (int b = 0; b < 256; b++)
                foreach (byte version in new byte[] { 0, 1, 2, 255 })
                    for (int check = 0; check < 256; check++)
                    {
                        var read = TeraTypeRecord.Read((byte)a, (byte)b, version, (byte)check);
                        if (read.State == TeraTypeRecord.State.Stored) { stored++; Check(version == 1 && TeraTypeRecord.Valid(read.Type) && TeraTypeRecord.Valid(read.First), "only types there are"); }
                        else Check(read.Type == -1 && read.First == -1, "no type without a good entry");
                        if (read.State == TeraTypeRecord.State.Newer) Check(version > 1 && !read.MayWrite, "a later version is kept");
                        if (version == 0) Check(read.State is TeraTypeRecord.State.Empty or TeraTypeRecord.State.Foreign, "no version 0");
                    }
        Check(stored == 19 * 19, "as many as pairs of types");
        foreach (int wrong in new[] { -1, 18, 20, 255 })
        {
            bool refused = false;
            try { TeraTypeRecord.Write(four, wrong, 0); } catch (ArgumentOutOfRangeException) { refused = true; }
            Check(refused, "no such type is written");
        }
    }

    static void Records()
    {
        // (the order of the blocks written out, not the code's own table)
        string[] orders = { "ABCD", "ABDC", "ACBD", "ACDB", "ADBC", "ADCB", "BACD", "BADC", "BCAD", "BCDA", "BDAC", "BDCA",
                            "CABD", "CADB", "CBAD", "CBDA", "CDAB", "CDBA", "DABC", "DACB", "DBAC", "DBCA", "DCAB", "DCBA" };
        var random = new Random(20261231);
        for (int n = 0; n < 32 * 40; n++)
        {
            uint personal = (uint)random.NextInt64(1L << 32) & ~(31u << 13) | (uint)(n % 32) << 13;
            var plain = new byte[344];                  // (328 and the 16 worked-out ones of the party behind them)
            random.NextBytes(plain);
            for (int i = 0; i < 4; i++) plain[i] = (byte)(personal >> 8 * i);
            int at = 8 + orders[n % 32 % 24].IndexOf('A') * 80 + 0x44;
            for (int i = 0; i < 4; i++) plain[at + i] = 0;
            int sum = 0;
            for (int i = 8; i < 328; i += 2) sum += BitConverter.ToUInt16(plain, i);
            plain[6] = (byte)sum; plain[7] = (byte)(sum >> 8);
            var coded = (byte[])plain.Clone();
            uint key = personal;
            for (int i = 8; i < 328; i += 2)
            {
                key = key * 0x41C64E6D + 0x6073;
                ushort v = (ushort)(BitConverter.ToUInt16(plain, i) ^ key >> 16);
                coded[i] = (byte)v; coded[i + 1] = (byte)(v >> 8);
            }
            Check(TeraTypeRecord.At(coded) == at, "the place in order " + n % 32);
            Check(TeraTypeRecord.Read(coded).State == TeraTypeRecord.State.Empty, "an ordinary Pokemon has nothing");
            var kept = (byte[])coded.Clone();
            var four = new byte[4];
            TeraTypeRecord.Write(four, n % 18, (n + 5) % 18);
            var made = TeraTypeRecord.With(coded, four);
            Check(coded.AsSpan().SequenceEqual(kept), "the old record is not touched");
            Check(TeraTypeRecord.Read(made) is var e && e.Type == n % 18 && e.First == (n + 5) % 18, "written and read");
            var open = (byte[])made.Clone();
            TeraTypeRecord.Crypt(open);
            sum = 0;
            for (int i = 8; i < 328; i += 2) sum += BitConverter.ToUInt16(open, i);
            Check(BitConverter.ToUInt16(open, 6) == (ushort)sum, "its checksum is right");
            for (int i = 0; i < 344; i++)
                Check(open[i] == plain[i] || i is 6 or 7 || i >= at && i < at + 4, "nothing else changes: byte " + i);
            Check(TeraTypeRecord.With(made, new byte[4]).AsSpan().SequenceEqual(coded), "zero again gives the old record");
        }
        Check(TeraTypeRecord.Read(new byte[327]).State == TeraTypeRecord.State.Foreign, "a short record");
    }

    static void Defaults()
    {
        int second = 0;
        for (uint n = 0; n < 65536; n++)
        {
            int type = TeraTypeRecord.Default(n * 0x10001u + 7, 10, 2);
            Check(type is 10 or 2 && type == TeraTypeRecord.Default(n * 0x10001u + 7, 10, 2), "one of its own, always the same");
            if (type == 2) second++;
            Check(TeraTypeRecord.Default(n, 9, 9) == 9, "one type only");
        }
        Check(second is > 30000 and < 35536, "about half each: " + second);
        // (the choice may not follow the low digits that other rules use)
        for (int digit = 0; digit < 10; digit++)
        {
            int count = 0;
            for (uint n = 0; n < 10000; n++) if (TeraTypeRecord.Default(n * 10 + (uint)digit, 10, 2) == 2) count++;
            Check(count is > 4000 and < 6000, "digit " + digit + ": " + count);
        }
        Check(TeraTypeRecord.Default(1, 18, 4) == 4 && TeraTypeRecord.Default(1, 4, 255) == 4 && TeraTypeRecord.Default(1, 18, -1) == 0, "a missing type");
        // fixed for good: people's Pokemon must not change their type with an update
        Check(TeraTypeRecord.Default(0, 1, 2) == 1 && TeraTypeRecord.Default(1, 1, 2) == 2 && TeraTypeRecord.Default(0x12345678, 1, 2) == ((unchecked(0x12345678u * 0x9E3779B1u) >> 31) == 0 ? 1 : 2), "the rule stays");
    }
}
