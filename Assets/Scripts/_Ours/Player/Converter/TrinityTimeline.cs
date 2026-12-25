// PC platform layer: read local transformation tracks during preparation.
using System;
using System.Collections.Generic;
using System.IO;

namespace PcConvert
{
    internal sealed class TrinityTimeline
    {
        internal static bool MoveCondition(string field,string value,bool local,bool trainer,int attackerSize=-1,int defenderSize=-1,int move=0,int targetStance=-1,int gemType=-1,int doubleTargets=0) => field switch
        {
            "PokeAnimeState" => move==908 && value=="Poke1Ground" || value==(targetStance switch
            {
                0=>"Poke2Ground", 1=>"Poke2Water", 2=>"Poke2Sky", _=>null
            }),
            "PokeGem" => value==((uint)gemType<18 ? "AtkGem" : "AtkNotGem"),
            "PokeGemType" => TeraHit.Matches(gemType,value),
            "PokeSizeCategory" => MatchesSize(value,attackerSize,defenderSize),
            "Rule" => doubleTargets>0 ? value is "Double" or "NoSingle" : value is "Single" or "NoDouble",
            "BattleMode" => value=="CommandBattle",
            "Mode" => value is "NoRaid" or "NoNushi" or "NoDanBoss" || value==(trainer ? "Trainer" : "Wild"),
            "TargetMulti" => value==(move==913 ? "DEF02" : "DEF01") ||
                move==902 && doubleTargets==2 && value=="DEF02",
            // Violet tests the parity of the attacker's view slot. This
            // selects a track before any per-shot camera mirroring.
            "TargetPosition" => value==(local ? "AttackerForward" : "AttackerBack"),
            "Camera" => value=="BattleCamera",
            "PokeNushi" => value=="DefNoNushi",
            "DanBoss" => value is "DefNoDanCar" or "DefNoDanPoke" or "AtkNoDanCar" or "AtkNoDanPoke",
            // Violet's script tests the playback mode here.
            // The same Normal mode selects CommandBattle for either actor.
            // Attacker side still controls camera mirroring in PcMovePlayback.
            "SelfOther" => value=="Self",
            _ => false
        };

        // SetRotationtoTarget axis 1 keeps a turn horizontal, axis 0
        // follows elevation too. Violet adds the pitch
        // offset to the elevation, atan2(y,horizontal), so both raise the
        // object together. The source-to-Unity X reflection reverses yaw.
        internal static (float pitch,float yaw)? Aim(float x,float y,float z,int axis,float pitch,float yaw)
        {
            float horizontal=MathF.Sqrt(x*x+z*z);
            if (axis==1) y=0;
            if (horizontal==0 && y==0) return null;
            const float degrees=180f/MathF.PI;
            return (-pitch-MathF.Atan2(y,horizontal)*degrees,
                MathF.Atan2(x,z)*degrees-yaw);
        }

        // Shader numbers are local to a particle bank. Interleaving equal
        // indices from different banks draws background smoke over the charge.
        // Opaque programs draw in 3100..3999 and blended ones in 4000..4899, so a
        // move with more than a hundred programs never puts an opaque emitter
        // among the blended ones (each band keeps the banks' order up to 900).
        internal const int QueueBand=900;
        internal static int BankQueue(int offset,int shader,bool blend)
        {
            if (offset<0 || shader<0) throw new ArgumentOutOfRangeException(nameof(offset));
            return (blend ? 4000 : 3100)+(int)Math.Min((long)offset+shader,QueueBand-1);
        }

        // Shield sorts its emitter sets before drawing: the key is a priority
        // byte over a packed view depth, in descending order, so the farthest
        // set draws first. Returns each bank's queue offset for that order.
        // Equal depths keep creation order.
        internal static int[] DepthOffsets(float[] depth,int[] size)
        {
            if (depth.Length!=size.Length) throw new ArgumentException("Bank depth and size counts differ");
            var order=new int[depth.Length];
            for (int i=0;i<order.Length;i++) order[i]=i;
            Array.Sort(order,(a,b)=>depth[a]!=depth[b] ? depth[b].CompareTo(depth[a]) : a.CompareTo(b));
            var offsets=new int[depth.Length];
            int offset=0;
            foreach (int bank in order)
            {
                offsets[bank]=offset;
                offset=checked(offset+size[bank]);
            }
            return offsets;
        }

        internal static float ChargeLift(float height,float depth,float radius,float fov)
        {
            if (depth<=0 || radius<=0) return 0;
            return MathF.Max(0,height+radius-depth*MathF.Tan(fov*MathF.PI/360));
        }

        internal static (float x,float y,float z) LengthScale(float distance,float basis,bool x,bool y,bool z)
        {
            float ratio=distance/basis;
            if (!(basis>0) || !float.IsFinite(ratio) || distance<0)
                throw new InvalidDataException("Invalid move length scale");
            return (x ? ratio : 1,y ? ratio : 1,z ? ratio : 1);
        }

        // SetTranslation (as in Violet) scales the displacement,
        // never the anchor. Reflect source X before applying the actor rotation.
        internal static (float x,float y,float z) TranslationOffset(
            (float x,float y,float z) offset,bool adjust,float targetScale)
        {
            float factor=adjust ? targetScale : 1f;
            return (-offset.x*factor,offset.y*factor,offset.z*factor);
        }

        // Battle floors are planar. A downward cast starts at the authored
        // lateral offset and must actually reach the floor to move the mount.
        internal static bool ReachesFloor(float start,float distance,float floor)=>
            distance<0 && start>=floor && start+distance<=floor;

        // Violet's Model/SetAllOtherVisibility
        // excludes atkObj and every defObjArr member.
        // A self/field move can have a dummy foe for camera placement.
        internal static bool Bystander<T>(T actor,T user,T primary,T secondary,bool targetless) where T:class
        {
            var same=EqualityComparer<T>.Default;
            return actor!=null && !same.Equals(actor,user) && !same.Equals(actor,secondary) &&
                (targetless || !same.Equals(actor,primary));
        }

        // Particle/Stop does something only with Fade or Kill set (Violet's handler reads the two flags and
        // calls nothing else), so a bare Stop leaves the bank emitting.
        internal static bool StopActs(Cue stop)=>
            stop.Has("Fade") && stop.Flag("Fade") || stop.Has("Kill") && stop.Flag("Kill");

        // A hard teardown takes precedence when both requests are present.
        internal static (int end,bool kill,bool fade) ParticleStop(int frame,int duration,bool kill,bool fade)=>
            (kill || fade ? frame : duration,kill,fade && !kill);

        internal static bool MoveField(string command,string target)=>
            command=="Title/PostEffect/FieldColorParam" && target=="outdoor_env.lightapplier";

        static bool MatchesSize(string value,int attackerSize,int defenderSize)
        {
            int size=value.StartsWith("Atk",StringComparison.Ordinal) ? attackerSize :
                value.StartsWith("Def",StringComparison.Ordinal) ? defenderSize : -1;
            if ((uint)size>3) return false;
            bool inverse=value.AsSpan(3).StartsWith("NoSize",StringComparison.Ordinal);
            int expected=value.Substring(3) switch
            {
                "SizeS" or "NoSizeS"=>0, "SizeM" or "NoSizeM"=>1,
                "SizeL" or "NoSizeL"=>2, "SizeLL" or "NoSizeLL"=>3, _=>-1
            };
            return expected>=0 && (inverse ? size!=expected : size==expected);
        }

        // Native SEQ_DEF_NODE ids. Only fall back for joints with a
        // corresponding engine query. Left/right markers stay distinct.
        internal static int NativeJoint(string node)=>node switch
        {
            "eff_attack01"=>1, "eff_rangeattack01"=>2, "waist"=>3,
            "eff_overhead01"=>4, "eff_front01"=>5, "eff_headcenter01"=>6,
            "eff_eye01"=>7, "eff_mouth01"=>8, "eff_horn01"=>9,
            "eff_tail01"=>10, "eff_hand01"=>11, "eff_hand02"=>12,
            "eff_foot01"=>13, "eff_foot02"=>14, "eff_center01"=>15,
            // Our fit, not the source's: Violet's Tera scene lands the orb on the rig's "head" bone; a BDSP model without
            // a bone of that name (Metagross) uses its head-centre point. Only asked when no Transform has the name.
            "head"=>6,
            _=>-1
        };

        // A numbered SV locator BDSP's sequence points lack (eff_rangeattack02, eff_attack02, eff_eye02) falls back to its
        // family's first point; null for a first point, an unnumbered name, and the hand/foot pairs (left and right stay
        // distinct, as in NativeJoint).
        internal static string FamilyFirst(string node)
        {
            int n=node.Length;
            if (n<3 || !char.IsDigit(node[n-1]) || !char.IsDigit(node[n-2]) || node.EndsWith("01",StringComparison.Ordinal) ||
                node.StartsWith("eff_hand",StringComparison.Ordinal) || node.StartsWith("eff_foot",StringComparison.Ordinal)) return null;
            return node.Substring(0,n-2)+"01";
        }

        internal static readonly string[] NativeJointNames={"eff_attack01","eff_rangeattack01","waist","eff_overhead01","eff_front01",
            "eff_headcenter01","eff_eye01","eff_mouth01","eff_horn01","eff_tail01","eff_hand01","eff_hand02","eff_foot01","eff_foot02",
            "eff_center01"};

        // Our fit, not the source's: a locator name no rig carries (ew0906's eff_centor01; how Violet resolves it is not
        // known) as the one rig locator it misspells: same length, one letter different, a letter rather than a digit
        // (so eff_hand02 never becomes eff_hand01), and unique. PcMovePlayback.Anchor logs each use once.
        internal static string OneLetter(string node,IEnumerable<string> names)
        {
            string found=null;
            foreach (string name in names)
            {
                if (name.Length!=node.Length || string.Equals(name,node,StringComparison.OrdinalIgnoreCase)) continue;
                int at=-1,diff=0;
                for (int i=0;i<node.Length && diff<2;i++)
                    if (char.ToLowerInvariant(name[i])!=char.ToLowerInvariant(node[i])) { diff++; at=i; }
                if (diff!=1 || char.IsDigit(node[at]) || char.IsDigit(name[at])) continue;
                if (found!=null && !string.Equals(found,name,StringComparison.OrdinalIgnoreCase)) return null;
                found=name;
            }
            return found;
        }

        // An SV locator as BDSP's own effect locator (Dpr.Battle.View.JointName, the model's _locators): eff_<family><NN> is
        // Eff<Family><NN>, or Eff<Family><NN>_01 for the families BDSP numbers per attack motion (EffAttack02_01,
        // EffShoot02_01); SV's rangeattack is BDSP's shoot, as eff_rangeattack01 is BDSP's SHOOT point. Names compare
        // without case or underscores. Null when BDSP has no such locator.
        internal static string BdspJoint(string node,IEnumerable<string> joints)
        {
            if (!node.StartsWith("eff_",StringComparison.Ordinal)) return null;
            string key=node.Replace("rangeattack","shoot").Replace("_","").ToLowerInvariant();
            foreach (string joint in joints)
            {
                string name=joint.Replace("_","").ToLowerInvariant();
                if (name==key || name==key+"01") return joint;
            }
            return null;
        }

        // Timeline node names that name an actor rather than one of its points (ew0780/0790/0893 CameraShake on "DEF").
        internal static bool DefenderNode(string node) => node is "DEF" or "DEF01";
        internal static bool ActorNode(string node) => node=="ATK" || DefenderNode(node);

        // As Violet's SetTranslation. With no named
        // target, modes 1 and 2 offset the subject itself. Only 2 turns the
        // displacement into the subject's local axes. Zero is an absolute key.
        internal static string TranslationAnchor(string subject,string target,int mode) =>
            target=="" && mode is 1 or 2 && ActorNode(subject) ? subject : target;

        internal static bool AttachedOrigin(string target,string node,(float x,float y,float z) offset)=>
            target=="0" && node=="0" && offset==default;

        internal static bool RotationAttachment(int frame,string mount,string reference,
            int attachFrame,string attachedMount,string node)=>
            frame==attachFrame && mount==attachedMount && !string.IsNullOrEmpty(node) && reference==node;

        // Ratios outside the frame are valid during authored pans.
        internal static bool ValidComposition(float x,float y,float length)=>
            float.IsFinite(x) && float.IsFinite(y) && float.IsFinite(length) && length>0;

        // In Violet's scripts zero selects the
        // waitCamera controller's vertical lens. All enabled configurations
        // in waitCamera_array use 40 degrees, independently of the host view.
        internal static float CompositionLens(float authored) => authored==0 ? 40f : authored;

        // Violet gives the camera
        // half the timeline duration, truncated. Its 30 Hz update increments
        // before sampling. The Lua camera ease table starts at sine-in (0)
        // with linear at 30, unlike the particle timeline's linear slot 0.
        internal static float CompositionWeight(int mode,int start,int end,int frame)
        {
            if (frame<start) return 0;
            int steps=(end-start)/2,step=(frame-start)/2+1;
            if (steps<=1 || step>=steps) return 1;
            float t=(float)step/steps;
            // The script uses a single half-wave here, not two sine-in curves.
            if (mode==2) return (1-MathF.Cos(MathF.PI*t))*.5f;
            if (mode is >=0 and <=20) return NatDexMoveMedia.ScriptEase(mode+1,t);
            float Back(float x,float amount)=>x*x*((amount+1)*x-amount);
            return mode switch
            {
                21=>Back(t,1.70158f),
                22=>1-Back(1-t,1.70158f),
                23=>t<.5f ? Back(2*t,2.5949095f)*.5f : 1-Back(2-2*t,2.5949095f)*.5f,
                _=>t
            };
        }

        // Violet shifts both eye and aim. The ratios are
        // fractions of the angle, not linear coordinates on the image plane.
        // Violet uses the source's 960:540 half-frame extents.
        // Return the focus relative to the optical axis per unit of depth.
        static (float halfX,float halfY) CompositionAngles(float lens)
        {
            float halfY=lens*MathF.PI/360;
            return (MathF.Atan2(960,540/MathF.Tan(halfY)),halfY);
        }

        internal static (float x,float y) CompositionSlope(float ratioX,float ratioY,float lens)
        {
            var (halfX,halfY)=CompositionAngles(lens);
            return (MathF.Tan((2*ratioX-1)*halfX),MathF.Tan((1-2*ratioY)*halfY));
        }

        // Violet extracts the target's rotation from its world
        // matrix before applying the local camera angles. The battler's
        // partner or selected foe does not supply this orientation.
        internal static System.Numerics.Vector3 CompositionActorOffset(
            System.Numerics.Quaternion basis,float pitch,float yaw)
        {
            const float rad=MathF.PI/180;
            var local=System.Numerics.Quaternion.CreateFromYawPitchRoll(yaw*rad,pitch*rad,0);
            return System.Numerics.Vector3.Transform(System.Numerics.Vector3.UnitZ,basis*local);
        }

        // AutoRotate reads the composition subject's own basis (as in Violet).
        // An authored horizontal marker can face either way regardless of whose
        // position it samples. Use the formation only for a missing/vertical basis.
        internal static (float x,float z) CompositionAxis(string subject,float x,float z,
            (float x,float z)? marker)
        {
            if (marker is {} axis)
            {
                float length=MathF.Sqrt(axis.x*axis.x+axis.z*axis.z);
                if (length>0 && float.IsFinite(length)) return (axis.x/length,axis.z/length);
            }
            return subject=="ATK" ? (-x,-z) : (x,z);
        }

        // CompositionCamera: with CanFlip, Violet's script decides the mirror (RatioX 1-x,
        // RotateY negated): the target battler's position is even (the player's side) unless FlipReverce.
        internal static bool CompositionFlip(bool canFlip,bool flipReverse,bool targetOnPlayerSide) =>
            canFlip && targetOnPlayerSide!=flipReverse;

        /// <summary>
        /// Distance from the camera to its subject at which a second point also falls inside a
        /// rectangle on the screen. The point is relative to the subject in camera axes (right, up,
        /// away); screen positions run from 0 to 1, from the left and from the top.
        /// </summary>
        internal static float CompositionLength(float x, float y, float z, float lens, float ratioX, float ratioY,
            float left, float right, float top, float bottom, float minimum, float maximum)
        {
            // Written as "all of these hold" so that NaN is refused as well.
            bool valid = left <= right && top <= bottom
                && minimum > 0 && minimum <= maximum && maximum < float.PositiveInfinity
                && lens > 0 && lens < 180;
            if (!valid) throw new System.IO.InvalidDataException("Invalid target composition bounds");

            var (halfX, halfY) = CompositionAngles(lens);
            float forWidth = CompositionReach(x, z, halfX, ratioX, left, right);
            // Screen positions grow downwards, the camera's y axis upwards.
            float forHeight = CompositionReach(-y, z, halfY, ratioY, top, bottom);
            return System.Math.Clamp(System.MathF.Max(forWidth, forHeight), minimum, maximum);
        }

        // The distance one screen direction asks for.
        static float CompositionReach(float shift, float depth, float halfAngle, float origin, float near, float far)
        {
            const float Negligible = 0.001f;

            // Width of the picture, at the subject's depth, that puts the point on an edge.
            // Only edges on the point's side of the subject can be reached.
            float toNear = shift / (near - origin);
            float toFar = shift / (far - origin);
            bool moves = System.MathF.Abs(shift) > Negligible;
            bool nearCounts = moves && near != origin && toNear > 0;
            bool farCounts = moves && far != origin && toFar > 0;

            // The nearest distance that satisfies one of them is enough. A point right on the
            // subject still gets a usable distance, from a picture one unit wide.
            float width = 1;
            float edge = far;
            if (farCounts && !(nearCounts && toNear < toFar)) width = toFar;
            else if (nearCounts)
            {
                width = toNear;
                edge = near;
            }

            float flat = width / (2 * System.MathF.Tan(halfAngle));
            if (System.MathF.Abs(depth) < Negligible) return flat;

            // The point is not at the subject's depth: nearer it needs more distance, farther
            // away less, and the more so the closer its edge is to the border of the picture.
            float weight = 1.5f * System.MathF.Abs(edge - 0.5f);
            float share = depth < 0 ? -depth / flat : -depth / (flat + depth);
            return System.MathF.Abs(flat * (1 + weight * share));
        }

        internal static float AnimationRate(int frame,int start,int end,float speed)=>
            frame>=start && frame<end ? speed : 1;

        internal TrinityTimeline(int frames,bool hisui=false)
        {
            if (frames<1 || frames>3600) throw new InvalidDataException("Invalid move duration");
            Duration=frames;
            if (hisui) TicksPerSecond=30;
        }

        // A target-only scene starts on the field scene's exclusive end.
        // Keep its local track indices for bindings (notably TAKARA_EFF).
        // Only cue times move. The first scene's emitters must still stop
        // when its camera resets, including finite particles and fades.
        readonly int impactStart;
        internal TrinityTimeline(TrinityTimeline field,TrinityTimeline impact)
            : this(checked(field.Duration+impact.Duration))
        {
            if (field.TicksPerSecond!=60 || impact.TicksPerSecond!=60 || field.impactStart!=0 || impact.impactStart!=0)
                throw new InvalidDataException("Invalid Violet impact timeline");
            impactStart=field.Duration;
            Events.AddRange(field.Events);
            foreach (var cue in impact.Events) Events.Add(cue.Delayed(impactStart));
        }

        internal int SceneEnd(int start)=>impactStart>0 && start<impactStart ? impactStart : Duration;

        // Hisui battle lanes use 30 ticks per second. Other move banks use 60.
        internal readonly int TicksPerSecond=60;
        // Particle banks count 60 ticks per second in every game. Arceus's Springtide Storm shows it: its tornado lane lasts
        // 93 script ticks and holds the closing blast 110 particle ticks after its start.
        internal int ParticleRate => 60/TicksPerSecond;
        internal int ParticleTick(float seconds)=>(int)(seconds*60);
        // A camera reset may precede the end of a ranged recovery.
        // Preserve the final pose without extending effect emission windows.
        internal int WithRecovery(int release,double seconds)=>
            Math.Max(Duration,checked(release+(int)Math.Ceiling(seconds*TicksPerSecond)));

        // Posting an event and finishing its timeline can happen in the same
        // host frame. Let the audio thread start the voice before retiring it.
        internal static bool KeepPostedVoice(int posted,int frame,bool playing,bool paused) =>
            posted==frame || playing || paused;

        internal int Tick(float seconds)=>(int)(seconds*TicksPerSecond);
        public readonly int Duration;
        public readonly List<Cue> Events = new();

        // PokeSizeCategory is an enum with medium as the omitted default.
        internal static int ActorSize(byte[] config)
        {
            var table = new TrinityTable(config);
            int size = table.Has(0) ? table.U8(0) : 1;
            return size <= 3 ? size : throw new InvalidDataException("Invalid actor size category");
        }

        // Lustre has no individual Z-A size roll. Use the centre of each
        // form's authored range for the staged shot. Missing bounds mean 1.
        internal static float StageSize(byte[] config)
        {
            var table=new TrinityTable(config);
            float Bound(int i)=>table.Has(i) ? BitConverter.Int32BitsToSingle(table.Int(i)) : 1;
            float low=Bound(1), high=Bound(2);
            if (!(low>0 && low<=high && high<10)) throw new InvalidDataException("Invalid actor scale range");
            return (low+high)*.5f;
        }

        // The Z-A target adjustment advances in fifths relative to medium,
        // with a two-step transition from medium to large. Unbound is neutral.
        internal static float TargetScale(int category)
        {
            if ((uint)category > 3) return 1;
            int steps = category < 2 ? category - 1 : category;
            return 1 + steps / 5f;
        }

        // Z-A writes to the emitting track, not the whole scene.
        // In Nihil Light only the readiness ring requests the actor's scale.
        internal float ZaEmissionScale(Cue emit,int actorSize)
        {
            foreach (var key in Events)
                if (key.Command=="gfa/AdjustScale/AdjustScaleTarget" &&
                    AdjustsEmitter(key.Track,key.Start,emit.Track,emit.Start,key.Name("Target")))
                    return TargetScale(actorSize>=0 ? actorSize : emit.SizeClass);
            return 1;
        }

        internal static bool AdjustsEmitter(int track,int start,int emitterTrack,int frame,string target) =>
            track==emitterTrack && start<=frame && target=="ATK";

        // Violet's battle camera shake: the amplitude of a Title/Battle/CameraShake cue at progress t.
        // d2 is the squared distance from the camera's look point to the shaken node and is compared with all three
        // ranges as they are (no square root in the source): beyond ShakeDistance nothing, from StartAttenRange to
        // EndAttenRange a linear fall-off, and the whole cue is weighted by sin(pi*t).
        internal static float ShakeAmplitude(float value,float d2,float distance,float startAtten,float endAtten,float t) =>
            ShakeAmplitude(value,0,d2,distance,startAtten,endAtten,t);

        // CameraShakeFade (as in Violet) stores EndValue - StartValue as the per-cue slope the shake task
        // adds (slope * t + value); CameraShake stores a zero slope.
        internal static float ShakeAmplitude(float value,float slope,float d2,float distance,float startAtten,float endAtten,float t)
        {
            if (d2>distance || t<0 || t>1) return 0;
            value+=slope*t;
            if (d2>=startAtten)
            {
                if (d2>=endAtten) return 0;
                if (endAtten-startAtten!=0) value*=(endAtten-d2)/(endAtten-startAtten);
            }
            return value*MathF.Sin(MathF.PI*t);
        }

        // Premultiplied source for One, OneMinusSrcAlpha. ObjectBlendColor
        // can exceed one (Electro Shot), so only coverage is saturated.
        internal static (float r,float g,float b,float a) ObjectBlendLinear(float r,float g,float b,float alpha)
        {
            float a=Math.Clamp(alpha,0,1);
            return (r*a,g*a,b*a,a);
        }

        // Legacy display-space fallback. Title/BlendColor/ObjectBlendColor (Violet eases Begin/End Color and Alpha and writes them
        // to every material's ObjectBlendColor) is the last step of Violet's Pokemon material programs: the sss and standard
        // fragment stages end in out.rgb = mix(shaded, blend.rgb, blend.a), in linear space, after fog. Lustre renders in
        // gamma space and draws the tint as an alpha-blended shell over the model, which gives S + dst * (1 - A) on sRGB
        // values. A and S are fitted so the result equals the linear mix exactly over a black and a white destination: for
        // a black tint (the darkening cues) that is exact for every destination. Returns the shell's colour and alpha.
        internal static (float r,float g,float b,float a) ObjectBlendOverlay(float r,float g,float b,float alpha)
        {
            float a=Math.Clamp(alpha,0,1);
            if (!(a>0)) return (0,0,0,0);
            static float Encode(float c)
            {
                c=Math.Clamp(c,0,1);
                return c<=.0031308f ? 12.92f*c : 1.055f*MathF.Pow(c,1/2.4f)-.055f;
            }
            float Black(float k)=>Encode(a*Math.Max(k,0));
            float White(float k)=>Encode(1-a+a*Math.Max(k,0));
            float sr=Black(r), sg=Black(g), sb=Black(b);
            float keep=Math.Clamp((White(r)-sr+White(g)-sg+White(b)-sb)/3,0,1);
            float cover=1-keep;
            if (!(cover>0)) return (0,0,0,0);
            return (Math.Clamp(sr/cover,0,1),Math.Clamp(sg/cover,0,1),Math.Clamp(sb/cover,0,1),cover);
        }

        // Parallel tracks may address the same object for different size classes.
        // Keep the track index and authored ordering even when times coincide.
        public readonly struct Cue
        {
            readonly TrinityTable data;
            public readonly int Track, Start, End, SizeClass;
            public readonly string Target, Command;

            internal Cue(int track, int sizeClass, TrinityTable item)
            {
                data = item;
                Track = track;
                SizeClass = sizeClass;
                Start = item.Int(2);
                End = item.Int(3);
                Target = item.Text(0);
                Command = item.Text(1);
            }

            internal Cue WithTarget(string target)
            {
                var copy=new Cue(this,target);
                return copy;
            }

            Cue(Cue cue,string target)
            {
                this=cue;
                Target=target;
            }

            internal Cue Delayed(int ticks)=>new Cue(this,ticks);
            Cue(Cue cue,int ticks)
            {
                this=cue;
                Start=checked(cue.Start+ticks);
                End=checked(cue.End+ticks);
            }

            TrinityTable Parameter(string name)
            {
                foreach (var parameter in data.Children(9))
                    if (parameter.Text(0) == name) return parameter.Table(2);
                throw new InvalidDataException("Missing timeline parameter " + name);
            }

            public bool Has(string name)
            {
                foreach (var parameter in data.Children(9))
                    if (parameter.Text(0) == name) return true;
                return false;
            }

            public float TranslationY => (float)Parameter("Translation").Floats(0, 3)[1];
            public string Name(string key) => Parameter(key).Text(0);
            public int Integer(string key) => Parameter(key).Int(0);
            public (float x, float y, float z) Vector(string key)
            {
                var value = Parameter(key).Floats(0, 3);
                return ((float)value[0], (float)value[1], (float)value[2]);
            }
            public int ShakePattern => Parameter("ShakePattern").U8(0);
            public int ShakeAxis => Parameter("ShakeAxis").U8(0);
            public int Ease => Parameter("EasingType").U8(0);

            public int OptionalEase
            {
                get
                {
                    foreach (var parameter in data.Children(9))
                        if (parameter.Text(0) == "EasingType") return parameter.Table(2).U8(0);
                    return 0;
                }
            }

            public bool Flag(string name) => Parameter(name).U8(0) != 0;

            // (a parameter the cue may leave out: null when it does)
            TrinityTable? OptionalParameter(string name)
            {
                foreach (var parameter in data.Children(9))
                    if (parameter.Text(0) == name) return parameter.Table(2);
                return null;
            }
            public float? OptionalScalar(string name) =>
                OptionalParameter(name) is TrinityTable p ? BitConverter.Int32BitsToSingle(p.Int(0)) : null;
            public bool? OptionalFlag(string name) => OptionalParameter(name) is TrinityTable p ? p.U8(0) != 0 : null;
            public string OptionalName(string name) => OptionalParameter(name)?.Text(0);
            public float Scalar(string name) => BitConverter.Int32BitsToSingle(Parameter(name).Int(0));
        }

        // Z-A's particle clock on its 30 fps timelines: two particle ticks per frame for every bank. A Particle/Emit cue carries
        // no rate of its own (Link, ForceCalcFrame), and no emitter field we read changes it. The trainer floor charge
        // (charge_ground01) ran at one tick per frame here until 2026-12-19, to end with the field shake: that was our fit (T6).
        internal static int ParticleTicks(string bank) => 2;

        // Z-A publishes attackLoopFrame / 30 as AwaitableSecond.
        // The continuation waits for its removal. Only subsequent
        // timeline keys wait. Already-running particles stay on the 60 Hz clock.
        internal static int ZaAttackTick(int frame,int waitAt,int loopFrames)=>
            checked((frame+(frame>waitAt ? loopFrames : 0))*2);

        // As in Z-A.
        // On a level field the local offsets from support
        // reduce to heights above the arena floor. Keep high locks intact.
        internal static float ZaBeamAimY(float originY,float lockY,float floor,float radius,int attackerSize)
        {
            if (originY<=lockY || radius<=0) return lockY;
            float cap=Math.Min(originY-floor,radius*TargetScale(attackerSize));
            return Math.Max(lockY,floor+cap);
        }

        // Snapshot the lock at Title/Bullet/Shoot. Subsequent skeletal
        // motion must not redirect the shot or reschedule its impact.
        internal readonly struct ZaBeamLaunch
        {
            internal readonly (float x,float y,float z) Target;
            internal readonly float Distance;
            internal readonly int TravelTicks;

            internal ZaBeamLaunch((float x,float y,float z) origin,(float x,float y,float z) target,
                float floor,float radius,int attackerSize,float speed)
            {
                target.y=ZaBeamAimY(origin.y,target.y,floor,radius,attackerSize);
                Target=target;
                float dx=target.x-origin.x,dy=target.y-origin.y,dz=target.z-origin.z;
                Distance=(float)Math.Sqrt(dx*dx+dy*dy+dz*dz);
                TravelTicks=(int)Math.Ceiling(Distance*60/speed);
            }
        }

        // Z-A type 4 starts with unit Y, then advances along
        // the first shape's height. A damage cue
        // doesn't define the end of the beam.
        internal static (float x,float y,float z) ZaBeamScale(int elapsedTicks,float speed,float height,int attackerSize)
        {
            // With isCorrectAttackerSize, the launch
            // basis uses the size table. Only Y is overwritten.
            float radial=TargetScale(attackerSize);
            return (radial,elapsedTicks<=0 ? 1f : Math.Min(height,elapsedTicks*speed/60f),radial);
        }

        internal static float SphereDistance(float diameter,float verticalFov)
        {
            // The ray to the silhouette is tangent to the sphere.
            return (float)(diameter*.5/Math.Sin(verticalFov*Math.PI/360));
        }

        internal static float SphereFov(float radius, float distance, float aspect)
        {
            // The narrower axis limits the cone. Use the tangent, since the
            // silhouette is closer to the eye than the equatorial plane.
            double depth = Math.Sqrt((distance - radius) * (distance + radius));
            return (float)(Math.Atan2(radius, depth * Math.Min(aspect, 1f)) * 360 / Math.PI);
        }

        // The move track stores translation in metres and phase in turns.
        // This is independent of camera shake and the Z-A scene clock.
        internal static float MoveShake(int frame,int start,int end,float rate,float final,float phase,float turns)
        {
            if (frame<start || frame>=end) return 0;
            float t=(frame-start)/(float)(end-start);
            return (rate+(final-rate)*t)*MathF.Sin(2*MathF.PI*(phase+(turns-phase)*t));
        }

        // SV uses two authoring paths for the same frame-history effect.
        // Unspecified ramp starts inherit the value at that tick. Keep the
        // result seekable so skipping ticks never loses an enable or reset.
        internal sealed class FeedbackTrack
        {
            readonly List<(int start,int end)> windows=new();
            readonly List<(int start,int end,int ease,float from,float to)> ramps=new();

            internal FeedbackTrack() { }
            internal FeedbackTrack(IEnumerable<Cue> ordered)
            {
                foreach (var cue in ordered)
                {
                    switch (cue.Command)
                    {
                        case "Title/PostEffect/FeedbackBlurEnable":
                            if (cue.Flag("Enable")) Enable(cue.Start,cue.End);
                            break;
                        case "Title/PostEffect/FeedbackBlurParam":
                            Ramp(cue.Start,cue.End,cue.OptionalEase,null,cue.Scalar("BlendWeight"));
                            break;
                        case "Light/SetDirectApplierFloat" when cue.Name("Name")=="Global":
                            string key=cue.Name("AttributeName");
                            if (key is not ("PfxFeedbackEnable" or "PfxFeedbackBlendWeight")) break;
                            // The timeline spells both parameter names this way.
                            float? from=cue.Flag("ChangeBeginParameter") ? cue.Scalar("BeginParamater") : null;
                            float to=cue.Flag("ChangeEndParameter") ? cue.Scalar("EndParamater") : 0;
                            if (key=="PfxFeedbackEnable")
                            {
                                if (from>0 || to>0) Enable(cue.Start,cue.End);
                            }
                            else Ramp(cue.Start,cue.End,cue.OptionalEase,from,to);
                            break;
                    }
                }
            }

            internal bool Active => windows.Count!=0 && ramps.Count!=0;
            internal void Enable(int start,int end)=>windows.Add((start,end));
            internal void Ramp(int start,int end,int ease,float? from,float to)=>
                ramps.Add((start,end,ease,from ?? Weight(start),to));

            float Weight(int frame)
            {
                for (int i=ramps.Count-1;i>=0;i--)
                {
                    var k=ramps[i];
                    if (frame<k.start) continue;
                    if (frame>=k.end || k.end-k.start<=1) return k.to;
                    return k.from+(k.to-k.from)*Ease(k.ease,k.start,k.end,frame);
                }
                return 0;
            }

            internal float Sample(int frame)
            {
                foreach (var window in windows)
                    if (frame>=window.start && frame<window.end) return Math.Clamp(Weight(frame),0,1);
                return 0;
            }
        }

        internal readonly struct Shake
        {
            internal readonly int Start, End, Pattern;
            readonly float amplitude, frequency, from, to;
            readonly bool additive;

            internal Shake(Cue cue,int delay=0) : this(checked(cue.Start+delay), checked(cue.End+delay), cue.ShakePattern,
                cue.Scalar("ValueAmplitude"), cue.Scalar("ValueFrequency"),
                cue.Scalar("StartCoef"), cue.Scalar("EndCoef"),cue.OptionalFlag("IsAdd")==true) { }

            internal Shake(int start, int end, int pattern, float amplitude, float frequency, float from, float to,bool additive=false)
            {
                Start = start;
                End = end;
                Pattern = pattern;
                this.amplitude = amplitude;
                this.frequency = frequency;
                this.from = from;
                this.to = to;
                this.additive = additive;
            }

            // A non-additive CameraShake start clears the shake object's six term lists and pushes one
            // (ValueAmplitude, ValueFrequency) pair into the list ShakePattern names: 0-2 translate X/Y/Z,
            // 3-5 rotate X/Y/Z (amplitude in degrees, turned into radians there). Its evaluator sums
            // amplitude*sin(2*pi*frequency*seconds) per list and scales it by StartCoef..EndCoef through easing
            // table slot 0 (linear), over (end-start)/30 seconds. ShakeAxis is not
            // read by this command. Phase restarts with the cue.
            internal float Sample(float frame)=>Sample(frame,this);

            float Sample(float frame,Shake clock)
            {
                if (frame < clock.Start || frame >= clock.End) return 0;
                float elapsed = frame - clock.Start;
                float gain = clock.from + (clock.to - clock.from) * (elapsed / (clock.End - clock.Start));
                return amplitude * gain * (float)Math.Sin(2 * Math.PI * frequency * elapsed / 30);
            }

            // IsAdd skips the reset and coefficient writes.
            // Nihil Light adds X and Z to the same Y clock, in authored track order.
            internal static (float x,float y,float z) Translation(Shake[] terms,float frame)
            {
                float x=0,y=0,z=0;
                Shake clock=default;
                foreach (var term in terms)
                {
                    if (term.Start>frame) break;
                    if (!term.additive)
                    {
                        clock=term;
                        x=y=z=0;
                    }
                    float value=term.Sample(frame,clock);
                    if (term.Pattern==0) x+=value;
                    if (term.Pattern==1) y+=value;
                    if (term.Pattern==2) z+=value;
                }
                return (x,y,z);
            }
        }

        // The wait orbit can drift off the pivot while still looking straight up.
        internal static bool CollapsedView(float x,float y,float z,float forwardY)=>
            Math.Abs(y)<=2 && (x*x+z*z<=.04f || forwardY>.98f);

        // Lustre's optional stationary field view. Keep the original optical axis
        // in the frame and solve the five clipping planes in camera space.
        internal struct WaitFit
        {
            readonly float slope,aspect,near;
            float above,below,side,clearance;
            internal WaitFit(float slope,float aspect,float near) : this()
            {
                this.slope=slope;
                this.aspect=aspect;
                this.near=near;
            }
            internal void Include(float x,float y,float z)
            {
                above=MathF.Max(above,y-z*slope);
                below=MathF.Max(below,-y-z*slope);
                side=MathF.Max(side,MathF.Abs(x)/aspect-z*slope);
                clearance=MathF.Max(clearance,near-z);
            }
            // Keep the union of the poses seen during one stationary shot.
            // A downstroke must not shrink a previous upstroke's clearance.
            internal void IncludePose(WaitFit pose)
            {
                if (slope!=pose.slope || aspect!=pose.aspect || near!=pose.near ||
                    !float.IsFinite(pose.above) || !float.IsFinite(pose.below) ||
                    !float.IsFinite(pose.side) || !float.IsFinite(pose.clearance)) return;
                above=MathF.Max(above,pose.above);
                below=MathF.Max(below,pose.below);
                side=MathF.Max(side,pose.side);
                clearance=MathF.Max(clearance,pose.clearance);
            }
            internal (float lift,float pull) Offset()
            {
                if (!(slope>0 && aspect>0)) return default;
                float extent=MathF.Max(MathF.Max(side,clearance*slope),(above+below)*.5f);
                float pull=extent/slope;
                if (!float.IsFinite(pull) || pull<=0) return default;
                // Use only the lift still needed after the retreat.
                return (MathF.Max(above-extent,MathF.Min(0,extent-below)),pull);
            }
        }

        // Lustre's optional bridge from the host wait pose to the first Violet
        // framing. Allow the destination's deliberate crop as it comes into
        // view, but never let the eye cross the subject on the way there.
        internal static float ApproachPull(float progress,float overflow,float destination,float clearance)
        {
            if (!(progress>0 && progress<1)) return 0;
            float pull=MathF.Max(clearance,overflow-progress*destination);
            return float.IsFinite(pull) ? MathF.Max(0,pull) : 0;
        }

        // Return only the clearance no longer needed by the current pose.
        internal static float FieldClearance(float side,float above,float below,float lift,
            float slope,float previous,float decay,float keep)
        {
            float minimum=MathF.Max(0,MathF.Max(side,MathF.Max(above-lift,below+lift)))/slope;
            return MathF.Max(minimum,previous*decay*keep);
        }

        // How far an upward-looking eye has to back out over the floor, after
        // moving by rise in height, until the silhouette fits. The overflows are
        // measured from the original eye. sine is the view's upward slope.
        internal static float FloorRetreat(float side,float above,float below,float slope,float sine,float rise)
        {
            float cosine=MathF.Sqrt(MathF.Max(0,1-sine*sine));
            float need=MathF.Max((side+rise*sine*slope)/(cosine*slope),
                (above-rise*(cosine-sine*slope))/(sine+cosine*slope));
            // Past half the lens no distance brings the feet into the picture.
            float feet=cosine*slope-sine;
            if (feet>.05f) need=MathF.Max(need,(below+rise*(cosine+sine*slope))/feet);
            return MathF.Max(0,need);
        }

        // Our own return to the battle pose (not a source cue): cubic in-out.
        internal static float ReturnWeight(float frame, int release, int duration)
            => 1 - Ease(9, release, duration, frame);

        // A one-frame cut at the break is still a close-up. The first
        // subsequent camera move introduces the full-body composition.
        internal static bool OpensReveal(int start,int end,int reveal)
            => start>reveal && end-start>1;

        internal readonly struct Shot
        {
            public readonly int start, end, ease;
            public readonly float distance, fov, pitch, yaw;
            public readonly (float x, float y, float z) offset;
            public readonly string node;

            public Shot(Cue cue)
            {
                start = cue.Start;
                end = cue.End;
                ease = cue.Ease;
                distance = cue.Scalar("Length");
                fov = cue.Scalar("fovy");
                pitch = cue.Scalar("RotateX");
                yaw = cue.Scalar("RotateY");
                offset = cue.Vector("Offset");
                node = cue.Name("Node");
                if (!(distance > 0 && distance < 100 && fov > 1 && fov < 170 &&
                    Math.Abs(pitch) <= 90 && Math.Abs(yaw) <= 360 && end >= start))
                    throw new InvalidDataException("Invalid camera cue");
            }

            public float Weight(float frame) => Ease(ease, start, end, frame);
        }

        // Violet writes the character light after interpolation.
        // The colour channels lose their fractional byte, and half floats
        // discard the low mantissa bits instead of rounding to nearest.
        internal static float RimChannel(float value) => value>0 ? MathF.Floor(MathF.Min(value,1)*255f)/255f : 0;
        internal static float RimScalar(float value)
        {
            int bits=BitConverter.SingleToInt32Bits(value);
            int exponent=(bits>>23)&255;
            if (exponent<112) return 0;
            // Keep invalid input and overflow out of the HDR target.
            if (exponent>142) return float.IsFinite(value) ? Math.Clamp(value,-65504f,65504f) : 0f;
            return TrinityModel.Half((ushort)(((bits>>16)&0x8000)|((exponent-112)<<10)|((bits>>13)&1023)));
        }

        // Z-A passes EasingType straight to its easing table.
        // The table has ScriptEase's order: 0 linear, then sine, quad, cubic, quart, quint, expo and circ, each
        // in, out, in-out (1-21). Slots 22 and up are not decoded and stay linear.
        public static float Ease(int type, int start, int end, float frame)
        {
            if (frame < start) return 0;
            if (frame >= end) return 1;
            return NatDexMoveMedia.ScriptEase(type, (frame - start) / (end - start));
        }

        // The shell is a separate mesh. Wide limbs may extend through it
        // before the animation disables the outgoing rig.
        internal static int ConcealTick(int hideFrame,int shellTick)
            => shellTick>=0 ? Math.Min(2*hideFrame,shellTick) : 2*hideFrame;

        // Unique scale sets the distance from the floor to the pivot. The
        // animated shrink is the only scale that translates the actor root.
        internal static (float scale,float height) StagePose(float unique,float shrink,float stage,float pivot)
            => (unique*shrink,stage+(pivot-stage)*(1-shrink));

        // Full Mega uses DEF for the incoming form. The Primal boss scene reverses
        // those roles. Short cuts instead change the one ATK rig in place.
        internal static bool IncomingAnchor(bool boss, int exchange, string target, int frame)
            => boss ? target=="ATK" : exchange>0 ? frame>=exchange : target=="DEF";

        internal sealed class Placement
        {
            public readonly bool Grounded, FaceActor;
            public readonly int TranslationFrame;
            public readonly string TranslationTarget, TranslationNode;
            public readonly (float x, float y, float z) Offset;
            readonly List<(int start, int end, int ease, float size)> keys = new();

            public Placement(IEnumerable<Cue> ordered)
            {
                foreach (var cue in ordered)
                {
                    if (cue.Command == "GameObject/SetRotationByTarget") FaceActor = true;
                    if (cue.Command == "GameObject/SetTranslation")
                    {
                        TranslationFrame = cue.Start;
                        TranslationTarget = cue.Name("Target");
                        TranslationNode = cue.Name("Node");
                        Grounded = TranslationNode == "origin";
                        Offset = cue.Vector("Translation");
                    }
                    if (cue.Command != "GameObject/SetScale") continue;
                    float scale = cue.Scalar("Scale");
                    if (!(scale > 0 && scale < 100)) throw new InvalidDataException("Invalid transform scale");
                    keys.Add((cue.Start, cue.End, cue.OptionalEase, scale));
                }
            }

            public float Scale(float frame)
            {
                float result = 1;
                foreach (var key in keys)
                {
                    if (frame < key.start) break;
                    float weight = key.end - key.start <= 1 ? 1 : Ease(key.ease, key.start, key.end, frame);
                    result += (key.size - result) * weight;
                }
                return result;
            }
        }

        public TrinityTimeline(byte[] bytes,Func<string,string,bool> matches=null)
        {
            var root = new TrinityTable(bytes);
            Duration = root.Int(1);
            if (Duration <= 0 || !root.Has(0)) throw new InvalidDataException("Invalid timeline header");
            int index = 0;
            foreach (var track in root.Children(0))
            {
                int sizeClass = -1;
                bool enabled=true;
                if (track.Has(3))
                    foreach (var condition in track.Children(3))
                    {
                        string value=condition.Text(1);
                        if (matches!=null && value!="None" && !matches(condition.Text(0),value)) enabled=false;
                        if (condition.Text(0) == "PokeSizeCategory")
                            sizeClass = condition.Text(1) switch
                            {
                                "AtkSizeS" => 0, "AtkSizeM" => 1, "AtkSizeL" => 2, "AtkSizeLL" => 3, _ => -1
                            };
                    }
                if (!enabled) { index++; continue; }
                foreach (var lane in track.Children(2))
                    foreach (var item in lane.Children(2))
                        Events.Add(new Cue(index, sizeClass, item));
                index++;
            }
        }
    }
}
