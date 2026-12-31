// PC platform layer: retain Violet's typed jewel and crown resources during conversion.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    // Violet's move host binds hitparts to TAKARA_EFF outside the move's own
    // scene. The timeline, including every transform and Emit, stays in the move.
    internal static class TeraHit
    {
        internal const string Target="TAKARA_EFF", Audio="PLAY_EJ_TAKARA_ADD";
        const string Prefix="effect/battle_ej/ej_hitparts/ej_hitparts";
        static readonly string[] Types={"Normal","Fighting","Flying","Poison","Ground","Rock","Bug","Ghost","Steel",
            "Fire","Water","Grass","Electric","Psychic","Ice","Dragon","Dark","Fairy"};

        // Violet binds the shared component. For Stellar the move host
        // overrides PokeGemType with the attack type (83668..83815).
        internal static int Resolve(int teraType,int moveType)
        {
            int type=teraType==19 ? moveType : teraType;
            return (uint)type<Types.Length ? type : -1;
        }

        // Drum Beating and Psychic Tera Blast each place three hitparts
        // tracks at one tick. Each track has its own transform before Emit.
        internal static string Mount(int track)=>Target+"#"+track.ToString(CultureInfo.InvariantCulture);
        internal static bool IsMount(string name)=>name.StartsWith(Target+"#",StringComparison.Ordinal);
        internal static bool Matches(int type,string value) => (uint)type<Types.Length && Types[type]==value;
        internal static string Scene(int type)=>Prefix+TeraMedia.Suffix(type)+"_0.trsot";
        internal static string Bank(int type)=>Prefix+TeraMedia.Suffix(type)+".ptcl";

        internal static void Validate(int type,byte[] bytes)
        {
            int banks=0,sounds=0;
            void Visit(TrinityTable node,bool hit,int depth)
            {
                if (depth>64) throw new InvalidDataException("Invalid hitparts scene depth");
                string kind=node.Text(0);
                if (kind=="trinity_SceneObject") hit=new TrinityTable(node.Blob(1)).Text(0)=="hitparts";
                if (hit && kind=="trinity_ParticleComponent" && new TrinityTable(node.Blob(1)).Text(0)==Bank(type)) banks++;
                if (hit && kind=="pe_ParticleAudioComponent")
                {
                    var sound=new TrinityTable(node.Blob(1));
                    if (sound.Text(0)==Audio && sound.U8(2)==1) sounds++;
                }
                foreach (var child in node.Children(2)) Visit(child,hit,depth+1);
            }
            foreach (var root in new TrinityTable(bytes).Children(4)) Visit(root,false,0);
            if (banks!=1 || sounds!=1) throw new InvalidDataException("Invalid Tera hit binding "+type);
        }
    }

    // Crown geometry, textures and programs live together in particle banks.
    // Preserve each entire bank for the move shader translator. The shell is
    // a separate material pass over selected surfaces of the normal model.
    internal static class TeraMedia
    {
        const string Effects = "effect/battle_ej/";
        const string SystemResources = "system_resource/gfx2/";

        internal static string Suffix(int type) => type switch
        {
            >= 0 and <= 17 => type.ToString("D2", CultureInfo.InvariantCulture),
            19 => "99",
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        // The jewel uses Violet's AdjustScaleTarget, distinct from
        // the stage adjustment used by Z-A move effects.
        internal static float CrownScale(int category) => category switch
        {
            0 => .55f, 2 => 1.75f, 3 => 2f, _ => 1f
        };

        // Violet's scale of a move cue's Target: a battler gives its size class; any other object gives
        // the scale an AdjustScale or AdjustScaleTarget key stored on it, and 1 when it has none.
        internal static float ActorSizeScale(string target, int userSize, int targetSize, float? stored) => target switch
        {
            "ATK" => CrownScale(userSize),
            "DEF" or "DEF01" or "DEF02" or "DEF03" or "DEF04" or "DEF05" => CrownScale(targetSize),
            _ => stored ?? 1f
        };

        // Distance along the camera's backward axis needed to contain one
        // point in a symmetric perspective frustum, preserving the focal length.
        internal static float FramePull(float x,float y,float z,float slope,float aspect)
        {
            if (!(slope>0 && aspect>0)) return 0;
            float distance=MathF.Max(MathF.Abs(x)/aspect,MathF.Abs(y))/slope-z;
            return float.IsFinite(distance) ? MathF.Max(0,distance) : 0;
        }

        // Centre the vertical span of the projected bounds. The nearer corners need extra
        // distance even when their horizontal and vertical offsets are both small.
        internal static (float lift,float pull) FaintFit(float side,float above,float below,float slope,float clearance) =>
            ((above-below)*.5f, MathF.Max(clearance,MathF.Max(side,(above+below)*.5f)/slope));

        internal static string Jewel(int type)
        {
            string name = "jewel_m" + Suffix(type);
            return "effect/materials/" + name + "/" + name + ".trmtr";
        }

        internal static string Crown(int type, bool mask = false) => JewelBank("crown",type,mask);

        static string JewelBank(string part,int type,bool mask)
        {
            if (mask && type is not (5 or 9 or 10 or 11))
                throw new ArgumentOutOfRangeException(nameof(type));
            string key = Suffix(type) + (mask ? "_mask" : "");
            return Effects + "ej_" + key + "/ej_" + part + key + ".ptcl";
        }

        internal const string StarProgram=SystemResources+"shader/NX64/env_titan/system/post_effects_bloom_star.";
        internal const string StarLight="env/spl/spl_01/spl_01.trlgt";
        internal const string DefaultJewel=SystemResources+"material/env_titan/default_jewel.trmtr";
        internal const string BodyShader=SystemResources+"shader/NX64/env_titan/material/pokemon_effect.";

        // Violet supplies one material with the texture bindings, followed
        // by a typed override. Keep the HDR inputs in linear space.
        internal sealed class Shell
        {
            internal readonly Dictionary<string,string> Maps=new(StringComparer.Ordinal);
            internal readonly Dictionary<string,float> Scalars=new(StringComparer.Ordinal);
            internal readonly Dictionary<string,double[]> Vectors=new(StringComparer.Ordinal);
            readonly Dictionary<string,string> options=new(StringComparer.Ordinal);
            readonly TrinityTable shader;

            internal Shell(Func<string,byte[]> read,int type)
            {
                shader=new TrinityTable(read(BodyShader+"trsha"));
                if (shader.Text(0)!="PokemonEffect" || shader.Text(1)!="pokemon_effect.bnsh" ||
                    shader.Count(4)==0 || shader.Count(4)%2!=0)
                    throw new InvalidDataException("Invalid jewel shader definition");
                foreach (string resource in new[]{DefaultJewel,Jewel(type)})
                {
                    var set=new TrinityTable(read(resource));
                    if (set.Count(1)!=1) throw new InvalidDataException("Invalid jewel material count");
                    var material=set.Child(1,0);
                    foreach (var pass in material.Children(1))
                    {
                        string name=pass.Text(0);
                        if (name is not ("PokemonEffect" or "PokemonEffectClearCoat"))
                            throw new InvalidDataException("Unexpected jewel technique");
                        foreach (var option in pass.Children(1)) options[option.Text(0)]=option.Text(1);
                    }
                    foreach (var slot in material.Children(2))
                    {
                        string path=slot.Text(1);
                        const string prefix="../../texture/env_titan/";
                        if (!path.StartsWith(prefix,StringComparison.Ordinal) || !path.EndsWith(".bntx",StringComparison.Ordinal))
                            throw new InvalidDataException("Unknown jewel texture");
                        Maps[slot.Text(0)]=SystemResources+path.Substring(6);
                    }
                    foreach (var field in material.Children(4))
                        Scalars[field.Text(0)]=BitConverter.Int32BitsToSingle(field.Int(1));
                    foreach (var field in material.Children(7))
                        if (field.Has(1)) Vectors[field.Text(0)]=field.Floats(1,4);
                }
                if (!Vectors.ContainsKey("EmissionColor") || !Vectors.ContainsKey("EmissionFresnelColor") ||
                    !Scalars.ContainsKey("IndexOfRefraction") || !Scalars.ContainsKey("Thickness") ||
                    Scalars.Values.Any(x=>!float.IsFinite(x)) ||
                    Vectors.Values.SelectMany(v=>v).Any(x=>!double.IsFinite(x)))
                    throw new InvalidDataException("Invalid jewel lighting parameters");
            }

            // The two words select static material options and per-surface
            // options. An eye uses a distinct fragment program even if its
            // texture layout and typed material match the body.
            internal int Program(bool eye,bool secondUv=false)
            {
                int Word(int slot)
                {
                    int key=0;
                    foreach (var field in shader.Children(slot))
                    {
                        string name=field.Text(0);
                        int value=field.U8(2);
                        if (name=="IsEye") value=eye ? 1 : 0;
                        else if (name=="NumRequiredUV") value=secondUv ? 1 : 0;
                        else if (options.TryGetValue(name,out var selected))
                            value=field.Children(1).Select(c=>c.Text(0)).ToList().IndexOf(selected);
                        int shift=field.U8(5), mask=field.Int(6);
                        if (value<0 || shift>30 || mask==0 || ((value<<shift)&~mask)!=0)
                            throw new InvalidDataException("Invalid jewel shader option "+name);
                        key|=value<<shift;
                    }
                    return key;
                }
                ulong key=(uint)Word(2) | (ulong)(uint)Word(3)<<32;
                for (int i=0;i<shader.Count(4)/2;i++)
                    if (shader.Hash(4,i)==key) return i;
                throw new InvalidDataException("Missing jewel shader variation");
            }
        }

        // Terapagos' Stellar Form has its own scene, ej_99_trtl (Violet): the Stellar crown, prism and parts without the
        // core (no ej_core99 nor its ej_transform_end99_core), and its own faint (ej_transform_down99_trtl_fade).
        internal const int Terapagos = 1024;
        internal static bool TerapagosScene(int type, int species) => type == 19 && species == Terapagos;

        internal static bool MaskScene(int type,int species) => species==1017 && type is 5 or 9 or 10 or 11;

        internal static string CrownObject(int type,bool turtle)
        {
            string name="ej_"+Suffix(type)+(turtle ? "_trtl" : "");
            return Effects+name+"/"+name+"_0.trsot";
        }

        // Violet binds ATK_CROWN_LOC to the scene's coreNN.locator (Lua
        // listing 824635..824662). SetTranslation samples its position once.
        internal static double[] CrownLocator(int type,byte[] scene)
        {
            var cores=new TrinityTable(scene).Children(4).Where(n=>n.Text(0)=="trinity_SceneObject")
                .SelectMany(n=>n.Children(2)).Where(n=>n.Text(0)=="trinity_SceneObject" &&
                    new TrinityTable(n.Blob(1)).Text(0)=="core"+Suffix(type));
            foreach (var child in cores.SelectMany(n=>n.Children(2)).Where(n=>n.Text(0)=="trinity_SceneObject"))
            {
                var node=new TrinityTable(child.Blob(1));
                if (node.Text(0)=="locator") return LocatorTranslation(node);
            }
            throw new InvalidDataException("Missing Tera core locator");
        }

        internal static double[] LocatorTranslation(TrinityTable node)
        {
            var point=node.Table(1).Floats(2,3);
            if (point.Any(x=>!double.IsFinite(x))) throw new InvalidDataException("Invalid Tera core location");
            return point;
        }

        internal static string MaskObject(int type)
        {
            if (!MaskScene(type,1017)) throw new ArgumentOutOfRangeException(nameof(type));
            string name="ej_"+Suffix(type)+"_mask";
            return Effects+name+"/"+name+"_0.trsot";
        }

        // Violet's gem manager mounts the scene, then resolves
        // crownNN/maskNN. The model and the particle attached to its feeler have
        // separate local transforms. Neither is the battler's move size class.
        internal static (float scale,double[] rotation) MaskMount(int type,byte[] scene)
        {
            string id=Suffix(type);
            TrinityTable Node(TrinityTable parent,int field,string name) =>
                parent.Children(field).Only(n=>n.Text(0)=="trinity_SceneObject" &&
                    new TrinityTable(n.Blob(1)).Text(0)==name);
            var root=Node(new TrinityTable(scene),4,"ej_"+id+"_mask");
            var model=Node(root,2,"crown"+id);
            var particle=Node(model,2,"mask"+id);
            var socket=new TrinityTable(particle.Blob(1));
            var pose=socket.Table(1);
            var modelPose=new TrinityTable(model.Blob(1)).Table(1);
            var scale=modelPose.Floats(0,3,1);
            var angles=pose.Floats(1,3);
            if (socket.Text(4)!="root_feeler" || !(scale[0]>0 && scale[0]<=float.MaxValue) ||
                scale.Any(x=>x!=scale[0]) || modelPose.Floats(1,3).Any(x=>x!=0) ||
                modelPose.Floats(2,3).Any(x=>x!=0) || pose.Floats(0,3,1).Any(x=>x!=1) ||
                pose.Floats(2,3).Any(x=>x!=0) || angles.Any(x=>double.IsNaN(x)||double.IsInfinity(x)) ||
                !particle.Children(2).Any(c=>c.Text(0)=="trinity_ParticleComponent" &&
                    new TrinityTable(c.Blob(1)).Text(0)==Crown(type,true)))
                throw new InvalidDataException("Unexpected Ogerpon crown attachment");
            return ((float)scale[0],SceneSocketRotation(angles));
        }

        // Violet's scene reader composes Ry * Rx * Rz.
        // The scene socket counter-rotates root_feeler. The FRES _mask_add and
        // rigged gem meshes share landmarks in that frame. Applying the bone
        // Euler order to the socket turns the particle face across the rig.
        internal static double[] SceneSocketRotation(double[] xyz)
        {
            var q=System.Numerics.Quaternion.CreateFromYawPitchRoll((float)xyz[1],(float)xyz[0],(float)xyz[2]);
            return new double[]{q.X,q.Y,q.Z,q.W};
        }

        // The crown's appear particles (ej_transform_endNN), played as the gem exchange puts the crown on.
        internal static IEnumerable<string> Appear(int type, bool terapagos = false,bool mask=false)
        {
            string appear = "ej_transform_end" + Suffix(type);
            if (mask)
            {
                yield return Effects+appear+"_mask/"+appear+"_mask.ptcl";
                yield break;
            }
            foreach (string part in new[] { "core", "crown", "flower" })
                if (!(terapagos && part == "core"))
                    yield return Effects + appear + "/" + appear + "_" + part + ".ptcl";
        }

        // A Terastallized Pokemon's faint: the crown's vanish effect and the crystal debris falling off the body.
        // Violet's OutDead branch references this by logical path. It shares a pack with
        // the scene object, so listing only standalone timeline packs misses it.
        internal const string FaintTimeline=Effects+"ej_transform_down/ej_transform_down.trtml";

        internal const string MaskTimeline=Effects+"ej_transform_mask_down/ej_transform_mask_down.trtml";
        internal const string TurtleTimeline=Effects+"ej_transform_trtl_down/ej_transform_trtl_down.trtml";

        internal sealed class FaintTrack
        {
            internal readonly int Duration,Hide;
            internal readonly (int start,int stop,bool kill,bool fade) Crown,Debris;
            internal readonly (float x,float y,float z) DebrisScale;

            internal FaintTrack(TrinityTimeline track,int type)
            {
                Duration=track.Duration;
                TrinityTimeline.Cue Get(string target,string command) =>
                    track.Events.Only(c=>c.Target==target && c.Command==command);
                (int,int,bool,bool) Window(string target)
                {
                    var start=Get(target,"Particle/Emit");
                    var stop=Get(target,"Particle/Stop");
                    if (start.Start<0 || start.Start>=stop.Start || stop.Start>=Duration ||
                        !TrinityTimeline.StopActs(stop))
                        throw new InvalidDataException("Invalid Terastal faint window for "+target);
                    return (start.Start,stop.Start,stop.Flag("Kill"),stop.Flag("Fade"));
                }
                Crown=Window("ATK_CROWN_DOWN00");
                string body="debris_body"+Suffix(type);
                Debris=Window(body);
                string node=Get(body,"GameObject/SetTranslation").Name("Node");
                DebrisScale=Get(body,"GameObject/SetScale").Vector("Scale");
                var hide=Get("ATK","Title/Battle/GemVisible");
                Hide=hide.Start;
                if (hide.Flag("CrownVisible") || Hide<Crown.start || Hide>=Duration ||
                    node!="eff_center01" || Get(body,"Title/Battle/AdjustScaleTarget").Name("Target")!="ATK" ||
                    !Valid(DebrisScale.x) || !Valid(DebrisScale.y) || !Valid(DebrisScale.z))
                    throw new InvalidDataException("Unexpected Terastal faint placement");
                static bool Valid(float value) => float.IsFinite(value) && value>0;
            }
        }

        internal static string Vanish(int type, bool terapagos = false,bool mask=false)
        {
            string down = "ej_transform_down" + Suffix(type);
            if (mask) return Effects+down+"_mask/"+down+"_mask_fade.ptcl";
            return Effects + down + "/" + down + (terapagos ? "_trtl_fade.ptcl" : type == 19 ? "_fade.ptcl" : "_crown_fade.ptcl");
        }

        internal static string Debris(int type)
        {
            string down = "ej_transform_down" + Suffix(type);
            return Effects + down + "/" + down + "_debris_body.ptcl";
        }

        // Violet's per-form Tera placement table (GemSettingRootTable, read by the gem manager's Lua, TERASTAL_RESEARCH 1.2).
        internal const string GemTable="world/data/gem/gem/gem_array.bin";

        // Remap keys once, at conversion, before any national form is looked up. Violet's internal
        // species ordering diverges from the National Dex, including Ogerpon and Terapagos.
        internal static string NationalGemKey(string key,IReadOnlyDictionary<int,int> numbers)
        {
            if (key=="_defult") return key;
            if (key.Length<5 || key[4]!='_' ||
                !int.TryParse(key.Substring(0,4),NumberStyles.None,CultureInfo.InvariantCulture,out int source))
                throw new InvalidDataException("Unknown Violet gem placement key: "+key);
            // (a Pokemon this copy of the game does not have: a key that names none)
            if (!numbers.TryGetValue(source,out int national) || national is <1 or >9999) return (char)('A'+source/1000)+key.Substring(1);
            return national.ToString("D4",CultureInfo.InvariantCulture)+key.Substring(4);
        }

        // Only after exact matching fails on a native BDSP model. The ends of these
        // bind chains have matching axes. Venusaur's central stalk is the parent
        // of six petals and Victreebel's terminal feeler follows two segments.
        // The egg and tree joints coincide in both bind poses.
        internal static string NativeGemBone(int species,int form,string node) => (species,form,node) switch
        {
            (3,0,"center_feeler") => "FeelerA2",
            (71,0,"feeler_c") => "Feeler2",
            (102,0,"spine_a") => "WaistA2",
            (103,0,"head_a") => "Head",
            _ => TrinityMotion.Canon(node)
        };

        internal static int GemSlot(int type) => type switch
        {
            >=0 and <18 => type,
            19 => 18, // Lustre Stellar maps to Violet's 99, group 18
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };

        internal readonly struct GemMount
        {
            internal readonly string Node;
            internal readonly float[] Position,Rotation;
            internal readonly float Scale;
            internal GemMount(string node,double[] values,int slot=0)
            {
                int start=slot*7;
                if (string.IsNullOrEmpty(node) || start<0 || start>values.Length-7 ||
                    !(values[start+6]>0) || values.Skip(start).Take(7).Any(x=>!float.IsFinite((float)x)))
                    throw new InvalidDataException("Invalid Tera placement");
                Node=node;
                Position=new[]{(float)values[start],(float)values[start+1],(float)values[start+2]};
                Rotation=new[]{(float)values[start+3],(float)values[start+4],(float)values[start+5]};
                Scale=(float)values[start+6];
            }
        }

        internal static IReadOnlyDictionary<string,TrinityTable> IndexGems(byte[] table) =>
            new TrinityTable(table).Children(0).ToDictionary(r=>r.Text(0),StringComparer.Ordinal);

        internal static (GemMount model,GemMount effect) GemPlacement(byte[] table,int species,int sex,int form,int type) =>
            GemPlacement(IndexGems(table),species,sex,form,type);

        internal static (GemMount model,GemMount effect) GemPlacement(IReadOnlyDictionary<string,TrinityTable> rows,
            int species,int sex,int form,int type)
        {
            string Key(int s,int f)=>species.ToString("D4",CultureInfo.InvariantCulture)+"_"+s.ToString(CultureInfo.InvariantCulture)+"_"+
                f.ToString("D2",CultureInfo.InvariantCulture);
            int own=SourceForms.Source(species,form);
            // (the table files the female Pyroar as form 1)
            if (!(sex==1 && (rows.TryGetValue(Key(1,own),out var row) || own==0 && rows.TryGetValue(Key(1,1),out row))) && !rows.TryGetValue(Key(0,own),out row) && !rows.TryGetValue("_defult",out row))
                throw new InvalidDataException("Tera placement table has no default row");
            // The manager chooses the individual entry when any SRT component or locator
            // differs from the default. Equal entries yield the same mount either way.
            int slot=GemSlot(type);
            var model=row.Has(3) && row.Has(4)
                ? new GemMount(row.Table(4).Text(slot),row.Floats(3,19*7),slot)
                : new GemMount(row.Text(2),row.Floats(1,7));
            return (model,new GemMount(row.Text(6),row.Floats(5,7)));
        }

        internal static string Prism(int type,bool mask=false) => JewelBank("prism",type,mask);
        internal static string Parts(int type,bool mask=false) => JewelBank("parts",type,mask);
        internal static string Core(int type) => Effects+"ej_"+Suffix(type)+"/ej_core"+Suffix(type)+".ptcl";

        internal static IEnumerable<string> Resources()
        {
            yield return GemTable;
            for (int type=0;type<18;type++)
            {
                yield return TeraHit.Scene(type);
                yield return TeraHit.Bank(type);
            }
            yield return FaintTimeline;
            foreach (var part in TeraFaintLayers.Resources()) yield return part;
            foreach (var part in TeraFaintRecall.Resources()) yield return part;
            yield return MaskTimeline;
            yield return TurtleTimeline;
            yield return DefaultJewel;
            yield return StarLight;
            yield return StarProgram+"trsha";
            yield return StarProgram+"bnsh";
            yield return BodyShader + "trsha";
            yield return BodyShader + "bnsh";
            foreach (string layer in new[] { "fresnel_noise", "emissive_normal", "emissive_color",
                "clear_coat_normal", "base_normal" })
                yield return SystemResources + "texture/env_titan/default_" + layer + ".bntx";

            foreach (int type in Enumerable.Range(0, 18).Append(19))
            {
                string id = Suffix(type);
                string scene = Effects + "ej_" + id + "/ej_";
                yield return Jewel(type);
                yield return CrownObject(type,false);
                yield return Crown(type);
                foreach (string role in new[] { "core", "parts", "prism" })
                    yield return scene + role + id + ".ptcl";
                if (type != 19)
                    yield return "effect/battle_ee/ee326/ee326_cover_crown" + id + ".ptcl";
                foreach (string part in Appear(type))
                    yield return part;
                yield return Vanish(type);
                yield return Debris(type);

                // Ogerpon has per-mask banks. Terapagos defines distinct
                // on-field and offscreen scenes, with no matching named crown.
                if (type is 5 or 9 or 10 or 11)
                {
                    yield return MaskObject(type);
                    yield return Crown(type, true);
                    yield return Prism(type,true);
                    yield return Parts(type,true);
                    yield return Vanish(type,mask:true);
                    foreach (var appear in Appear(type,mask:true)) yield return appear;
                }
            }
            foreach (string scene in new[] { "ej_99_trtl", "ej_99_trtl_offscreen" })
                yield return Effects + scene + "/" + scene + "_0.trsot";
            yield return Vanish(19, true);
        }

        internal static bool ReceivesShell(string technique, int? enabled) =>
            enabled.HasValue ? enabled.Value == 1 :
            technique is "Standard" or "SSS" or "Fabric" or "TransparentInner" or "FresnelBlend"
                or "Iridescence" or "NonDirectional" or "Eye" or "SSSEffect";

        // Older body passes share the skinned colour, normal, tangent and UV
        // streams required by the Violet program. Do not send their separate
        // flame, glass, iris or clear-coat layers through the body pass.
        internal static bool BodyPass(string technique,int? enabled,string name)
        {
            if (technique=="Eye" || name.IndexOf("eye",StringComparison.OrdinalIgnoreCase)>=0) return false;
            if (enabled==null && technique is "PokeDefaultShader" or "IkCharacter") return true;
            return ReceivesShell(technique,enabled);
        }

        internal static bool ReceivesShell(TrinityTable material)
        {
            foreach (var flag in material.Children(9))
                if (flag.Text(0) == "EnableJewel") return ReceivesShell(null, flag.Int(1));
            return material.Has(1) && material.Count(1) != 0 &&
                ReceivesShell(material.Child(1, 0).Text(0), null);
        }

        internal static string FileName(string resource) =>
            TrinityArchive.Hash(resource).ToString("x16", CultureInfo.InvariantCulture) + Path.GetExtension(resource);

        /// <summary>The parts of the set that came with Scarlet/Violet's expansion: Ogerpon's masks, the Stellar type and Terapagos. Each is
        /// played for its own Pokemon or type only, so a copy without one keeps the rest (the game side looks for the files).</summary>
        internal enum Part { Common, Mask, Stellar, Turtle }
        internal static Part PartOf(string resource)
        {
            string name=Path.GetFileName(resource);
            return name.Contains("trtl",StringComparison.Ordinal) ? Part.Turtle : name.Contains("_mask",StringComparison.Ordinal) ? Part.Mask :
                resource==Jewel(19) || resource.StartsWith(Effects,StringComparison.Ordinal) && Path.GetFileNameWithoutExtension(name) is var stem &&
                    (stem.EndsWith("99",StringComparison.Ordinal) || stem.Contains("99_",StringComparison.Ordinal)) ? Part.Stellar : Part.Common;
        }

        /// <summary>Which of them an archive has whole; Terapagos' is of the Stellar type.</summary>
        internal static HashSet<Part> Owned(TrinityArchive archive)
        {
            var parts=Resources().GroupBy(PartOf).Where(g=>g.All(archive.Has)).Select(g=>g.Key).ToHashSet();
            if (!parts.Contains(Part.Stellar)) parts.Remove(Part.Turtle);
            return parts;
        }

        // Call in the importer's temporary stage. An incomplete archive must
        // not publish a partial typed set or substitute another type's crown.
        internal static int Write(TrinityArchive archive, string stage, Func<bool> cancelled)
        {
            var parts = Owned(archive);
            if (!parts.Contains(Part.Common)) return 0;
            string[] paths = Resources().Where(p=>parts.Contains(PartOf(p))).ToArray();
            int[] types = Enumerable.Range(0,18).Concat(parts.Contains(Part.Stellar) ? new[]{19} : Array.Empty<int>()).ToArray();
            int[] ogerpon = parts.Contains(Part.Mask) ? new[]{5,9,10,11} : Array.Empty<int>();
            string dir = Directory.CreateDirectory(Path.Combine(stage, "Tera"));
            foreach (string resource in paths)
            {
                if (cancelled?.Invoke() == true) throw new OperationCanceledException();
                byte[] bytes = archive.Read(resource);
                if (bytes.Length == 0) throw new InvalidDataException("Empty Tera component");
                if (resource==GemTable)
                {
                    var numbers=archive.NationalNumbers();
                    foreach (var row in new TrinityTable(bytes).Children(0))
                        row.ReplaceText(0,NationalGemKey(row.Text(0),numbers));
                }
                if (resource.EndsWith(".ptcl", StringComparison.Ordinal))
                {
                    var bank = new TrinityParticles(bytes);
                    int count = bank.Programs().Count();
                    if (count == 0 || bank.Emitters.SelectMany(e => e.Children.Prepend(e))
                        .Any(e => (uint)e.ShaderIndex >= (uint)count))
                        throw new InvalidDataException("Invalid Tera particle program");
                }
                File.WriteAllBytes(Path.Combine(dir, FileName(resource)), bytes);
            }
            byte[] Read(string resource)=>File.ReadAllBytes(Path.Combine(dir,FileName(resource)));
            for (int type=0;type<18;type++) TeraHit.Validate(type,Read(TeraHit.Scene(type)));
            foreach (string timeline in new[]{FaintTimeline,MaskTimeline,TurtleTimeline}.Where(t=>parts.Contains(PartOf(t))))
            {
                _=new TeraFaintActions(new TrinityTimeline(Read(timeline)));
                _=new TeraFaintRecall(Read,timeline);
                _=new TeraFaintLayers(Read,true,timeline);
                _=new TeraFaintLayers(Read,false,timeline);
            }
            // Four independent accessory graphs share two shader banks. Keep a
            // single copy of each dependency and publish only selected variants.
            var masks=new Dictionary<string,byte[]>(StringComparer.Ordinal);
            byte[] ReadMask(string path)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                if (!masks.TryGetValue(path,out var bytes))
                {
                    if (masks.Count>=192) throw new InvalidDataException("Too many mask dependencies");
                    masks[path]=bytes=archive.Read(path);
                    if (bytes.Length==0) throw new InvalidDataException("Empty mask resource");
                    if (!paths.Contains(path)) File.WriteAllBytes(Path.Combine(dir,FileName(path)),bytes);
                }
                return bytes;
            }
            var selected=ogerpon.SelectMany(type=>new TeraMask(type,ReadMask).Programs);
            foreach (var group in selected.GroupBy(p=>p.shader))
            {
                var ids=group.Select(p=>p.index).Distinct().OrderBy(i=>i).ToArray();
                using var output=new BinaryWriter(File.Create(Path.Combine(dir,Path.ChangeExtension(FileName(group.Key),"orb"))));
                output.Write(Path.GetFileNameWithoutExtension(group.Key));
                output.Write(ids.Length);
                foreach (int id in ids) output.Write(id);
            }
            paths=paths.Union(masks.Keys).ToArray();
            masks.Clear();
            var stars=new SvStarProfile(Read(StarLight));
            var starPrograms=Read(StarProgram+"bnsh");
            stars.Variants(Read(StarProgram+"trsha"),BitConverter.ToInt32(starPrograms,124));
            var faint=new TrinityTimeline(Read(FaintTimeline));
            foreach (int type in types) _=new FaintTrack(faint,type);
            var maskTrack=ogerpon.Length==0 ? null : new TrinityTimeline(Read(MaskTimeline));
            foreach (int type in ogerpon) _=new FaintTrack(maskTrack,type);
            if (parts.Contains(Part.Turtle)) _=new FaintTrack(new TrinityTimeline(Read(TurtleTimeline)),19);
            GemPlacement(Read(GemTable),0,0,0,0);
            var programs=Read(BodyShader+"bnsh");
            if (programs.Length<136 || BitConverter.ToUInt32(programs,0)!=0x48534e42 ||
                BitConverter.ToInt32(programs,28)!=programs.Length)
                throw new InvalidDataException("Invalid jewel shader archive");
            int variants=BitConverter.ToInt32(programs,124);
            if (variants<=0 || variants!=new TrinityTable(Read(BodyShader+"trsha")).Count(4)/2)
                throw new InvalidDataException("Jewel shader archive and definition disagree");
            var surfaces=new SortedSet<int>();
            foreach (int type in types)
            {
                var shell=new Shell(Read,type);
                if (shell.Maps.Values.Any(path=>!paths.Contains(path)))
                    throw new InvalidDataException("Missing jewel texture");
                for (int variant=0;variant<4;variant++)
                    if ((uint)shell.Program((variant&1)!=0,(variant&2)!=0)>=(uint)variants)
                        throw new InvalidDataException("Missing jewel program");
                // The eye fragment variant discards unconditionally (its whole program is
                // `discard`: checked for both UV layouts of all 19 typed materials). Only mesh
                // variants that can write colour need a second render pass.
                surfaces.Add(shell.Program(false));
                surfaces.Add(shell.Program(false,true));
            }
            using var map=new BinaryWriter(File.Create(Path.Combine(dir,Path.ChangeExtension(FileName(BodyShader+"bnsh"),"jewel"))));
            map.Write(surfaces.Count);
            foreach (int program in surfaces) map.Write(program);
            return paths.Length;
        }
    }
}
