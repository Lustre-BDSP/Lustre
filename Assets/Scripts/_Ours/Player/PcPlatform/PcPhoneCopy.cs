#if !SWITCH
// PC platform layer, phones: the player's own copy of the game in the app's folder, for "Convert here" (PcFirstRun). It is thousands of files, copied in
// with a cable or in the Files app, and nothing tells when that is done: the folder is looked at every two seconds on a thread of its own, and is
// taken as whole when it has not grown for a few seconds. It is only read, where it lies.
using System;
using System.IO;
using System.Linq;
using System.Threading;
using PcConvert;
using UnityEngine;

namespace PcPlatform
{
    public sealed class PcPhoneCopy : IDisposable
    {
        const int Every = 2000, Quiet = 3;                  // (looks without a change until it is whole)

        /// <summary>What to convert: the folder that holds exefs and romfs, or a .nup file; null: there is none.</summary>
        public string Path { get; private set; }
        public long Bytes { get; private set; }
        /// <summary>It has not grown for a few seconds.</summary>
        public bool Whole { get; private set; }
        volatile bool over;

        public PcPhoneCopy(string folder)
        {
            new Thread(() =>
            {
                int quiet = 0;
                while (!over)
                {
                    try
                    {
                        string found = Find(folder);
                        long size = found == null ? 0 : Size(found);
                        quiet = found != null && found == Path && size == Bytes ? quiet + 1 : 0;
                        Path = found; Bytes = size; Whole = quiet >= Quiet;
                    }
                    catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { quiet = 0; Whole = false; }        // (it changes under the look)
                    Thread.Sleep(Every);
                }
            }) { IsBackground = true, Name = "Lustre copy of the game" }.Start();
        }

        public void Dispose() => over = true;

        /// <summary>The copy in this folder: the folder first, it needs no more room.</summary>
        public static string Find(string folder)
        {
            string data = PcPrepare.FindData(folder, out _);
            if (data != null)
            {
                var romfs = Directory.GetParent(data);
                // (dropped in as the two folders, or as the one that holds them; Data without romfs around it is taken as it is)
                return string.Equals(romfs.Name, "romfs", StringComparison.OrdinalIgnoreCase) ? romfs.Parent.FullName : romfs.FullName;
            }
            return Directory.GetFiles(folder).Where(NupFile.Is).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        }

        static long Size(string path)
        {
            if (File.Exists(path)) return new FileInfo(path).Length;
            // (the app's folder itself can be the one that holds both: only the two count)
            return new DirectoryInfo(path).GetDirectories().Where(d => d.Name.Equals("exefs", StringComparison.OrdinalIgnoreCase) || d.Name.Equals("romfs", StringComparison.OrdinalIgnoreCase))
                .Sum(d => d.EnumerateFiles("*", SearchOption.AllDirectories).Sum(f => f.Length));
        }

        /// <summary>How the conversion before this start was ended, for its player; null when it was not ended from outside.</summary>
        public static string StoppedWords(PcStageLog.Ended e)
        {
            if (e == null) return null;
            if (e.OwnFault)
                return "The last conversion stopped while " + StageWords(e.Stage) + ". Lustre ended by an error of its own, the phone had memory left. What was finished is kept. If it happens again, let a computer " +
                    "make the files, and please report it with the log: " + LogPlace;
            string why = e.Away ? "Lustre was not in front then, and the phone may end what is not in front. Please leave Lustre open until it is done."
                : !e.ShortOfMemory ? "Lustre was closed from outside: by hand, by the phone or because it switched off. Please leave Lustre open until it is done."
                : "The phone ended Lustre" + (e.LeftMb >= 0 && e.LeftMb < 400 || e.LeastLeftMb >= 0 && e.LeastLeftMb < 400 ? ", because it needed more memory than the phone gives" : ", most likely for its memory") +
                  (e.MostMb > 0 ? " (it had used up to " + e.MostMb + " MB)" : "") + ". Close other apps before you try again, or let a computer make the files.";
            return "The last conversion stopped while " + StageWords(e.Stage) + ". " + why + " What was finished is kept.";
        }

        /// <summary>Where the player finds the log of the run that ended.</summary>
#if UNITY_IOS && !UNITY_EDITOR
        const string LogPlace = "in the Files app, Lustre's folder, Lustre-log-before.txt and Lustre-memory.txt.";
#else
        const string LogPlace = "hold the Lustre icon and choose Share log.";
#endif

        /// <summary>A stage of PcStageLog in plain words.</summary>
        public static string StageWords(string stage)
        {
            stage ??= "";
            if (stage.StartsWith("code generation", StringComparison.Ordinal)) return "it was making the game's code";
            if (stage.StartsWith("edit layer", StringComparison.Ordinal)) return "it was putting Lustre's changes into the game's code";
            if (stage.Contains("shaders")) return "it was converting the game's files and shaders";
            if (stage.Contains("bundles") || stage.Contains("clips") || stage.Contains("start-up assets")) return "it was converting the game's files";
            if (stage.StartsWith("reading", StringComparison.Ordinal)) return "it was reading your copy of the game";
            return "it was at work on: " + stage;
        }

#if UNITY_IOS && !UNITY_EDITOR
        // (as PcAndroid: a conversion, files on their way in, a movie or a long text are no reason to go dark; iOS also stops an app then)
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Start() => Screen.sleepTimeout = SleepTimeout.NeverSleep;
#endif
    }
}
#endif
