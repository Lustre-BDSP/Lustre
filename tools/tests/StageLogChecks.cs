// The memory log of a conversion (PcStageLog) without Unity: what a stage took, the stages side by side, and what a conversion leaves that is ended from outside.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using PcPlatform;

namespace UnityEngine
{
    static class Application { public static event Action lowMemory, quitting; public static event Action<string, string, LogType> logMessageReceivedThreaded; public static void Low() => lowMemory?.Invoke(); public static void Quit() => quitting?.Invoke();
        public static void Threw(string what, string calls) => logMessageReceivedThreaded?.Invoke(what, calls, LogType.Exception); }
    enum LogType { Error, Assert, Warning, Log, Exception }
    static class Debug { public static readonly List<string> Lines = new(); public static void Log(object o) { lock (Lines) Lines.Add("" + o); } public static void LogWarning(object o) => Log(o); public static void LogException(Exception x) => Application.Threw(x.GetType().Name + ": " + x.Message, x.StackTrace); }
    enum RuntimeInitializeLoadType { BeforeSceneLoad }
    class RuntimeInitializeOnLoadMethodAttribute : Attribute { public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType type) { } }
}
namespace PcPlatform
{
    static class PcPaths { public static string UserDir; }
    static class PcTarget { public static bool Phone => false; }
    static class PcFolder { public const int Release = 0; }
}

static class StageLogChecks
{
    const int MB = 1 << 20;
    static void Expect(bool ok, string what) { if (!ok) throw new Exception("stage log: " + what); }

    static IntPtr Take(int mb)
    {
        IntPtr p = Marshal.AllocHGlobal((nint)mb * MB);
        for (long i = 0; i < (long)mb * MB; i += 4096) Marshal.WriteByte(p, (int)i, 1);
        return p;
    }

    static long Number(string line, string after)
    {
        int at = line.IndexOf(after, StringComparison.Ordinal);
        Expect(at >= 0, "no \"" + after + "\" in: " + line);
        return long.Parse(new string(line.Substring(at + after.Length).TakeWhile(char.IsDigit).ToArray()));
    }

    static int Main(string[] args)
    {
        PcPaths.UserDir = args[0];
        string log = Path.Combine(args[0], PcStageLog.FileName), mark = Path.Combine(args[0], PcStageLog.MarkName);
        try
        {
            switch (args[1])
            {
                case "off":
                    PcStageLog.Begin("the game"); PcStageLog.Next("reading"); PcStageLog.Beside("shaders").Dispose(); PcStageLog.End("done");
                    Expect(!Directory.EnumerateFileSystemEntries(args[0]).Any() && UnityEngine.Debug.Lines.Count == 0, "written though it is off");
                    break;
                case "whole":
                    PcStageLog.Begin("the game", 3);
                    PcStageLog.Next("sounds", 1);
                    long before = PcMemory.Now().Used / MB;
                    IntPtr big = Take(300);
                    Thread.Sleep(200);
                    Marshal.FreeHGlobal(big);
                    PcStageLog.Next("bundles");
                    PcStageLog.Next("bundles");
                    var shaders = PcStageLog.Beside("shaders", 7);
                    Expect(File.ReadAllText(mark).StartsWith("converting: bundles + shaders\n"), "the mark: " + File.ReadAllText(mark));
                    PcStageLog.Begin("a mod");
                    PcStageLog.End("done");
                    UnityEngine.Application.Low();
                    shaders.Dispose();
                    shaders.Dispose();
                    PcStageLog.Generator("Stage prepare method bodies: wall 1 ms");
                    PcStageLog.End("done");
                    Expect(!File.Exists(mark), "the mark is still there");
                    var l = File.ReadAllLines(log);
                    Expect(l.SequenceEqual(UnityEngine.Debug.Lines.Select((x, i) => l[i].Substring(0, 13) + x.Substring("[Memory] ".Length))), "the log and the file differ");
                    string End(string stage) => l.Single(x => x.Contains(" end   " + stage + " |"));
                    long most = Number(End("sounds"), "most ");
                    Expect(most >= before + 295 && most < before + 400, "300 MB more than " + before + ": " + End("sounds"));
                    Expect(Number(End("bundles"), "most ") < before + 100, "the memory of the stage before: " + End("bundles"));
                    Expect(End("sounds").Contains("| 1 worker |") && End("bundles").Contains("| 3 workers |") && End("shaders").Contains("| 7 workers |"), "the workers");
                    Expect(End("shaders").Contains("ASKED FOR MEMORY 1 times") && End("bundles").Contains("ASKED FOR MEMORY 1 times") && !End("sounds").Contains("ASKED"), "the system's calls");
                    Expect(End("code generation: method bodies").Contains(" s"), "the generator's part");
                    Expect(l.Count(x => x.Contains(" start ")) == 4 && l[^1].Contains("CONVERTED the game, done | most " + most + " MB during sounds | least left "), l[^1]);
                    Expect(l.All(x => !x.Contains("?")), "something is not known here");
                    break;
                case "failed":
                    UnityEngine.Application.Threw("Before", "nothing runs");
                    PcStageLog.NotBegun("Converting the game", new InvalidOperationException("no workers"));
                    PcStageLog.Begin("the game", 2);
                    PcStageLog.Next("listing the bundles");
                    UnityEngine.Application.Threw("NullReferenceException: nothing", "  at A.B()\n  at C.D()\n");
                    PcStageLog.Failure("sounds/a.bnk: cannot be read");
                    for (int i = 0; i < 100; i++) PcStageLog.Failure("again");
                    PcStageLog.End("FAILED: it stopped");
                    PcStageLog.Failure("After");
                    string all = File.ReadAllText(log);
                    Expect(all.Contains("Converting the game could not begin. ERROR: InvalidOperationException: no workers"), "what could not begin: " + all);
                    Expect(all.Contains("ERROR: NullReferenceException: nothing\n               at A.B()\n               at C.D()\n") && all.Contains("ERROR: sounds/a.bnk: cannot be read\n"), "the errors: " + all);
                    Expect(all.Split("ERROR: again").Length == 19 && !all.Contains("Before") && !all.Contains("After") && all.TrimEnd().Split('\n')[^1].Contains("CONVERTED the game, FAILED: it stopped"), "how many: " + all);
                    break;
                case "killed":
                    PcStageLog.Begin("the game", 2);
                    PcStageLog.Next("edit layer");
                    if (args.Length > 2) PcStageLog.InBackground(true);
                    Take(200);
                    Thread.Sleep(700);
                    kill(Environment.ProcessId, 9);
                    break;
                case "after":
                    PcStageLog.Begin("the game", 2);                        // (known before the new one writes its own)
                    var e = PcStageLog.Stopped;
                    Expect(e != null && e.Stage == "edit layer" && e.What == "the game" && e.UsedMb >= 200 && e.MostMb >= e.UsedMb && e.LeftMb > 0 && e.LeastLeftMb <= e.LeftMb && e.Away == args.Length > 2, "what stopped: " + e);
                    Expect(File.ReadAllText(log).Contains(" The last conversion stopped during edit layer, with ".TrimStart()), "not in the log");
                    // by its own error: what the system says, else by the memory that was left
                    PcStageLog.Ended Of(long left, long least, bool away, bool? said) => new PcStageLog.Ended { LeftMb = left, LeastLeftMb = least, Away = away, Fault = said };
                    Expect(Of(4400, 4400, false, null).OwnFault && !Of(4400, 300, false, null).OwnFault && !Of(4400, 4400, true, null).OwnFault && !Of(-1, -1, false, null).OwnFault &&
                        !Of(4400, 4400, false, false).OwnFault && Of(100, 100, true, true).OwnFault, "whose fault");
                    PcStageLog.Next("reading");
                    UnityEngine.Application.Quit();
                    Expect(!File.Exists(mark), "closed by the player, and the mark is there");
                    PcStageLog.End("stopped");
                    break;
                case "clean":
                    PcStageLog.Begin("the game");
                    Expect(PcStageLog.Stopped == null, "stopped, though it was not");
                    PcStageLog.End("done");
                    break;
            }
            Console.Write("ok");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
    }

    [DllImport("libc")] static extern int kill(int pid, int signal);
}
