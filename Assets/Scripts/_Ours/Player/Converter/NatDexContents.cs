// PC platform layer: what a chosen copy of a Switch game lacks because it is not updated (a Lustre extension). Read from the
// contents alone, as the folders carry no reliable version: the species in the personal table, the moves, the Mega rules and the
// model catalog, against what the same tables of a complete copy hold. Only tables are read: a second at most for each game.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    public static class NatDexContents
    {
        /// <summary>A game (its place in the import's list) and what its copy lacks, in the menus' English words, with their numbers.</summary>
        public sealed class Older
        {
            public int Slot;
            public List<(string words, object[] with)> Lacks = new List<(string, object[])>();
            public string English => string.Join(", ", Lacks.Select(l => string.Format(System.Globalization.CultureInfo.InvariantCulture, l.words, l.with)));
        }

        public const string Said = "{0} is not up to date. Not in this copy: {1}.", Later = "You can import an updated copy later.";
        const int Violet = 1, Shield = 2, LegendsZa = 4;

        // How many species a complete copy has (its forms not counted): Scarlet/Violet's and Legends Z-A's personal table, field 1 on;
        // Sword/Shield's, the mark at 0x21.
        const int VioletSpecies = 733, ShieldSpecies = 664, ZaSpecies = 364;

        // The Megas that stand behind the others in Z-A's table of changes, and the two Primals beside it: species, form.
        static readonly (int species, int form)[] ZaUpdate =
        {
            (26,2), (26,3), (254,1), (257,1), (260,1), (358,1), (380,1), (381,1), (384,1), (398,1), (485,1), (491,1), (623,1), (678,2), (678,3), (740,1),
            (768,1), (801,2), (801,3), (807,1), (952,1), (970,1), (978,3), (978,4), (978,5), (998,1), (382,1), (383,1)
        };

        /// <summary>The chosen games that are not up to date; paths in the order of the import's list. A copy that cannot be read is not
        /// named here: the import tells why.</summary>
        internal static List<Older> Of(string[] paths, IKrakenDecoder decoder)
        {
            var found = new List<Older>();
            void Look(int slot, Action<string, Older> read)
            {
                if (slot >= paths.Length || string.IsNullOrEmpty(paths[slot])) return;
                var older = new Older { Slot = slot };
                try { read(paths[slot], older); }
                catch (Exception e) when (SourceFiles.Unreadable(e) || SourceFiles.IsFile(e) || e is KrakenMissingException) { return; }
                if (older.Lacks.Count > 0) found.Add(older);
            }
            void Archive(string root, Action<TrinityArchive> read) { using var archive = new TrinityArchive(Path.Combine(root, "romfs/arc"), decoder); read(archive); }
            Look(Violet, (root, older) => Archive(root, archive => OfViolet(archive, older)));
            Look(Shield, OfShield);
            Look(LegendsZa, (root, older) => Archive(root, archive => OfZa(archive, older)));
            return found;
        }

        static HashSet<(int species, int form)> Rows(TrinityArchive archive) =>
            new TrinityTable(archive.Read("avalon/data/personal_array.bin")).Children(0).Where(r => r.U8(1) != 0 && r.U16(0, 4) != 0)
                .Select(r => (r.U16(0, 4), r.U16(0, 2))).ToHashSet();

        static void Species(Older older, int there, int whole) { if (there < whole) older.Lacks.Add(("{0} Pokémon", new object[] { whole - there })); }

        static void OfViolet(TrinityArchive archive, Older older)
        {
            var rows = Rows(archive);
            var models = TrinityModel.Catalog(archive, "");
            Expansion(older, rows.Count(k => k.form == 0), VioletSpecies, s => rows.Contains((s, 0)) && models.ContainsKey((s, 0)), Enumerable.Range(1011, 7),
                Enumerable.Range(1018, 8), "Pokémon of The Teal Mask and The Indigo Disk", "Pokémon of The Indigo Disk");
            int moves = NatDexMoves.Present(archive).Count, all = NatDexMoves.Last - NatDexMoves.First + 1;
            if (moves == 0) older.Lacks.Add(("Gen 9 moves, Abilities and items, and with them Terastallization", Array.Empty<object>()));
            else if (moves < all) older.Lacks.Add(("{0} moves", new object[] { all - moves }));
        }

        static void OfShield(string root, Older older)
        {
            var rows = OfficialRow.Shield(root);
            if (rows.Count == 0) return;                       // (no table: the import names the file)
            Expansion(older, rows.Keys.Count(k => k.form == 0), ShieldSpecies, s => rows.ContainsKey((s, 0)), Enumerable.Range(891, 3), Enumerable.Range(894, 5),
                "Pokémon of The Isle of Armor and The Crown Tundra", "Pokémon of The Crown Tundra");
        }

        // An expansion's Pokemon came with an update for everybody: named by the expansion when one of its new species is missing, else counted.
        static void Expansion(Older older, int there, int whole, Func<int, bool> has, IEnumerable<int> first, IEnumerable<int> second, string both, string one)
        {
            if (!first.All(has)) older.Lacks.Add((both, Array.Empty<object>()));
            else if (!second.All(has)) older.Lacks.Add((one, Array.Empty<object>()));
            else Species(older, there, whole);
        }

        static void OfZa(TrinityArchive archive, Older older)
        {
            Species(older, Rows(archive).Count(k => k.form == 0), ZaSpecies);
            var rules = MegaSources.FromZA(archive).Select(r => (r.Species, r.To)).ToHashSet();
            var models = TrinityModel.Catalog(archive);
            int gone = ZaUpdate.Count(k => !rules.Contains(k) || !models.ContainsKey(k));
            if (gone > 0) older.Lacks.Add(("{0} Mega Evolutions and Primal Reversions", new object[] { gone }));
        }
    }
}
