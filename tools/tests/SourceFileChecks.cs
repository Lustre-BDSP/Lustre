// What the player reads when a file of a game is missing or damaged (SourceFiles): the game, the file and what is wrong, never a system key or
// a reader's own words; and that each file is told once with all that needed it.
using System;
using System.Collections.Generic;
using System.IO;
using PcConvert;

static class SourceFileChecks
{
    sealed class Throws : IKrakenDecoder
    {
        readonly Exception e;
        internal Throws(Exception e) { this.e = e; }
        public byte[] Decode(byte[] compressed, int length) => throw e;
    }

    // a model pack of one Kraken-compressed file
    static byte[] OnePack()
    {
        var d = new byte[80];
        System.Text.Encoding.ASCII.GetBytes("GFLXPACK").CopyTo(d, 0);
        BitConverter.GetBytes(1).CopyTo(d, 16);
        BitConverter.GetBytes(48L).CopyTo(d, 24);
        BitConverter.GetBytes((ushort)3).CopyTo(d, 50);
        BitConverter.GetBytes(16).CopyTo(d, 52);
        BitConverter.GetBytes(8).CopyTo(d, 56);
        BitConverter.GetBytes(72L).CopyTo(d, 64);
        return d;
    }

    internal static void Run()
    {
        void Expect(string got, string want, string what) { if (got != want) throw new Exception("Source files: " + what + ": \"" + got + "\", not \"" + want + "\""); }
        string root = Path.Combine(Path.GetTempPath(), "lustre-source-" + Guid.NewGuid().ToString("N")), arc = Path.Combine(root, "sv", "romfs", "arc"), pack = Path.Combine(root, "swsh", "romfs", "pm0835_00.gfpak");
        Directory.CreateDirectory(arc);
        Directory.CreateDirectory(Path.GetDirectoryName(pack));
        try
        {
            SourceFiles.Use((Path.Combine(root, "sv") + Path.DirectorySeparatorChar, "Scarlet/Violet"), (Path.Combine(root, "swsh"), "Sword/Shield"), (null, "X/Y"));
            string Of(Action a) { try { a(); return "nothing"; } catch (Exception e) { return SourceFiles.Why(e); } }
            // the system's own errors, with its texts and as the keys a packaged player has
            Expect(Of(() => new TrinityArchive(arc, null)), "Scarlet/Violet: romfs/arc/data.trpfd is missing", "a missing file");
            Expect(SourceFiles.Why(new FileNotFoundException("IO_FileNotFound_FileName, " + pack, pack)), "Sword/Shield: romfs/pm0835_00.gfpak is missing", "a missing file, as a key");
            Expect(SourceFiles.Why(new DirectoryNotFoundException("IO_PathNotFound_Path, " + pack)), "Sword/Shield: romfs/pm0835_00.gfpak is missing", "a missing folder, as a key");
            Expect(SourceFiles.Why(new DirectoryNotFoundException("Could not find a part of the path '" + pack + "'.")), "Sword/Shield: romfs/pm0835_00.gfpak is missing", "a missing folder");
            Expect(SourceFiles.Why(new UnauthorizedAccessException("UnauthorizedAccess_IODenied_Path, " + pack)), "Sword/Shield: romfs/pm0835_00.gfpak may not be read or written", "no permission");
            Expect(SourceFiles.Why(new FileNotFoundException("IO_FileNotFound")), "a file of the game is missing", "a missing file without a name");
            Expect(SourceFiles.Why(new IOException("IO_DiskFull_Path_AllocationSize, x, 1", unchecked((int)0x80070070))), "there is no space left on the drive", "a full drive");
            Expect(SourceFiles.Why(new OverflowException("Arg_OverflowException")), "its data is damaged or of an unknown version", "a number out of range");
            Expect(SourceFiles.Why(new InvalidDataException("No textured parts")), "No textured parts", "the importer's own words");
            // damaged ones name themselves, however deep the error arises
            File.WriteAllBytes(Path.Combine(arc, "data.trpfd"), new byte[64]);
            Expect(Of(() => new TrinityArchive(arc, null)), "Scarlet/Violet: romfs/arc/data.trpfd is empty, cut short or damaged", "an index of zeroes");
            File.WriteAllBytes(pack, new byte[100]);
            Expect(Of(() => new GfPack(pack, null)), "Sword/Shield: romfs/pm0835_00.gfpak is empty, cut short or damaged", "a pack of zeroes");
            var twice = SourceFiles.Damaged("a", new InvalidDataException("b"));
            Expect(SourceFiles.Damaged("c", twice).Message, twice.Message, "the innermost place stays");

            // what ends an import instead of leaving something out
            void Ends(Exception e, bool want, string what) { if (SourceFiles.Stops(e) != want || want && (SourceFiles.IsFile(e) || SourceFiles.Unreadable(e))) throw new Exception("Source files: " + what + (want ? " must end the import" : " must not end the import")); }
            int full = OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28;
            string made = Path.Combine(root, "made", "x.lmodel");
            Ends(new IOException("IO_x, " + made, full), true, "a full drive");
            Ends(new IOException("IO_DiskFull_Path_AllocationSize, " + made + ", 5"), true, "a full drive (whole size)");
            Ends(new IOException("IO_x", 5), true, "a failing drive");
            Ends(new AggregateException(new InvalidDataException("x"), new IOException("x", full)), true, "a full drive in a thread");
            Ends(new KrakenMissingException(null), true, "no decoder");
            Ends(new OperationCanceledException(), true, "a cancelled import");
            Ends(new DirectoryNotFoundException("IO_PathNotFound_Path, " + made), true, "the import's own folder gone");
            Ends(new UnauthorizedAccessException("UnauthorizedAccess_IODenied_Path, " + made), true, "no right to write");
            Ends(new FileNotFoundException("IO_FileNotFound_FileName, " + pack, pack), false, "a game's missing file");
            Ends(new UnauthorizedAccessException("UnauthorizedAccess_IODenied_Path, " + pack), false, "a game's file without the right");
            Ends(SourceFiles.Damaged("a", null), false, "a damaged file");
            Ends(new EndOfStreamException("IO_EOF_ReadBeyondEOF"), false, "a file cut short");
            Expect(SourceFiles.Sentence(new IOException("IO_x, " + made, full)), "There is no space left on the drive. Nothing was changed.", "a full drive as the player reads it");
            Expect(SourceFiles.Why(new AggregateException(new InvalidDataException("x"), new IOException("x", full))), "there is no space left on the drive", "the error that ended it");
            // the system's own error of a write: /dev/full has no room
            if (File.Exists("/dev/full"))
            {
                Exception write = null;
                try { using var f = new FileStream("/dev/full", FileMode.Open, FileAccess.Write); f.Write(new byte[100000]); f.Flush(); }
                catch (Exception e) { write = e; }
                Ends(write, true, "a write without room (" + write?.GetType().Name + ")");
                Expect(SourceFiles.Why(write), "there is no space left on the drive", "a write without room");
                // through a pack's reader and the line that leaves things out: the same error comes out
                var told0 = new List<string>();
                Exception through = null;
                File.WriteAllBytes(pack, OnePack());
                try
                {
                    try { new GfPack(pack, new Throws(write)).ReadAt(0); }
                    catch (Exception e) { SourceFiles.Left(told0.Add, "a model", e); }
                }
                catch (Exception e) { through = e; }
                if (through != write || told0.Count != 0) throw new Exception("Source files: a full drive was left out like a model: " + through);
            }
            // a game whose drive was taken out
            SourceFiles.StillThere();
            Directory.Move(Path.Combine(root, "swsh"), Path.Combine(root, "gone"));
            Expect(Of(() => SourceFiles.Left(null, "a model", SourceFiles.Absent("x"))), "Sword/Shield can no longer be read. Was its drive removed?", "a drive taken out");
            Directory.Move(Path.Combine(root, "gone"), Path.Combine(root, "swsh"));

            var told = new List<string>();
            SourceFiles.Left(told.Add, "cries", SourceFiles.Absent("X: a.pck"));
            SourceFiles.Left(told.Add, "sounds of moves", SourceFiles.Absent("X: a.pck"));
            SourceFiles.Left(told.Add, "cries", SourceFiles.Absent("X: a.pck"));
            SourceFiles.Left(told.Add, "No. 906", SourceFiles.Absent("X: b"));
            Expect(string.Join("|", told), "Left out: cries (X: a.pck is missing).|Left out: No. 906 (X: b is missing).", "each file once");
            Expect(string.Join("|", SourceFiles.Losses()), "X: a.pck is missing. Left out: cries, sounds of moves.|X: b is missing. Left out: No. 906.", "the list");
            Expect(SourceFiles.Losses(1)[0], "X: a.pck is missing. Left out: cries and 1 more.", "a short list");
            Expect(SourceFiles.Mon(906, 0) + SourceFiles.Mon(19, 1) + SourceFiles.Mon(668, SexLooks.Female), "No. 906No. 19 (form 1)No. 668 (female)", "Pokemon");
            SourceFiles.Use();
            Expect(SourceFiles.Losses().Count.ToString(), "0", "a new import starts empty");
        }
        finally { Directory.Delete(root, true); }
    }
}
