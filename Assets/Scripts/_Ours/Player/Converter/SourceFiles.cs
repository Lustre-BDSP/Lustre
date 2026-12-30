// PC platform layer: which game and which file an import could not read, in words for the player.
//
// The importer reads thousands of files of up to nine games; one can be missing, cut short or damaged. Every error is then told as
// "<game>: <file> is missing" (Why): the packaged player has only keys for the system's own error texts ("IO_FileNotFound_FileName"), and a
// reader deep in a file does not know which one it was. What a missing file belongs to is left out and the import goes on (Left); each
// file is told once, with all that needed it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class SourceFiles
    {
        static (string root,string game)[] roots=Array.Empty<(string,string)>();
        static string[] there=Array.Empty<string>();             // (the ones that were there at the start)
        static readonly Dictionary<string,List<string>> losses=new Dictionary<string,List<string>>();
        static readonly SortedSet<string> gone=new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>The folders (or 3DS images) of this import and their games. Forgets what an earlier import left out.</summary>
        internal static void Use(params (string root,string game)[] games)
        {
            roots=games.Where(g=>!string.IsNullOrWhiteSpace(g.root)).Select(g=>(Slashes(Path.GetFullPath(g.root)).TrimEnd('/'),g.game))
                .OrderByDescending(g=>g.Item1.Length).ToArray();
            there=roots.Select(g=>g.root).Where(Present).ToArray();
            lock (losses) { losses.Clear(); gone.Clear(); }
        }

        static string Slashes(string path) => path.Replace('\\','/');

        /// <summary>"Scarlet/Violet: romfs/arc/data.trpfs", or the whole path of a file of no known game.</summary>
        internal static string Place(string path)
        {
            string full;
            try { full=Slashes(Path.GetFullPath(path)); }
            catch (Exception e) when (e is ArgumentException or IOException or NotSupportedException) { return path; }
            foreach (var (root,game) in roots)
            {
                if (string.Equals(full,root,StringComparison.OrdinalIgnoreCase)) return game+": "+Path.GetFileName(root);
                if (full.StartsWith(root+"/",StringComparison.OrdinalIgnoreCase)) return game+": "+full.Substring(root.Length+1);
            }
            return full;
        }

        static bool Present(string root) => Directory.Exists(root) || File.Exists(root);

        /// <summary>Stops the import when a game that was there at its start is gone (its drive was taken out): its files would all be
        /// "missing" and the import end without them.</summary>
        internal static void StillThere()
        {
            foreach (string root in there)
                if (!Present(root)) throw new IOException(Game(root)+" can no longer be read. Was its drive removed?");
        }

        static string Game(string root) => roots.First(g=>g.root==root).game;
        static bool OfAGame(string path)
        {
            string place=Place(path);
            return roots.Any(g=>place.StartsWith(g.game+": ",StringComparison.Ordinal));
        }

        /// <summary>The drive is full: ENOSPC, EDQUOT (69 on macOS); ERROR_HANDLE_DISK_FULL, ERROR_DISK_FULL. Asking for a file's whole size at
        /// once fails with a text only.</summary>
        internal static bool Full(Exception e) => e is IOException && ((Path.DirectorySeparatorChar=='\\' ? (e.HResult&0xFFFF) is 39 or 112
            : e.HResult is 28 or 122 || e.HResult==69 && OperatingSystem.IsMacOS()) || e.Message.StartsWith("IO_DiskFull",StringComparison.Ordinal));

        /// <summary>An error after which nothing may be left out and the import go on: the drive is full or fails, a file that is not one of a
        /// game's is not there, the Kraken decoder is gone, the import was cancelled. Every "leave this out" asks here first.</summary>
        internal static bool Stops(Exception e)
        {
            if (e is AggregateException all) return all.Flatten().InnerExceptions.Any(Stops);
            if (e is OperationCanceledException or KrakenMissingException) return true;
            if (e.Data.Contains(Mark) || e is EndOfStreamException) return false;
            if (e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException)
                return PathIn(e) is string path ? !OfAGame(path) : Key.IsMatch(e.Message) || e is not FileNotFoundException;
            return e is IOException;
        }

        /// <summary>"No. 906", "No. 19 (form 1)", "No. 668 (female)".</summary>
        internal static string Mon(int species,int form) => "No. "+species+(form==0 ? "" : form>=SexLooks.Female ? " (female)" : " (form "+form+")");

        const string Mark="source file";

        /// <summary>A file (or a part of one) that is there but cannot be read as what it is.</summary>
        internal static InvalidDataException Damaged(string place,Exception inner)
        {
            if (inner?.Data.Contains(Mark)==true && inner is InvalidDataException told) return told;
            var e=new InvalidDataException(place+" is empty, cut short or damaged",inner);
            e.Data[Mark]=true;
            return e;
        }

        /// <summary>A sound in that bank that cannot be decoded, and why.</summary>
        internal static InvalidDataException Undecodable(string bank,Exception inner)
        {
            var e=new InvalidDataException(Place(bank)+" has a sound that cannot be decoded: "+Why(inner),inner);
            e.Data[Mark]=true;
            return e;
        }

        internal static FileNotFoundException Absent(string place)
        {
            var e=new FileNotFoundException(place+" is missing");
            e.Data[Mark]=true;
            return e;
        }

        /// <summary>What reading a damaged file throws (not: the Kraken decoder is gone, the drive is full, a cancelled import).</summary>
        internal static bool Unreadable(Exception e) => e is InvalidDataException or EndOfStreamException or OverflowException or IndexOutOfRangeException
            or ArgumentException or KeyNotFoundException or ConvertException or TimeoutException;

        /// <summary>The error is about a file of a game, not about what the importer makes of its contents.</summary>
        internal static bool IsFile(Exception e) => !Stops(e) && (e.Data.Contains(Mark) || e is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException);

        // "IO_FileNotFound_FileName, /path": a player without the system's texts.
        static readonly Regex Key=new Regex(@"^[A-Z][A-Za-z0-9]*_[A-Za-z0-9_]+(?:, (?<rest>.*))?$",RegexOptions.Singleline);

        static string PathIn(Exception e)
        {
            if (e is FileNotFoundException { FileName: { Length: >0 } name }) return name;
            var key=Key.Match(e.Message);
            string text=key.Success ? key.Groups["rest"].Value : Regex.Match(e.Message,"'([^']+)'").Groups[1].Value;
            return text.Length>0 && Path.IsPathRooted(text) ? text : null;
        }

        /// <summary>The error in plain words, without a full stop.</summary>
        internal static string Why(Exception e)
        {
            if (e is AggregateException all) return Why(all.Flatten().InnerExceptions.OrderByDescending(Stops).First());
            if (e.Data.Contains(Mark)) return e.Message;
            if (Full(e)) return "there is no space left on the drive";
            string path=PathIn(e);
            string place=path==null ? "a file of the game" : Place(path);
            bool key=Key.IsMatch(e.Message);
            switch (e)
            {
                case FileNotFoundException or DirectoryNotFoundException:
                    // (the importer's own words: "This player is incomplete: ...")
                    return !key && (path==null || !OfAGame(path) && !e.Message.Contains(path)) ? e.Message : place+" is missing";
                case UnauthorizedAccessException: return place+" may not be read or written";
                case EndOfStreamException: return place+" ends too early";
                case InvalidDataException or ConvertException or TimeoutException when !key: return e.Message;
                case IOException:
                    return key || path!=null ? place+" could not be read or written" : e.Message;
            }
            return Unreadable(e) ? "its data is damaged or of an unknown version" : key ? e.GetType().Name : e.Message;
        }

        /// <summary>The same as a sentence, for an import that ended with this error.</summary>
        internal static string Sentence(Exception e)
        {
            string why=Why(e);
            why=char.ToUpperInvariant(why[0])+why.Substring(1)+(why.EndsWith(".",StringComparison.Ordinal) || why.EndsWith("?",StringComparison.Ordinal) ? "" : ".");
            return Full(e) || e is IOException && Stops(e) ? why+" Nothing was changed." : why;
        }

        /// <summary>Tells that `what` is left out because of this error: a file's first loss as a line of its own, later ones only in the list
        /// (Losses).</summary>
        internal static void Left(Action<string> say,string what,Exception e)
        {
            if (Stops(e)) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(e).Throw();
            StillThere();
            string why=Why(e);
            bool first;
            lock (losses)
            {
                if (first=!losses.TryGetValue(why,out var list)) losses.Add(why,list=new List<string>());
                if (list.Contains(what)) return;
                list.Add(what);
                gone.Add(what+" ("+why+")");
            }
            Noted?.Invoke("left\t"+why+"\t"+what);
            if (first) say?.Invoke("Left out: "+what+" ("+why+").");
        }

        /// <summary>Tells what the importer could not make of a game's contents (the message says what and why) and goes on without it.</summary>
        internal static void Skipped(Action<string> say,string message)
        {
            lock (losses) gone.Add(message);
            Noted?.Invoke("gone\t"+message);
            say?.Invoke(message);
        }

        /// <summary>Gets a line for all that is left out; Again takes it back in an import that goes on (ImportSteps).</summary>
        internal static Action<string> Noted;
        internal static void Again(string line)
        {
            var p=line.Split('\t',3);
            lock (losses)
            {
                if (p[0]!="left") { gone.Add(line.Substring(5)); return; }
                if (!losses.TryGetValue(p[1],out var list)) losses.Add(p[1],list=new List<string>());
                if (!list.Contains(p[2])) list.Add(p[2]);
                gone.Add(p[2]+" ("+p[1]+")");
            }
        }

        /// <summary>All that this import left out, one line each. The layer keeps them (NatDexImport.LeftFile).</summary>
        internal static List<string> Gone() { lock (losses) return gone.ToList(); }

        // Files whose readers do without them quietly: what is lost with each. (A game's index, tables of rules and models tell by themselves.)
        const string Banks="romfs/audio/wwise/bin/Switch/", Loose="romfs/bin/sound/NX64/wwise/bank/";
        static readonly (string game,string file,string what)[] Quiet={
            ("Scarlet/Violet",Banks+"PM_VOICE.bnk","cries of new Pokémon"),("Scarlet/Violet",Banks+"PM_SKILLS.bnk","sounds of Scarlet/Violet's moves"),
            ("Scarlet/Violet",Banks+"Stream.pck","some cries and sounds of Scarlet/Violet"),("Scarlet/Violet",Banks+"BATTLE_SYSTEM.bnk","Terastal sounds"),
            ("Scarlet/Violet",Banks+"Init.bnk","Terastal sounds"),("Scarlet/Violet","exefs/main","swirling particles, unless Legends Z-A has them"),
            ("Legends Z-A",Banks+"PM_SKILLS.bnk","sounds of Legends Z-A's moves"),("Legends Z-A",Banks+"PM.bnk","sounds of Alpha Pokémon"),
            ("Legends Arceus",Loose+"PM_SKILLS.bnk","sounds of Legends Arceus' moves"),("Legends Arceus",Loose+"Default.pck","sounds of Legends Arceus' moves"),
            ("Legends Arceus",Loose+"LooseMedia.pck","sounds of Legends Arceus' moves"),
            ("Legends Arceus","romfs/bin/archive/field/light.gfpak","the light of Legends Arceus' moves"),
            ("Sword/Shield","romfs/bin/pml/personal/personal_total.bin","Sword/Shield's values and move lists"),
            ("Sword/Shield","romfs/bin/pml/item/item.dat","Sword/Shield's TMs"),
            ("Sword/Shield","romfs/bin/archive/field/resident/data_table.gfpak","where Sword/Shield's Pokémon live"),
            ("Sword/Shield","romfs/bin/archive/field/resident/lightpreset.gfpak","the glare of Sword/Shield's moves"),
            ("Sword/Shield","exefs/main","the glare of Sword/Shield's moves"),
            ("Sword/Shield",Loose+"Battle_System_Flow.bnk","some sounds of Sword/Shield's moves"),
            ("Sword/Shield","romfs/bin/message/English/common/btl_std.tbl","battle lines of Sword/Shield"),
        };

        /// <summary>Tells which of those files a chosen game lacks.</summary>
        internal static void Check(Action<string> say)
        {
            foreach (var (game,file,what) in Quiet)
                foreach (var (root,name) in roots)
                    if (name==game && !File.Exists(Path.Combine(root,file))) Left(say,what,Absent(Place(Path.Combine(root,file))));
        }

        /// <summary>Every file that could not be read, with what was left out for it.</summary>
        internal static List<string> Losses(int each=int.MaxValue)
        {
            lock (losses)
                return losses.Select(l=>l.Key+". Left out: "+string.Join(", ",l.Value.Take(each))+(l.Value.Count>each ? $" and {l.Value.Count-each} more" : "")+".").ToList();
        }
    }

    /// <summary>Records of a game's file. One that is missing, or there twice where one belongs, is a fault of the file: InvalidDataException, not
    /// LINQ's InvalidOperationException, which would be a fault of the importer.</summary>
    internal static class Records
    {
        internal static T Only<T>(this IEnumerable<T> records,Func<T,bool> match=null)
        {
            var found=default(T);
            int count=0;
            foreach (var r in records)
                if (match==null || match(r)) { found=r; if (++count>1) break; }
            return count==1 ? found : throw new InvalidDataException(count==0 ? "A record is missing" : "A record is there twice");
        }

        internal static T Foremost<T>(this IEnumerable<T> records,Func<T,bool> match=null)
        {
            foreach (var r in records) if (match==null || match(r)) return r;
            throw new InvalidDataException("A record is missing");
        }
    }
}
