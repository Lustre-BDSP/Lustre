// PC platform layer: finds shader bundles made by an older converter and builds them again. Our own code.
// Every move, Mega scene and weather bundle the converter writes gets a version stamp beside it (converter.stamp: the
// ConverterVersion it was made with, and a digest of the bundles that compile wrote, so the stamp holds only for them).
// Prepare recompiles affected bundles whose stamp is older (a bundle from before the stamp, or one the stamp was not written
// for, counts as 0) again from the sources its import left in the folder, with this player's shader writer. One constant
// covers every converter change, so an older import gets each later pass (actor rim, screen effects, the Z-A radial blur,
// the move refraction backdrop, ...) without a check per feature.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class MoveBundleUpgrade
    {
        // (the timeline commands the shader writer adds the actor rim pass for: the animated rim and the rim blend; moves 748,
        // 828, 850, 873 and 915 use only the first)
        internal static readonly string[] RimCommands={ "Title/BlendColor/Rim", "Title/BlendColor/RimBlend" };

        static bool Contains(byte[] data,byte[] text) => data.AsSpan().IndexOf(text)>=0;

        // (the timeline commands and light keys the shader writer adds the screen-effect passes for: SvScreenPost; the pass
        // names are the shader writer's SvRadialPass / SvAberrationPass)
        internal static readonly string[] ScreenPostCommands={ "Title/PostEffect/RadialBlurParam", "Title/PostEffect/ChromaticAberationParam",
            "PfxRadialBlurIntensity" };
        internal const string ScreenPostPass="svpost_radial";

        static bool Uses(string move,string[] names)
        {
            var commands=names.Select(Encoding.ASCII.GetBytes).ToArray();
            return Directory.EnumerateFiles(move,"*.trtml").Any(file=>{
                byte[] data=File.ReadAllBytes(file);
                return commands.Any(command=>Contains(data,command));
            });
        }

        internal static bool WantsRim(string move) => Uses(move,RimCommands);
        internal static bool WantsScreenPost(string move) => Uses(move,ScreenPostCommands);

        // (the Z-A scenes' timeline command the shader writer adds the radial blur pass to a scene pack for)
        internal static readonly string[] SceneBlurCommands={ "PostEffect/RadialBlurParam" };
        internal static bool WantsSceneBlur(string pack) => Uses(pack,SceneBlurCommands);

        // Bump when conversion output changes: any commit that changes what the shader writer or the bundle builder puts
        // into a move, Mega scene or weather bundle (a new pass, a program change, a binding or layout change) raises this
        // by one, and prepare then rebuilds affected bundles stamped older. 1: the first stamp (every bundle made before it is
        // rebuilt once). 2: a Mega scene pack whose Z-A post program list names Z-A's FXAA gets its zapost_fxaa pass.
        // 3: the Tera crystal programs decode their colour reads (base, emission map, refraction backdrop) before lighting.
        // 4: the Scarlet/Violet move and Tera bundles get Violet's bloom and display curve passes (svbloom0-3, SvBloom).
        // 5: the Mega scene packs get the decode / encode passes of their linear blending (bloom5, bloom6).
        // 6: mesh particle programs can also draw instanced (per-particle inputs from instance rows, pass tag LustreInstanced).
        // 7: a water program reading a texture unit its material does not bind reads zero (Splintered Stormshards' cut), and a
        //    gpuProgramID collision probes a further ID derived from the pass's own hash instead of failing the bundle.
        // 8: gpuProgramIDs are unique across the data folder's bundles (GpuProgramIds, gpu_program_ids.bin), not only within
        //    one process: every bundle is built again once against the registry.
        // 9: the character rim program blends premultiplied and composites Violet's light-pass rim for SV moves.
        // 10: PICA lighting LUT output scales (0x1d2) apply to the reflection tables of the Alola water programs.
        // 11: an Alola mote whose streak stage multiplies a zero MATC constant reads the second particle colour there too
        //     (WaterProgram.ReadsTint: the Guardian of Alola giant's dust).
        // 12: the Alola particle constant stages come from the emitter's stage mask (WaterProgram.ConstantStages): stage 0
        //     reads opaque white, the others the particle colour, as the game's draw writes them.
        // 13: Violet's six-level bloom and star pass consume accumulated linear light.
        // 14: bind the linear-target switch as the same scalar in converted particles and local passes.
        // 15: convert the two Ultra Sun trainer ring materials with the weather programs.
        // 16: Tera's field grade accepts linear HDR between the composite and display passes.
        // 17: the same field bundle supplies Violet's half-size radial blur and full-size resolve.
        // 18: Order Up compiles its own body and eye programs when present.
        // 19: Tera supplies the linear ObjectBlendColor pass for moves.
        // 20: Last Respects retains the signed, zero-alpha projector pair.
        // 21: Shield path 4 has its own display transfers around linear blending.
        // 22: Shield glare programs are available only with the imported preset bank.
        // 23 to 25: development builds of the steps below; their bundles are made again.
        // 26: Legends Arceus moves get their own linear blending, glow and highlight roll-off (HisuiLook); Violet's zero-alpha
        //     light layers draw in moves and Tera scenes instead of being erased by SrcAlpha; Shield's display transfers end
        //     at 1, as its 8 bit target does, and its moves key a rim light on a battler, its soft particles
        //     compare their own depth with the scene's in the depth buffer's range, and its negative colours reach the blend; a move's
        //     refraction layers redraw the picture at its own brightness.
        // 27: a particle mesh's UV input moves out of the normal channel, which dropped its last number (every pack with
        //     particle programs, the Mega scene's too); Violet's draw path decides how its layers blend.
        // 28: the Terastal crystal stands a hair nearer than the body it covers (the Tera folder alone).
        internal const int ConverterVersion=28;
        internal const string StampFile="converter.stamp";

        // A stamp names the converter version AND the bundles it was written for: "<version> <digest>", the digest being
        // BundleDigest of the folder's *.bundle files right after the compile. Only the compile writes it (CompileMove,
        // CompileParticles). A stamp without a digest (before this rule, or written by hand), or one whose digest no longer
        // matches the bundles beside it (a bundle copied in from other data, or left by an older compile), counts as 0, so
        // prepare compiles that folder again: a stamp can never mark a bundle current that this converter did not make.

        /// <summary>The converter version a folder's bundle was made with: 0 without a readable stamp, or when the stamp
        /// was not written for the bundles now in the folder.</summary>
        internal static int StampOf(string folder)
        {
            string path=Path.Combine(folder,StampFile);
            if (!File.Exists(path)) return 0;
            var parts=File.ReadAllText(path).Split((char[])null,StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length!=2 || !int.TryParse(parts[0],NumberStyles.None,CultureInfo.InvariantCulture,out int v)) return 0;
            string digest=BundleDigest(folder);
            return digest!=null && string.Equals(parts[1],digest,StringComparison.Ordinal) ? v : 0;
        }

        /// <summary>SHA-256 (first 16 hex digits) over the names and bytes of the folder's *.bundle files in name order;
        /// null without one.</summary>
        internal static string BundleDigest(string folder)
        {
            var files=Directory.Exists(folder) ? Directory.GetFiles(folder,"*.bundle").OrderBy(x=>x,StringComparer.Ordinal).ToArray()
                : Array.Empty<string>();
            if (files.Length==0) return null;
            using var sha=System.Security.Cryptography.SHA256.Create();
            var buffer=new byte[1<<20];
            foreach (string file in files)
            {
                byte[] name=Encoding.UTF8.GetBytes(Path.GetFileName(file)+"\0");
                sha.TransformBlock(name,0,name.Length,null,0);
                using var stream=File.OpenRead(file);
                for (int n;(n=stream.Read(buffer,0,buffer.Length))>0;) sha.TransformBlock(buffer,0,n,null,0);
            }
            sha.TransformFinalBlock(Array.Empty<byte>(),0,0);
            return Convert.ToHexString(sha.Hash).ToLowerInvariant()[..16];
        }

        // (internal for the environment checks; in the player only the compiles below call it.) A compile that left no
        // bundle (a failed one keeps only its coverage report) gets no stamp, so the next prepare tries it again.
        internal static void WriteStamp(string folder)
        {
            string path=Path.Combine(folder,StampFile), digest=BundleDigest(folder);
            if (digest==null) { File.Delete(path); return; }
            File.WriteAllText(Path.Combine(folder,StampFile),
                ConverterVersion.ToString(CultureInfo.InvariantCulture)+" "+digest+"\n");
        }

        /// <summary>The converter's move compile (TrinityPresentation.CompileMove), stamping the folder after it.</summary>
        internal static void CompileMove(string template,string folder)
        {
            TrinityPresentation.CompileMove(template,folder);
            WriteStamp(folder);
        }

        /// <summary>The converter's particle compile for a Mega scene pack or weather folder (TrinityPresentation.CompileParticles),
        /// stamping the folder after it.</summary>
        internal static void CompileParticles(string template,string folder)
        {
            TrinityPresentation.CompileParticles(template,folder);
            WriteStamp(folder);
        }

        internal enum Kind { Move, Particles }

        // A move whose model effects were compiled at import from a program bank the import did not keep (its *.effect bindings
        // without effect.bnsh) cannot be compiled again from its folder: a rebuild would drop those programs and the move would
        // not play (seen: 880 and 912 of an older import). It stays as it is; a re-import brings the passes.
        static bool Rebuildable(string move) =>
            File.Exists(Path.Combine(move,"effect.bnsh")) || !Directory.EnumerateFiles(move,"*.effect").Any();

        /// <summary>Every converted bundle folder of these mods (folders or data files) with its compile: the Scarlet/Violet moves
        /// (NatDex/Moves/&lt;id&gt;), the Galar, Hisui and Z-A move folders, the Tera folders, the Mega scene pack and the Mega
        /// weather folder. (The model panel and prism bundles are not covered.)</summary>
        // A failed compile deletes its bundle but leaves the coverage report naming the failures, so a folder with either one is
        // compiled again (its stamp stays old) once a newer converter is in.
        static bool Converted(string folder,string bundle) => File.Exists(Path.Combine(folder,bundle)) ||
            File.Exists(Path.Combine(folder,Path.ChangeExtension(bundle,TrinityPresentation.ShaderCoverage)));

        internal static IEnumerable<(string folder,Kind kind)> Bundles(IEnumerable<string> mods)
        {
            foreach (string mod in mods)
            {
                string natdex=Path.Combine(mod,"NatDex"), moves=Path.Combine(natdex,"Moves");
                if (Directory.Exists(moves))
                    foreach (string move in Directory.GetDirectories(moves).OrderBy(x=>x,StringComparer.Ordinal))
                    {
                        string name=Path.GetFileName(move);
                        bool sv=int.TryParse(name,NumberStyles.None,CultureInfo.InvariantCulture,out _);
                        if ((sv || name is "Galar" or "Hisui" or "ZA") && Converted(move,"particles.bundle"))
                            yield return (move,Kind.Move);
                    }
                foreach (string tera in new[]{"Tera","TeraScene"})
                    if (Converted(Path.Combine(natdex,tera),"particles.bundle")) yield return (Path.Combine(natdex,tera),Kind.Move);
                string pack=Path.Combine(mod,"Mega","Presentation"), weather=Path.Combine(mod,"Mega","Weather");
                if (Converted(pack,"particles.bundle")) yield return (pack,Kind.Particles);
                if (Converted(weather,"water.bundle")) yield return (weather,Kind.Particles);
            }
        }

        /// <summary>The bundle folders with changes since their converter stamp. A move folder that cannot be compiled again goes to
        /// kept instead.</summary>
        internal static List<(string folder,Kind kind)> Stale(IEnumerable<string> mods,List<string> kept=null)
        {
            var stale=new List<(string,Kind)>();
            foreach (var bundle in Bundles(mods))
            {
                int version=StampOf(bundle.folder);
                if (version>=ConverterVersion) continue;
                // 28 changes the crystal's programs, and only the Tera folder has them.
                if (version==27 && Path.GetFileName(bundle.folder)!="Tera") continue;
                if (bundle.kind==Kind.Move && !Rebuildable(bundle.folder)) kept?.Add(bundle.folder);
                else stale.Add(bundle);
            }
            return stale;
        }

        /// <summary>Builds each stale bundle again. Returns how many were rebuilt; a failed one is reported and left out, as a
        /// failed import leaves it (its stamp stays old, so the next prepare tries again).</summary>
        internal static int Rebuild(IEnumerable<string> mods,string template,Action<string,int,int> progress,Action<string> say,Func<bool> cancelled)
        {
            if (TrinityPresentation.CompileMove==null || TrinityPresentation.CompileParticles==null || !File.Exists(template)) return 0;
            var kept=new List<string>();
            var stale=Stale(mods,kept);
            if (kept.Count>0)
                say("moves "+string.Join(", ",kept.Select(Path.GetFileName))+" keep their shader bundles (made by an older converter, "+
                    "but their folder lacks the model effect programs a rebuild needs): re-import them for the newer passes");
            int built=0;
            var changed=new HashSet<string>();              // the data files among them
            try
            {
            for (int i=0;i<stale.Count;i++)
            {
                if (cancelled()) throw new OperationCanceledException();
                var (folder,kind)=stale[i];
                progress(folder,i,stale.Count);
                if (File.Split(folder,out string file,out _) && changed.Add(file)) File.MountForWriting(file);
                try
                {
                    if (kind==Kind.Move) CompileMove(template,folder);
                    else CompileParticles(template,folder);
                    built++;
                }
                catch (Exception ex) when (ex is InvalidDataException or ConvertException)
                {
                    say(folder+": "+ex.Message);
                }
            }
            }
            finally { foreach (string file in changed) { File.Mount(file).Commit(); File.Close(file); } }
            if (stale.Count>0) say($"rebuilt {built} of {stale.Count} shader bundles made by an older converter (version {ConverterVersion})");
            return built;
        }
    }
}
