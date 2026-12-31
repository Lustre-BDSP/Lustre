// The player's copy of the game in a phone's folder (PcPhoneCopy) without Unity: found, still growing, whole; and how an ended conversion is told.
using System;
using System.IO;
using System.Threading;
using PcPlatform;

namespace UnityEngine
{
    enum RuntimeInitializeLoadType { BeforeSceneLoad }
    class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
}
namespace PcConvert
{
    static class NupFile { public static bool Is(string f) => f != null && f.EndsWith(".nup", StringComparison.OrdinalIgnoreCase); }
}
namespace PcPlatform
{
    public static class PcStageLog { public sealed class Ended { public string What, Stage, At; public long UsedMb = -1, LeftMb = -1, MostMb = -1, LeastLeftMb = -1; public bool Away, OwnFault; public bool ShortOfMemory => LeftMb >= 0 && LeftMb < 1024 || LeastLeftMb >= 0 && LeastLeftMb < 1024; } }
    static class PcPrepare
    {
        // (the places the real one looks at: the folder itself, and the folders in it)
        public static string FindData(string picked, out string problem)
        {
            problem = null;
            string At(string d) => Path.Combine(d, "RomFS", "Data") is string p && File.Exists(Path.Combine(p, "globalgamemanagers")) ? p : null;
            if (At(picked) is string own) return own;
            foreach (string d in Directory.GetDirectories(picked)) if (At(d) is string p) return p;
            problem = "none";
            return null;
        }
    }
}

static class PhoneCopyChecks
{
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("phone copy: " + what); }
    static bool Within(int seconds, Func<bool> what) { for (int i = 0; i < seconds * 20; i++) { if (what()) return true; Thread.Sleep(50); } return false; }

    static int Main(string[] a)
    {
        string folder = a[0], game = Path.Combine(folder, "My game"), data = Path.Combine(game, "RomFS", "Data");
        Expect(PcPhoneCopy.Find(folder) == null, "an empty folder");
        File.WriteAllBytes(Path.Combine(folder, "b.nup"), new byte[10]);
        File.WriteAllBytes(Path.Combine(folder, "a.lustre"), new byte[10]);
        Expect(PcPhoneCopy.Find(folder) == Path.Combine(folder, "b.nup"), "a .nup file");
        Directory.CreateDirectory(data);
        Directory.CreateDirectory(Path.Combine(game, "exefs"));
        File.WriteAllBytes(Path.Combine(data, "globalgamemanagers"), new byte[100]);
        File.WriteAllBytes(Path.Combine(game, "exefs", "main"), new byte[50]);
        File.WriteAllBytes(Path.Combine(game, "note.txt"), new byte[7]);
        Expect(PcPhoneCopy.Find(folder) == game, "the folder comes before the .nup file");
        using (var copy = new PcPhoneCopy(folder))
        {
            Expect(Within(5, () => copy.Path == game && copy.Bytes == 150), "path and size: " + copy.Path + " " + copy.Bytes);
            Expect(!copy.Whole, "whole at the first look");
            File.WriteAllBytes(Path.Combine(data, "more"), new byte[1000]);
            Expect(Within(5, () => copy.Bytes == 1150) && !copy.Whole, "it grows");
            Expect(Within(12, () => copy.Whole), "it is whole once it stands still");
        }
        string W(string stage, bool away, long left) => PcPhoneCopy.StoppedWords(new PcStageLog.Ended { Stage = stage, Away = away, LeftMb = left, LeastLeftMb = left, MostMb = 2900 });
        Expect(PcPhoneCopy.StoppedWords(null) == null, "nothing was ended");
        string s = W("code generation: method bodies", false, 40);
        Expect(s.Contains("while it was making the game's code") && s.Contains("needed more memory") && s.Contains("2900 MB"), s);
        s = W("bundles and clips + shaders", false, 900);
        Expect(s.Contains("files and shaders") && s.Contains("most likely"), s);
        s = W("bundles", false, 3000);
        Expect(s.Contains("closed from outside") && !s.Contains("memory"), s);
        s = W("bundles", false, -1);
        Expect(s.Contains("closed from outside") && !s.Contains("memory"), s);
        s = W("edit layer", true, 40);
        Expect(s.Contains("not in front") && !s.Contains("2900"), s);
        s = PcPhoneCopy.StoppedWords(new PcStageLog.Ended { Stage = "code generation: method bodies", LeftMb = 4400, LeastLeftMb = 4400, OwnFault = true });
        Expect(s.Contains("error of its own") && s.Contains("Share log") && !s.Contains("most likely"), s);
        Console.Write("ok");
        return 0;
    }
}
