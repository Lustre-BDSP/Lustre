// PC platform layer: prepare local battle presentation resources.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    internal static class TrinityPresentation
    {
        internal const string Common = "m_shinka_cmn_";
        internal static Action<string,string> CompileParticles, CompilePanels, CompileMove;
        // The shader converter writes one beside each bundle it compiles (<bundle>.coverage.txt):
        // "<pack>: converted/total", then each unconverted program.
        internal const string ShaderCoverage=".coverage.txt";

        internal static string ShaderPackName(string bundle)
        {
            string directory=Path.GetDirectoryName(Path.GetFullPath(bundle));
            return Path.GetFileName(Path.GetDirectoryName(directory))+"/"+Path.GetFileName(directory)+"/"+Path.GetFileName(bundle);
        }

        internal static void WriteShaderReport(string bundle,IEnumerable<string> lines)
        {
            string report=Path.ChangeExtension(bundle,ShaderCoverage);
            string staged=report+"."+Guid.NewGuid().ToString("N")+".tmp";
            try
            {
                File.WriteAllLines(staged,lines);
                File.Move(staged,report,true);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }

        // A bank can fail before a single program is counted. Retain a retry
        // marker even for old imports with no report, and invalidate any old
        // success claim before removing the only other way to find this pack.
        const string PendingCoverage=": shader conversion incomplete";
        internal static void BeginShaderBundle(string bundle)
        {
            WriteShaderReport(bundle,new[]{ShaderPackName(bundle)+PendingCoverage});
            File.Delete(bundle);
        }

        // Prepare's coverage lines, per pack, and the total over all of them.
        internal static IEnumerable<string> CoverageReport(string root)
        {
            int converted=0,total=0,packs=0,incomplete=0;
            foreach (string file in Directory.EnumerateFiles(root,"*"+ShaderCoverage,SearchOption.AllDirectories).OrderBy(f=>f,StringComparer.Ordinal))
            {
                string line=File.ReadLines(file).FirstOrDefault() ?? "";
                if (line.EndsWith(PendingCoverage,StringComparison.Ordinal))
                {
                    incomplete++;
                    yield return "Shader coverage "+line;
                    continue;
                }
                var m=System.Text.RegularExpressions.Regex.Match(line,@": (\d+)/(\d+) programs");
                if (!m.Success) throw new InvalidDataException("Malformed shader coverage "+file);
                converted+=int.Parse(m.Groups[1].Value,System.Globalization.CultureInfo.InvariantCulture);
                total+=int.Parse(m.Groups[2].Value,System.Globalization.CultureInfo.InvariantCulture);
                packs++;
                yield return "Shader coverage "+line;
            }
            yield return $"Shader coverage total: {converted}/{total} programs converted in {packs} packs"+
                (incomplete==0 ? "" : $", {incomplete} incomplete packs excluded");
        }

        internal static string SizeFile(int species,int form) => $"size-{species}-{form}.bin";

        internal static int ShortRingFrame(IEnumerable<TrinityTimeline.Cue> events)
        {
            var emit=events.Foremost(e=>e.Target==Common+"ring_short03" && e.Command=="Particle/Emit");
            if (!events.Any(e=>e.Track==emit.Track && e.Command=="GameObject/Attach" &&
                e.Name("Target")=="Ob_bangle" && e.Name("Node")=="obj_stone_eff" && e.Start<=emit.Start))
                throw new InvalidDataException("Missing short bracelet attachment");
            return emit.Start;
        }

        static string Scene(string prefix, int species, string variant = "") =>
            prefix + "pm" + species.ToString("D4", System.Globalization.CultureInfo.InvariantCulture) + variant;

        static string FormFile(string prefix, int species, int form) => $"{prefix}form_{species}_{form}.trtml";

        // Z-A names the Full and the Short scene of each form in megaevo_data (MegaRule.Demo/DemoShort). Several Megas
        // share one (m_shinka_grow, m_shinka_pm_oyabun_grow, m_shinka_pcshort, m_shinka_growshort ...), so the names
        // come from the table, never from the species number.
        internal static IEnumerable<(string file, string scene)> SceneFiles(MegaRule rule)
        {
            if (rule.Primal) yield break;
            foreach (var (prefix, name) in new[] { ("m_shinka_", rule.Demo), ("m_short_", rule.DemoShort) })
            {
                if (string.IsNullOrEmpty(name)) continue;
                if (name.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')))
                    throw new InvalidDataException("Invalid transformation scene name");
                yield return (FormFile(prefix, rule.Species, rule.To), $"ik_demo/ee/{name}/{name}.trtml");
            }
        }

        /// <summary>Each form's own scenes. A form whose scene is not there is shown with the common one (Timeline).</summary>
        internal static void PrepareScenes(TrinityArchive source, IEnumerable<MegaRule> rules, string directory, Action<string> say = null)
        {
            var common = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var rule in rules)
                foreach (var (file, path) in SceneFiles(rule))
                {
                    if (!source.Has(path))
                    {
                        common.Add($"{rule.Species}/{rule.To}");
                        continue;
                    }
                    byte[] bytes = source.Read(path);
                    _ = new TrinityTimeline(bytes);
                    File.WriteAllBytes(Path.Combine(directory, file), bytes);
                }
            if (common.Count > 0) say?.Invoke("No transformation scenes of their own in Legends Z-A (the common one is used): " + string.Join(", ", common));
        }

        // The character light bank holds the starting exponent and vertical
        // falloff. RimBlend changes the exponent as well as the opacity.
        // bloom.bin, filmic.bin and exposure.bin are Z-A's values for our own glow, tone curve and meter (Lustre fits T7-T9: the
        // passes and the metering are ours); ZaPostChain.Prepare below keeps Z-A's own programs for the mega.zapost option.
        internal static void PrepareLighting(TrinityArchive source,string directory)
        {
            var master=new TrinityTable(source.Read("light/master/master/master.trlgt"));
            var global=master.Children(1).Only(t=>t.Text(0)=="Global");
            var bloom=global.Children(3).Where(k=>k.Text(0) is "PfxBloomEnable" or "PfxBloomIntensity"
                or "PfxEyeAdaptationEnable" or "TMChangeSpeed" or "TMMinBrightness" or "TMMaxBrightness"
                or "PfxTonemapMode" or "PfxFilmicSlope" or "PfxFilmicToe" or "PfxFilmicShoulder"
                or "PfxFilmicBlackClip" or "PfxFilmicWhiteClip" or "PfxBloomThreshold" or "PfxBloomIntensityMax" or "BlurRadius")
                .ToDictionary(k=>k.Text(0),k=>(float)k.Floats(1,1)[0]);
            var profile=BloomProfile(bloom["PfxBloomEnable"],bloom["PfxBloomIntensity"],
                bloom["PfxBloomThreshold"],bloom["PfxBloomIntensityMax"],bloom["BlurRadius"]);
            using (var output=new BinaryWriter(File.Create(Path.Combine(directory,"bloom.bin"))))
                foreach (float field in profile) output.Write(field);

            // Pass only the active curve to the offline shader builder.
            using (var output=new BinaryWriter(File.Create(Path.Combine(directory,"filmic.bin"))))
                if (bloom["PfxTonemapMode"]==3)
                    foreach (string key in new[]{"Slope","Toe","Shoulder","BlackClip","WhiteClip"})
                        output.Write(bloom["PfxFilmic"+key]);

            var exposure=ExposureProfile(bloom["PfxEyeAdaptationEnable"],bloom["TMMinBrightness"],
                bloom["TMMaxBrightness"],bloom["TMChangeSpeed"]);
            using (var output=new BinaryWriter(File.Create(Path.Combine(directory,"exposure.bin"))))
                foreach (float field in exposure) output.Write(field);

            // The Z-A post chain option (Lustre extension): its programs, variations, constants and bokeh texture.
            ZaPostChain.Prepare(source,global,directory);

            var light=master.Children(1).Only(t=>t.Text(0)=="rim_6" && t.Text(1)=="Rim");
            var values=light.Children(3).ToDictionary(k=>k.Text(0),k=>(float)k.Floats(1,1)[0]);
            var fields=new[]{values["Power"],values["Decay"],values["RimOffset"]};
            if (fields.Any(x=>!float.IsFinite(x)) || fields[0]<=0 || fields[1]<=0)
                throw new InvalidDataException("Invalid character rim lighting");
            using var writer=new BinaryWriter(File.Create(Path.Combine(directory,"rim.bin")));
            foreach (float field in fields) writer.Write(field);
        }

        internal static float[] ExposureProfile(float enabled,float low,float high,float speed)
        {
            if (!float.IsFinite(enabled) || !float.IsFinite(low) || !float.IsFinite(high) ||
                !float.IsFinite(speed) || low<0 || high<low || speed<0 || speed>1)
                throw new InvalidDataException("Invalid exposure limits");
            return new[]{low,high,enabled>0 ? speed : 0,0f};
        }

        internal static float[] BloomProfile(float enabled,float intensity,float threshold,float limit,float radius)
        {
            if (!float.IsFinite(enabled) || !float.IsFinite(intensity) || !float.IsFinite(threshold) ||
                !float.IsFinite(limit) || !float.IsFinite(radius) || radius<0 || intensity<0 || threshold<0 || limit<0)
                throw new InvalidDataException("Invalid bloom profile");
            return new[]{enabled>0 ? intensity : 0,threshold,limit,radius};
        }

        /// <summary>A Z-A light's Rim group (Power, Decay, RimOffset) as the light pass's record (power, s1, s2): Z-A's
        /// uploader clamps Power to 0..100 and Decay to 0..1, and turns RimOffset,
        /// clamped to 0..1, into 1/(1-RimOffset) (10000 once 1-RimOffset is at most 1e-4). The pass (system/light
        /// variants 116+) draws rim = min(s2 (1-N.V), 1)^power x mix(1, N.y/2+1/2, s1): Decay is the underside fade and
        /// RimOffset widens the rim.</summary>
        internal static (float power,float decay,float scale) RimShape(float power,float decay,float offset)
        {
            float rest=1-Math.Clamp(offset,0,1);
            return (Math.Clamp(power,0,100),Math.Clamp(decay,0,1),rest<=1e-4f ? 10000 : 1/rest);
        }

        internal static (float power,float opacity) RimTransition(float initial,float power,float alpha,float progress)
        {
            progress=Math.Clamp(progress,0,1);
            return (initial+(power-initial)*progress,alpha*progress);
        }

        public static void Prepare(TrinityArchive source, IEnumerable<MegaRule> rules, string directory, Action<string> say = null)
        {
            Directory.CreateDirectory(directory);
            PrepareLighting(source,directory);
            TrinityTrainer.Prepare(source, directory);
            var names = new HashSet<string>(StringComparer.Ordinal);
            PrepareScenes(source, rules, directory, say);
            foreach (var prefix in new[] { "m_shinka_", "m_short_" })
                foreach (var suffix in new[] { "pc", "npc", "poke", "grow" }) names.Add(prefix + suffix);
            // The field-side finish of the Full scene and its two banks.
            names.Add(Finale.Name);
            foreach (string part in Finale.Banks)
            {
                string path = $"ik_effect/data/demo/em/{Finale.Name}/{part}.ptcl";
                if (!source.Has(path)) continue;
                byte[] data = source.Read(path);
                _ = new TrinityParticles(data);
                File.WriteAllBytes(Path.Combine(directory, part + ".ptcl"), data);
            }
            foreach (int species in new[] { 382, 383 })
            {
                string full=Scene("g_bousou_",species);
                string scene=$"ik_demo/ee/m_bousou_cmn/{full}.trtml";
                if (source.Has(scene))
                {
                    var data=source.Read(scene);
                    var sequence=new Sequence(new TrinityTimeline(data),false,1);
                    foreach (var effect in sequence.Effects)
                    {
                        string file=effect.key+".ptcl";
                        byte[] bank=source.Read("ik_effect/data/demo/em/g_bousou_cmn/"+file);
                        _=new TrinityParticles(bank);
                        File.WriteAllBytes(Path.Combine(directory,file),bank);
                    }
                    File.WriteAllBytes(Path.Combine(directory,full+".trtml"),data);
                }
                string name = Scene("gsk_short_", species);
                names.Add(name);
                foreach (string part in new[] { "shell01", "charge01", "impact01", "impact02" })
                {
                    string key = name + "_" + part + ".ptcl";
                    string path = "ik_effect/data/demo/em/gsk_cmn/" + key;
                    if (!source.Has(path)) continue;
                    var bytes = source.Read(path);
                    _ = new TrinityParticles(bytes);
                    File.WriteAllBytes(Path.Combine(directory, key), bytes);
                }
            }
            foreach (string name in names.OrderBy(n => n, StringComparer.Ordinal))
            {
                string path = $"ik_demo/ee/{name}/{name}.trtml";
                if (!source.Has(path)) continue;
                byte[] data = source.Read(path);
                _ = new TrinityTimeline(data);
                File.WriteAllBytes(Path.Combine(directory, name + ".trtml"), data);
            }
            foreach (string key in new[] { "charge_shell01", "charge_impact01", "mark01", "charge_ground01",
                "charge_short01", "charge_short02", "ring01", "ring02", "ring02p", "ring03", "ring_short03" })
            {
                string path = $"ik_effect/data/demo/em/m_shinka_cmn/{Common}{key}.ptcl";
                if (!source.Has(path)) continue;
                byte[] data = source.Read(path);
                _ = new TrinityParticles(data);
                File.WriteAllBytes(Path.Combine(directory, key + ".ptcl"), data);
            }
        }

        // Z-A stores neutral linear-light values on separate sky, GI and
        // directional tracks. An unchecked endpoint inherits the environment.
        // ResetDirectApplier is a timed release, even after the last color key.
        internal sealed class LightTrack
        {
            readonly (int start,int end,int ease,float? from,float? to)[] keys;
            readonly int release, restored;

            internal LightTrack(IEnumerable<TrinityTimeline.Cue> events,string group,string attribute)
            {
                var reset=events.FirstOrDefault(c=>c.Command=="Light/ResetDirectApplier");
                release=reset.Command==null ? int.MaxValue : reset.Start;
                restored=reset.End;
                keys=events.Where(c=>c.Command=="Light/SetDirectApplierVector4" &&
                    c.Name("Name")==group && c.Name("AttributeName")==attribute)
                    .OrderBy(c=>c.Start).Select(c=>(c.Start,c.End,c.OptionalEase,
                        c.Flag("ChangeBeginParameter") ? c.Vector("BeginParamater").x : (float?)null,
                        c.Flag("ChangeEndParameter") ? c.Vector("EndParamater").x : (float?)null)).ToArray();
            }

            internal LightTrack((int start,int end,int ease,float? from,float? to)[] keys,int release,int restored)
                => (this.keys,this.release,this.restored)=(keys,release,restored);

            /// <summary>No key holds or moves this value at that frame.</summary>
            internal bool Idle(float frame)=>frame>=release && frame>=restored || !keys.Any(k=>frame>=k.start);

            internal float Sample(float frame,float original)
            {
                if (frame>=release && frame>=restored) return original;
                for (int i=keys.Length-1;i>=0;--i)
                {
                    var k=keys[i];
                    if (frame<k.start) continue;
                    float from=k.from??original, to=k.to??original;
                    float value=from+(to-from)*TrinityTimeline.Ease(k.ease,k.start,k.end,frame);
                    if (frame>=release) return value+(original-value)*TrinityTimeline.Ease(0,release,restored,frame);
                    return value;
                }
                return original;
            }
        }

        internal sealed class StageLighting
        {
            internal readonly LightTrack Direct, Ambient, Fog, Sky;
            internal StageLighting(IEnumerable<TrinityTimeline.Cue> events)
            {
                // The four direct slots match. The battle arena has one sun.
                Direct=new LightTrack(events,"dir_0","Color");
                Ambient=new LightTrack(events,"GILightCommon","Color");
                Fog=new LightTrack(events,"Fog","DistanceFogColorFar");
                Sky=new LightTrack(events,"Sky","SkyZenithColor");
            }
        }

        // These tracks are stored in authoring order. A zero target is an
        // explicit ramp back to neutral, including when omitted by FlatBuffers.
        internal sealed class PostTrack
        {
            readonly (int start, int end, int ease, float value, bool mark)[] keys;
            // per key: the radial blur's screen attenuation (StartScreenAtten, EndScreenAtten; Z-A's defaults 0 and 1)
            readonly (float start, float end)[] atten;

            public PostTrack(IEnumerable<TrinityTimeline.Cue> events, string command)
            {
                var cues = events.Where(c => c.Command == command).OrderBy(c => c.Start).ToArray();
                keys = cues.Select(c => (c.Start, c.End, c.OptionalEase, c.Scalar("Intensity"),
                    command == "PostEffect/RadialBlurParam" && c.Flag("EnableTarget") &&
                    c.Name("Target") == Common + "mark01")).ToArray();
                atten = cues.Select(c => (c.OptionalScalar("StartScreenAtten") ?? 0f, c.OptionalScalar("EndScreenAtten") ?? 1f)).ToArray();
            }

            internal PostTrack(IEnumerable<(int start, int end, int ease, float value, bool mark)> values)
            {
                keys = values.OrderBy(k => k.start).ToArray();
                atten = keys.Select(_ => (0f, 1f)).ToArray();
            }

            public float Sample(float frame, out bool mark) => Sample(frame, out mark, out _);

            /// <summary>The value at `frame`, whether the key that set it centres on the mark, and that key's screen attenuation.</summary>
            public float Sample(float frame, out bool mark, out (float start, float end) screen)
            {
                float previous = 0;
                mark = false;
                screen = (0, 1);
                for (int i = 0; i < keys.Length; i++)
                {
                    var key = keys[i];
                    if (frame < key.start) break;
                    mark = key.mark;
                    screen = atten[i];
                    if (frame < key.end)
                        return previous + (key.value - previous) *
                            TrinityTimeline.Ease(key.ease, key.start, key.end, frame);
                    previous = key.value;
                }
                return previous;
            }

            /// <summary>Z-A's screen attenuation of a radial blur centred on a target (documented finding): the target's distance
            /// from the picture's centre, 2 max(|x - .5|, |y - .5|) in viewport units, keeps the full intensity up to `start`
            /// and fades it linearly to 0 at `end`.</summary>
            internal static float ScreenAtten(float intensity, float distance, float start, float end)
            {
                distance = Math.Min(distance, end);
                if (distance <= start) return intensity;
                return distance < end && end - start != 0 ? (end - distance) * intensity / (end - start) : 0;
            }
        }

        // The short cut hides its actor with a character command. The full
        // version uses two actors. Keep a single battler and switch its skin
        // between those events so the battle never loses its animation owner.
        internal sealed class Sequence
        {
            public readonly PostTrack Blur, Dispersion;
            public readonly int Hide, Reveal, Duration, Exchange, Start, ChargeStart, ChargeDetach;
            public readonly float BaseScale=1, RevealScale=1, StageHeight;
            public bool Boss => Start>0;
            public readonly TrinityTimeline.Cue[] AppealSpeed = Array.Empty<TrinityTimeline.Cue>();
            public readonly TrinityTimeline.Placement Actor;
            public readonly (int start, int end, int ease, float y)[] RevealMoves = Array.Empty<(int, int, int, float)>();
            public readonly TrinityTimeline.Cue[] Blends;
            public readonly TrinityTimeline.Cue EntryFade;
            public readonly float MarkHeight;
            public readonly Dictionary<string,(int frame,string actor,string node,float height,int detach)[]> Anchors=new();
            public readonly int FadeStart, FadeWhite, FadeReturn, FieldFrame, LightHold, LightEnd;
            public readonly List<TrinityTimeline.Shot> Shots = new();
            public readonly TrinityTimeline.Shot RevealMove;
            public readonly int SizeClass;
            public readonly Dictionary<string, TrinityTimeline.Placement> Placements = new();
            public readonly List<(string key, int start, int stop, float size, bool fade)> Effects = new();

            // The first visibility key at or after the hide, else the last appeal start.
            internal static int BriefReveal(int hide, IEnumerable<int> shown, IEnumerable<int> appeals)
            {
                var after = shown.Where(f => f >= hide).ToArray();
                return after.Length > 0 ? after.Min() : appeals.Max();
            }

            // Loop ends can kill the emitter before a later stop on the
            // same track. A fade closes births but lets live fragments finish.
            internal static (int stop, bool fade) EmissionWindow(int start, int end, bool fade,
                IEnumerable<(int frame, bool fade)> stops)
            {
                foreach (var stop in stops)
                    if (stop.frame > start && stop.frame < end)
                        (end, fade) = stop;
                return (end, fade);
            }

            public Sequence(TrinityTimeline data, bool brief, float diameter, int actorSize = -1,
                float originalSize=1, float evolvedSize=1)
            {
                var events = data.Events;
                EntryFade=events.FirstOrDefault(e=>e.Command=="Title/UI/FadeInCurrentTypeNoWait");
                Blur = new PostTrack(events, "PostEffect/RadialBlurParam");
                Dispersion = new PostTrack(events, "PostEffect/ChromaticAberationParam");
                Duration = data.Duration;
                bool boss=events.Any(e=>e.Command=="Particle/Emit" && e.Target.StartsWith("g_bousou_pm",StringComparison.Ordinal));
                Actor = new TrinityTimeline.Placement(events.Where(e => e.Target==(boss ? "DEF" : "ATK")
                    && e.Command=="GameObject/SetScale" && (!boss || e.Scalar("Scale")>0)).OrderBy(e=>e.Start));
                Blends = events.Where(e => (e.Target=="ATK" || e.Target=="DEF") &&
                    e.Command is "BlendColor/Rim" or "BlendColor/RimBlend" or "BlendColor/ObjectBlendColor")
                    .OrderBy(e=>e.Start).ToArray();
                if (boss || !brief)
                {
                    var fade = events.FirstOrDefault(c => c.Command == "Fade/SetFadeOut");
                    FadeStart = fade.Start;
                    FadeWhite = fade.End;
                    FadeReturn = events.FirstOrDefault(c => c.Command == "Fade/SetFadeIn").Start;
                }
                if (boss)
                {
                    StageHeight=events.Where(e=>e.Target=="ATK" && e.Start==0 && e.Command=="GameObject/SetTranslation")
                        .Select(e=>e.TranslationY).FirstOrDefault();
                    // The opening shot belongs to the dungeon ceiling. Enter
                    // on the first shot of the actual battler in a field battle.
                    var shots=events.Where(e=>e.Command=="gfa/CompositionCamera/CompositionCamera" &&
                        e.Name("Target") is "ATK" or "DEF" && e.Scalar("Length")>0).OrderBy(e=>e.Start);
                    foreach (var shot in shots) Shots.Add(new TrinityTimeline.Shot(shot));
                    Start=Shots.First().start;
                    FieldFrame=events.Foremost(e=>e.Command=="gfa/Camera/RemoveCameraStack").Start;
                    Hide=events.Foremost(e=>e.Target=="DEF" && e.Command=="Model/SetVisibility" && !e.Flag("Visibility")).Start;
                    Reveal=Exchange=events.Foremost(e=>e.Target=="ATK" && e.Command=="Title/Character/PlayVirtualAnimation").Start;
                    BaseScale=events.Foremost(e=>e.Target=="DEF" && e.Command.EndsWith("/PokeUniqueScale",StringComparison.Ordinal)).Scalar("Value");
                    if (Start<=0 || Start>=Hide || Hide>=Reveal || Reveal>=FieldFrame || FieldFrame>Duration ||
                        !(BaseScale>0 && BaseScale<10)) throw new InvalidDataException("Invalid Primal camera timeline");
                }
                else if (brief)
                {
                    Hide = events.Foremost(c => c.Target == "ATK" && c.Command == "Title/Character/EnableInvisible").Start;
                    // Z-A's per-form Short scenes (m_shinka_pcshort/growshort) show the new form with a visibility
                    // key after the invisible span; their only appeal animation opens the scene. The older m_short_*
                    // set restarts the appeal at the reveal instead.
                    Reveal = BriefReveal(Hide,
                        events.Where(c => c.Target == "ATK" && c.Command == "Model/SetVisibility" && c.Flag("Visibility")).Select(c => c.Start),
                        events.Where(c => c.Target == "ATK" && c.Command == "Title/Character/PlayVirtualAnimation").Select(c => c.Start));
                }
                else
                {
                    FieldFrame = events.FirstOrDefault(c => c.Command == "gfa/Camera/RemoveCameraStack").Start;
                    // Each actor has its own scale for the staged shot. The
                    // camera release also restores the field scale.
                    float ActorScale(string target,float defaultSize)
                    {
                        var values=events.Where(e=>e.Target==target && e.Start==0 &&
                            e.Command=="Title/Pokemon/PokeUniqueScale").Select(e=>e.Scalar("Value"));
                        float value=values.DefaultIfEmpty(defaultSize).Last();
                        if (!(value>0 && value<10)) throw new InvalidDataException("Invalid transformation scale");
                        return value;
                    }
                    // A timeline setting replaces the individual size for that actor.
                    BaseScale=ActorScale("ATK",originalSize);
                    RevealScale=ActorScale("DEF",evolvedSize);
                    // Unbound DEF moves translate the incoming form relative
                    // to its reveal pose. Bound placements use a different origin.
                    RevealMoves = events.Where(c => c.Target == "DEF" && c.Command == "GameObject/SetTranslation"
                        && string.IsNullOrEmpty(c.Name("Target"))).OrderBy(c => c.Start)
                        .Select(c => (c.Start, c.End, c.OptionalEase, c.TranslationY)).ToArray();
                    var light = events.Where(c => c.Target == "DEF" && c.Command == "BlendColor/ObjectBlendColor")
                        .OrderBy(c => c.Start).LastOrDefault();
                    LightHold = light.Start;
                    LightEnd = light.End;
                    Hide = events.Foremost(c => c.Target == "ATK" && c.Command == "Model/SetVisibility" && !c.Flag("Visibility")).Start;
                    Reveal = events.Foremost(c => c.Target == "DEF" && c.Command == "Model/SetVisibility" && c.Flag("Visibility")).Start;
                }
                if (Hide < 0 || Hide > Reveal || Reveal >= Duration || Duration > 900)
                    throw new InvalidDataException("Invalid transformation sequence");

                var primal = events.Where(c => c.Start>=Start && c.Target.StartsWith(boss ? "g_bousou_pm" : "gsk_short_pm", StringComparison.Ordinal)
                    && (c.Command == "Particle/Emit" || c.Command == "Particle/EmitLoop")).ToList();
                if (brief || boss)
                {
                    AppealSpeed = events.Where(c => c.Target=="ATK" && c.Command=="Title/Animation/SetMasterSpeedChara")
                        .OrderBy(c=>c.Start).ToArray();
                    if (!boss) Exchange = events.Foremost(c => c.Target=="ATK" && c.Command=="Title/Battle/ChangeForm").Start;
                    if (Exchange < Hide || Exchange > Reveal) throw new InvalidDataException("Invalid form change time");
                }
                void AddEffect(TrinityTimeline.Cue cue, string key, float scale)
                {
                    bool loop = cue.Command == "Particle/EmitLoop";
                    var stops = events.Where(e => e.Track == cue.Track && e.Command == "Particle/Stop" && TrinityTimeline.StopActs(e))
                        .Select(e => (e.Start, e.OptionalFlag("Fade")==true && e.OptionalFlag("Kill")!=true));
                    var window = EmissionWindow(cue.Start, loop ? cue.End : Duration,
                        loop && cue.Flag("Fade") && !cue.Flag("Kill"), stops);
                    Effects.Add((key, cue.Start, window.stop, scale, window.fade));
                }

                if (primal.Count != 0)
                {
                    foreach (var cue in primal)
                    {
                        if (cue.Target.Any(c => !char.IsLetterOrDigit(c) && c != '_')) throw new InvalidDataException();
                        Placements[cue.Target] = new TrinityTimeline.Placement(
                            events.Where(c => c.Track == cue.Track).OrderBy(c => c.Start));
                        AddEffect(cue, cue.Target, 1);
                    }
                    return;
                }

                // Parallel tracks hold complete sets for different sizes. Choose a
                // set by its shell diameter and keep the impact and mark paired.
                var groups = events.Where(c => (c.Command == "Particle/Emit" || c.Command == "Particle/EmitLoop")
                    && c.Target.StartsWith(Common, StringComparison.Ordinal))
                    .OrderBy(c => c.Track).GroupBy(c => c.Target).Select(g => g.ToArray()).ToArray();
                var shells = groups.Foremost(g => g[0].Target == Common + (brief ? "charge_short01" : "charge_shell01"));
                float Scale(TrinityTimeline.Cue cue) =>
                    events.Foremost(e => e.Track == cue.Track && e.Command == "GameObject/SetScale").Scalar("Scale");
                int variant = actorSize < 0 ? -1 : Array.FindIndex(shells,c => c.SizeClass == actorSize);
                // Older prepared folders and unconditional timelines have no size selector.
                if (variant < 0) variant = Enumerable.Range(0, shells.Length).OrderBy(i => Math.Abs(Scale(shells[i]) - diameter)).First();
                var cameras = events.Where(c => c.Command == "gfa/CompositionCamera/CompositionCamera")
                    .GroupBy(c => c.Track).OrderBy(g => g.Key).ToArray();
                if (!brief && cameras.Length > 0)
                {
                    int index = Array.FindIndex(cameras, g => g.First().SizeClass == (actorSize >= 0 ? actorSize : shells[variant].SizeClass));
                    if (index < 0) index = Math.Min(variant, cameras.Length - 1);
                    // Species-specific timelines sometimes provide only the
                    // largest size classes. The trainer track contains all four.
                    SizeClass = actorSize >= 0 ? actorSize : Math.Max(0, cameras[index].First().SizeClass);
                    foreach (var c in cameras[index].OrderBy(c => c.Start))
                        Shots.Add(new TrinityTimeline.Shot(c));
                    RevealMove=Shots.FirstOrDefault(s=>TrinityTimeline.OpensReveal(s.start,s.end,Reveal));
                }
                foreach (var group in groups)
                {
                    int match = actorSize < 0 ? -1 : Array.FindIndex(group,c => c.SizeClass == actorSize);
                    var cue = group[match >= 0 ? match : Math.Min(variant, group.Length - 1)];
                    string key = cue.Target.Substring(Common.Length);
                    if (key.Length == 0 || key.Any(c => !(c >= 'a' && c <= 'z' || c >= '0' && c <= '9' || c == '_')))
                        throw new InvalidDataException("Invalid effect name");
                    if (key is "charge_shell01" or "charge_impact01" or "charge_short02")
                        Anchors[key]=events.Where(e=>e.Track==cue.Track &&
                                e.Command is "GameObject/SetTranslation" or "GameObject/AttachTransform")
                            .OrderBy(e=>e.Start).Select(e=>(e.Start,e.Name("Target"),e.Name("Node"),
                                e.Command=="GameObject/SetTranslation" ? e.TranslationY : 0f,
                                e.Command=="GameObject/AttachTransform" ? e.End : e.Start)).ToArray();
                    if (key == "mark01")
                        MarkHeight = events.Foremost(c => c.Track == cue.Track && c.Command == "GameObject/SetTranslation").TranslationY;
                    if (key == "charge_short01")
                    {
                        var attach = events.Foremost(e => e.Track == cue.Track && e.Command == "GameObject/AttachTransform"
                            && e.Name("Target") == "ATK" && e.Name("Node") == "eff_center01");
                        ChargeStart = cue.Start;
                        ChargeDetach = attach.End;
                    }
                    float scale = Scale(cue) * data.ZaEmissionScale(cue,actorSize);
                    if (!(scale > 0 && scale < 100)) throw new InvalidDataException("Invalid effect scale");
                    AddEffect(cue, key, scale);
                }
            }
        }

        // m_shinka_fin, the field-side finish after the Full scene: the battler shrinks about eff_center01 into a
        // magenta blend, vanishes, and returns with the fin_impact burst under a fading magenta rim. Each bank has
        // one track per actor size class.
        internal sealed class Finale
        {
            public const string Name = "m_shinka_fin";
            public static readonly string[] Banks = { Name + "_loop", Name + "_impact" };
            public readonly int Duration, HideStart, HideEnd, RimReset = int.MaxValue;
            public readonly TrinityTimeline.Placement Actor;
            public readonly TrinityTimeline.Cue[] Blends;
            public readonly List<(string key, int start, int stop, float size, bool fade)> Effects = new();
            // The frames in which a bank follows the battler's eff_center01; it keeps the last sample otherwise.
            public readonly Dictionary<string, (int start, int end)[]> Attached = new();

            public Finale(TrinityTimeline data, int actorSize)
            {
                var events = data.Events;
                Duration = data.Duration;
                var hide = events.Foremost(c => c.Target == "ATK" && c.Command == "Title/Character/EnableInvisible");
                (HideStart, HideEnd) = (hide.Start, hide.End);
                Actor = new TrinityTimeline.Placement(events.Where(e => e.Target == "ATK" && e.Command == "GameObject/SetScale")
                    .OrderBy(e => e.Start));
                Blends = events.Where(e => e.Target == "ATK" &&
                    e.Command is "BlendColor/Rim" or "BlendColor/RimBlend" or "BlendColor/ObjectBlendColor")
                    .OrderBy(e => e.Start).ToArray();
                var reset = events.FirstOrDefault(e => e.Target == "ATK" && e.Command == "BlendColor/ResetRim");
                if (reset.Command != null) RimReset = reset.Start;
                if (Duration <= 0 || Duration > 900 || HideStart > HideEnd || HideEnd > Duration)
                    throw new InvalidDataException("Invalid finish timeline");
                foreach (var group in events.Where(c => c.Command is "Particle/Emit" or "Particle/EmitLoop" &&
                    Banks.Contains(c.Target)).GroupBy(c => c.Target))
                {
                    var cues = group.OrderBy(c => c.Track).ToArray();
                    int match = Array.FindIndex(cues, c => c.SizeClass == actorSize);
                    // Without a size class the medium track (or the only one) plays.
                    var cue = cues[match >= 0 ? match : Math.Min(1, cues.Length - 1)];
                    float scale = events.Foremost(e => e.Track == cue.Track && e.Command == "GameObject/SetScale").Scalar("Scale");
                    if (!(scale > 0 && scale < 100)) throw new InvalidDataException("Invalid effect scale");
                    bool loop = cue.Command == "Particle/EmitLoop";
                    var stops = events.Where(e => e.Track == cue.Track && e.Command == "Particle/Stop" && TrinityTimeline.StopActs(e))
                        .Select(e => (e.Start, e.OptionalFlag("Fade")==true && e.OptionalFlag("Kill")!=true));
                    var window = Sequence.EmissionWindow(cue.Start, loop ? cue.End : Duration,
                        loop && cue.Flag("Fade") && !cue.Flag("Kill"), stops);
                    Effects.Add((cue.Target, cue.Start, window.stop, scale, window.fade));
                    Attached[cue.Target] = events.Where(e => e.Track == cue.Track && e.Command == "GameObject/AttachTransform"
                        && e.Name("Target") == "ATK").OrderBy(e => e.Start).Select(e => (e.Start, Math.Max(e.End, e.Start + 1))).ToArray();
                }
            }

            public bool Hidden(float frame) => frame >= HideStart && frame < HideEnd;

            // A blend key keeps its end value until the next key of its kind; ResetRim clears the rim.
            public TrinityTimeline.Cue Active(bool rim, float frame)
            {
                if (rim && frame >= RimReset) return default;
                return Blends.LastOrDefault(k => k.Start <= frame && (k.Command == "BlendColor/ObjectBlendColor") != rim);
            }

            public bool Follows(string key, float frame) =>
                Attached.TryGetValue(key, out var spans) && spans.Any(s => frame >= s.start && frame < s.end);
        }

        public static TrinityTimeline Timeline(Func<string,string> resolve, int species, int form, bool brief)
        {
            if (species is 382 or 383)
            {
                string scene = brief ? null : resolve(Scene("g_bousou_",species)+".trtml");
                scene ??= resolve(Scene("gsk_short_", species) + ".trtml");
                return scene == null ? null : new TrinityTimeline(File.ReadAllBytes(scene));
            }
            string prefix = brief ? "m_short_" : "m_shinka_";
            string path = resolve(FormFile(prefix, species, form));
            // The Short scenes' PlayerType tracks are the trainer's (TR, the bangle and its ring; read by ShortRing), so
            // the Pokemon's Short sequence leaves them out. The Full scenes keep theirs: they carry the ATK visibility keys.
            Func<string,string,bool> pokemon = brief ? (field, value) => field != "PlayerType" : null;
            // Preserve caches prepared before per-form lookup was available.
            if (path == null && (form == 1 || form == 2))
                path = resolve(Scene(prefix, species, form == 1 ? "x" : "y") + ".trtml");
            path ??= resolve(Scene(prefix, species) + ".trtml") ?? resolve(prefix + "poke.trtml");
            return path == null ? null : new TrinityTimeline(File.ReadAllBytes(path), pokemon);
        }

        // The player's ring cut of the form's own Short scene (its Tr1Player tracks), or the shared m_short_pc scene
        // of imports made before the per-form scenes, or of scenes without a ring.
        public static TrinityTimeline ShortRing(Func<string,string> resolve, int species, int form)
        {
            Func<string,string,bool> player = (field, value) => field != "PlayerType" || value == "Tr1Player";
            if (resolve(FormFile("m_short_", species, form)) is string own)
            {
                var cut = new TrinityTimeline(File.ReadAllBytes(own), player);
                if (cut.Events.Any(e => e.Target == Common + "ring_short03" && e.Command == "Particle/Emit")) return cut;
            }
            return resolve("m_short_pc.trtml") is string shared ? new TrinityTimeline(File.ReadAllBytes(shared)) : null;
        }
    }
}
