// Lustre.DevTools: the developer command that builds the edit layer's bundle for this player (desktop CoreCLR players only; never
// part of a player's normal first start). tools/editlayer/README.md; replaces the old tools/editlayer/build.sh + the setup stage's
// Python glue - setup/stages/editlayer.py only starts the player. The player compiles this folder (tools/editlayer/devtools, with
// its Porter) at the start of the command with the developer's own Roslyn (Lustre.Player PcDevCommands) and runs Main: Unity takes
// no assembly named Microsoft.CodeAnalysis* into a build, so neither this code nor Roslyn is part of the player itself.
//
//   Lustre.x86_64 -batchmode -nographics -logFile <log> --build-editlayer --project <checkout> --dump <exefs/+romfs/ folder>
//       --work <folder> --refpack <.NET reference pack folder>
//       [--generated <folder>: build on these generated assemblies, no generation] [--no-bundle]
//
// What it does (everything in this process: the player's own generator, graft library, the porter and Roslyn):
//   1. generates the game's code from the developer's own dump, with the inline-lift targets derived from the edit layer's port -
//      generate, port, derive, again until the targets are the ones the generation used (a fixed point);
//   2. takes the edits - the committed port (tools/editlayer/ported: our hook and added-member sources, ported once from the
//      former base source and owned here since), port-clean's clean-room hooks and the hand-finished manual hooks -, compiles the
//      patch assembly against this player's Lustre.Player / AkWwise, applies it (graft patch) and makes the Switch facade;
//   3. FAILS on any hook file that does not compile, any _Ours method that would need a stub, any descriptor not applied (beyond
//      tools/editlayer/known_unapplied.tsv: the reviewed list, each with its reason), and when the final generation does not match
//      the generator profile's hashes;
//   4. writes the bundle into this player (StreamingAssets/Lustre/editlayer) and runs the first start's step once (EditLayer.Apply):
//      the manifest records its result hash, which every player's first start must reproduce.
// Exit codes: 0 done, 1 failed (the log says why), 2 bad arguments. The build reads no uDPR or game source and no git.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Lustre.Graft;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;
using Microsoft.CodeAnalysis.Text;
using PcPlatform;
using UnityEngine;

namespace Lustre.DevTools
{
    public static class EditLayerBuild
    {
        sealed class Failed : Exception { public Failed(string m) : base(m) { } }

        static void Say(string s) { UnityEngine.Debug.Log("[EditLayerBuild] " + s); PcArgs.ToTerminal("[EditLayerBuild] " + s + "\n"); }

        /// <summary>Entered from the player (Lustre.Player's PcDevCommands, which compiled this assembly with the developer's Roslyn):
        /// the exit code.</summary>
        public static int Main(string[] args)
        {
            try { return Run(); }
            catch (Failed e) { Say("FAILED: " + e.Message); return 1; }
            catch (Exception e) { Say("FAILED: " + e); return 1; }
        }

        static string Need(string arg)
        {
            var v = PcArgs.Get(arg);
            if (string.IsNullOrEmpty(v)) throw new Failed("missing " + arg + " (usage: see EditLayerBuild.cs)");
            return Path.GetFullPath(v);
        }

        public static string Sha256(string path)
        {
            using var sha = SHA256.Create(); using var s = File.OpenRead(path);
            return BitConverter.ToString(sha.ComputeHash(s)).Replace("-", "").ToLowerInvariant();
        }

        // ---------------------------------------------------------------------------------------------------------- the command

        /// <summary>The project has the free DOTween: no DOTweenPro.Scripts, the game's animation calls go to Lustre.Animation.</summary>
        static bool FreeTweens;
        static string[] TweenAssemblies => FreeTweens ? new[] { "DOTween.Modules.dll" } : new[] { "DOTween.Modules.dll", "DOTweenPro.Scripts.dll" };

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Run()
        {
            string project = Need("--project"), dump = Need("--dump"), work = Need("--work"), refpack = Need("--refpack");
            SetPathMap(project, work);
            string tweens = PcArgs.Get("--dotween") ?? EditLayer.Pro;              // (what setup/lib/tween_route.py found in the project: editlayer.py)
            if (tweens != EditLayer.Pro && tweens != EditLayer.Free) throw new Failed("--dotween is pro or free, not " + tweens);
            FreeTweens = tweens == EditLayer.Free;
            string managed = Path.Combine(Application.dataPath, "Managed");
            // Windows CoreCLR puts the managed assemblies next to the executable.
            if (!File.Exists(Path.Combine(managed, "Lustre.Player.dll")))
                managed = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Managed"));

            string staged = Environment.GetEnvironmentVariable("LUSTRE_EDITLAYER_MANAGED_STAGING");
            if (!string.IsNullOrEmpty(staged))
                managed = Path.GetFullPath(staged);
            string sa = Path.Combine(PcShipped.Dir, "editlayer");
            string tools = Path.Combine(project, "tools", "editlayer");
            if (!File.Exists(Path.Combine(managed, "Lustre.Player.dll"))) throw new Failed("not a desktop (CoreCLR) player: " + managed);
            Directory.CreateDirectory(work);
            Say($"player {Application.dataPath}, project {project}, dump {dump}, work {work}");
            // a bundle from an earlier build would steer this run's generation (PcGenerate reads its lists): it is moved aside for
            // the run and comes back unless this run publishes a bundle that passed the first start's step (--no-bundle, a failure)
            // The Switch facade in Managed belongs to the installed bundle: it is kept beside it (or a marker that there was none)
            // and comes back with it. A replaced bundle is renamed to .retired before it is deleted, so .previous is never partial.
            string previous = sa + ".previous", retired = sa + ".retired";
            string facade = Path.Combine(managed, "UnityEngine.SwitchModule.dll");
            string facadeKept = previous + ".SwitchModule.dll", facadeNone = previous + ".no-SwitchModule";
            if (Directory.Exists(retired)) DeleteTree(retired);                              // (a run stopped after publishing)
            if (Directory.Exists(previous)) { if (Directory.Exists(sa)) DeleteTree(sa); }    // an interrupted run: previous is the installed one
            else
            {
                if (File.Exists(facadeKept)) File.Delete(facadeKept);
                if (File.Exists(facadeNone)) File.Delete(facadeNone);
                if (File.Exists(facade)) File.Copy(facade, facadeKept, true); else File.WriteAllText(facadeNone, "");
                if (Directory.Exists(sa)) Directory.Move(sa, previous);
            }
            bool published = false;
            try
            {
                published = Steps(project, dump, work, refpack, managed, sa, tools);
            }
            finally
            {
                if (published) { if (Directory.Exists(previous)) { Directory.Move(previous, retired); DeleteTree(retired); } }
                else
                {
                    if (Directory.Exists(sa)) DeleteTree(sa);
                    if (Directory.Exists(previous)) { Directory.Move(previous, sa); Say("the installed bundle is kept: " + sa); }
                    if (File.Exists(facadeKept)) File.Copy(facadeKept, facade, true);
                    else if (File.Exists(facadeNone) && File.Exists(facade)) File.Delete(facade);
                }
                if (File.Exists(facadeKept)) File.Delete(facadeKept);
                if (File.Exists(facadeNone)) File.Delete(facadeNone);
            }
            return 0;
        }

        /// <summary>The command's steps: true when a bundle was written into <paramref name="sa"/> and passed the check.</summary>
        static bool Steps(string project, string dump, string work, string refpack, string managed, string sa, string tools)
        {
            string exefs = PcGenerate.FindExefs(dump), metadata = PcGenerate.FindMetadata(Path.Combine(dump, "romfs", "Data"));
            if (exefs == null || metadata == null) throw new Failed("the dump needs exefs/ and romfs/Data (" + dump + ")");
            var dotween = CompileDotween(project, managed, refpack, Path.Combine(work, "dotween"));
            string outDir = Path.Combine(work, "out"), targets = Path.Combine(work, "inline_targets.keys");
            var exclude = Path.Combine(tools, "inline_exclude.tsv");
            string gen;
            var given = PcArgs.Get("--generated");
            if (!string.IsNullOrEmpty(given))
            {
                gen = Path.GetFullPath(given);
                Build(project, gen, outDir, managed, dotween, refpack);
            }
            else
            {
                gen = null;
                string generator = GeneratorId(project, managed);
                for (int round = 1; ; round++)
                {
                    if (round > 4) throw new Failed("the inline-lift targets did not settle in 4 rounds");
                    // a round generated without inline-lift targets (a fresh setup's first round) cannot place the hooks that only
                    // apply to lifted code: it only reports unapplied descriptors and derives the targets; the round the targets
                    // settle on was generated WITH them, so the final round is always validated strictly. A list kept from an earlier
                    // run in this --work folder may lack a target a new hook needs: strict only when this round derives the same list
                    bool withTargets = File.Exists(targets);
                    gen = Generate(exefs, metadata, Path.Combine(work, "generated"), withTargets ? targets : null, exclude, generator);
                    Build(project, gen, outDir, managed, dotween, refpack, strict: withTargets, settledAgainst: withTargets ? targets : null);
                    var derived = Path.Combine(outDir, "inline_targets.keys");
                    if (File.Exists(targets) && File.ReadAllBytes(derived).SequenceEqual(File.ReadAllBytes(targets)))
                    {
                        Say($"inline-lift targets stable after {round} round(s): {File.ReadAllLines(targets).Length} keys");
                        break;
                    }
                    File.Copy(derived, targets, true);
                    Say($"inline-lift targets derived ({File.ReadAllLines(targets).Length} keys) - generating again with them");
                }
                ProfileCheck(exefs, metadata, gen, targets);
            }
            if (PcArgs.Has("--no-bundle")) { Say("done (no bundle): " + Path.Combine(outDir, "build")); return false; }
            Bundle(project, managed, sa, outDir, dotween, File.Exists(targets) ? targets : null, exclude, gen, work, refpack);
            return true;
        }

        // ---------------------------------------------------------------------------------------------------------- generation

        /// <summary>The code generator this player runs: the SHA-256 of setup/data/generator.json's assemblies as this player loads
        /// them from its Managed/ folder. Generated code is reused only when it was made by the same generator.</summary>
        static string GeneratorId(string project, string managed)
        {
            using var doc = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(project, "setup", "data", "generator.json")));
            var sb = new StringBuilder();
            foreach (var name in doc.RootElement.GetProperty("assemblies").EnumerateArray().Select(e => e.GetString()).OrderBy(n => n, StringComparer.Ordinal))
            {
                var path = Path.Combine(managed, name);
                if (!File.Exists(path)) throw new Failed("the generator's " + name + " is not in this player's Managed/ (" + managed + ")");
                sb.Append(Sha256(path)).Append("  ").Append(name).Append('\n');
            }
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(Encoding.UTF8.GetBytes(sb.ToString()))).Replace("-", "").ToLowerInvariant();
        }

        static string Generate(string exefs, string metadata, string dir, string targets, string exclude, string generator)
        {
            string gen = Path.Combine(dir, "gen"), rec = Path.Combine(dir, "inputs.txt");
            // the dump's own inputs too: a --work folder reused for another dump must not hand back that dump's generated code
            string want = $"targets {(targets != null ? Sha256(targets) : "-")}\nexclude {Sha256(exclude)}\ngenerator {generator}\n" +
                          $"exefs {Sha256(Path.Combine(exefs, "main"))}\nmetadata {Sha256(metadata)}\n";
            int keyLines = want.Count(c => c == '\n');
            if (File.Exists(rec) && File.ReadAllText(rec).StartsWith(want, StringComparison.Ordinal))
            {
                var files = File.ReadAllLines(rec).Skip(keyLines).Select(l => l.Split(new[] { "  " }, 2, StringSplitOptions.None)).ToList();
                if (files.Count > 0 && files.All(f => File.Exists(Path.Combine(gen, f[1])) && Sha256(Path.Combine(gen, f[1])) == f[0]))
                {
                    Say("generated code made by this generator with these inline-lift inputs is still there: " + gen);
                    return gen;
                }
            }
            if (targets != null) Environment.SetEnvironmentVariable("CPP2IL_INLINE_TARGETS", targets);
            else Environment.SetEnvironmentVariable("CPP2IL_INLINE_TARGETS", null);
            Environment.SetEnvironmentVariable("CPP2IL_INLINE_LIFT_EXCLUDE", exclude);
            Say($"generating (inline targets: {targets ?? "none"})");
            var r = PcGenerate.Run(exefs, metadata, gen, Say);
            // "does not match": generated, but not (yet) with the inputs the profile's hashes are for - checked at the end
            if (!r.Ok && (r.Problem == null || !r.Problem.Contains("does not match"))) throw new Failed("generating: " + r.Problem);
            Say($"generated in {r.Seconds:F0} s" + (r.Ok ? " (= the profile)" : " (not the profile's inputs yet)"));
            var sb = new StringBuilder(want);
            foreach (var f in Directory.GetFiles(gen, "*.dll").OrderBy(f => f, StringComparer.Ordinal))
                sb.Append(Sha256(f)).Append("  ").Append(Path.GetFileName(f)).Append('\n');
            File.WriteAllText(rec, sb.ToString());
            return gen;
        }

        static void ProfileCheck(string exefs, string metadata, string gen, string targets)
        {
            var profile = PcGenerate.Match(exefs, metadata, PcGenerate.LoadProfiles(PcGenerate.Dir), out var problem)
                          ?? throw new Failed(problem);
            var bad = PcGenerate.CheckOutputs(profile, gen);
            if (bad.Count > 0)
                throw new Failed($"the generated code (inline targets sha256 {Sha256(targets).Substring(0, 12)}) does not match profile {profile.Id}'s " +
                                 $"hashes ({string.Join(", ", bad.Take(4))}): the profile is for other generation inputs - after a validated run, " +
                                 $"update StreamingAssets/Lustre/generator/{profile.Id}/outputs.sha256 from {gen}");
            Say($"generated code = profile {profile.Id} ({profile.Outputs.Count} DLLs)");
        }

        // ---------------------------------------------------------------------------------------------------------- inputs

        static readonly string[] Nowarn = { "CS0618", "CS0649", "CS0414", "CS0169", "CS0219", "CS0162", "CS0168", "CS1998", "CS0067", "CS0108", "CS0114", "CS1701", "CS1702" };

        /// <summary>DOTween's modules and DOTween Pro's scripts as assemblies of their own (in the player they compile into
        /// Assembly-CSharp-firstpass / Assembly-CSharp): the generated game code's copies of them are retargeted to these.
        /// With the free DOTween there are only the modules.</summary>
        static string CompileDotween(string project, string managed, string refpack, string dir)
        {
            Directory.CreateDirectory(dir);
            var defines = File.ReadAllLines(Path.Combine(project, "tools", "editlayer", "player_defines.txt")).Select(l => l.Trim()).Where(l => l.Length > 0);
            var refs = Directory.GetFiles(refpack, "*.dll").OrderBy(f => f, StringComparer.Ordinal).ToList();
            refs.AddRange(Directory.GetFiles(managed, "UnityEngine*.dll").OrderBy(f => f, StringComparer.Ordinal));
            refs.AddRange(Directory.GetFiles(managed, "Unity.*.dll").OrderBy(f => f, StringComparer.Ordinal));
            refs.AddRange(new[] { "DOTween.dll", "DOTweenPro.dll" }.Select(n => Path.Combine(managed, n)).Where(File.Exists));
            var jobs = new (string Name, string Dir, string[] Deps)[]
            {
                ("DOTween.Modules", Path.Combine(project, "Assets", "Plugins", "Demigiant", "DOTween", "Modules"), new string[0]),
                ("DOTweenPro.Scripts", Path.Combine(project, "Assets", "DOTweenProSources"), new[] { "DOTween.Modules" }),
            };
            foreach (var (name, src, deps) in FreeTweens ? jobs.Take(1) : jobs)
            {
                var sources = Directory.Exists(src) ? Directory.GetFiles(src, "*.cs").OrderBy(f => f, StringComparer.Ordinal).ToList() : new List<string>();
                if (sources.Count == 0) throw new Failed($"no sources for {name} in {src} (DOTween / DOTween Pro are each builder's own)");
                var args = new List<string> { "-target:library", "-nostdlib", "-unsafe", "-langversion:latest", "-deterministic", "-optimize+",
                    "-nowarn:" + string.Join(",", Nowarn) };
                args.AddRange(defines.Select(d => "-define:" + d));
                args.AddRange(refs.Concat(deps.Select(d => Path.Combine(dir, d + ".dll"))).Select(r => "-r:" + r));
                args.AddRange(sources);
                args.Add("-out:" + Path.Combine(dir, name + ".dll"));
                var errors = Csc(args, dir);
                if (errors.Count > 0) throw new Failed($"{name} does not compile: {errors[0]}");
            }
            return dir;
        }

        // ---------------------------------------------------------------------------------------------------------- the build

        /// <summary>The patch assembly against the generated assemblies in <paramref name="gen"/>: tools/editlayer/build.sh's steps.</summary>
        static void Build(string project, string gen, string outDir, string managed, string dotween, string refpack, bool strict = true,
            string settledAgainst = null)
        {
            string tools = Path.Combine(project, "tools", "editlayer"), ours = Path.Combine(project, "Assets", "Scripts", "_Ours");
            string defines = Path.Combine(tools, "player_defines.txt");
            string g = Path.Combine(outDir, "gen"), aot = Path.Combine(outDir, "aot"), manual = Path.Combine(outDir, "manual"), clean = Path.Combine(outDir, "clean_all");
            Directory.CreateDirectory(g); Directory.CreateDirectory(aot);
            var log = new StreamWriter(Path.Combine(outDir, "build.log")) { AutoFlush = true };
            var stdout = Console.Out; var stderr = Console.Error;
            Console.SetOut(log); Console.SetError(log);
            try
            {
                Say("== 0. inputs");
                foreach (var a in new[] { "Lustre.Player.dll", "AkWwise.dll" }) File.Copy(Path.Combine(managed, a), Path.Combine(aot, a), true);
                if (Directory.Exists(manual)) DeleteTree(manual);
                if (Directory.Exists(clean)) DeleteTree(clean);
                CopyTree(Path.Combine(tools, "manual"), manual, f => true);
                CopyTree(Path.Combine(tools, "cleanroom", "src"), clean, f => true);
                var shipped = Path.Combine(outDir, "cleanroom_shipped.tsv");
                {
                    var sb = new StringBuilder();
                    foreach (var line in File.ReadAllLines(Path.Combine(tools, "cleanroom", "cleanroom_shipped.tsv")))
                    {
                        if (line.StartsWith("#")) continue;
                        var f = line.Split('\t');
                        if (f.Length < 2 || f[1] == "(removed)" || f[1] == "clean file" || File.Exists(Path.Combine(clean, f[1]))) sb.Append(line).Append('\n');
                        else throw new Failed("cleanroom_shipped.tsv names " + f[1] + ", which tools/editlayer/cleanroom/src lacks");
                    }
                    File.WriteAllText(shipped, sb.ToString());
                }
                string skip = Path.Combine(tools, "phase2_keys.tsv");

                Say("== 1. retarget Wwise, " + (FreeTweens ? "scene animations (Lustre.Animation)" : "DOTween Pro") + " / DOTween Modules");
                string unfit = EditLayer.RetargetGame(Path.Combine(gen, "Assembly-CSharp.dll"), Path.Combine(aot, "AkWwise.dll"), FreeTweens ? null : Path.Combine(dotween, "DOTweenPro.Scripts.dll"),
                    Path.Combine(dotween, "DOTween.Modules.dll"), Path.Combine(aot, "Lustre.Player.dll"), g, Path.Combine(g, "Assembly-CSharp.dll"));
                if (unfit != null) throw new Failed(unfit + " (build.log)");
                foreach (var a in new[] { "AssetAssistant.dll", "nn.dll", "DebugLog.dll" }) File.Copy(Path.Combine(gen, a), Path.Combine(g, a), true);
                foreach (var a in FreeTweens ? new[] { "DOTween.dll" } : new[] { "DOTween.dll", "DOTweenPro.dll" }) File.Copy(Path.Combine(managed, a), Path.Combine(g, a), true);
                foreach (var a in TweenAssemblies) File.Copy(Path.Combine(dotween, a), Path.Combine(g, a), true);

                var asms = new[] { "Assembly-CSharp", "AssetAssistant", "nn" };
                foreach (var a in asms) Patch.Keys_(Path.Combine(g, a + ".dll"), Path.Combine(g, a + ".keys.tsv"));
                // (port-clean takes them comma-separated: a work folder whose path has a comma cannot be passed that way)
                if (g.Contains(',')) throw new Failed("the --work folder's path has a comma, which port-clean's keys list cannot carry: " + g);
                string keysCsv = string.Join(",", asms.Select(a => Path.Combine(g, a + ".keys.tsv")));
                Say("== 3. references, port");
                string b2 = Path.Combine(outDir, "build"), hooks = Path.Combine(outDir, "hooks"), added = Path.Combine(outDir, "added");
                foreach (var d in new[] { b2, hooks, added }) if (Directory.Exists(d)) DeleteTree(d);
                Directory.CreateDirectory(Path.Combine(b2, "ref"));
                foreach (var a in asms)
                    Patch.Publicize(Path.Combine(g, a + ".dll"), Path.Combine(b2, "ref", RefName(a) + ".dll"), new[] { Path.Combine(aot, "AkWwise.dll") });
                var engineRefs = new List<string>();
                engineRefs.AddRange(Directory.GetFiles(refpack, "*.dll"));
                engineRefs.AddRange(Directory.GetFiles(managed, "UnityEngine*.dll"));
                engineRefs.AddRange(Directory.GetFiles(managed, "Unity.*.dll"));
                engineRefs.AddRange(Directory.GetFiles(g, "DOTween*.dll"));
                engineRefs.Add(Path.Combine(managed, "SharpCompress.dll"));
                engineRefs.Add(Path.Combine(g, "DebugLog.dll"));
                engineRefs.Add(Path.Combine(aot, "Lustre.Player.dll"));
                engineRefs.Add(Path.Combine(aot, "AkWwise.dll"));
                engineRefs.Sort(StringComparer.Ordinal);                    // (build.sh: one `ls` of them all, LC_ALL=C)
                File.WriteAllText(Path.Combine(b2, "engine_refs.txt"), string.Join("\n", engineRefs) + "\n");

                // the port's work list: the edited methods minus the shipped clean-room ones and the closed ones
                var leaveOut = new HashSet<string>(File.ReadAllLines(shipped).Concat(File.ReadAllLines(Path.Combine(tools, "closed_edits.tsv")))
                    .Where(l => !l.StartsWith("#")).Select(l => l.Split('\t')[0]));
                CommittedPort(tools, hooks, added, leaveOut);
                if (Lustre.Porter.PortClean.Run(new[] { "port-clean", clean, shipped, defines, hooks, keysCsv }) != 0) throw new Failed("port-clean (build.log)");
                MergeManual(manual, hooks, HeldOut(tools, "manual"));
                var oursFiles = Directory.GetFiles(ours, "*.cs", SearchOption.AllDirectories)
                    .Where(f => !System.Text.RegularExpressions.Regex.IsMatch(f.Replace('\\', '/'), "/_Ours/(Player|Wwise|DevTools)/|/Editor/"))
                    .OrderBy(f => f, StringComparer.Ordinal).ToList();
                File.WriteAllText(Path.Combine(outDir, "ours_files.txt"), string.Join("\n", oursFiles) + "\n");
                File.WriteAllText(Path.Combine(outDir, "Il2CppStringHash.cs"), "using System;\n" + File.ReadAllText(Path.Combine(tools, "stringhash", "Il2CppStringHash.cs")));
                var extraSrc = new[] { Path.Combine(outDir, "Il2CppStringHash.cs"), Path.Combine(tools, "api_retarget", "ApiRetarget.cs"),
                    Path.Combine(tools, "dvt", "PcDebugViewTableData.cs"), Path.Combine(tools, "gametext", "PcGameText.cs") };
                var extraDesc = Path.Combine(outDir, "extra_descriptors.tsv");
                File.WriteAllText(extraDesc, "redirect_call\t*\tSystem.String::GetHashCode\tLustre.Compat.Il2CppStringHash::GetHashCode\n" +
                    string.Concat(File.ReadAllLines(Path.Combine(tools, "api_retarget", "api_retarget.tsv")).Concat(File.ReadAllLines(Path.Combine(tools, "layouts.tsv")))
                        .Where(l => !l.StartsWith("#")).Select(l => l + "\n")));

                Say("== 4. build");
                CompilePatch(b2, hooks, added, oursFiles, extraSrc, extraDesc, engineRefs, defines, skip, asms, gen);
                foreach (var a in asms)
                {
                    Console.WriteLine("== graft patch " + a);
                    Patch.Apply(Path.Combine(g, a + ".dll"), Path.Combine(b2, "patch", "Assembly-CSharp.dll"), Path.Combine(b2, "descriptors.tsv"), Path.Combine(b2, "final", a + ".dll"), gen);
                }
                File.Copy(Path.Combine(g, "DebugLog.dll"), Path.Combine(b2, "final", "DebugLog.dll"), true);
                // the generator's inline-lift targets, derived from this port: every key the edit layer carries (ported.tsv's first column)
                var derived = File.ReadAllLines(Path.Combine(hooks, "ported.tsv")).Select(l => l.Split('\t')[0]).Where(k => k.Length > 0)
                    .Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
                var derivedFile = Path.Combine(outDir, "inline_targets.keys");
                File.WriteAllText(derivedFile, string.Join("\n", derived) + "\n");
                Say($"inline targets: {derived.Count} keys");
                bool settled = settledAgainst == null || File.ReadAllBytes(derivedFile).SequenceEqual(File.ReadAllBytes(settledAgainst));
                Validate(b2, tools, Unapplied(b2, asms), strict && settled);

                Say("== 5. the Switch facade");
                string final = Path.Combine(b2, "final");
                var gameDlls = asms.Select(a => Path.Combine(final, a + ".dll")).ToArray();
                if (FacadeTool.Facade("UnityEngine.SwitchModule", final, gameDlls) != 0) throw new Failed("the Switch facade (build.log)");
                FacadeMembers.Run(Path.Combine(final, "UnityEngine.SwitchModule.dll"), Path.Combine(tools, "switch_facade.tsv"), Path.Combine(b2, "facade_members.tsv"), gameDlls);
                Say($"done: {Path.Combine(b2, "patch", "Assembly-CSharp.dll")}, {File.ReadAllLines(Path.Combine(b2, "descriptors.tsv")).Count(l => !l.StartsWith("#"))} descriptor lines");
            }
            finally { Console.SetOut(stdout); Console.SetError(stderr); log.Dispose(); }
        }

        static string RefName(string a) => a == "Assembly-CSharp" ? "Assembly-CSharp.Generated" : a;

        /// <summary>tools/editlayer/ported/held_out.tsv's names of one kind (kind, name, reason): parts of the edit layer that wait for
        /// a clean-room version (docs/cleanroom/PROTOCOL.md) and are left out of the build until it comes.</summary>
        static HashSet<string> HeldOut(string tools, string kind)
        {
            var f = Path.Combine(tools, "ported", "held_out.tsv");
            return File.Exists(f) ? new HashSet<string>(File.ReadAllLines(f).Where(l => !l.StartsWith("#") && l.Length > 0).Select(l => l.Split('\t'))
                .Where(c => c.Length > 1 && c[0] == kind).Select(c => c[1])) : new HashSet<string>();
        }

        /// <summary>The committed port (tools/editlayer/ported/hooks + added: port2's and port-added's result, now our own source) as
        /// the porter would have written it. A key a clean-room row or a closed edit takes over later leaves with its hook files and
        /// ported.tsv rows - the porter never ported those keys.</summary>
        static void CommittedPort(string tools, string hooks, string added, HashSet<string> leaveOut)
        {
            string port = Path.Combine(tools, "ported");
            foreach (var need in new[] { Path.Combine(port, "hooks", "src"), Path.Combine(port, "hooks", "descriptors"), Path.Combine(port, "hooks", "ported.tsv"),
                         Path.Combine(port, "added", "src"), Path.Combine(port, "added", "descriptors") })
                if (!File.Exists(need) && !Directory.Exists(need)) throw new Failed("the committed port lacks " + need + " (tools/editlayer/ported/README.md)");
            CopyTree(Path.Combine(port, "hooks"), hooks, f => true);
            CopyTree(Path.Combine(port, "added"), added, f => true);
            foreach (var n in new[] { "moved_members.tsv", "rejected.tsv" }) if (!File.Exists(Path.Combine(hooks, n))) File.WriteAllText(Path.Combine(hooks, n), "");
            static string Strip(string k) { int at = k.IndexOf('@'); return at < 0 ? k : k.Substring(0, at); }
            var dropped = new HashSet<string>(StringComparer.Ordinal);
            foreach (var d in Directory.GetFiles(Path.Combine(hooks, "descriptors"), "*.tsv").OrderBy(f => f, StringComparer.Ordinal))
                if (File.ReadAllLines(d).Select(l => l.Split('\t')).Any(c => c.Length > 1 && c[0] != "type" && leaveOut.Contains(Strip(c[1]))))
                {
                    var stem = Path.GetFileNameWithoutExtension(d);
                    dropped.Add(stem);
                    File.Delete(d);
                    var src = Path.Combine(hooks, "src", stem + ".cs");
                    if (File.Exists(src)) File.Delete(src);
                }
            var ported = Path.Combine(hooks, "ported.tsv");
            File.WriteAllLines(ported, File.ReadAllLines(ported).Where(l =>
            {
                var c = l.Split('\t');
                return !(leaveOut.Contains(c[0]) || c.Length > 4 && dropped.Contains(c[4]));
            }));
            Say($"committed port: {Directory.GetFiles(Path.Combine(hooks, "src"), "*.cs").Length} hook files, {Directory.GetFiles(Path.Combine(added, "src"), "*.cs").Length} " +
                $"added-member files; {dropped.Count} left to clean-room rows / closed edits" + (dropped.Count > 0 ? ": " + string.Join(" ", dropped.OrderBy(x => x, StringComparer.Ordinal)) : ""));
        }

        const string ReplacesPorted = "# replaces ported ";

        /// <summary>The hand-finished hook files (harness rebuild.sh's manual step); the ones held_out.tsv names (kind `manual`) are left out.
        /// What two files may do to one method does not depend on the order of files or rows:
        /// - hooks at different places of a method are all kept, whichever files they are in;
        /// - a hook at the same place (kind and anchor) in two files, or a file that replaces a whole method another one hooks: the build
        ///   stops (Clashes) - the hooks go into one file, where their order can be read;
        /// - a ported hook goes only when a manual file names it: "# replaces ported &lt;its file name&gt;" in the descriptors.</summary>
        static void MergeManual(string manual, string hooks, HashSet<string> held)
        {
            string ported = Path.Combine(hooks, "ported.tsv"), rejected = Path.Combine(hooks, "rejected.tsv");
            foreach (var d in Directory.GetFiles(Path.Combine(manual, "descriptors"), "*.tsv").OrderBy(f => f, StringComparer.Ordinal))
            {
                string stem = Path.GetFileNameWithoutExtension(d), src = Path.Combine(manual, "src", stem + ".cs");
                var rows = File.ReadAllLines(d).Where(l => !l.StartsWith("#")).Select(l => l.Split('\t')).Where(f => f.Length > 1 && f[0] != "type").ToList();
                string key = rows[0][1];
                // a held-out manual file takes its ported hook out as well: its method stays unedited (the ported hook it finishes did not
                // apply, and may call what is held out with it)
                foreach (var name in File.ReadAllLines(d).Where(l => l.StartsWith(ReplacesPorted)).Select(l => l.Substring(ReplacesPorted.Length).Trim()))
                {
                    var o = Path.Combine(hooks, "descriptors", name + ".tsv");
                    if (!File.Exists(o)) throw new InvalidDataException($"manual hook file {stem} replaces the ported {name}, which is not there");
                    File.Delete(o);
                    var os = Path.Combine(hooks, "src", name + ".cs");
                    if (File.Exists(os)) File.Delete(os);
                }
                Drop(rejected, key + "\t"); Drop(ported, key + "\t");
                // a held-out manual file is not compiled, but its ported.tsv rows stay: they are inline-lift targets, and the generator
                // profile's hashes are for the full target set (a target on an unedited method only keeps its calls as calls)
                if (held.Contains(stem)) Say("manual hook file held out for a clean-room version (its method stays unedited): " + stem);
                else
                {
                    File.Copy(d, Path.Combine(hooks, "descriptors", stem + ".tsv"), true);
                    File.Copy(src, Path.Combine(hooks, "src", stem + ".cs"), true);
                }
                var text = File.ReadAllText(src);
                string Kinds(Func<string[], bool> which) => string.Join("+", rows.Where(which).Select(f => f[0]).Distinct().OrderBy(k => k, StringComparer.Ordinal));
                string pkey = text.Contains("NOT carried") ? key : Strip(key);
                File.AppendAllText(ported, $"{pkey}\treplace\tours\tmanual({Kinds(f => true)})\t{stem}\n");
                foreach (var k2 in rows.Select(f => Strip(f[1])).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                {
                    if (k2 == Strip(key) || text.Contains("NOT carried: " + k2)) continue;
                    Drop(rejected, k2 + "\t");
                    File.AppendAllText(ported, $"{k2}\treplace\tours\tmanual({Kinds(f => f[1] == k2 || f[1].StartsWith(k2 + "@", StringComparison.Ordinal))})\t{stem}\n");
                }
                foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, @"^// CARRIES: (\S+)", System.Text.RegularExpressions.RegexOptions.Multiline))
                {
                    Drop(rejected, m.Groups[1].Value + "\t");
                    File.AppendAllText(ported, $"{m.Groups[1].Value}\treplace\tours\tmanual({Kinds(f => true)})\t{stem}\tvia={Strip(key)}\n");
                }
            }
            Clashes(Path.Combine(hooks, "descriptors"));
            static string Strip(string k) { int at = k.IndexOf('@'); return at < 0 ? k : k.Substring(0, at); }
            static void Drop(string file, string containing)
            {
                if (File.Exists(file)) File.WriteAllLines(file, File.ReadAllLines(file).Where(l => !l.Contains(containing)));
            }
        }

        static void Clashes(string descriptors)
        {
            var whole = new[] { "replace", "replace_ctor", "wrap_method" };
            var perType = new[] { "type", "enum_value", "init", "field_type", "remove_member", "layout", "check_divs" };      // (not a place in a method)
            var hooks = Directory.GetFiles(descriptors, "*.tsv").OrderBy(f => f, StringComparer.Ordinal)
                .SelectMany(f => File.ReadAllLines(f).Where(l => !l.StartsWith("#")).Select(l => l.Split('\t')).Where(r => r.Length > 2 && !perType.Contains(r[0]))
                    .Select(r => (File: Path.GetFileNameWithoutExtension(f), Kind: r[0], Method: r[1], Anchor: r[2])));
            var found = new List<string>();
            foreach (var method in hooks.GroupBy(h => h.Method).Where(m => m.Select(h => h.File).Distinct().Count() > 1))
            {
                string Files(IEnumerable<(string File, string Kind, string Method, string Anchor)> of) => string.Join(" and ", of.Select(h => h.File).Distinct());
                if (method.Any(h => whole.Contains(h.Kind))) found.Add($"{Files(method)}: {method.Key} is replaced whole by one and hooked by the other");
                else
                    foreach (var place in method.GroupBy(h => (h.Kind, h.Anchor)).Where(p => p.Select(h => h.File).Distinct().Count() > 1))
                        found.Add($"{Files(place)}: {method.Key}, both {place.Key.Kind} {place.Key.Anchor}");
            }
            if (found.Count > 0) throw new InvalidDataException("hook files clash, put the hooks into one file: " + string.Join("; ", found));
        }

        /// <summary>build_patch's compile: declarations (deferring the overrides of members another hook adds), augmented
        /// references, the full compile. Any hook file or _Ours file that does not compile FAILS the build.</summary>
        static void CompilePatch(string b2, string hooks, string added, List<string> oursFiles, string[] extraSrc, string extraDesc,
            List<string> engineRefs, string defines, string skip, string[] asms, string gen)
        {
            foreach (var d in new[] { "ref/augmented", "decl", "patch", "final" }) Directory.CreateDirectory(Path.Combine(b2, d));
            // (without debug information: it lists the ids of all reference assemblies, some of which are written anew in every build, and its
            // checksum gets into the patch. The same source would have another label each time, and every finished folder would prepare again.)
            var common = new List<string> { "-target:library", "-nostdlib", "-unsafe", "-langversion:latest", "-debug-", "-fullpaths", "-deterministic",
                "-nowarn:" + string.Join(",", Nowarn.Concat(new[] { "CS0109", "CS0436" })) };
            common.AddRange(File.ReadAllLines(defines).Select(l => l.Trim()).Where(l => l.Length > 0).Select(l => "-define:" + l));
            common.AddRange(engineRefs.Select(r => "-r:" + r));
            common.AddRange(oursFiles);
            common.AddRange(Directory.GetFiles(Path.Combine(added, "src"), "*.cs").OrderBy(f => f, StringComparer.Ordinal));
            common.AddRange(extraSrc);
            var hookFiles = Directory.GetFiles(Path.Combine(hooks, "src"), "*.cs").OrderBy(f => f, StringComparer.Ordinal).ToList();
            var skipKeys = new HashSet<string>(File.ReadAllLines(skip).Where(l => !l.StartsWith("#") && l.Length > 0).Select(l => l.Split('\t')[0]));
            void Descriptors(List<string> files)
            {
                var lines = new List<string>();
                foreach (var f in files) lines.AddRange(File.ReadAllLines(Path.Combine(hooks, "descriptors", Path.GetFileNameWithoutExtension(f) + ".tsv")));
                foreach (var d in Directory.GetFiles(Path.Combine(hooks, "descriptors"), "*.tsv").OrderBy(f => f, StringComparer.Ordinal))
                    if (!File.Exists(Path.Combine(hooks, "src", Path.GetFileNameWithoutExtension(d) + ".cs"))) lines.AddRange(File.ReadAllLines(d));
                foreach (var d in Directory.GetFiles(Path.Combine(added, "descriptors"), "*.tsv").OrderBy(f => f, StringComparer.Ordinal)) lines.AddRange(File.ReadAllLines(d));
                lines.AddRange(File.ReadAllLines(extraDesc));
                var seen = new HashSet<string>();
                File.WriteAllLines(Path.Combine(b2, "descriptors.tsv"), lines.Where(l =>
                {
                    var f = l.Split('\t');
                    return !(f.Length > 1 && skipKeys.Contains(f[1])) && (f[0] != "type" || seen.Add(l));
                }));
            }
            var deferred = new List<string>();
            string declRef = "ref";
            bool noDefer = false;
            for (int round = 1; round <= 60; round++)
            {
                Descriptors(hookFiles);
                var decl = new List<string>(common); decl.AddRange(hookFiles); decl.AddRange(asms.Select(a => "-r:" + Path.Combine(b2, declRef, RefName(a) + ".dll")));
                var rsp = Path.Combine(b2, "decl.rsp");
                File.WriteAllLines(rsp, decl.Select(a => a.StartsWith("-") ? (a.StartsWith("-r:") ? "-r:\"" + a.Substring(3) + "\"" : a) : "\"" + a + "\""));
                var declOut = new StringWriter();
                var logOut = Console.Out;
                Console.SetOut(declOut);
                int declCode;
                try { declCode = Lustre.Porter.Decl.Run(new[] { "decl", rsp, Path.Combine(b2, "decl", "Assembly-CSharp.dll") }); }
                finally { Console.SetOut(logOut); }
                Console.Write(declOut.ToString());
                if (declCode != 0)
                {
                    // only the overrides of members another hook file adds (CS0115 before the augmented reference) may wait
                    var errors = declOut.ToString().Split('\n').ToList();
                    var bad = hookFiles.Where(f => errors.Any(e => e.StartsWith(f + "(", StringComparison.Ordinal))).ToList();
                    if (!noDefer && bad.Count > 0 && bad.All(f => errors.Where(e => e.StartsWith(f + "(", StringComparison.Ordinal)).All(e => e.Contains("error CS0115"))))
                    {
                        deferred.AddRange(bad); hookFiles = hookFiles.Except(bad).ToList(); continue;
                    }
                    throw new Failed("hook files do not compile (declarations): " + string.Join(", ", (bad.Count > 0 ? bad : new List<string> { "?" }).Select(Path.GetFileName).Take(8)) + " - build.log");
                }
                // (gen: the full generated folder - the core library and Unity's modules - for field_type's value type / class)
                foreach (var a in asms)
                    if (Patch.Augment(Path.Combine(b2, "ref", RefName(a) + ".dll"), Path.Combine(b2, "decl", "Assembly-CSharp.dll"), Path.Combine(b2, "descriptors.tsv"),
                            Path.Combine(b2, "ref", "augmented", RefName(a) + ".dll"), gen) != 0) throw new Failed("graft patch augment " + a + " (build.log)");
                if (!noDefer && deferred.Count > 0) { hookFiles.AddRange(deferred); declRef = "ref/augmented"; noDefer = true; continue; }
                noDefer = true;
                var full = new List<string>(common); full.AddRange(hookFiles); full.AddRange(asms.Select(a => "-r:" + Path.Combine(b2, "ref", "augmented", RefName(a) + ".dll")));
                full.Add("-out:" + Path.Combine(b2, "patch", "Assembly-CSharp.dll"));
                var errs = Csc(full, b2);
                if (errs.Count == 0) { Say($"patch assembly: {hookFiles.Count} hook files compile, 0 dropped, 0 _Ours methods stubbed"); return; }
                foreach (var e in errs) Console.WriteLine(e);
                throw new Failed($"the patch assembly does not compile ({errs.Count} errors, e.g. {errs[0]}) - a hook file would be dropped or an _Ours method stubbed");
            }
            throw new Failed("the declarations compile did not settle");
        }

        static List<string> Unapplied(string b2, string[] asms)
        {
            var applied = new HashSet<int>();
            foreach (var a in asms)
            {
                var f = Path.Combine(b2, "final", a + ".dll.applied");
                if (File.Exists(f)) foreach (var l in File.ReadAllLines(f)) if (int.TryParse(l.Split('\t')[0].Trim(), out var n)) applied.Add(n);
            }
            var lines = File.ReadAllLines(Path.Combine(b2, "descriptors.tsv"));
            var res = new List<string>();
            for (int i = 0; i < lines.Length; i++)
                if (!lines[i].StartsWith("#") && !lines[i].StartsWith("type\t") && !applied.Contains(i + 1)) res.Add((i + 1) + "\t" + lines[i]);
            File.WriteAllLines(Path.Combine(b2, "unapplied.tsv"), res);
            return res;
        }

        /// <summary>Every descriptor applied, except the reviewed ones in tools/editlayer/known_unapplied.tsv (kind, target, anchor).</summary>
        static void Validate(string b2, string tools, List<string> unapplied, bool strict = true)
        {
            var known = new HashSet<string>(File.ReadAllLines(Path.Combine(tools, "known_unapplied.tsv")).Where(l => !l.StartsWith("#") && l.Length > 0)
                .Select(l => string.Join("\t", l.Split('\t').Take(3))));
            var unexpected = unapplied.Select(l => l.Split('\t')).Where(f => !known.Contains(string.Join("\t", f.Skip(1).Take(3)))).ToList();
            Say($"descriptors: {File.ReadAllLines(Path.Combine(b2, "descriptors.tsv")).Count(l => !l.StartsWith("type\t") && !l.StartsWith("#"))} hooks/members, " +
                $"{unapplied.Count} not applied ({unapplied.Count - unexpected.Count} of them reviewed in known_unapplied.tsv)");
            if (unexpected.Count > 0 && !strict)
            {
                Say($"{unexpected.Count} descriptor(s) not applied in this round, generated without the derived inline-lift targets - not " +
                    "checked here; the round with the derived targets is validated strictly");
                return;
            }
            if (unexpected.Count > 0)
                throw new Failed($"{unexpected.Count} descriptor(s) not applied, e.g. line {unexpected[0][0]}: {string.Join(" ", unexpected[0].Skip(1).Take(3))} " +
                                 "(build/graft.log says why; build/unapplied.tsv)");
        }

        // ---------------------------------------------------------------------------------------------------------- the bundle

        static void Bundle(string project, string managed, string sa, string outDir, string dotween, string targets, string exclude, string gen, string work, string refpack)
        {
            string tools = Path.Combine(project, "tools", "editlayer"), b2 = Path.Combine(outDir, "build"), final = Path.Combine(b2, "final");
            File.Copy(Path.Combine(final, "UnityEngine.SwitchModule.dll"), Path.Combine(managed, "UnityEngine.SwitchModule.dll"), true);
            Directory.CreateDirectory(Path.Combine(sa, "patch"));
            File.Copy(Path.Combine(b2, "patch", "Assembly-CSharp.dll"), Path.Combine(sa, "patch", "Assembly-CSharp.dll"), true);
            File.Copy(Path.Combine(b2, "descriptors.tsv"), Path.Combine(sa, "descriptors.tsv"), true);
            foreach (var n in TweenAssemblies) File.Copy(Path.Combine(dotween, n), Path.Combine(sa, n), true);
            File.Copy(Path.Combine(tools, "dvt", "dvt_literals.txt"), Path.Combine(sa, "dvt_literals.txt"), true);
            foreach (var list in new[] { "game_literals.txt", "game_literals_sha256.txt" })     // indices + their texts' SHA-256 (another edition)
                File.Copy(Path.Combine(tools, "gametext", list), Path.Combine(sa, list), true);
            File.Copy(Path.Combine(tools, "runtime_initializers.tsv"), Path.Combine(sa, "runtime_initializers.tsv"), true);
            if (targets != null) File.Copy(targets, Path.Combine(sa, "inline_targets.keys"), true);
            File.Copy(exclude, Path.Combine(sa, "inline_exclude.tsv"), true);
            var gman = File.ReadAllText(Path.Combine(project, "setup", "data", "generator.json"));
            int at = gman.IndexOf("\"commit\"", StringComparison.Ordinal);
            string generator = at < 0 ? "" : gman.Substring(gman.IndexOf('"', gman.IndexOf(':', at)) + 1, 40);
            // the label names the patch assembly (shown by the player); the developers' private commits stay out of the repository
            // (with the free DOTween it says so: a game assembly or prepared game made by the other kind is never taken for this one's)
            string label = (FreeTweens ? "lustre-free-" : "lustre-") + Sha256(Path.Combine(sa, "patch", "Assembly-CSharp.dll")).Substring(0, 8);
            var manifest = new List<(string, string)> { ("label", label), ("generator", generator),
                ("sha256:runtime_initializers.tsv", Sha256(Path.Combine(sa, "runtime_initializers.tsv"))) };
            if (FreeTweens) manifest.Add(("dotween", EditLayer.Free));
            void Write(IEnumerable<(string, string)> extra) => File.WriteAllText(Path.Combine(sa, "manifest.tsv"),
                "# the edit layer bundle (Lustre.x86_64 --build-editlayer): key <tab> value\n" + string.Concat(manifest.Concat(extra).Select(kv => kv.Item1 + "\t" + kv.Item2 + "\n")));
            Write(new (string, string)[0]);

            // the check: the first start's own step on the developer's generated code; its result is what every player must make
            var check = Path.Combine(work, "check");
            if (Directory.Exists(check)) DeleteTree(check);
            var bundle = EditLayer.Load(sa);
            var r = EditLayer.Apply(bundle, gen, managed, check, Say);
            if (!r.Ok) throw new Failed("the first start's step on this build: " + r.Problem);
            var facades = new List<string>();
            // (the BCL facades a Unity player leaves out - System.Core, ...: from the SDK the reference pack belongs to,
            // <dotnet>/packs/Microsoft.NETCore.App.Ref/<v>/ref/<tfm> -> <dotnet>/shared/Microsoft.NETCore.App/<newest>)
            var dotnetRoot = Path.GetFullPath(Path.Combine(refpack, "..", "..", "..", "..", ".."));
            // newest by version number (10.0.2 after 9.0.12); a prerelease (10.0.0-rc.2) before its release; a folder whose name is
            // no version is not a runtime
            static (Version v, bool release)? RuntimeVersion(string d)
            {
                var name = Path.GetFileName(d);
                int dash = name.IndexOf('-');
                return Version.TryParse(dash < 0 ? name : name.Substring(0, dash), out var v) ? (v, dash < 0) : null;
            }
            var fw = Directory.GetDirectories(Path.Combine(dotnetRoot, "shared", "Microsoft.NETCore.App")).Where(d => RuntimeVersion(d) != null)
                .OrderBy(d => RuntimeVersion(d).Value.v).ThenBy(d => RuntimeVersion(d).Value.release).ThenBy(d => d, StringComparer.Ordinal)
                .LastOrDefault() ?? "";
            foreach (var line in File.ReadAllLines(Path.Combine(check, "editlayer.log")))
            {
                const string tag = "referenced, not in Managed: ";
                int i = line.IndexOf(tag, StringComparison.Ordinal);
                if (i < 0) continue;
                var n = line.Substring(i + tag.Length).Trim();
                var src = Path.Combine(fw, n + ".dll");
                if (File.Exists(src) && !File.Exists(Path.Combine(managed, n + ".dll"))) { File.Copy(src, Path.Combine(managed, n + ".dll")); facades.Add(n); }
            }
            var result = Path.Combine(check, "Assembly-CSharp.dll");
            Write(new[] { ("patch_failures", r.Failures.ToString()), ("sha256:Assembly-CSharp.dll", Sha256(result)), ("sha256:DebugLog.dll", Sha256(Path.Combine(check, "DebugLog.dll"))) });
            Say($"bundle {label} -> {sa}; game assembly sha256 {Sha256(result).Substring(0, 12)}, {r.Failures} refusals as built; facades added: {(facades.Count > 0 ? string.Join(", ", facades) : "none")}");
        }

        // ---------------------------------------------------------------------------------------------------------- helpers

        /// <summary>csc's own command line through Roslyn's parser (the same options, references and files as the csc of a build
        /// script): compile and emit (+ portable PDB); the errors, or none.</summary>
        // csc's -pathmap for everything compiled here: the assemblies name no folder of this machine (the PE's PDB path,
        // CallerFilePath, #line and the PDB's document names) - the work folder, the checkout and the home folder, most specific first
        static ImmutableArray<KeyValuePair<string, string>> s_pathMap = ImmutableArray<KeyValuePair<string, string>>.Empty;

        static void SetPathMap(string project, string work)
        {
            s_pathMap = new[] { (work, "/_work/"), (project, "/_/"), (Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "/_home/") }
                .Where(p => !string.IsNullOrEmpty(p.Item1))
                .Select(p => new KeyValuePair<string, string>(Path.TrimEndingDirectorySeparator(Path.GetFullPath(p.Item1)) + Path.DirectorySeparatorChar, p.Item2))
                .OrderByDescending(p => p.Key.Length).ToImmutableArray();
        }

        static string MapPath(string path)
        {
            foreach (var p in s_pathMap)
                if (path.StartsWith(p.Key, StringComparison.Ordinal)) return p.Value + path.Substring(p.Key.Length).Replace('\\', '/');
            return path;
        }

        static List<string> Csc(List<string> args, string baseDir)
        {
            var parsed = CSharpCommandLineParser.Default.Parse(args, baseDir, sdkDirectory: null);
            var errors = parsed.Errors.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
            if (errors.Count > 0) return errors;
            var trees = new List<SyntaxTree>();
            foreach (var f in parsed.SourceFiles)
            {
                using var s = File.OpenRead(f.Path);
                var text = SourceText.From(s, encoding: null, checksumAlgorithm: parsed.ChecksumAlgorithm, throwIfBinaryDetected: true);
                trees.Add(CSharpSyntaxTree.ParseText(text, parsed.ParseOptions, f.Path));
            }
            var refs = parsed.MetadataReferences.Select(r => (MetadataReference)MetadataReference.CreateFromFile(r.Reference, r.Properties)).ToList();
            var outName = parsed.OutputFileName ?? (Path.GetFileNameWithoutExtension(parsed.SourceFiles[0].Path) + ".dll");
            // as csc's CommonCompiler.CreateCompilation: the desktop identity comparer (the generated code names the IL2CPP profile's
            // System / System.Core 4.0.0.0 with the Silverlight key - unified with the reference pack's like csc does)
            var options = parsed.CompilationOptions.WithAssemblyIdentityComparer(DesktopAssemblyIdentityComparer.Default)
                .WithSourceReferenceResolver(new SourceFileResolver(ImmutableArray<string>.Empty, parsed.BaseDirectory, parsed.PathMap.AddRange(s_pathMap)));
            var comp = CSharpCompilation.Create(parsed.CompilationName ?? Path.GetFileNameWithoutExtension(outName), trees, refs, options);
            var outPath = Path.Combine(parsed.OutputDirectory, outName);
            var pdbPath = parsed.PdbPath ?? Path.ChangeExtension(outPath, ".pdb");
            var emit = parsed.EmitOptions;
            if (parsed.EmitPdb) emit = emit.WithPdbFilePath(MapPath(pdbPath));       // the file itself is written to pdbPath
            using var pe = new MemoryStream();
            using var pdb = parsed.EmitPdb ? new MemoryStream() : null;
            // (csc: a default Win32 version resource from the assembly attributes when no /win32res is given)
            using var win32 = comp.CreateDefaultWin32Resources(versionResource: true, noManifest: parsed.NoWin32Manifest, manifestContents: null, iconInIcoFormat: null);
            var res = comp.Emit(pe, pdb, win32Resources: win32, options: emit);
            errors = res.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.ToString()).ToList();
            if (errors.Count > 0) return errors;
            foreach (var (name, bytes) in new[] { (outName, pe.ToArray()), (Path.GetFileName(pdbPath), pdb?.ToArray()) })
            {
                var leak = bytes == null ? null : MachinePath(bytes);
                if (leak != null) return new List<string> { name + " names a folder of this machine (" + leak + "): the path map missed it" };
            }
            File.WriteAllBytes(outPath, pe.ToArray());
            if (pdb != null) File.WriteAllBytes(pdbPath, pdb.ToArray());
            return errors;
        }

        /// <summary>The first mapped folder (UTF-8 or UTF-16, either separator) still in an emitted file, or null: a source reached
        /// another way (a symlink, another drive-letter case) is not mapped, and this stops the build rather than ship the path.</summary>
        static string MachinePath(byte[] bytes)
        {
            foreach (var p in s_pathMap)
            {
                var folder = Path.TrimEndingDirectorySeparator(p.Key);
                foreach (var form in new[] { folder, folder.Replace('\\', '/') }.Distinct())
                    foreach (var enc in new System.Text.Encoding[] { System.Text.Encoding.UTF8, System.Text.Encoding.Unicode })
                        if (bytes.AsSpan().IndexOf(enc.GetBytes(form)) >= 0) return form;
            }
            return null;
        }

        static void CopyTree(string src, string dst, Func<string, bool> take)
        {
            Directory.CreateDirectory(dst);
            foreach (var d in Directory.GetDirectories(src, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(Path.Combine(dst, Path.GetRelativePath(src, d)));
            foreach (var f in Directory.GetFiles(src, "*", SearchOption.AllDirectories)) if (take(f)) File.Copy(f, Path.Combine(dst, Path.GetRelativePath(src, f)), true);
        }

        static void DeleteTree(string dir)
        {
            foreach (var f in Directory.GetFiles(dir, "*", SearchOption.AllDirectories)) File.SetAttributes(f, FileAttributes.Normal);   // (git's read-only objects)
            Directory.Delete(dir, true);
        }
    }
}
#endif
