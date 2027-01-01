// Lustre.Graft.EditLayer: the edit layer put onto the user's own generated game code - the game assembly a player runs after its
// first start (docs/PLAYER_PACKAGING.md 1a).
//
// The generated assemblies (Assembly-CSharp, AssetAssistant, nn, DebugLog: PcGenerate, checked against the profile's hashes) get:
//   1. their own copies of the Wwise integration and of DOTween Pro's scripts / DOTween's modules dropped, every reference pointed
//      at the player's AkWwise and the bundle's DOTweenPro.Scripts / DOTween.Modules (graft patch retarget). A bundle built with the
//      free DOTween (manifest: "dotween free"; setup/lib/tween_route.py) has no DOTweenPro.Scripts: the game's calls to those scripts
//      go to the player's Lustre.Animation.SceneTween;
//   2. the patch assembly applied (graft patch, once per generated assembly, same descriptors): our hooks, our added members, the
//      clean-room methods and _Ours' game side, compiled by the setup stage `editlayer` against the developer's own generated code;
//   3. one game assembly made of them, as the player's serialized scripts name it (graft flatten: AssetAssistant + nn + DebugLog +
//      DOTween Pro's scripts into Assembly-CSharp), the game assembly's own non-public members opened to itself (graft relax,
//      internal only: no IgnoresAccessChecksTo - the shippable access rules).
// The bundle (StreamingAssets/Lustre/editlayer, written by setup/stages/editlayer.py, never in the repository) holds the patch
// assembly, the descriptors, the two DOTween assemblies, the generator's inline-lift lists and manifest.tsv; the manifest names the
// SHA-256 the result had when the developer built the same steps from the same generated code - the player's result must equal it.
// Same code in the developers' graft tool (tools/editlayer/graft: `graft editlayer apply`), which the setup stage runs as its check.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace Lustre.Graft;

public static class EditLayer
{
    public sealed class Bundle
    {
        public string Dir;
        public readonly Dictionary<string, string> Manifest = new Dictionary<string, string>(StringComparer.Ordinal);
        public string Path(string name) => System.IO.Path.Combine(Dir, name);
        public string Get(string key) => Manifest.TryGetValue(key, out var v) ? v : null;
        public string Label => Get("label") ?? "?";
        /// <summary>Which DOTween the bundle was built with: Free, or Pro when it does not say (every released Lustre).</summary>
        public string Tweens => Get("dotween") ?? Pro;
        public bool FreeTweens => Tweens == Free;
        /// <summary>The generator's inline-lift target list (CPP2IL_INLINE_TARGETS) when the bundle has one.</summary>
        public string InlineTargets => File.Exists(Path("inline_targets.keys")) ? Path("inline_targets.keys") : null;
        public string InlineExclude => File.Exists(Path("inline_exclude.tsv")) ? Path("inline_exclude.tsv") : null;

        /// <summary>The game a bundle without a "profile" key was built and checked with.</summary>
        public const string DefaultProfile = "bd130";

        /// <summary>The SHA-256 the game assembly must have for this game profile (PcGenerate's profile id): the manifest's
        /// "sha256:Assembly-CSharp.dll@<id>" (recorded for the other editions, setup/stages/product.py --record), else the plain
        /// "sha256:Assembly-CSharp.dll" when the profile is the one the bundle was built from. Null: nothing recorded for it.
        /// profileId null: the plain key (the developer's own check).</summary>
        public string ExpectedGameHash(string profileId)
        {
            const string key = "sha256:Assembly-CSharp.dll";
            if (profileId == null) return Get(key);
            return Get(key + "@" + profileId) ?? (profileId == (Get("profile") ?? DefaultProfile) ? Get(key) : null);
        }
    }

    public sealed class Result
    {
        public bool Ok;
        public string Problem;
        public int Failures;
        public double Seconds;
    }

    public const string Pro = "pro", Free = "free";
    const string ProScripts = "DOTweenPro.Scripts.dll";
    static readonly string[] Files = { "patch/Assembly-CSharp.dll", "descriptors.tsv", "DOTween.Modules.dll", ProScripts, "manifest.tsv" };

    /// <summary>The bundle in <paramref name="dir"/>, or null when there is none (no folder); an incomplete one throws, a missing
    /// manifest included.</summary>
    public static Bundle Load(string dir)
    {
        if (dir == null || !Directory.Exists(dir)) return null;
        var b = new Bundle { Dir = dir };
        if (File.Exists(b.Path("manifest.tsv")))
            foreach (var line in File.ReadAllLines(b.Path("manifest.tsv")))
            {
                if (line.Length == 0 || line[0] == '#') continue;
                var f = line.Split('\t');
                if (f.Length >= 2) b.Manifest[f[0]] = f[1];
            }
        if (b.Tweens != Pro && b.Tweens != Free) throw new InvalidDataException("the edit layer bundle " + dir + " names an unknown DOTween: " + b.Tweens);
        var missing = Files.Where(f => !(b.FreeTweens && f == ProScripts) && !File.Exists(b.Path(f))).ToList();
        if (missing.Count > 0) throw new FileNotFoundException("the edit layer bundle " + dir + " lacks " + string.Join(", ", missing));
        if (b.FreeTweens && File.Exists(b.Path(ProScripts)))
            throw new InvalidDataException("the edit layer bundle " + dir + " was built with the free DOTween and holds " + ProScripts);
        return b;
    }

    /// <summary>Step 1, here and in the setup's edit layer build (EditLayerBuild.cs): the generated game assembly with its own copies of the
    /// Wwise integration, of DOTween Pro's scripts and of DOTween's modules dropped and their uses pointed at these assemblies. Without
    /// <paramref name="proScripts"/> (the free DOTween) the uses of the scripts go to Lustre's own components in <paramref name="player"/>.
    /// Returns the problem, or null.</summary>
    public static string RetargetGame(string generated, string wwise, string proScripts, string modules, string player, string work, string output)
    {
        string ak = System.IO.Path.Combine(work, "ak.dll"), dtp = System.IO.Path.Combine(work, "dtp.dll");
        bool free = proScripts == null;
        if (free && Retarget.Run(generated, player, dtp, sceneTweens: true) != 0)
            return "the generated code uses DOTween Pro in a way Lustre's own components have no answer for";
        if (Retarget.Run(free ? dtp : generated, wwise, ak) != 0)
            return "the generated code's Wwise layer does not match this player's AkWwise";
        if (!free && Retarget.Run(ak, proScripts, dtp) != 0)
            return "the generated code's DOTween Pro scripts do not match this player's";
        if (Retarget.Run(free ? ak : dtp, modules, output) != 0)
            return "the generated code's DOTween modules do not match this player's";
        File.Delete(ak); File.Delete(dtp);
        return null;
    }

    public static string Sha256(string path)
    {
        using var sha = SHA256.Create();
        using var s = File.OpenRead(path);
        return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
    }

    /// <summary>The game assembly from the generated assemblies in <paramref name="genDir"/> and the bundle, written to
    /// <paramref name="outDir"/>/Assembly-CSharp.dll + DebugLog.dll (a name a type is loaded by: "T, DebugLog"); references are
    /// resolved against the player's <paramref name="managedDir"/>. The steps' own notes go to <paramref name="outDir"/>/editlayer.log.
    /// <paramref name="profileId"/>: the game the code was generated from (its expected hash: Bundle.ExpectedGameHash); null: the
    /// bundle's own check. <paramref name="record"/>: a game with no hash recorded yet is built and its hash only printed (setup's
    /// product --record), never for a player's first start.</summary>
    public static Result Apply(Bundle bundle, string genDir, string managedDir, string outDir, Action<string> log, string profileId = null, bool record = false)
    {
        var result = new Result();
        var started = DateTime.UtcNow;
        var work = System.IO.Path.Combine(outDir, "editlayer.work");
        var stdout = Console.Out; var stderr = Console.Error;
        StreamWriter notes = null;
        string relaxBefore = Environment.GetEnvironmentVariable("GRAFT_RELAX_INTERNAL_ONLY");
        try
        {
            Directory.CreateDirectory(outDir);
            if (Directory.Exists(work)) Directory.Delete(work, true);
            string gen2 = System.IO.Path.Combine(work, "gen"), final = System.IO.Path.Combine(work, "final"), patchDir = System.IO.Path.Combine(work, "patch");
            Directory.CreateDirectory(gen2); Directory.CreateDirectory(final); Directory.CreateDirectory(patchDir);
            notes = new StreamWriter(System.IO.Path.Combine(outDir, "editlayer.log")) { AutoFlush = true };
            Console.SetOut(notes); Console.SetError(notes);
            string Need(string dir, string name)
            {
                var p = System.IO.Path.Combine(dir, name);
                if (!File.Exists(p)) throw new FileNotFoundException(name + " is missing in " + dir);
                return p;
            }

            var phases = Need(bundle.Dir, "runtime_initializers.tsv");
            if (bundle.Get("sha256:runtime_initializers.tsv") != Sha256(phases))
                return Fail(result, "the edit layer's startup phase record differs from its manifest");

            // 1. Wwise -> the player's AkWwise; DOTween Pro's scripts / DOTween's modules -> the bundle's assemblies (with the free DOTween
            // the scripts -> the player's own SceneTween)
            log?.Invoke("edit layer " + bundle.Label + ": retargeting the generated Wwise and DOTween copies");
            string problem = RetargetGame(Need(genDir, "Assembly-CSharp.dll"), Need(managedDir, "AkWwise.dll"), bundle.FreeTweens ? null : bundle.Path(ProScripts),
                bundle.Path("DOTween.Modules.dll"), Need(managedDir, "Lustre.Player.dll"), work, System.IO.Path.Combine(gen2, "Assembly-CSharp.dll"));
            if (problem != null) return Fail(result, problem + " (editlayer.log)");
            foreach (var a in new[] { "AssetAssistant.dll", "nn.dll", "DebugLog.dll" }) File.Copy(Need(genDir, a), System.IO.Path.Combine(gen2, a));
            foreach (var a in bundle.FreeTweens ? new[] { "DOTween.dll" } : new[] { "DOTween.dll", "DOTweenPro.dll" }) File.Copy(Need(managedDir, a), System.IO.Path.Combine(gen2, a));
            foreach (var a in bundle.FreeTweens ? new[] { "DOTween.Modules.dll" } : new[] { "DOTween.Modules.dll", ProScripts }) File.Copy(bundle.Path(a), System.IO.Path.Combine(gen2, a));
            var patch = System.IO.Path.Combine(patchDir, "Assembly-CSharp.dll");
            File.Copy(bundle.Path("patch/Assembly-CSharp.dll"), patch);

            // 2. the patch, once per generated assembly (each applies the descriptors that name its own types)
            log?.Invoke("edit layer: applying the patch");
            foreach (var a in new[] { "Assembly-CSharp", "AssetAssistant", "nn" })
            {
                Console.WriteLine("== graft patch " + a);
                // (genDir: the core library and Unity's modules the copy in gen2 references, for field_type's value type / class)
                result.Failures += Patch.Apply(System.IO.Path.Combine(gen2, a + ".dll"), patch, bundle.Path("descriptors.tsv"), System.IO.Path.Combine(final, a + ".dll"), genDir);
            }
            if (int.TryParse(bundle.Get("patch_failures"), out int expected) && expected != result.Failures)
                return Fail(result, $"the patch did not apply as when this player was built ({result.Failures} refusals, {expected} expected; editlayer.log)");

            // 3. one game assembly, as the player's serialized scripts name it
            log?.Invoke("edit layer: one game assembly");
            var others = new List<string> { System.IO.Path.Combine(final, "AssetAssistant.dll"), System.IO.Path.Combine(final, "nn.dll") };
            // a game-free player (bootstrap.txt) ships no DebugLog: one in Managed/ is what an earlier first start installed there, on
            // other game data or before a new release was unpacked over this one, and must not change the result
            bool ownsDebugLog = File.Exists(System.IO.Path.Combine(managedDir, "DebugLog.dll")) &&
                                !File.Exists(System.IO.Path.Combine(bundle.Dir, "..", "bootstrap.txt"));
            if (!ownsDebugLog) others.Add(System.IO.Path.Combine(gen2, "DebugLog.dll"));
            if (!bundle.FreeTweens && !File.Exists(System.IO.Path.Combine(managedDir, ProScripts))) others.Add(System.IO.Path.Combine(gen2, ProScripts));
            var flat = System.IO.Path.Combine(work, "flat.dll");
            Merge.Flatten(System.IO.Path.Combine(final, "Assembly-CSharp.dll"), flat, managedDir, others.ToArray());
            Environment.SetEnvironmentVariable("GRAFT_RELAX_INTERNAL_ONLY", "1");
            var universe = new Universe(flat, managedDir);
            Access.Relax(universe.Target, universe);
            Console.WriteLine("reviewed startup phase attributes changed: " + RuntimePhases.Apply(universe.Target, phases));
            Console.WriteLine("members named on an open generic type corrected: " + OpenGenericMembers.Apply(universe.Target));
            // written and checked in the work folder first: a rejected result leaves outDir's files as they were
            var output = System.IO.Path.Combine(outDir, "Assembly-CSharp.dll");
            var candidate = System.IO.Path.Combine(work, "Assembly-CSharp.dll");
            universe.Target.Write(candidate);

            // the developer's build of the same steps from the same generated code had this result
            var want = bundle.ExpectedGameHash(profileId);
            var have = Sha256(candidate);
            Console.WriteLine("result " + output + " sha256 " + have + (want != null ? " (expected " + want + ")" : "") + (profileId != null ? " profile " + profileId : ""));
            log?.Invoke("edit layer: game assembly sha256 " + have + (profileId != null ? " (" + profileId + ")" : ""));
            if (want == null && profileId != null && !record)
                return Fail(result, "this player records no game assembly for " + profileId + " (sha256 " + have.Substring(0, 12) + "; editlayer.log)");
            if (want != null && want != have)
                return Fail(result, "the game assembly differs from the one this player was built and tested with (sha256 " + have.Substring(0, 12) +
                                    ", expected " + want.Substring(0, 12) + "; editlayer.log)");
            File.Copy(candidate, output, true);
            File.Copy(System.IO.Path.Combine(gen2, "DebugLog.dll"), System.IO.Path.Combine(outDir, "DebugLog.dll"), true);
            Directory.Delete(work, true);
            result.Ok = true;
            return result;
        }
        catch (Exception e)
        {
            Console.WriteLine(e.ToString());
            return Fail(result, "putting the edit layer onto the generated code failed: " + e.GetType().Name + ": " + e.Message);
        }
        finally
        {
            Environment.SetEnvironmentVariable("GRAFT_RELAX_INTERNAL_ONLY", relaxBefore);
            Console.SetOut(stdout); Console.SetError(stderr);
            notes?.Dispose();
            result.Seconds = (DateTime.UtcNow - started).TotalSeconds;
        }
    }

    static Result Fail(Result r, string problem) { r.Problem = problem; return r; }
}
