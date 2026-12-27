// The titles of the tunes of Pokémon Super Mystery Dungeon, read from the player's copy. Owned code.
//
// The game has a jukebox: a list of its tunes with their Japanese titles. The same titles stand among its Japanese texts, and a text has the same number in every
// language; so the English title is found over that number.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace PcMusic
{
    internal static class N3dsJukebox
    {
        const int Largest = 8 << 20, Entry = 36;
        const int MostText = 8 << 20;     // characters of one file's texts together (the game: 0.4 million)

        /// <summary>English titles by the tunes' names (as `nameOf` makes them). Throws when the copy has none.</summary>
        public static Dictionary<string, string> Titles(N3dsRom rom, Func<string, string> nameOf)
        {
            // (American and European English; a copy can hold both, and then the one of the other region is empty)
            string english = rom.Size("message_us.bin") >= rom.Size("message_en.bin") ? "message_us.bin" : "message_en.bin";
            var japanese = Texts(rom, "message.bin");
            var translated = Texts(rom, english);
            var byTitle = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, text) in japanese)
            {
                if (!translated.TryGetValue(key, out string t)) continue;
                string title = Plain(text);
                t = Plain(t);
                // (a dungeon's name can stand there twice, once with an addition)
                if (title.Length > 0 && t.Length > 0 && (!byTitle.TryGetValue(title, out string other) || t.Length < other.Length)) byTitle[title] = t;
            }

            var b = rom.Read("jukebox.bin", Largest);
            int head = Start(b);
            long table = U32(b, head), count = U32(b, head + 4L);
            if (count > b.Length / Entry) throw Broken();
            var titles = new Dictionary<string, string>(StringComparer.Ordinal);
            int left = MostText;
            for (int i = 0; i < count; i++)
                if (byTitle.TryGetValue(Plain(Text(b, U32(b, table + i * Entry + 4), ref left)), out string t)) titles[nameOf(Text(b, U32(b, table + i * Entry), ref left))] = t;
            if (titles.Count == 0) throw Broken();
            return titles;
        }

        // the texts used everywhere, by their numbers: one file in an archive that knows its files by the checksums of their names
        static Dictionary<uint, string> Texts(N3dsRom rom, string archive)
        {
            var h = rom.Read(archive, 0, 0x34, 0x34);
            if (h[0] != 'F' || h[1] != 'A' || h[2] != 'R' || h[3] != 'C') throw Broken();
            var index = rom.Read(archive, U32(h, 0x24), U32(h, 0x28), Largest);
            int head = Start(index);
            long table = U32(index, head), count = U32(index, head + 4L);
            uint wanted = Checksum("common.bin");
            if (count > index.Length / 12) throw Broken();
            for (int i = 0; i < count; i++)
            {
                if (U32(index, table + i * 12L) != wanted) continue;
                var b = rom.Read(archive, (long)U32(h, 0x2C) + U32(index, table + i * 12L + 4), U32(index, table + i * 12L + 8), Largest);
                int start = Start(b);
                long lines = U32(b, start), at = U32(b, start + 4L);
                if (lines > b.Length / 12) throw Broken();
                var texts = new Dictionary<uint, string>();
                int left = MostText;
                for (int k = 0; k < lines; k++) texts[U32(b, at + k * 12L + 4)] = Text(b, U32(b, at + k * 12L), ref left);
                return texts;
            }
            throw Broken();
        }

        // files of this game begin with "SIR0" and the place of what they are about
        static int Start(byte[] b)
        {
            if (b.Length < 16 || b[0] != 'S' || b[1] != 'I' || b[2] != 'R' || b[3] != '0') throw Broken();
            uint at = U32(b, 4);
            return at <= b.Length - 8 ? (int)at : throw Broken();
        }

        // (`left`: how many characters may still come; many entries of a damaged file can point to the same long text)
        static string Text(byte[] b, uint at, ref int left)
        {
            long end = at;
            while (end <= b.Length - 2 && (b[end] | b[end + 1]) != 0 && end - at < 8192) end += 2;
            if (end > b.Length - 2 || (left -= (int)(end - at) / 2) < 0) throw Broken();
            return Encoding.Unicode.GetString(b, (int)at, (int)(end - at));
        }

        // without the game's own signs: "[M:Q04]" in the jukebox, single characters in the texts
        static string Plain(string text)
        {
            var s = new StringBuilder();
            bool sign = false;
            foreach (char c in text)
                if (c == '[') sign = true;
                else if (c == ']') sign = false;
                else if (!sign && c >= ' ' && (c < 0xA000 || c >= 0xF900)) s.Append(c);
            return s.ToString().Trim().Replace('’', '\'');
        }

        // CRC-32 of the name in UTF-16
        static uint Checksum(string name)
        {
            uint c = uint.MaxValue;
            foreach (byte b in Encoding.Unicode.GetBytes(name))
            {
                c ^= b;
                for (int i = 0; i < 8; i++) c = (c & 1) != 0 ? c >> 1 ^ 0xEDB88320 : c >> 1;
            }
            return ~c;
        }

        static uint U32(byte[] b, long at) => at < 0 || at > b.Length - 4 ? throw Broken() : (uint)(b[at] | b[at + 1] << 8 | b[at + 2] << 16 | b[at + 3] << 24);
        static InvalidDataException Broken() => new InvalidDataException("The titles in this copy cannot be read.");
    }
}
