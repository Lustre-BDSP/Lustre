// PC platform layer: prepare local move timelines and their source resources.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using MoveRole = PcConvert.TrinityBattleModel.Role;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    // Shield reads four target / first / last triplets.
    // Participant selectors visit all occupied slots. Only prop and
    // particle selectors use the inclusive sequence group range.
    internal readonly struct GalarStencil
    {
        readonly ReadOnlyMemory<byte> payload;
        public GalarStencil(ReadOnlyMemory<byte> payload)
        {
            if (payload.Length!=48) throw new InvalidDataException("Invalid Galar stencil targets");
            this.payload=payload;
        }
        internal bool Matches(int target,int group=0)
        {
            if (target is <1 or >4) return false;
            var data=payload.Span;
            for (int i=0;i<data.Length;i+=12)
                if (BitConverter.ToInt32(data.Slice(i))==target &&
                    (target<=2 || group>=BitConverter.ToInt32(data.Slice(i+4)) && group<=BitConverter.ToInt32(data.Slice(i+8))))
                    return true;
            return false;
        }
    }

    // As in Shield. The correction flag and parameter
    // envelope are independent. Reset chooses the scene's defaults as the
    // destination, leaving unrelated camera effects and the flag alone.
    internal readonly struct GalarCorrection
    {
        internal readonly (float r,float g,float b) Scale,Bias;
        internal readonly float Brightness,Saturation,Contrast,Temperature,Sepia;
        internal readonly bool Invert;

        internal GalarCorrection((float,float,float) scale,(float,float,float) bias,float brightness,
            float saturation,float contrast,float temperature,float sepia,bool invert)
        {
            Scale=scale;
            Bias=bias;
            Brightness=brightness;
            Saturation=saturation;
            Contrast=contrast;
            Temperature=temperature;
            Sepia=sepia;
            Invert=invert;
        }

        // As in Shield, convert the source
        // white to RGB relative to its 6500 K white. The default primaries
        // are Rec.709. The per-row normalisation
        // of the inverse primaries matrix cancels in the ratios.
        static (double r,double g,double b) White(double kelvin)
        {
            double k=Math.Clamp(kelvin,2000,25000);
            double x;
            if (k<4000)
            {
                double log=Math.Log(k);
                x=1.208-.012*log*log;
            }
            else if (k<=7000)
                x=.244063+99.11/k+2967800/(k*k)-4607000000d/(k*k*k);
            else
                x=.23704+247.48/k+1901800/(k*k)-2006400000d/(k*k*k);
            double y=2.87*x-3*x*x-.275;
            double X=x/y,Z=(1-x-y)/y;
            return (.468*X-.222-.072*Z,-.2589*X+.5011+.0111*Z,.015*X-.055+.285*Z);
        }
        static readonly (double r,double g,double b) Neutral=White(6500);

        // BDSP exposes the temperature field but its shader consumes only
        // the RGB scale. Keep the envelope in raw units until draw time.
        internal (float r,float g,float b) RenderScale()
        {
            if (Temperature==6500) return Scale;
            var white=White(Temperature);
            return ((float)(Scale.r*white.r/Neutral.r),(float)(Scale.g*white.g/Neutral.g),
                    (float)(Scale.b*white.b/Neutral.b));
        }

        internal static (GalarCorrection value,int ease,bool reset) Parse(ReadOnlyMemory<byte> payload)
        {
            if (payload.Length!=60) throw new InvalidDataException("Invalid Galar colour key");
            int Word(int i)=>BitConverter.ToInt32(payload.Span.Slice(i*4));
            float Scalar(int i)
            {
                float value=BitConverter.Int32BitsToSingle(Word(i));
                if (!float.IsFinite(value)) throw new InvalidDataException("Non-finite Galar colour key");
                return value;
            }
            return (new GalarCorrection((Scalar(0),Scalar(1),Scalar(2)),(Scalar(3),Scalar(4),Scalar(5)),
                Scalar(6),Scalar(7),Scalar(8),Scalar(9),Scalar(10),Word(11)!=0),Word(12),Word(14)!=0);
        }

        internal GalarCorrection Sample(GalarCorrection target,GalarCorrection original,bool reset,int ease,float time)
        {
            if (reset) target=original;
            if (time>=1) return target;
            float t=NatDexMoveMedia.ScriptEase(ease,time);
            float Mix(float a,float b)=>a+(b-a)*t;
            // The inversion switch changes immediately, even for a timed key.
            return new GalarCorrection((Mix(Scale.r,target.Scale.r),Mix(Scale.g,target.Scale.g),Mix(Scale.b,target.Scale.b)),
                (Mix(Bias.r,target.Bias.r),Mix(Bias.g,target.Bias.g),Mix(Bias.b,target.Bias.b)),
                Mix(Brightness,target.Brightness),Mix(Saturation,target.Saturation),Mix(Contrast,target.Contrast),
                Mix(Temperature,target.Temperature),Mix(Sepia,target.Sepia),target.Invert);
        }
    }

    internal static class NatDexMoveMedia
    {
        // Shield schedules interpolations in whole pairs of SESD ticks.
        // The start key itself can fall on either half of an update.
        internal static int GalarTaskEnd(int start,int end)=>start+2*((end-start)/2);

        // Shield writes an instantaneous reset directly to the
        // camera. The scheduled move keeps its own
        // endpoints and writes them again until its last update.
        internal static bool GalarResetKeepsTween(int start,int end,int tweenEnd) =>
            GalarTaskEnd(start,end)==start && start<tweenEnd;

        // Shield permits both overshoot and negative rates.
        internal static float GalarAxis(float from,float to,int rate,bool enabled)=>
            !enabled ? from : rate==100 ? to : from+(to-from)*(rate*.01f);

        // PokemonMoveRelativePoke skips the scale flag
        // and clears it. The next two flags copy facing and rotate the
        // displacement. Camera keys use
        // a different layout and may scale their offsets.
        internal static (bool copyFacing,bool rotateOffset) GalarTravelFlags(ReadOnlySpan<byte> key)
        {
            if (key.Length<60) throw new InvalidDataException("Truncated Shield relative movement");
            return (BitConverter.ToInt32(key.Slice(8*4))!=0,BitConverter.ToInt32(key.Slice(9*4))!=0);
        }

        // Shield checks only the final eye Y, after shake.
        internal static float GalarEyeOffset(float eye,float shake,float floor,float near,bool check)=>
            check ? Math.Max(shake,floor+near-eye) : shake;

        const string Prefix = "arc/effectbattle_ewew";
        static readonly byte[] SceneObject=Encoding.ASCII.GetBytes("trinity_SceneObject");
        static readonly byte[] BattleCommand=Encoding.ASCII.GetBytes("Title/Battle/");
        static readonly byte[] ParticleMagic=Encoding.ASCII.GetBytes("VFXB");

        // Galar and Hisui can have several scripts per move, including
        // turn-specific and Pokemon-only variants. Keep their paths separate
        // from Violet's archive hashes even where the numeric IDs overlap.
        internal static bool MaxMove(int id)=>id is 743 or >=757 and <=774;

        // The original BDSP move table enables Body Press and Life Dew.
        // Other rows in this range include unused data and dummy scripts.
        // A copied move still uses the ordinary script. The dedicated
        // sequence may require an extra clip and joints unique to its owner.
        internal static bool SignatureOwner(int id,int species,int form) => (id,species,form) switch
        {
            // These use a form change, regular motion slots, or channels
            // requiring a renderer the staged body does not yet expose.
            (786,849,0 or 1) or (795,890,0) or (801,80,2) or
            (821,144,1) or (822,146,1) or (823,145,1)=>true,
            _=>SignatureRig(id,form)==species
        };

        // Galar's owner timelines select individual clips in two four-slot
        // attack banks. Passing these through BDSP's state enum turns the
        // second special attack into a kick and loses the scripted motion.
        internal static string SignatureSlot(int slot)=>slot switch {
            9=>"to_ba20_buturi02",12=>"to_ba21_tokusyu01",13=>"to_ba21_tokusyu02",_=>null
        };

        internal static bool SignatureState(string state)=>
            state is "to_ba50_wideuse01" or "to_ba50_wideuse02" or "to_ba50_wideuse03" or
                "to_ba20_buturi02" or "to_ba21_tokusyu01" or "to_ba21_tokusyu02";

        internal static IEnumerable<string> SignatureActions(int species,int form)
        {
            if (species is 818 or 887 or 815 or 877 or 849 or 893 or 892 ||
                (species,form) is (888 or 889,1) or (890,0 or 1) or (898,1))
            {
                yield return "to_ba50_wideuse01";
                yield return "to_ba50_wideuse02";
                if (species==890 && form==0) yield return "to_ba50_wideuse03";
            }
            if ((species,form)==(865,0)) yield return SignatureSlot(9);
            if ((species,form) is (898,1 or 2)) yield return SignatureSlot(12);
            if ((species,form) is (812 or 894 or 895,0) or (199,1)) yield return SignatureSlot(13);
        }

        internal static bool GalarMove(int id)=>id is >=744 and <=756 or 775 or >=777 and <=790 or >=792 and <=826;

        internal static int LooseMove(string file)
        {
            string stem=Path.GetFileNameWithoutExtension(file);
            bool max=stem.StartsWith("eg",StringComparison.Ordinal);
            if (!max && !stem.StartsWith("ew",StringComparison.Ordinal)) return -1;
            int end=stem.IndexOf('_');
            var digits=stem.AsSpan(2,(end<0 ? stem.Length : end)-2);
            return ushort.TryParse(digits,NumberStyles.None,CultureInfo.InvariantCulture,out var id) && id!=0 && (!max || MaxMove(id)) ? id : -1;
        }

        internal static string LegendsTimeline(int id)
        {
            string key="ew"+id.ToString("D4",CultureInfo.InvariantCulture);
            return $"ik_effect/data/battle/{key.Substring(0,4)}/{key}/{key}.trtml";
        }

        // Shield: the returning task moves 60 cm
        // in three updates, then returns in eleven. The other task eases
        // from the current offset over six updates and holds. Each Shield
        // update spans two SESD ticks.
        internal static int HitBackTicks(bool returns)=>returns ? 28 : 12;
        internal static float HitBackAmount(bool returns,float t)
        {
            if (!returns) return ScriptEase(8,t);
            float frame=t*14;
            return frame<=3 ? frame/3 : (14-frame)/11;
        }

        // As in Shield. The last sample is written
        // before the task ends. It stays in the additive position lane.
        internal static float ShakeOffset(float amplitude,float final,float phase,float turns,float t)
        {
            float angle=t>=1 ? turns : phase+(turns-phase)*t;
            float distance=t>=1 ? final : amplitude+(final-amplitude)*t;
            if (angle*2==MathF.Truncate(angle*2)) return 0;
            return .01f*distance*(float)Math.Sin(2*Math.PI*angle);
        }

        // Preserve independent channels on the same prop. The yaw here is
        // already in Lustre coordinates, with Shield's X axis reflected.
        internal static (float x,float y,float z) GalarShakeAxis((float x,float y,float z) old,
            int axis,float value,float yaw)
        {
            if (axis==0) return (-value,old.y,old.z);
            if (axis==1) return (old.x,value,old.z);
            if (axis==2) return (old.x,old.y,value);
            float radians=yaw*(MathF.PI/180);
            float s=value*MathF.Sin(radians),c=value*MathF.Cos(radians);
            if (axis==3) return (-c,old.y,s);
            if (axis==4) return (s,old.y,c);
            throw new InvalidDataException("Unknown Galar shake axis");
        }

        // These move scripts put the sine family before quadratic, like
        // Z-A's timeline easing table (TrinityTimeline.Ease).
        // Legends Arceus' actor dash and return keys store an ease value that a 34-entry table
        // turns into an index of its ease functions, which run in ScriptEase's order
        // (linear, then sine, quad, cubic, quart ... each in, out, in-out). Values outside it are linear.
        static readonly byte[] HisuiEases={8,7,9,0,1,2,3,7,8,9,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30};
        internal static int HisuiEase(int value) => value>=1 && value<=HisuiEases.Length ? HisuiEases[value-1] : 0;

        // Hisui particle position, rotation and scale use the same table as
        // the actor lanes. The back-in
        // function deliberately moves outside the endpoints.
        internal static float HisuiParticleEase(int value,float t)
        {
            int mode=HisuiEase(value);
            // The second recoil in move 835 uses the four-piece bounce-in, not a linear slide.
            if (mode==28 && t>0 && t<1)
            {
                float x=1-t;
                return 1-(x<4f/11 ? 121*x*x/16 : x<8f/11 ? 9.075f*x*x-9.9f*x+3.4f :
                    x<.9f ? 12.066482f*x*x-19.635458f*x+8.898061f : 10.8f*x*x-20.52f*x+10.72f);
            }
            if (mode==22 && t>0 && t<1) return t*t*t-t*MathF.Sin(MathF.PI*t);
            return ScriptEase(mode,t);
        }

        // Legends Arceus interpolates Euler components before
        // constructing the rotation. Shortest-arc interpolation loses the
        // authored full turns, including Victory Dance's second revolution.
        internal static float HisuiTurn(float start,float degrees,bool relative,int ease,float t) =>
            start+(relative ? degrees : degrees-start)*HisuiParticleEase(ease,t);

        // Shield multiplies a battler's lit colour in linear light (PokeDefaultShader), these battlers are lit in display
        // values: the factor that does the same there. Taken as it is, Thunderous Kick's nine times red became 125 times.
        internal static float GalarTint(float factor)=>MathF.Pow(MathF.Max(0,factor),1/2.2f);

        internal static float ScriptEase(int mode,float t)
        {
            if (mode==0 || t<=0 || t>=1) return t;
            float In(float x)=>mode switch
            {
                <=3=>1-MathF.Cos(x*MathF.PI*.5f),
                <=6=>x*x,
                <=9=>x*x*x,
                <=12=>x*x*x*x,
                <=15=>x*x*x*x*x,
                <=18=>MathF.Pow(2,10*x-10),
                <=21=>1-MathF.Sqrt(1-x*x),
                _=>x
            };
            return (mode%3) switch
            {
                1=>In(t),2=>1-In(1-t),_=>t<.5f ? .5f*In(t*2) : 1-.5f*In(2-2*t)
            };
        }

        // SESD v4 describes its command payload sizes in the file header.
        // Each record starts with its frame interval and a fixed number of
        // selectors. The final hash selects the variable length payload.
        internal static IEnumerable<(int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)> GalarCues(byte[] data,bool? local=null,int attackerSize=-1,int defenderSize=-1,bool max=false,bool doubles=false,bool? rare=null)
        {
            if (data.Length<28 || Encoding.ASCII.GetString(data,0,4)!="SESD" || BitConverter.ToInt32(data,4)!=4)
                throw new InvalidDataException("Expected SESD v4");
            int selectors=BitConverter.ToInt32(data,16), count=BitConverter.ToInt32(data,20);
            if ((uint)selectors>1024 || (uint)count>(data.Length-28)/12)
                throw new InvalidDataException("Invalid SESD dictionary");
            var sizes=new Dictionary<ulong,int>();
            int at=24;
            for (int i=0;i<count;i++,at+=12)
                sizes[BitConverter.ToUInt64(data,at)]=BitConverter.ToInt32(data,at+8);
            int header=12+12*selectors+8;
            while (at<data.Length-4)
            {
                if (data.Length-at-4<header) throw new InvalidDataException("Truncated SESD cue");
                int start=BitConverter.ToInt32(data,at), end=BitConverter.ToInt32(data,at+4);
                int group=BitConverter.ToInt32(data,at+8);
                bool conditional=false,skip=false;
                for (int j=0;j<selectors;j++)
                {
                    int offset=at+12+j*12;
                    int value=BitConverter.ToInt32(data,offset+8);
                    if (value==0) continue;
                    // The side selector pairs Ally and EM sound events with
                    // the corresponding camera and beam keys. The importer
                    // walks both sides to preserve all media dependencies.
                    if (!local.HasValue) { conditional=true; continue; }
                    // GRP_OPT_RULE (BattleViewSystem): 1 single, 2 double, 4 not single, 6 raid, 7 not raid.
                    // The battle hook plays these timelines in singles only, except Coaching in doubles.
                    // GRP_OPT_RARE: 60 the attacker is shiny, 61 it is not. GRP_OPT_POKE_SIZE: 100/102 the
                    // attacker/defender is exactly size L, 101/103 it is below L (an XL battler matches neither;
                    // sizes here are S..LL as 0..3, BDSP's XS..XL minus one, so L is 2 in both).
                    // An unknown selector must never cause both alternatives to play.
                    bool? match=BitConverter.ToUInt64(data,offset) switch {
                        0xce454976f69f0033UL when value is 1 or 2 => value==(local.Value ? 1 : 2),
                        0x48fc95125c069b9dUL when value is 1 or 2 or 4 or 6 or 7 => value switch { 1=>!doubles, 2 or 4=>doubles, 6=>false, _=>true },
                        0x9bc53d11f9eb957bUL when value is 60 or 61 && rare.HasValue => (value==60)==rare.Value,
                        0xac6745c3ba170710UL when value is 62 or 63 => value==63,
                        0xbc4fb9bd2e3b1193UL when value is 64 or 65 => value==65,
                        // Values 170-173 are GRP_OPT_BTL_JOKER's (JK1, JK2, JK3, NOT_JOKER; the option values are unique
                        // across BDSP's GRP_OPT enums). The joker is the Dynamax Adventure legend (BTL_CLIENT's JK3Joker,
                        // CMD_Raid_Capture_vsJoker); no Lustre battle is one, so 173. The selector's name hash is not matched.
                        0xd5d6a78a8fc4f229UL when value is >=170 and <=173 => value==173,
                        0x0f61e7d2fdc48d05UL when value is >=66 and <=70 => max ? value is 66 or 69 : value==67,
                        0x086f0614a7ca4f16UL when value is 100 or 101 && (uint)attackerSize<=3 => value==100 ? attackerSize==2 : attackerSize<2,
                        0x086f0614a7ca4f16UL when value is 102 or 103 && (uint)defenderSize<=3 => value==102 ? defenderSize==2 : defenderSize<2,
                        _=>null
                    };
                    if (!match.HasValue) conditional=true;
                    else skip|=!match.Value;
                }
                at+=header;
                ulong command=BitConverter.ToUInt64(data,at-8);
                if (!sizes.TryGetValue(command,out int size) || (uint)size>data.Length-at-4)
                    throw new InvalidDataException("Invalid SESD command payload");
                if (!skip) yield return (start,end,command,new ReadOnlyMemory<byte>(data,at,size),group,conditional);
                at+=size;
            }
            if (BitConverter.ToInt32(data,at)!=-1) throw new InvalidDataException("Missing SESD terminator");
        }

        // Glacial Lance switches from relative participant IDs to absolute
        // field slots for the impact shot. Singles have only the first slot
        // on each side. Never map an absent partner onto the defender.
        internal static int SingleSlot(int slot,bool local) => slot switch
        {
            0 or 1 => slot,
            3 => local ? 0 : 1,
            4 => local ? 1 : 0,
            _ => throw new InvalidDataException("Unknown Galar singles slot")
        };

        // Pml.WazaData.WazaTarget: the user (7), the user's side (6), every
        // battler (8) or the field (10). Such a move has no opposing target.
        internal static bool SelfTarget(int target) => target is 6 or 7 or 8 or 10;

        // Special positions describe the field, independently of the
        // battlers' animation. In singles the enemy field and enemy
        // centroid share one mark. Neither is the attacker's position.
        internal static int SpecialSide(int position)=>position switch
        {
            0=>0,
            1 or 2=>1,
            _=>throw new InvalidDataException("Unknown Galar special position")
        };

        // Teatime addresses everyone (Shield WazaTarget 8). The flag
        // after the path and layer creates an instance per
        // target. Relative keys use that instance index.
        // The sound, music and background stay on one lane.
        internal static List<(int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)>
            TeatimeTargets(IEnumerable<(int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)> events,
                int[] extras=null)
        {
            var recipients=new[]{0}.Concat(extras ?? Array.Empty<int>()).ToArray();
            var result=new List<(int,int,ulong,ReadOnlyMemory<byte>,int,bool)>();
            var repeated=new HashSet<int>();
            ulong create=TrinityArchive.Hash("ParticleCreate");
            ulong move=TrinityArchive.Hash("ParticleMoveRelativePoke"),rotate=TrinityArchive.Hash("ParticleRotatePoke");
            ulong scale=TrinityArchive.Hash("ParticleScale"),turn=TrinityArchive.Hash("ParticleRotate");
            ulong shake=TrinityArchive.Hash("ParticleSpMoveShake");
            foreach (var key in events)
            {
                result.Add(key);
                if (key.command==create)
                {
                    if (key.payload.Length<264) throw new InvalidDataException("Missing Shield particle target flag");
                    if (key.payload.Span[260]!=0) repeated.Add(key.group);
                    else repeated.Remove(key.group);
                }
                if (!repeated.Contains(key.group)) continue;
                bool relative=key.command==move || key.command==rotate;
                if (!relative && key.command!=create && key.command!=scale && key.command!=turn && key.command!=shake) continue;
                if (relative && (key.payload.Length<4 || BitConverter.ToInt32(key.payload.Span)!=1))
                    throw new InvalidDataException("Unexpected Teatime particle target");
                if ((uint)key.group>ushort.MaxValue) throw new InvalidDataException("Unexpected Teatime particle group");
                foreach (int side in recipients)
                {
                    var data=key.payload;
                    if (relative)
                    {
                        var copy=data.ToArray();
                        BitConverter.GetBytes(side).CopyTo(copy,0);
                        data=copy;
                    }
                    result.Add((key.start,key.end,key.command,data,~(key.group | (side<<16)),key.conditional));
                }
            }
            return result;
        }

        // These Galar scripts concatenate every strike, whereas the battle
        // system calls the view once per landed hit. Each starts a fresh
        // camera section, including a new set of emit and sound keys.
        internal static (int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)[]
            GalarPlayback(byte[] data,int id,int hit,bool local,int attackerSize,int defenderSize,byte[] impact=null,bool? rare=null,int[] extras=null)
        {
            var keys=GalarCues(data,local,attackerSize,defenderSize,MaxMove(id),id==811,rare).OrderBy(c=>c.start).ToArray();
            if (id==752) return TeatimeTargets(keys,extras).ToArray();
            // Misty Explosion restores the battlers after the field blast.
            // Its separate target script owns the flash, flinch and gauge.
            // Keep those cues in the same playback so battle logic still
            // resolves damage only once.
            if (id==802)
            {
                if (impact==null || keys.Length==0) throw new InvalidDataException("Missing Misty Explosion stage");
                int offset=checked(keys.Max(k=>k.end)+1);
                var target=GalarCues(impact,local,attackerSize,defenderSize,rare:rare).OrderBy(k=>k.start).ToArray();
                if (target.Count(k=>k.command==TrinityArchive.Hash("GaugeDamage"))!=1)
                    throw new InvalidDataException("Expected one Misty Explosion impact");
                return keys.Concat(target.Select(k=>(checked(k.start+offset),checked(k.end+offset),
                    k.command,k.payload,k.group,k.conditional))).ToArray();
            }
            // A multi-hit script names each strike's frame window in SpecialChainAttakDefine (six start/end
            // pairs, unused ones empty). The battle plays the window of the landed hit; Dragon Darts and Scale
            // Shot repeat one window.
            var windows=ChainWindows(keys);
            if (windows==null) return keys;
            if ((uint)hit>=windows.Length) throw new InvalidDataException("Invalid Galar strike boundaries");
            var (from,until)=windows[hit];
            var strike=keys.Where(c=>c.start>=from && c.start<=until).Select(c=>
                (c.start-from,Math.Min(c.end,until)-from,c.command,c.payload,c.group,c.conditional)).ToArray();
            if (strike.Count(c=>c.command==TrinityArchive.Hash("GaugeDamage"))!=1)
                throw new InvalidDataException("Expected one impact in Galar strike");
            return strike;
        }

        internal static (int start,int end)[] ChainWindows(
            IEnumerable<(int start,int end,ulong command,ReadOnlyMemory<byte> payload,int group,bool conditional)> keys)
        {
            ulong define=TrinityArchive.Hash("SpecialChainAttakDefine");
            foreach (var key in keys)
            {
                if (key.command!=define) continue;
                var span=key.payload.Span;
                if (span.Length<48) throw new InvalidDataException("Short Galar strike table");
                var windows=new List<(int,int)>();
                for (int i=0;i<6;i++)
                {
                    int start=BitConverter.ToInt32(span.Slice(8*i)),end=BitConverter.ToInt32(span.Slice(8*i+4));
                    if (end>start && start>=0) windows.Add((start,end));
                }
                return windows.Count==0 ? null : windows.ToArray();
            }
            return null;
        }

        // Legends Arceus names a second script for some users (a
        // table of move, species, form, file). Every other _pokeonly
        // file in the dump, ew830, ew836 and ew844, is never opened.
        internal static string HisuiScript(int id,int species,int form) => (id,species,form) switch
        {
            (831,905,1)=>"ew831_pokeonly_1",
            (827,903,_) or (828,899,_) or (831,905,0) or (837,549,1) or (838,901,_) or
                (840,628,1) or (843,724,1) or (845,503,1)=>"ew"+id+"_pokeonly",
            _=>"ew"+id
        };

        // Check the whole presentation before attaching a player. Deferred
        // Unity destruction would otherwise block the other game's timeline.
        internal static bool HisuiReady(IEnumerable<(int kind,string resource)> cues,Func<string,bool> exists)
        {
            bool particles=false;
            foreach (var (kind,resource) in cues)
            {
                if (kind==150)
                {
                    if (string.IsNullOrEmpty(resource) ||
                        !exists(Path.Combine("Audio",NatDexVoice.Hash(resource).ToString("x8")+"_00.wav"))) return false;
                }
                else if (kind==2 && resource!="cmn_collision/cmn_collision_dummy.ptcl")
                {
                    if (!SafeResource(resource) || !exists(TrinityArchive.Hash(resource).ToString("x16")+".ptcl")) return false;
                    particles=true;
                }
            }
            return particles;
        }

        // Legends Arceus maps the sequence's locator IDs to names.
        // They are not BDSP's
        // SEQ_DEF_NODE values. 19 also casts down to the arena floor.
        internal static string HisuiNode(int joint)=>joint switch
        {
            0 or 19=>"origin",
            1=>"eff_attack01",2=>"eff_attack02",
            3=>"eff_rangeattack01",4=>"eff_rangeattack02",
            5=>"eff_center01",6=>"eff_front01",7=>"waist",
            8=>"eff_overhead01",9=>"eff_headcenter01",10=>"eff_mouth01",
            11=>"eff_eye01",12=>"eff_horn01",13=>"eff_tail01",
            14=>"eff_hand01",15=>"eff_hand02",16 or 17=>"eff_foot01",
            _=>null
        };

        // Kind 9's field 10 is a three-byte axis mask; Legends Arceus's exe
        // takes the new value on axes whose byte is set and keeps the
        // mount's current one where it is 0. Its exe reads the field without a
        // presence check; when it is missing here every axis moves.
        // Kind 12 has the same mask in field 8.
        internal static (bool x,bool y,bool z) HisuiAxes(TrinityTable body,int field=10) =>
            !body.Has(field) ? (true,true,true) : (body.U8(field)!=0,body.U8(field,1)!=0,body.U8(field,2)!=0);

        // Each lane's own number, 0 when the file leaves it out. Kind 12
        // names an effect by it, and it is not the lane's position.
        internal static int[] HisuiLaneIds(byte[] data) =>
            new TrinityTable(data).Children(0).Select(t=>t.Has(0) && t.Table(0).Has(0) ? t.Table(0).Int(0) : 0).ToArray();

        // Hisui stores a tagged command per lane entry. Particle references
        // and Wwise events occupy different fields in their respective tables.
        internal static IEnumerable<(int lane,int start,int end,int kind,string resource,TrinityTable body)> HisuiCues(byte[] data)
        {
            int lane=0;
            var root=new TrinityTable(data);
            if (!root.Has(0)) throw new InvalidDataException("Missing Hisui tracks");
            foreach (var track in root.Children(0))
            {
                foreach (var cue in track.Children(2))
                {
                    int kind=cue.U8(0);
                    var body=cue.Table(1);
                    string resource=kind switch { 2=>body.Text(2),148 or 150=>body.Text(3),_=>null };
                    yield return (lane,body.Int(0),body.Int(1),kind,resource,body);
                }
                lane++;
            }
        }

        internal static IEnumerable<string> GalarResources(ReadOnlyMemory<byte> payload)
        {
            // Paths are null-terminated fields inside command payloads,
            // not a separate resource table. Never use the stored path as
            // an output filename or allow it to escape the supplied dump.
            const string prefix="data:/bin/battle/waza/";
            string value=Encoding.ASCII.GetString(payload.Span);
            int at=0;
            while ((at=value.IndexOf(prefix,at,StringComparison.Ordinal))>=0)
            {
                at+=prefix.Length;
                int end=value.IndexOf('\0',at);
                if (end<0) yield break;
                string path=value.Substring(at,end-at);
                at=end+1;
                if (!SafeResource(path)) continue;
                if (path.StartsWith("particle/",StringComparison.Ordinal) && path.EndsWith(".ptcl",StringComparison.Ordinal) ||
                    path.StartsWith("model/",StringComparison.Ordinal) &&
                    (path.EndsWith(".gfbmdl",StringComparison.Ordinal) || path.EndsWith(".gfbanmcfg",StringComparison.Ordinal)))
                    yield return path;
            }
        }

        // Prop commands name only the model or motion configuration. The
        // model stores extensionless texture and shader names. Resolve them
        // inside its own folder, since unrelated props reuse shader names.
        internal static bool GalarCompanion(byte[] data,string file)
        {
            if (!SafeResource(file) || file.Contains("/")) return false;
            string ext=Path.GetExtension(file);
            if (ext is not (".bntx" or ".bnsh_vsh" or ".bnsh_fsh" or ".gfbanm")) return false;
            string name=ext==".gfbanm" ? file : Path.GetFileNameWithoutExtension(file);
            // The serialized string has a little-endian byte count before
            // the first character. Reject suffixes of other resource names.
            byte[] key=Encoding.ASCII.GetBytes(name+"\0");
            int offset=4;
            while (offset<data.Length)
            {
                int index=data.AsSpan(offset).IndexOf(key);
                if (index<0) break;
                offset+=index;
                if (BitConverter.ToInt32(data,offset-4)==name.Length) return true;
                offset++;
            }
            return false;
        }

        // Older imports have only the models and configurations. Check
        // sidecars before Unity adds the player so the SV fallback is usable.
        internal static bool PropReady(string resource,Func<string,bool> exists,Func<string,byte[]> read)
        {
            if (!SafeResource(resource)) return false;
            if (resource.EndsWith(".gfbanmcfg",StringComparison.Ordinal))
                return exists(resource) && exists(Path.ChangeExtension(resource,"gfbanm"));
            if (!resource.EndsWith(".gfbmdl",StringComparison.Ordinal)) return false;
            if (Path.GetFileName(resource).Contains("locator")) return true;
            if (!exists(resource)) return false;
            string folder=resource.Substring(0,resource.LastIndexOf('/')+1);
            var data=new TrinityTable(read(resource));
            foreach (var material in data.Children(6))
            {
                string shader=folder+material.Text(0);
                if (!exists(shader+".bnsh_fsh") || !exists(shader+".bnsh_vsh")) return false;
                foreach (var tex in material.Children(11))
                    if (!exists(folder+data.Name(2,tex.Int(1))+".bntx")) return false;
            }
            return true;
        }

        internal static bool SafeResource(string path) => !string.IsNullOrEmpty(path) &&
            path.Length<512 && !path.StartsWith("/",StringComparison.Ordinal) &&
            !path.Contains("..") && path.All(c=>c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_' or '-' or '.' or '/');

        internal static IEnumerable<string> GalarSounds(ReadOnlyMemory<byte> payload)
        {
            foreach (string field in Encoding.ASCII.GetString(payload.Span).Split('\0'))
                if (field.StartsWith("Play_",StringComparison.OrdinalIgnoreCase) && SafeResource(field))
                    yield return field;
        }

        // Galar can post an event borrowed from another move, a shared battle
        // event, or a species bank whose number has different padding from the
        // sequence file. Keep the event's prefix and digits verbatim: eg and ew
        // banks can contain the same event ID but different recordings.
        internal static IEnumerable<string> GalarEventBanks(string name)
        {
            static bool Digits(string s) => s.Length is >0 and <=4 && s.All(c=>c is >= '0' and <= '9');
            var parts=name.Split('_');
            if (parts.Length<3 || parts[0]!="Play" || !SafeResource(name)) yield break;
            string key=parts[1];
            if (key is "eg" or "ew")
            {
                yield return "Battle_System_Flow";
                yield break;
            }
            if (key.Length<=2 || key.Substring(0,2) is not ("eg" or "ew") || !Digits(key.Substring(2))) yield break;
            if (Digits(parts[2]))
            {
                string variant=key+"_"+parts[2];
                yield return variant;
                yield return variant+"_Ri";
            }
            yield return key;
            yield return key+"_Ri";
        }

        /// <summary>A sound of a source game (Wwise Vorbis or ADPCM) as a WAVE file of PCM16 with a plain header, as WaveLayout reads it.</summary>
        internal static byte[] DecodeWave(byte[] wem)
        {
            var (rate,channels,pcm)=WwiseVorbis.Is(wem) ? WwiseVorbis.Decode(wem) : NatDexVoice.DecodeChannels(wem);
            var wave=new byte[44+2*pcm.Length];
            using (var w=new BinaryWriter(new MemoryStream(wave)))
            {
                w.Write(0x46464952); w.Write(wave.Length-8); w.Write(0x45564157);
                w.Write(0x20746d66); w.Write(16); w.Write((ushort)1); w.Write((ushort)channels); w.Write(rate); w.Write(rate*channels*2);
                w.Write((ushort)(channels*2)); w.Write((ushort)16);
                w.Write(0x61746164); w.Write(2*pcm.Length);
            }
            Buffer.BlockCopy(pcm,0,wave,44,2*pcm.Length);
            return wave;
        }

        /// <summary>The same, for a sound of that bank: one that cannot be decoded is an error of the bank's file, and says why.</summary>
        internal static byte[] DecodeWave(byte[] wem,string bank)
        {
            try { return DecodeWave(wem); }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Undecodable(bank,e); }
        }

        internal static void CompileSources(string output,string template,Action<string> report,Func<bool> cancelled,ImportSteps steps)
        {
            if (TrinityPresentation.CompileMove==null) return;
            foreach (string game in new[]{"Galar","Hisui","ZA"})
            {
                string dir=Path.Combine(output,"Moves",game);
                if (!Directory.Exists(dir) || !Directory.EnumerateFiles(dir,"*.ptcl").Any()) continue;
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                report("Compiling "+game+" move shaders");
                steps.Do("shaders "+game,()=>{ MoveBundleUpgrade.CompileMove(template,dir); return null; });
            }
        }

        internal static (int rate,int channels,int length) WaveLayout(byte[] data)
        {
            // (DecodeWave's header)
            int Word(int at)=>BitConverter.ToInt32(data,at);
            if (data.Length<46 || data.Length>64*1024*1024 || Word(0)!=0x46464952 ||
                Word(8)!=0x45564157 || Word(12)!=0x20746d66 || Word(16)!=16 ||
                BitConverter.ToUInt16(data,20)!=1 || BitConverter.ToUInt16(data,34)!=16 ||
                Word(36)!=0x61746164 || Word(40)!=data.Length-44)
                throw new InvalidDataException("Expected PCM16 move audio");
            int channels=BitConverter.ToUInt16(data,22),rate=Word(24);
            if (channels is <1 or >2 || rate is <1 or >192000 || Word(40)%(channels*2)!=0)
                throw new InvalidDataException("Invalid move audio layout");
            return (rate,channels,Word(40)/2);
        }

        internal static (int rate,int channels,short[] pcm) Wave(byte[] data)
        {
            var (rate,channels,length)=WaveLayout(data);
            var pcm=new short[length];
            Buffer.BlockCopy(data,44,pcm,0,length*2);
            return (rate,channels,pcm);
        }

        // Append a tagged extension so old players still read the resource
        // list and existing imports keep their contact limit until reimport.
        const int BeamShapeV1=0x314D424E; // NBM1
        const int BeamShapeV2=0x324D424E; // NBM2
        internal static void WriteBeamShape(BinaryWriter writer,float height,float radius)
        {
            if (!(height>0 && height<=float.MaxValue)) throw new InvalidDataException("Invalid Z-A beam height");
            if (!(radius>0 && radius<=float.MaxValue)) throw new InvalidDataException("Invalid Z-A beam radius");
            writer.Write(BeamShapeV2);
            writer.Write(height);
            writer.Write(radius);
        }

        internal static float? ReadBeamShape(BinaryReader reader,out float radius)
        {
            radius=0;
            long remaining=reader.BaseStream.Length-reader.BaseStream.Position;
            if (remaining==0) return null;
            if (remaining is not (8 or 12) || reader.ReadInt32()!=(remaining==8 ? BeamShapeV1 : BeamShapeV2))
                throw new InvalidDataException("Unexpected Z-A beam shape");
            float height=reader.ReadSingle();
            if (!(height>0 && height<=float.MaxValue)) throw new InvalidDataException("Invalid Z-A beam height");
            if (remaining==12)
            {
                radius=reader.ReadSingle();
                if (!(radius>0 && radius<=float.MaxValue)) throw new InvalidDataException("Invalid Z-A beam radius");
            }
            return height;
        }

        // The Z-A field camera selects default_orbit on its property holder.
        // Use the neutral vertical input sample. The other samples require
        // stick input, which the move timeline does not record.
        internal readonly struct ZaFieldOrbit
        {
            internal const string FileName="920.orbit";
            internal readonly float Height,Radius,LookHeight,Fov;

            internal ZaFieldOrbit(float height,float radius,float lookHeight,float fov)
            {
                if (!(Math.Abs(height)<=float.MaxValue && radius>0 && radius<=float.MaxValue &&
                    Math.Abs(lookHeight)<=float.MaxValue && fov>0 && fov<180))
                    throw new InvalidDataException("Invalid Z-A field camera orbit");
                (Height,Radius,LookHeight,Fov)=(height,radius,lookHeight,fov);
            }

            // Eye and lookAt heights are both relative to the tracking
            // origin. The radius is measured on the horizontal plane.
            internal (float x,float y,float z) EyeOffset(float forwardX,float forwardZ)=>
                (-Radius*forwardX,Height,-Radius*forwardZ);

            internal void Write(BinaryWriter output)
            {
                output.Write(Height);
                output.Write(Radius);
                output.Write(LookHeight);
                output.Write(Fov);
            }

            internal static ZaFieldOrbit Read(BinaryReader input)
            {
                if (input.BaseStream.Length-input.BaseStream.Position!=16)
                    throw new InvalidDataException("Unexpected Z-A field camera layout");
                return new ZaFieldOrbit(input.ReadSingle(),input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
            }

            internal static ZaFieldOrbit FromScene(byte[] scene,byte[] settings)
            {
                var camera=new TrinityTable(scene).Children(4).SelectMany(node=>node.Children(2))
                    .Only(node=>node.Text(0)=="trinity_CameraEntity");
                var holder=camera.Children(2).Only(node=>node.Text(0)=="trinity_SceneObject" &&
                    new TrinityTable(node.Blob(1)).Text(0)=="OrbitsPropertyHolder");
                byte[] data=holder.Children(2).Only(node=>node.Text(0)=="trinity_PropertySheet").Blob(1);
                var entries=new TrinityTable(data).Children(2).Only().Children(0);
                static TrinityTable Property(IEnumerable<TrinityTable> list,string key,int type)=>
                    list.Only(p=>p.Text(0)==key && p.U8(1)==type && p.Has(2));
                string name=Property(entries,"default_orbit",3).Table(2).Text(0);
                var orbit=Property(entries,name,9).Table(2).Children(0);
                var middle=Property(orbit,"middle",9).Table(2).Children(0);
                float Scalar(string key)=>(float)BitConverter.Int64BitsToDouble(
                    unchecked((long)Property(middle,key,2).Table(2).U64(0)));
                // The vector union points directly to a struct, unlike the
                // scalar and nested sheet cases which point to tables.
                var offset=Property(middle,"lookAtOffset",5);
                int start=checked(offset.Offset(2)+offset.Int(2));
                var tracking=new TrinityTable(settings).Table(2).Floats(0,3);
                if (tracking.Any(v=>v!=0) || BitConverter.ToSingle(data,start)!=0 ||
                    BitConverter.ToSingle(data,checked(start+8))!=0)
                    throw new InvalidDataException("Unexpected Z-A field camera offset");
                return new ZaFieldOrbit(Scalar("height"),Scalar("radius"),BitConverter.ToSingle(data,start+4),Scalar("fovy"));
            }
        }

        static void WriteFieldOrbit(TrinityArchive archive,string folder)
        {
            const string scene="world/ik_obj_template/field/field_camera_/field_camera_0.trsot";
            const string settings="world/ik_data/field/camera/field_camera/data.bin";
            string path=Path.Combine(folder,ZaFieldOrbit.FileName);
            File.Delete(path);
            if (!archive.Has(scene) || !archive.Has(settings)) return;
            var orbit=ZaFieldOrbit.FromScene(archive.Read(scene),archive.Read(settings));
            using var output=new BinaryWriter(File.Create(path));
            orbit.Write(output);
        }

        // The move timeline names an AI projectile rather than an emitter.
        // Resolve that projectile and its hit scene while the archive is open.
        internal static void WriteNihil(TrinityArchive archive,string moves,Action<string> report=null)
        {
            string folder=Path.Combine(moves,"ZA");
            Directory.CreateDirectory(folder);
            try { WriteFieldOrbit(archive,folder); }
            catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is InvalidDataException or InvalidOperationException or FileNotFoundException or
                KeyNotFoundException or ArgumentException or OverflowException or IndexOutOfRangeException))
            {
                SourceFiles.Skipped(report,"Using the host camera for Nihil Light. "+SourceFiles.Why(ex));
            }
            var timeline=new TrinityTimeline(archive.Read(LegendsTimeline(920)));
            var shoot=timeline.Events.Only(c=>c.Command=="Title/Bullet/Shoot");
            TrinityTable Row(string table,int id)=>new TrinityTable(archive.Read(
                $"param_ai/data/ai/{table}/{table}_param/{table}_param_array.bin")).Children(0)
                .SelectMany(group=>group.Children(0)).Only(item=>item.Int(0)==id);
            var shot=Row("bullet",shoot.Integer("BulletID"));
            var move=Row("waza",shoot.Integer("OverwriteWazaParamID"));
            if (shot.Int(2)!=4 || shot.U8(20)!=1 || move.Text(4)!=shoot.Name("Locator") ||
                !shoot.Flag("isTargetRef") || move.Int(3)!=0 || move.Int(8)!=0 || move.Int(9)!=0)
                throw new InvalidDataException("Unexpected Z-A projectile");
            // Type 4 uses the first attackParamRange.shapeParams entry.
            // Height limits travel and the radius lifts aim over a low target.
            var range=shot.Table(41);
            if (range.Count(0)==0) throw new InvalidDataException("Missing Z-A beam shape");
            float height=BitConverter.Int32BitsToSingle(range.Child(0,0).Int(2));
            float radius=BitConverter.Int32BitsToSingle(range.Child(0,0).Int(1));
            var effects=new List<(string role,string resource,string sound)>();
            void Read(string path)
            {
                string key=Path.ChangeExtension(path,null)+"_0.trsot";
                foreach (var node in new TrinityTable(archive.Read(key)).Children(4)) Visit(node,0);
            }
            void Visit(TrinityTable node,int depth)
            {
                if (depth>32) throw new InvalidDataException("Deep move scene");
                if (node.Text(0)!="trinity_SceneObject") return;
                string name=new TrinityTable(node.Blob(1)).Text(0);
                string resource=null,sound="";
                foreach (var child in node.Children(2))
                {
                    switch (child.Text(0))
                    {
                        case "trinity_SceneObject": Visit(child,depth+1); break;
                        case "ManagedParticle": resource=new TrinityTable(child.Blob(1)).Text(0); break;
                        case "pe_ParticleAudioComponent": sound=new TrinityTable(child.Blob(1)).Text(0); break;
                    }
                }
                if (resource==null) return;
                if (!SafeResource(resource) || !resource.EndsWith(".ptcl",StringComparison.Ordinal))
                    throw new InvalidDataException("Unexpected move resource");
                string file=Path.Combine(folder,TrinityArchive.Hash(resource).ToString("x16")+".ptcl");
                if (!File.Exists(file)) File.WriteAllBytes(file,archive.Read(resource));
                effects.Add((string.IsNullOrEmpty(name) ? Path.GetFileNameWithoutExtension(resource) : name,resource,sound));
            }
            Read("world/ik_obj_template/effect/battle/ew09/ew0920_/ew0920.trsot");
            Read("world/ik_obj_template/effect/battle/cmn/ready/cmn_ready_foot_tp15_01_/cmn_ready_foot_tp15_01.trsot");
            Read(shot.Text(4));
            Read(shot.Child(42,0).Text(2));
            using var writer=new BinaryWriter(File.Create(Path.Combine(folder,"920.shot")));
            writer.Write(shot.Int(3));
            writer.Write(shot.Int(5));
            writer.Write(move.Int(2));
            writer.Write(effects.Count);
            foreach (var item in effects)
            {
                writer.Write(item.role);
                writer.Write(item.resource);
                writer.Write(item.sound);
            }
            WriteBeamShape(writer,height,radius);
            const string model="pm0770_51_00";
            const string stem="ik_pokemon/data/pm0770/"+model+"/"+model;
            var locators=Directory.CreateDirectory(Path.Combine(moves,"Locators"));
            // This dedicated rig bypasses the generic locator fill, which
            // skips a form once its .trskl exists. Pair it with its own size.
            int size=TrinityTimeline.ActorSize(archive.Read(stem+".trpokecfg"));
            File.WriteAllBytes(Path.Combine(locators,"718_5.size"),new[]{(byte)size,(byte)2});
            File.WriteAllBytes(Path.Combine(locators,"718_5.trskl"),archive.Read("ik_"+LocatorPath(model,2)));
            var clips=new List<(TrinityBattleModel.Role,byte[],byte[],byte[])>();
            var rig=archive.Read(stem+".trskl");
            foreach (var (role,name) in TrinityBattleModel.MoveClips.Where(item=>TrinityBattleModel.RangePhase(item.role)))
            {
                string key=stem+"_2"+name;
                clips.Add((role,rig,archive.Read(key+".tranm"),
                    archive.Has(key+".tracm") ? archive.Read(key+".tracm") : Array.Empty<byte>()));
            }
            using var output=File.Create(Path.Combine(locators,"718_5.lmotion"));
            TrinityBattleModel.WriteMotions(output,clips);
        }

        // Galar's model coordinates retain the full species height. Its
        // battle scene uses a second height from the same pack, even when
        // the camera explicitly disables offset scaling.
        internal static float BattleRatio(double raw,double battle)
        {
            double ratio=battle/raw;
            if (!(raw>0 && battle>0 && ratio>0 && ratio<=100 && (float)ratio>0))
                throw new InvalidDataException("Invalid Galar battle height");
            return (float)ratio;
        }

        // Shield reads config fields 9 and 8.
        // Their ratio sets the model's uniform world scale.
        // Sword, mane and hidden shapes can extend beyond the configured
        // height. Measuring the bind mesh would shrink the entire actor.
        internal static (float height,float ratio) GalarDimensions(byte[] config)
        {
            var data=new TrinityTable(config);
            double raw=data.Floats(8,1)[0],battle=data.Floats(9,1)[0];
            return ((float)(battle/100),BattleRatio(raw,battle));
        }

        internal static float GalarBattleHeight(byte[] config)=>GalarDimensions(config).height;

        internal static float GalarSignatureFit(byte[] config,bool packed,float worldScale,float meshHeight)
        {
            var (height,ratio)=GalarDimensions(config);
            // A dedicated Shield donor can inherit an already-scaled host.
            // Only retargeted bodies lack the config's original rest rig.
            return packed ? SignatureFit(ratio,worldScale) : SignatureFit(height,meshHeight*worldScale);
        }

        // The scale that draws a battler of the given rest height at Galar's battle height (both in metres); 1 when
        // either is unknown.
        internal static float SignatureFit(float battleHeight,float drawnHeight)
        {
            if (!(battleHeight>0 && drawnHeight>0 && float.IsFinite(battleHeight) && float.IsFinite(drawnHeight))) return 1f;
            float ratio=battleHeight/drawnHeight;
            return ratio>0 && ratio<1000 ? ratio : 1f;
        }

        // Snipe Shot frames the animated eyes and hand on the original
        // skeleton. A retargeted host fitted to its mesh bounds changes both
        // the silhouette and the distance from these joints to the muzzle.
        // Both Morpeko and Zarude have distinct form rigs. Key on the
        // active form instead of silently loading form zero.
        static readonly Dictionary<(int move,int form),int> signatureRigs=new()
        {
            [(744,0)]=890, [(745,0)]=818, [(751,0)]=887, [(778,0)]=812, [(780,0)]=815,
            [(781,1)]=888, [(782,1)]=889, [(783,0)]=877, [(783,1)]=877,
            [(794,0)]=865, [(816,0)]=893, [(816,1)]=893, [(817,0)]=892,
            [(818,1)]=892, [(819,0)]=894, [(820,0)]=895, [(824,1)]=898, [(825,2)]=898, [(826,1)]=199
        };
        internal static int? SignatureRig(int id,int form)=>
            signatureRigs.TryGetValue((id,form),out var owner) ? owner : null;
        internal static bool SignatureBody(int species,int form)=>
            signatureRigs.Any(item=>item.Key.form==form && item.Value==species);

        // The crowned swords require a second painted texture and separate
        // emission mask. Ordinary skins need neither for their action.
        internal static bool SignatureLayers(int species,int form)=>form==1 && species is 888 or 889;

        // Shield advances by elapsed seconds times the current rate. A
        // rendered frame can span several sequence keys, including an entire
        // speed pulse. Accumulate each interval up to its authored boundary.
        internal struct SignatureClock
        {
            int start;
            double phase;
            float speed;
            internal SignatureClock(int tick,float rate)
            {
                start=tick;
                phase=0;
                speed=rate;
            }
            internal double Sample(double tick)=>Math.Max(0,phase+Math.Max(0,tick-start)*speed);
            internal void Rate(int tick,float rate)
            {
                phase=Sample(tick);
                start=tick;
                speed=rate;
            }
        }

        internal static TrinityMotion SignatureMotion(byte[] bytes,TrinityModel model)
        {
            var motion=new TrinityMotion(bytes);
            // Signature actions live outside the regular .lmodel animation bank.
            // They still carry the model's material, UV and mesh visibility keys.
            TrinityBattleModel.ReadVisibility(new TrinityTable(bytes),motion,model,true);
            return motion;
        }

        // A missing map silently falls back to the host template in the
        // ordinary renderer. Never swap in a donor with that fallback.
        internal static bool SignatureMaterials(TrinityModel model,Func<string,bool> has)
        {
            if (model.Parts.Count==0) return false;
            foreach (var name in model.Parts.Select(part=>part.Material).Distinct())
            {
                if (string.IsNullOrEmpty(name) || !model.Surfaces.TryGetValue(name,out var surface) || !has(name))
                    return false;
                if (surface.IrisSources!=null && surface.IrisSources.Any(layer=>!has(layer))) return false;
                foreach (var key in surface.Maps.Keys)
                    if (key is "NormalMap" or "Ambient" or "SphereMap" or "EmissionMask" && !has(key+":"+name))
                        return false;
            }
            return true;
        }

        static void ExportSignatureBody(GfPack pack,GfPack basis,string prefix,string game,int species,int form)
        {
            using var bytes=new MemoryStream();
            // Pyro Ball and Thunder Cage key the additive colour of
            // layer one independently of their emission masks.
            bool liveAdditive=species is 815 or 894;
            TrinityBattleModel.Prepare(pack,false,bytes,(game,species,form),basis,liveAdditive);
            foreach (bool rare in new[]{false,true})
            {
                bytes.Position=0;
                var body=new TrinityBattleModel(bytes,rare,0);
                if (liveAdditive && !body.Model.Surfaces.Values.Any(s=>s.Colors.ContainsKey("L1AddColor0")))
                    throw new InvalidDataException("Missing live signature layer");
                if (!SignatureMaterials(body.Model,body.Colors.ContainsKey))
                    throw new InvalidDataException("Missing signature material maps");
                if (SignatureLayers(species,form) && !body.Model.Parts.Any(p=>body.Colors.ContainsKey("EmissionMask:"+p.Material) &&
                    body.Colors.ContainsKey("Layer1:"+p.Material)))
                    throw new InvalidDataException("Missing signature emission mask or painted layer");
            }
            File.WriteAllBytes(prefix+".lmodel",bytes.ToArray());
        }

        internal static void ExportSignatureClips(string root,string dir,IKrakenDecoder decoder,Action<string> report)
        {
            if (!File.Exists(Path.Combine(root,"romfs/bin/pokemon/table/poke_resource_table.gfbpmcatalog")) ||
                !Directory.Exists(Path.Combine(root,"romfs/bin/archive/pokemon"))) return;
            using var source=new NatDexImport.Source(root,"Sword/Shield",decoder);
            foreach (var entry in source.Folders)
            {
                var (species,form)=entry.Key;
                var actions=SignatureActions(species,form).ToArray();
                if (actions.Length==0 && !Enumerable.Range(744,83).Any(id=>SignatureOwner(id,species,form))) continue;
                string prefix=Path.Combine(dir,$"{species}_{form}");
                try
                {
                    string file=Path.Combine(root,"romfs/bin/archive/pokemon",entry.Value+".gfpak");
                    var pack=new GfPack(file,decoder);
                    string config=pack.Stem+".gfbpokecfg";
                    if (pack.Has(config))
                    {
                        var bytes=pack.Read(config);
                        Directory.CreateDirectory(dir);
                        File.WriteAllBytes(prefix+".gfbpokecfg",bytes);
                    }
                    byte[] rig=null;
                    foreach (var state in actions)
                    {
                        string action=state.Substring(2)+".gfbanm";
                        if (!pack.Has(pack.Stem+action)) continue;
                        var clip=pack.Read(pack.Stem+action);
                        if (rig==null)
                        {
                            rig=pack.Read(pack.Stem+".gfbmdl");
                            Directory.CreateDirectory(dir);
                            File.WriteAllBytes(prefix+".gfbmdl",rig);
                        }
                        File.WriteAllBytes(prefix+action,clip);
                    }
                    if (rig!=null && SignatureBody(species,form))
                    {
                        File.Delete(prefix+".lmodel");
                        try
                        {
                            GfPack basis=null;
                            if (source.Folders.TryGetValue((species,0),out string folder) && folder!=entry.Value)
                            {
                                string path=Path.Combine(root,"romfs/bin/archive/pokemon",folder+".gfpak");
                                if (File.Exists(path)) basis=new GfPack(path,decoder);
                            }
                            ExportSignatureBody(pack,basis,prefix,source.Game,species,form);
                        }
                        catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
                        {
                            SourceFiles.Skipped(report,$"Using the current battle model for {species}/{form} signature: {SourceFiles.Why(ex)}");
                        }
                    }
                }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
                {
                    SourceFiles.Skipped(report,$"Missing signature motion for {species}/{form}: {SourceFiles.Why(ex)}");
                }
            }
        }

        // Legends Arceus move sequences start a battler's loop attack with kind 34 (loop_attack_int 2 and
        // loop_attack_bool) and end it with kind 35, or set those parameters by name (kinds 30 and 29, which
        // also use loop_attack_int 1). Each form's animation graph maps loop attack n to its own rangeattack0n
        // start, loop and end. The move sidecar keeps them as the three range roles with the Legends Arceus rig
        // they were made for, all three from one stance, as in the Violet sidecars.
        internal static string[] HisuiLoopAttack(int index) => new[]{$"04{index+4}0_rangeattack0{index}_start",
            $"04{index+4}1_rangeattack0{index}_loop",$"04{index+4}2_rangeattack0{index}_end"};

        // Kinds 30 and 28 also set idle_emotion_int or one_attack_int by name, then fire idle_emotion_trigger or
        // one_attack_trigger (and later the matching stop trigger). Each form's Legends Arceus animation graph
        // (<pack>_base.tracs) picks the state: its idle_emotion or one_attack machine's Entry moves to the state whose
        // condition is "<parameter> == value", and the state plays the clip of its name. All 313 graphs agree:
        // one_attack_int 1/2/4 reach attack01/attack02/roar01, idle_emotion_int 3 reaches roar01, and the rest reach
        // rangeattack01_start or notice01 (no move uses those values). The battle models hold attack01, attack02 and
        // roar01 as these roles.
        internal static MoveRole? HisuiStateRole(string parameter,int value)=>(parameter,value) switch {
            ("one_attack_int",1)=>MoveRole.Strike, ("one_attack_int",2)=>MoveRole.Strike2,
            ("one_attack_int",4) or ("idle_emotion_int",3)=>MoveRole.Roar, _=>null };

        // Legends Arceus triggers one_attack_int
        // 1/2/3. Kind 34 sets loop_attack_int 2. The animation graph
        // advances one_attack 3 through rangeattack01 start, loop, end.
        // Kind 37 value 1 sets both damage01_bool and its
        // trigger. Kind 170 clears battle text.
        // Repeated identical lanes at a tick set the same trigger, whereas
        // later hits must retrigger it even when the HP changes only once.
        internal static IEnumerable<(int frame,MoveRole role)> HisuiActions(
            IEnumerable<(int kind,int frame,int side,int value)> cues)
        {
            var seen=new HashSet<(int,MoveRole)>();
            foreach (var cue in cues)
            {
                MoveRole? role=(cue.kind,cue.side,cue.value) switch
                {
                    (31,0,_)=>MoveRole.Strike,
                    (32,0,_)=>MoveRole.Strike2,
                    (33,0,_)=>MoveRole.Special,
                    (34,0,_)=>MoveRole.RangeStart,
                    (37,1,1)=>MoveRole.Damage,
                    _=>null
                };
                if (role.HasValue && seen.Add((cue.frame,role.Value))) yield return (cue.frame,role.Value);
            }
        }

        internal static string HisuiMotionFile(string moves,int species,int form,int index) =>
            Path.Combine(moves,"Motions",$"{species}_{form}_{index}.lmotion");

        // The sockets its owner scripts name (kinds 23 and 24), such as
        // Sneasler's claws. The battle locators do not contain them.
        internal static string HisuiSocketFile(string moves,int species,int form) =>
            Path.Combine(moves,"Locators",$"{species}_{form}.trskl");

        internal static int ExportHisuiLoopAttacks(string root,string moves,IKrakenDecoder decoder,Action<string> report,
            Func<bool> cancelled=null)
        {
            if (!File.Exists(Path.Combine(root,"romfs/bin/pokemon/table/poke_resource_table.trpmcatalog")) ||
                !Directory.Exists(Path.Combine(root,"romfs/bin/archive/pokemon"))) return 0;
            using var source=new NatDexImport.Source(root,"Legends Arceus",decoder);
            Directory.CreateDirectory(Path.Combine(moves,"Motions"));
            int written=0,failed=0;
            var roles=new[]{MoveRole.RangeStart,MoveRole.RangeLoop,MoveRole.RangeEnd};
            foreach (var entry in source.Folders)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                var (species,form)=entry.Key;
                try
                {
                    GfPack pack=null;
                    if (!File.Exists(HisuiSocketFile(moves,species,form)))
                    {
                        pack=new GfPack(Path.Combine(root,"romfs/bin/archive/pokemon",entry.Value+".gfpak"),decoder);
                        if (pack.Has(pack.Stem+"_pokelook.trskl"))
                        {
                            Directory.CreateDirectory(Path.Combine(moves,"Locators"));
                            File.WriteAllBytes(HisuiSocketFile(moves,species,form),pack.Read(pack.Stem+"_pokelook.trskl"));
                        }
                    }
                    foreach (int index in new[]{1,2})
                    {
                        string path=HisuiMotionFile(moves,species,form,index);
                        if (File.Exists(path)) { written++; continue; }
                        pack??=new GfPack(Path.Combine(root,"romfs/bin/archive/pokemon",entry.Value+".gfpak"),decoder);
                        string stem=pack.Stem;
                        var names=HisuiLoopAttack(index);
                        int stance=Enumerable.Range(0,3).FirstOrDefault(s=>names.All(n=>pack.Has($"{stem}_{s}{n}.tranm")),-1);
                        if (stance<0 || !pack.Has(stem+".trskl")) continue;
                        byte[] rig=pack.Read(stem+".trskl");
                        var clips=new List<(MoveRole,byte[],byte[],byte[])>();
                        for (int i=0;i<roles.Length;i++)
                        {
                            string file=$"{stem}_{stance}{names[i]}";
                            clips.Add((roles[i],rig,pack.Read(file+".tranm"),pack.Has(file+".tracm") ? pack.Read(file+".tracm") : Array.Empty<byte>()));
                        }
                        using var output=new MemoryStream();
                        TrinityBattleModel.WriteMotions(output,clips);
                        File.WriteAllBytes(path,output.ToArray());
                        written++;
                    }
                }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
                {
                    failed++;
                    if (SourceFiles.IsFile(ex)) SourceFiles.Left(report,"Legends Arceus' attack motions of "+SourceFiles.Mon(species,form),ex);
                    else SourceFiles.Skipped(report,$"Missing Legends Arceus loop attack for {species}/{form}: {SourceFiles.Why(ex)}");
                }
            }
            report($"Legends Arceus loop attacks: {written} written ({failed} forms unreadable).");
            return written;
        }

        internal static void ReportSequences(string sword,string hisui,TrinityArchive za,Action<string> report,
            string output=null,IKrakenDecoder decoder=null,Func<bool> cancelled=null,string zaRoot=null,ImportSteps steps=null)
        {
            void Step(string name,Action make) { if (steps==null) make(); else steps.Do(name,()=>{ make(); return null; }); }

            void Store(string game,string name,byte[] bytes)
            {
                string dir=Path.Combine(output,"Moves",game);
                Directory.CreateDirectory(dir);
                File.WriteAllBytes(Path.Combine(dir,name),bytes);
            }

            void Audio(string game,string directory,Dictionary<string,HashSet<string>> events)
            {
                if (output==null || events.Count==0) return;
                var resolved=new HashSet<uint>();
                var requested=new HashSet<uint>();
                int layers=0, decoded=0;
                IEnumerable<KeyValuePair<string,HashSet<string>>> Banks()
                {
                    foreach (var pair in events) yield return pair;
                    if (game!="Galar") yield break;
                    // Keep exact sequence bindings first. Group only the unresolved
                    // events by candidate bank, then require the original HIRC ID
                    // and Play action to resolve before accepting any media.
                    var extra=new Dictionary<string,HashSet<string>>(StringComparer.Ordinal);
                    foreach (string name in events.Values.SelectMany(names=>names).Distinct(StringComparer.OrdinalIgnoreCase))
                    {
                        if (resolved.Contains(NatDexVoice.Hash(name))) continue;
                        foreach (string bank in GalarEventBanks(name))
                        {
                            if (!extra.TryGetValue(bank,out var names)) extra.Add(bank,names=new HashSet<string>());
                            names.Add(name);
                        }
                    }
                    foreach (var pair in extra) yield return pair;
                }
                foreach (var pair in Banks())
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    requested.UnionWith(pair.Value.Select(NatDexVoice.Hash));
                    if (pair.Value.All(name=>resolved.Contains(NatDexVoice.Hash(name)))) continue;
                    string path=Path.Combine(directory,pair.Key+".bnk");
                    if (!File.Exists(path)) continue;
                    NatDexVoice.Bank bank;
                    try
                    {
                        bank=new NatDexVoice.Bank(path);
                        if (game!="Galar")
                            foreach (string pack in Directory.EnumerateFiles(directory,"*.pck").OrderBy(f=>f,StringComparer.Ordinal))
                                bank.Package(pack);
                    }
                    catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or OverflowException))
                    {
                        SourceFiles.Left(report,$"sounds of moves ({pair.Key})",SourceFiles.Damaged(SourceFiles.Place(path),e));
                        continue;
                    }
                    foreach (string name in pair.Value)
                    {
                        uint id=NatDexVoice.Hash(name);
                        if (resolved.Contains(id)) continue;
                        (byte[] action,byte[] sound,byte[] media)[] parts;
                        try { parts=bank.SkillParts(name); }
                        catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or OverflowException)) { continue; }
                        // (all layers of an event or none: a move with a sound missing keeps its other presentation)
                        var waves=new byte[parts.Length][];
                        try { for (int i=0;i<parts.Length;i++) if (game!="ZA" || WwiseVorbis.Is(parts[i].media)) waves[i]=DecodeWave(parts[i].media,path); }
                        catch (Exception e) when (SourceFiles.IsFile(e))
                        {
                            SourceFiles.Left(report,"the sound "+name+" and the move scene with it",e);
                            continue;
                        }
                        for (int i=0;i<parts.Length;i++)
                        {
                            string stem=id.ToString("x8")+"_"+i.ToString("D2",CultureInfo.InvariantCulture);
                            if (waves[i]!=null) { Store(game+"/Audio",stem+".wav",waves[i]); decoded++; }
                            Store(game+"/Audio",stem+".action",parts[i].action);
                            Store(game+"/Audio",stem+".sound",parts[i].sound);
                            Store(game+"/Audio",stem+".wem",parts[i].media);
                            layers++;
                        }
                        resolved.Add(id);
                    }
                }
                report($"{game} move audio prepared {resolved.Count}/{requested.Count} events ({layers} layers, {decoded} decoded).");
            }

            void Loose(string title,string root,string folder,string pattern)
            {
                if (root==null) return;
                string path=Path.Combine(root,"romfs/bin",folder);
                if (!Directory.Exists(path)) return;
                int commands=0,invalid=0,scripts=0;
                bool galar=pattern=="ew*.bseq";
                string game=galar ? "Galar" : "Hisui";
                var dependencies=new HashSet<string>(StringComparer.Ordinal);
                var ids=new HashSet<int>();
                var particles=new HashSet<string>(StringComparer.Ordinal);
                var sounds=new HashSet<string>(StringComparer.Ordinal);
                var banks=new Dictionary<string,HashSet<string>>();
                var files=Directory.EnumerateFiles(path,pattern);
                if (galar) files=files.Concat(Directory.EnumerateFiles(path,"eg*.bseq"));
                foreach (var file in files)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    int id=LooseMove(file);
                    if (id<0) continue;
                    if (galar && MaxMove(id)!=Path.GetFileName(file).StartsWith("eg",StringComparison.Ordinal)) continue;
                    try
                    {
                        if (File.Length(file)>16*1024*1024) throw new InvalidDataException("Excess move data");
                        byte[] bytes=File.ReadAllBytes(file);
                        bool stage=output!=null && (galar ? MaxMove(id) || GalarMove(id) : id is >=827 and <=850);
                        if (stage && SafeResource(Path.GetFileName(file)))
                        {
                            string bank=galar ? Path.GetFileNameWithoutExtension(file) : "PM_SKILLS";
                            if (!banks.ContainsKey(bank)) banks.Add(bank,new HashSet<string>(StringComparer.OrdinalIgnoreCase));
                            if (galar)
                            {
                                var names=GalarCues(bytes).SelectMany(c=>GalarSounds(c.payload)).ToArray();
                                banks[bank].UnionWith(names);
                                // A variant can share the main event bank.
                                string primary=(MaxMove(id) ? "eg" : "ew")+id.ToString(CultureInfo.InvariantCulture);
                                foreach (string other in new[]{primary,primary+"_Ri",primary+"_poke_Ri"})
                                {
                                    if (!banks.ContainsKey(other)) banks.Add(other,new HashSet<string>());
                                    banks[other].UnionWith(names);
                                }
                            }
                            else banks[bank].UnionWith(HisuiCues(bytes).Where(c=>c.kind is 148 or 150 && SafeResource(c.resource)).Select(c=>c.resource));
                        }
                        if (galar)
                        {
                            foreach (var cue in GalarCues(bytes))
                            {
                                commands++;
                                if (stage) dependencies.UnionWith(GalarResources(cue.payload));
                            }
                        }
                        else
                        {
                            var cues=HisuiCues(bytes).ToArray();
                            commands+=cues.Length;
                            foreach (var cue in cues)
                            {
                                if (cue.kind==2)
                                {
                                    particles.Add(cue.resource);
                                    if (stage && SafeResource(cue.resource)) dependencies.Add(cue.resource);
                                }
                                if (cue.kind is 148 or 150) sounds.Add(cue.resource);
                            }
                        }
                        if (stage && SafeResource(Path.GetFileName(file))) Store(game,Path.GetFileName(file),bytes);
                        ids.Add(id);
                        scripts++;
                    }
                    catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or ArgumentException or
                        IndexOutOfRangeException or OverflowException or UnauthorizedAccessException))
                    {
                        // A malformed optional move must not prevent model conversion.
                        invalid++;
                    }
                }
                Audio(game,Path.Combine(root,"romfs/bin/sound/NX64/wwise/bank"),banks);
                int stored=0;
                var pending=new Queue<string>(dependencies);
                while (pending.Count>0)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    string resource=pending.Dequeue();
                    byte[] content;
                    try
                    {
                        if (galar && resource.StartsWith("particle/",StringComparison.Ordinal))
                        {
                            string name=Path.GetFileName(resource);
                            string pack=Path.Combine(root,"romfs/bin/archive/battle/effect",Path.ChangeExtension(name,"gfpak"));
                            content=new GfPack(pack,decoder).Read(name);
                        }
                        else
                        {
                            string source=Path.Combine(root,galar ? "romfs/bin/battle/waza" : "romfs/bin/effect/battle/particle",resource);
                            if (File.Length(source)>67108864) throw new InvalidDataException("Oversized battle asset");
                            content=File.ReadAllBytes(source);
                            if (galar && resource.StartsWith("model/",StringComparison.Ordinal) &&
                                Path.GetExtension(resource) is ".gfbmdl" or ".gfbanmcfg")
                            {
                                bool motion=resource.EndsWith(".gfbanmcfg",StringComparison.Ordinal);
                                string prefix=resource.Substring(0,resource.LastIndexOf('/')+1);
                                foreach (string sibling in Directory.EnumerateFiles(Path.GetDirectoryName(source)))
                                {
                                    string leaf=Path.GetFileName(sibling);
                                    if (motion!=leaf.EndsWith(".gfbanm",StringComparison.Ordinal) ||
                                        !GalarCompanion(content,leaf)) continue;
                                    if (dependencies.Add(prefix+leaf)) pending.Enqueue(prefix+leaf);
                                }
                            }
                        }
                    }
                    catch (Exception e) when (!SourceFiles.Stops(e) && (e is IOException or InvalidDataException or ArgumentException or OverflowException))
                    {
                        SourceFiles.Skipped(report,$"Missing {title} move resource {resource}");
                        continue;
                    }
                    string hash=TrinityArchive.Hash(resource).ToString("x16");
                    Store(game,hash+Path.GetExtension(resource),content);
                    if (galar && resource.EndsWith(".bnsh_vsh",StringComparison.Ordinal))
                        Store(game,hash+".pair",BitConverter.GetBytes(TrinityArchive.Hash(Path.ChangeExtension(resource,"bnsh_fsh"))));
                    stored++;
                }
                if (output!=null) report($"{title} prepared {stored}/{dependencies.Count} referenced move assets.");
                report($"{title} move sources for {ids.Count} IDs ({scripts} scripts, {commands} cues, {invalid} unreadable).");
                if (particles.Count!=0)
                {
                    int resolved=particles.Count(name=>!string.IsNullOrEmpty(name) &&
                        !Path.IsPathRooted(name) && !name.Contains("..") && !name.Contains('\\') &&
                        File.Exists(Path.Combine(root,"romfs/bin/effect/battle/particle",name)));
                    report($"Legends Arceus resolved {resolved}/{particles.Count} particle files and found {sounds.Count} sound event names.");
                }
            }
            if (output!=null && sword!=null) Step("Sword/Shield's glare and clips",()=>
            {
                GalarGlare.Export(sword,Path.Combine(output,"Moves","Galar"),decoder,report,cancelled);
                GalarScale.Export(sword,Path.Combine(output,"Moves","Galar"),decoder,report,cancelled);
                ExportSignatureClips(sword,Path.Combine(output,"Moves","Galar"),decoder,report);
            });
            if (output!=null && hisui!=null && decoder!=null) Step("Legends Arceus' look and clips",()=>
            {
                ExportHisuiLoopAttacks(hisui,Path.Combine(output,"Moves","Hisui"),decoder,report,cancelled);
                HisuiLook.Export(hisui,Path.Combine(output,"Moves","Hisui"),decoder,report);
            });
            Step("scenes of Sword/Shield",()=>Loose("Sword/Shield",sword,"battle/waza/sequence","ew*.bseq"));
            Step("scenes of Legends Arceus",()=>Loose("Legends Arceus",hisui,"effect/battle/sequence","ew*.wbin"));
            // The personal table omits special actions. Search archive keys
            // directly, including moves beyond the last Scarlet/Violet ID.
            if (za!=null) Step("scenes of Legends Z-A",Legends);

            void Legends()
            {
                var keys=Enumerable.Range(1,9999).Where(id=>za.Has(LegendsTimeline(id))).ToArray();
                if (output!=null)
                {
                    foreach (int id in keys.Where(n=>n>NatDexMoves.Last))
                    {
                        string name=LegendsTimeline(id);
                        string pack="arc/"+name.Replace("/","")+".trpak";
                        foreach (var member in za.Members(n=>n==pack))
                        {
                            if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                            string ext=member.hash==TrinityArchive.Hash(name) ? ".trtml" :
                                member.data.AsSpan().StartsWith(ParticleMagic) ? ".ptcl" : ".data";
                            Store("ZA",member.hash.ToString("x16")+ext,member.data);
                        }
                    }
                }
                if (output!=null && keys.Contains(920))
                {
                    try { WriteNihil(za,Path.Combine(output,"Moves"),report); }
                    catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is InvalidDataException or InvalidOperationException or FileNotFoundException or KeyNotFoundException))
                    {
                        File.Delete(Path.Combine(output,"Moves","ZA","920.shot"));
                        SourceFiles.Skipped(report,"Incomplete Nihil Light resources. "+SourceFiles.Why(ex));
                    }
                }
                if (output!=null && zaRoot!=null)
                {
                    // Z-A resolves skill sounds outside the virtual animation
                    // timeline. Match names against actual HIRC events first.
                    string dir=Path.Combine(zaRoot,"romfs/audio/wwise/bin/Switch");
                    string file=Path.Combine(dir,"PM_SKILLS.bnk");
                    if (File.Exists(file))
                    {
                        try
                        {
                            var bank=new NatDexVoice.Bank(file);
                            var names=keys.Where(n=>n>NatDexMoves.Last)
                                .SelectMany(n=>Enumerable.Range(0,100).Select(i=>FormattableString.Invariant($"PLAY_EW{n:D4}_{i:D2}")))
                                .Where(n=>bank.Nodes.TryGetValue(NatDexVoice.Hash(n),out var node) && node.type==4).ToHashSet();
                            if (keys.Contains(920)) names.Add("START_EW_CMN_READY_15");
                            Audio("ZA",dir,new Dictionary<string,HashSet<string>> { ["PM_SKILLS"]=names });
                        }
                        catch (InvalidDataException) { report("Unreadable Legends Z-A skill bank."); }
                    }
                }
                report($"Legends Z-A move sources found for {keys.Length} primary timelines " +
                    $"({keys.Count(id=>id>NatDexMoves.Last)} beyond Scarlet/Violet).");
            }
        }

        // The model skeleton contains joints. Battle attachments live in
        // a separate skeleton selected by the same stance as the motion.
        internal static string LocatorPath(string folder,int stance=0)
            => $"pokemon/data/{folder.Substring(0,6)}/{folder}/locators/{folder}_{stance}0000_eff.trskl";

        // The four active masks have their own config and effect joints (including
        // eff_mask_center01). Their icon references identify the matching body.
        internal static string ActiveMaskFolder(int species,int form,string body) =>
            species==1017 && (uint)form<4 && body==$"pm1120_{11+form}_00" ? $"pm1120_{15+form}_00" : null;

        // Terastal and Stellar Terapagos use stance 2. A base-form clip
        // in stance 0 must not displace the form's own rig or its joints.
        internal static IEnumerable<(string folder,int mode)> MotionSources(string form,string basis)
        {
            foreach (string folder in new[]{form,basis}.Distinct())
                if (folder!=null)
                    for (int mode=0;mode<3;mode++)
                        yield return (folder,mode);
        }

        internal static int LocatorStance(string folder,int preferred,Func<string,bool> has)
        {
            if (has(LocatorPath(folder,preferred))) return preferred;
            for (int i=0;i<3;i++)
                if (i!=preferred && has(LocatorPath(folder,i))) return i;
            return preferred;
        }

        // Prefer the form's own battle stance, then its other complete takes.
        // Never borrow just the loop or end from a different rig or stance.
        internal static (string stem,int mode)? DownSource(string form,string basis,int stance,Func<string,bool> has)
        {
            foreach (string folder in new[]{form,basis}.Distinct())
            {
                if (folder==null) continue;
                string stem=$"pokemon/data/{folder.Substring(0,6)}/{folder}/{folder}";
                if (!has(stem+".trskl")) continue;
                foreach (int mode in Enumerable.Range(0,3).OrderBy(m=>m==stance ? 0 : 1))
                    if (TrinityBattleModel.DownClips.All(x=>has(stem+"_"+mode+x.name+".tranm")))
                        return (stem,mode);
            }
            return null;
        }

        // Z-A keeps the same files under "ik_". With fill, a form that already has a locator skeleton (Scarlet/Violet's,
        // written first) keeps all of its files, and the others gain only what they lack: the battle model can come from
        // Z-A where Scarlet/Violet has no such form.
        internal static int WriteLocators(TrinityArchive source,string moves,Func<bool> cancelled=null,string prefix="",bool fill=false,Action<string> say=null)
        {
            string directory=Path.Combine(moves,"Locators");
            Directory.CreateDirectory(directory);
            int count=0;
            var catalog=TrinityModel.Catalog(source,prefix);
            bool Has(string path)=>source.Has(prefix+path);
            byte[] Read(string path)=>source.Read(prefix+path);
            foreach (var entry in catalog)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                var (species,form)=entry.Key;
                try
                {
                    string target=Path.Combine(directory,$"{species}_{form}");
                    if (fill && File.Exists(target+".trskl")) continue;
                    var clips=new List<(TrinityBattleModel.Role,byte[],byte[],byte[])>();
                    string config=$"pokemon/data/{entry.Value.Substring(0,6)}/{entry.Value}/{entry.Value}.trpokecfg";
                    int stance=0;
                    catalog.TryGetValue((species,0),out string basis);
                    foreach (var (folder,mode) in MotionSources(entry.Value,basis))
                    {
                        string stem=$"pokemon/data/{folder.Substring(0,6)}/{folder}/{folder}";
                        byte[] rig=null;
                        foreach (var (role,name) in TrinityBattleModel.MoveClips)
                        {
                            if (clips.Any(c=>c.Item1==role)) continue;
                            string file=stem+"_"+mode+name+".tranm";
                            // Never splice a loop or finish from a different stance.
                            if (TrinityBattleModel.RangePhase(role) &&
                                !TrinityBattleModel.MoveClips.Where(x=>TrinityBattleModel.RangePhase(x.role))
                                    .All(x=>Has(stem+"_"+mode+x.name+".tranm"))) continue;
                            if (!Has(file) || !Has(stem+".trskl")) continue;
                            if (clips.Count==0) stance=mode;
                            rig??=Read(stem+".trskl");
                            string paired=Path.ChangeExtension(file,"tracm");
                            clips.Add((role,rig,Read(file),Has(paired) ? Read(paired) : Array.Empty<byte>()));
                        }
                    }
                    stance=LocatorStance(entry.Value,stance,Has);
                    // Only Violet's authored faint tracks use this supplement. A
                    // later Z-A locator fill must not replace it with a different take.
                    if (prefix.Length==0 && DownSource(entry.Value,basis,stance,Has) is { } down)
                    {
                        var rig=Read(down.stem+".trskl");
                        foreach (var (role,name) in TrinityBattleModel.DownClips)
                        {
                            string file=down.stem+"_"+down.mode+name+".tranm";
                            string paired=Path.ChangeExtension(file,"tracm");
                            clips.Add((role,rig,Read(file),Has(paired) ? Read(paired) : Array.Empty<byte>()));
                        }
                    }
                    if (Has(config) && !(fill && File.Exists(target+".size")))
                        File.WriteAllBytes(target+".size",new[]{(byte)TrinityTimeline.ActorSize(Read(config)),(byte)stance});
                    string path=LocatorPath(entry.Value,stance);
                    if (Has(path))
                    {
                        File.WriteAllBytes(target+".trskl",Read(path));
                        count++;
                    }
                    if (clips.Count>0 && !(fill && File.Exists(target+".lmotion")))
                    {
                        using var output=File.Create(target+".lmotion");
                        TrinityBattleModel.WriteMotions(output,clips);
                    }
                    if (prefix.Length==0 && ActiveMaskFolder(species,form,entry.Value) is string mask &&
                        !catalog.ContainsKey((species,form+4)))
                    {
                        string active=Path.Combine(directory,$"{species}_{form+4}");
                        string cfg=$"pokemon/data/{mask.Substring(0,6)}/{mask}/{mask}.trpokecfg";
                        int mode=LocatorStance(mask,stance,Has);
                        string locator=LocatorPath(mask,mode);
                        if (!Has(cfg) || !Has(locator)) continue;
                        File.WriteAllBytes(active+".trskl",Read(locator));
                        File.WriteAllBytes(active+".size",new[]{(byte)TrinityTimeline.ActorSize(Read(cfg)),(byte)mode});
                        if (File.Exists(target+".lmotion")) File.Copy(target+".lmotion",active+".lmotion",true);
                        count++;
                    }
                }
                catch (Exception e) when (say!=null && SourceFiles.IsFile(e))
                { SourceFiles.Left(say,$"attack motions of {SourceFiles.Mon(species,form)}",e); }
            }
            return count;
        }

        // Tinkaton supplies the hammer in its own attack clip. The generic
        // scene instead creates a separate hammer for a copied attack.
        internal static bool HammerOwner(int id,int species,int form)=>id==893 && species==959 && form==0;

        // These timelines animate the user's own rig through the three
        // range phases. A copied move still uses the generic scene.
        internal static bool RangeOwner(int id,int species,int form)=>(id,species,form) switch
        {
            (874,1000,0) or (901,901,_) or (902,1013,_) or (905,1018,0) or
            (906,1024,1) or (907,1019,0) or (909,1021,0)=>true,
            _=>false
        };

        // Only select an owner scene if all of its animation keys can be
        // satisfied. This preserves the generic scene for copies and for
        // existing installations without the directional sidecar clips.
        // The species and forms are Violet's own: it
        // compares the displayed battler, so a transformed user is an owner too.
        internal static bool OwnerScene(int id,int species,int form,bool boosted,Func<MoveRole,bool> has)
        {
            if (HammerOwner(id,species,form)) return has(MoveRole.Special) && has(MoveRole.Strike2);
            if (id==907 && boosted)
                return species==1019 && form==0 && has(MoveRole.Direction1) &&
                    has(MoveRole.Direction2) && has(MoveRole.Direction3);
            if (RangeOwner(id,species,form))
                return has(MoveRole.RangeStart) && has(MoveRole.RangeLoop) && has(MoveRole.RangeEnd);
            return (id,species,form) switch {
                (862,998,0) or (910,1022,0)=>has(MoveRole.Strike2),
                (906,1024,2) or (908,1020,0) or (911,1023,0)=>has(MoveRole.Special),
                (870,908,0) or (871,911,0) or (872,914,0) or (919,1025,0)=>has(MoveRole.Direction1),
                // Every mask, Terastallized (4-7) or not. MaskScene picks the timeline.
                (904,1017,>=0 and <=7)=>has(MoveRole.Direction1),
                (878,1007,0) or (879,1008,0)=>has(MoveRole.Direction1) && has(MoveRole.Direction2),
                _=>false
            };
        }

        // The animated Order Up model belongs to Tatsugiri. Its move
        // timeline number is one-based, but the model's form is zero-based.
        internal static bool CommanderSurface(int species,int form,int partnerForm) =>
            species==978 && (uint)partnerForm<3 && form==partnerForm;

        // Violet gives Salt Cure and Syrup Bomb separate turn-end scenes.
        // The rare syrup is selected by the original user, even on later
        // turns when a different battler may be facing the marked target.
        internal static bool RareSyrup(int species,bool shiny)=>shiny && species is 1011 or 1019;

        // The battle simulation decides how many strikes land. The first
        // Population Bomb timeline contains the wind-up, the others do not.
        // Violet's wazaeffect table lists a move's timelines as path, path2..path19.
        // Raging Bull's battle handler picks one of eight: 2 for a
        // Fighting-, 4 for a Fire- and 6 for a Water-type hit, plus 1 when it
        // breaks a screen. The type is the hit's, not the user's breed.
        internal static int RagingBullScene(int moveType,bool screenBroken)=>
            (moveType switch { 1=>2, 9=>4, 10=>6, _=>0 }) | (screenBroken ? 1 : 0);

        static string RagingBullVariant(int scene)=>
            ((scene>>1) switch { 1=>"_fighting", 2=>"_fire", 3=>"_water", _=>"" })+((scene&1)!=0 ? "_barrierbreak" : "");

        // Violet maps Ogerpon's forms 0-3 and their Terastallized 4-7 alike.
        static string MaskScene(int form)=>(form&3) switch { 1=>"_water", 2=>"_fire", 3=>"_rock", _=>"_grass" };

        internal static string TimelinePath(int id,int continuation,bool release=false,bool boosted=false,bool ownRange=false,int teraType=-1,
            int ownerForm=-1,int commanderForm=-1,bool residual=false,bool rareSyrup=false,int scene=0)
        {
            if (RaidScenes.Is(id)) return RaidScenes.Timeline(id);
            string key="ew"+id.ToString("D4",CultureInfo.InvariantCulture);
            if (residual && id is not (864 or 903)) return null;
            int hits=id switch { 860=>10,799=>5,813 or 818 or 865=>3,751 or 814 or 888 or 911=>2,_=>0 };
            if (hits>0 && (uint)continuation>=hits) return null;
            // The damage sequence needs the firing track. The unsuffixed
            // Electro Shot timeline contains only the preparation turn.
            string variant=id switch
            {
                864 when residual=>"_turn",
                903 when residual=>rareSyrup ? "_turn_rare" : "_turn",
                903 when rareSyrup=>"_rare",
                _ when hits>0=>"_"+(continuation+1).ToString(CultureInfo.InvariantCulture),
                // A battler without a Tera state uses the Normal scene.
                851=>"_"+BlastVariant(teraType),
                873=>RagingBullVariant(scene),
                904=>ownRange ? MaskScene(ownerForm) : "",
                // The three Commander timelines each bind a different Tatsugiri
                // model variant, in form order. The plain scene has no partner.
                856 when (uint)commanderForm<3=>"_poke_only"+(commanderForm+1).ToString(CultureInfo.InvariantCulture),
                // Violet's owner table assigns 906 to Terapagos.
                // _poke_only_2 is the spread scene (DEF01..05). A copied move
                // still uses _1 even when its user has the Stellar type.
                906=>ownRange && ownerForm==2 ? "_2" : "_1",
                907=>boosted ? "_2" : "_1",
                800 or 905 when release=>"_attack",
                _=>""
            };
            if (ownRange && id!=904) variant="_poke_only"+variant;
            return $"effect/battle_ew/{key}/{key}{variant}.trtml";
        }

        // The first Misty Explosion scene contains the field blast and
        // camera reset. The target's sound, flinch, particles and gauge
        // update are all in the separate bomb timeline in the same pack.
        internal static string VioletImpact(int id)=>id==802
            ? "effect/battle_ew/ew0802/ew0802_bomb.trtml" : null;

        // All Tera Blast variants share scene object names. Filter by
        // resource stem before checking for ambiguous bindings.
        // Stellar (19) has its own scene, ew0851_18 (audit T05), as Resolve's variant folder already says.
        internal static string BlastVariant(int type) =>
            (type is >=0 and <=17 ? type : type==19 ? 18 : 0).ToString("D2",CultureInfo.InvariantCulture);

        internal static bool MatchesParticle(int move,string path,int teraType=-1) =>
            move!=851 || Path.GetFileName(path).StartsWith("ew0851_"+BlastVariant(teraType)+"_",StringComparison.Ordinal);

        internal static int Move(string pack)
        {
            if (RaidScenes.Pack(pack) is var raid && raid>0) return raid;
            if (!pack.StartsWith(Prefix,StringComparison.Ordinal) || pack.Length<Prefix.Length+4 ||
                !int.TryParse(pack.AsSpan(Prefix.Length,4),NumberStyles.None,CultureInfo.InvariantCulture,out int id))
                return -1;
            return id;
        }

        // Trinity stores several FlatBuffer types without file identifiers.
        // A battle timeline has a track vector, duration and battle command.
        internal static bool IsTimeline(byte[] data)
        {
            if (data.Length<32) return false;
            int root=BitConverter.ToInt32(data,0);
            if (root<8 || root>data.Length-12) return false;
            long v=(long)root-BitConverter.ToInt32(data,root);
            if (v<4 || v>data.Length-8 || BitConverter.ToUInt16(data,(int)v)<8 ||
                BitConverter.ToUInt16(data,(int)v+4)!=4 || BitConverter.ToUInt16(data,(int)v+6)!=8)
                return false;
            return data.AsSpan().IndexOf(BattleCommand)>=0;
        }

        internal static ulong Resolve(string path,HashSet<ulong> available)
        {
            ulong hash=TrinityArchive.Hash(path);
            if (available.Contains(hash)) return hash;
            // The Stellar scene names a variant folder. Its particles are
            // stored under the base folder with the variant in the filename.
            const string variant="effect/battle_ew/ew0851_18/";
            if (path.StartsWith(variant+"ew0851_18_",StringComparison.Ordinal))
            {
                hash=TrinityArchive.Hash("effect/battle_ew/ew0851/"+path.Substring(variant.Length));
                if (available.Contains(hash)) return hash;
            }
            throw new InvalidDataException("Missing move resource "+path);
        }

        static void Bind(TrinityTable node,string target,int depth,List<(string target,string resource)> bindings)
        {
            if (depth>64) throw new InvalidDataException("Invalid move scene depth");
            string component=node.Text(0);
            if (component=="trinity_SceneObject") target=new TrinityTable(node.Blob(1)).Text(0);
            if (component is "trinity_ParticleComponent" or "trinity_ModelComponent" or "trinity_AnimationComponent")
                bindings.Add((target,new TrinityTable(node.Blob(1)).Text(0)));
            foreach (var child in node.Children(2)) Bind(child,target,depth+1,bindings);
        }

        static int ValidateShaders(byte[] data)
        {
            var bank=new TrinityParticles(data);
            int count=bank.Programs().Count();
            foreach (var emitter in bank.Emitters.SelectMany(parent=>parent.Children.Prepend(parent)))
                if ((uint)emitter.ShaderIndex>=(uint)count)
                    throw new InvalidDataException("Unresolved particle shader");
            return count;
        }

        // Model effects live in the global shader pack, outside the move's
        // particle banks. Preserve both words of the variation key. The second
        // chooses the render pass and UV layout at draw time.
        internal static IEnumerable<(string material,int program,int pass)> EffectPrograms(
            TrinityTable shader,TrinityTable materials)
        {
            if (shader.Text(0)!="Effect" || shader.Text(1)!="effect.bnsh")
                throw new InvalidDataException("Unexpected move model shader");
            int count=shader.Count(4);
            if (count==0 || count%2!=0) throw new InvalidDataException("Invalid effect key table");
            foreach (var material in materials.Children(1))
            {
                var technique=material.Child(1,0);
                if (technique.Text(0)!="Effect") continue;
                var options=technique.Children(1).ToDictionary(v=>v.Text(0),v=>v.Text(1));
                int key=0;
                foreach (var field in shader.Children(2))
                {
                    int value=field.U8(2);
                    if (options.TryGetValue(field.Text(0),out string selected))
                    {
                        // Older unlit materials use the Boolean spelling.
                        if (field.Text(0)=="RefractionMode" && selected=="False") selected="Disable";
                        value=field.Children(1).Select(x=>x.Text(0)).ToList().IndexOf(selected);
                    }
                    int mask=field.Int(6),shift=field.U8(5);
                    if (value<0 || shift>30 || mask==0 || ((value<<shift)&~mask)!=0)
                        throw new InvalidDataException("Invalid effect option "+field.Text(0));
                    key|=value<<shift;
                }
                bool found=false;
                for (int i=0;i<count/2;i++)
                {
                    ulong pair=shader.Hash(4,i);
                    if ((int)pair!=key) continue;
                    found=true;
                    yield return (material.Text(0),i,(int)(pair>>32));
                }
                if (!found) throw new InvalidDataException("Missing effect shader variant");
            }
        }

        static string MoveDirectory(string path)
        {
            const string prefix="effect/battle_ew/ew";
            if (path.StartsWith(prefix,StringComparison.Ordinal) && path.Length>prefix.Length+4 &&
                int.TryParse(path.Substring(prefix.Length,4),NumberStyles.None,CultureInfo.InvariantCulture,out int id)
                && (GalarMove(id) || id is >=NatDexMoves.First and <=NatDexMoves.Last)) return id.ToString(CultureInfo.InvariantCulture);
            throw new InvalidDataException("Invalid move model directory");
        }

        internal static int PrepareEffects(TrinityArchive archive,string folder,IEnumerable<string> models)
        {
            const string prefix="system_resource/gfx2/shader/NX64/env_titan/special/effect.";
            if (!archive.Has(prefix+"trsha") || !archive.Has(prefix+"bnsh")) return 0;
            var shader=new TrinityTable(archive.Read(prefix+"trsha"));
            byte[] bank=archive.Read(prefix+"bnsh");
            if (bank.Length<136 || Encoding.ASCII.GetString(bank,0,4)!="BNSH" ||
                BitConverter.ToInt32(bank,28)!=bank.Length || BitConverter.ToInt32(bank,124)!=shader.Count(4)/2)
                throw new InvalidDataException("Invalid move effect shader archive");
            int total=0;
            foreach (string model in models.Distinct())
            {
                string path=Path.ChangeExtension(model,"trmtr");
                if (!archive.Has(path)) continue;
                var bindings=EffectPrograms(shader,new TrinityTable(archive.Read(path))).ToList();
                if (bindings.Count==0) continue;
                string move=MoveDirectory(model);
                string directory=Path.Combine(folder,move);
                Directory.CreateDirectory(directory);
                File.WriteAllBytes(Path.Combine(directory,"effect.bnsh"),bank);
                using var writer=new BinaryWriter(File.Create(Path.Combine(directory,TrinityArchive.Hash(path).ToString("x16")+".effect")));
                writer.Write(bindings.Count);
                foreach (var b in bindings)
                {
                    writer.Write(b.material);
                    writer.Write(b.program);
                    writer.Write(b.pass);
                }
                total+=bindings.Count;
            }

            return total;
        }

        // Star bosses have a separate prop rig and trainer. The ordinary
        // Revavroom model does not contain the chassis or its mount points.
        internal static (string rider,string paint) StarTeam(int move)=>move switch {
            896=>("tr0280_fire",""),897=>("tr0320_eviil","_00"),898=>("tr0300_poison","_03"),
            899=>("tr0290_battle","_02"),900=>("tr0310_mr","_01"),
            _=>throw new ArgumentOutOfRangeException(nameof(move))
        };

        internal static (TrinityMotion motion,float sample) StarPose(Dictionary<string,TrinityMotion> clips,
            int frame,int start,int stop)
        {
            var motion=clips["idle"];
            double seconds=frame/60.0;
            if (frame>=start && frame<stop && clips.TryGetValue("attack",out var active))
            {
                seconds=(frame-start)/60.0;
                motion=active;
            }
            else if (frame>=start && clips.TryGetValue("start",out var entry))
            {
                seconds=(frame-start)/60.0;
                if (frame>=stop)
                {
                    seconds=(frame-stop)/60.0;
                    var exit=clips["end"];
                    if (seconds<exit.Duration) motion=exit;
                    else seconds-=exit.Duration;
                }
                else if (seconds<entry.Duration) motion=entry;
                else
                {
                    seconds-=entry.Duration;
                    motion=clips["loop"];
                }
            }
            double duration=motion.Duration;
            return (motion,duration>0 ? (float)(seconds*motion.Fps)%(motion.Frames-1) : 0f);
        }

        internal const string BattleRimFile="battle.rim";

        // Violet's deferred light pass scales a rim by mix(1, N.y/2 + 1/2, Decay) (system/light variant 0), Decay being the
        // light record's rim Decay (Power is clamped to 0..100, Decay to 0..1).
        // Battles in the open world light their Pokemon with Paldea's field packs (env/spl/*): the decay of their rim_6
        // record. Every pack must agree; the one value is written for the move playback (PcMovePlayback.SampleActorRims).
        internal static float WriteBattleRim(TrinityArchive source,string moves)
        {
            var found=new HashSet<float>();
            foreach (var (_,_,data) in source.Members(n=>n.StartsWith("arc/envspl",StringComparison.Ordinal) &&
                n.EndsWith(".trlgt.trpak",StringComparison.Ordinal)))
            {
                if (data.AsSpan().StartsWith("BNTX"u8)) continue;              // the packs' textures
                var light=new TrinityTable(data);
                foreach (var group in light.Children(1).Where(g=>g.Text(0)=="rim_6" && g.Text(1)=="Rim"))
                    foreach (var key in group.Children(3).Where(k=>k.Text(0)=="Decay"))
                        found.Add((float)key.Floats(1,1)[0]);
            }
            if (found.Count!=1 || found.Single() is not (>=0f and <=1f))
                throw new InvalidDataException($"Open-world rim decay: {found.Count} values");
            float decay=found.Single();
            File.WriteAllBytes(Path.Combine(moves,BattleRimFile),BitConverter.GetBytes(decay));
            return decay;
        }

        internal static void WriteStarmobile(TrinityArchive source,string moves,Func<bool> cancelled)
        {
            var folder=Path.Combine(moves,"Starmobile");
            foreach (var actor in new[]{"ob0009_dbase","ob0010_dflags","ob0011_dflagl","ob0012_speaker",
                "ob0013_dhadou","ob0014_dougil","ob0015_dougir","ob0016_dmirror","ob0017_dframe",
                "ob0018_dwooferl","ob0019_dwooferr","ob0020_dball","ob0021_dbalr"}
                .Concat(Enumerable.Range(896,5).Select(i=>StarTeam(i).rider)))
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                bool rider=actor.StartsWith("tr",StringComparison.Ordinal);
                bool chassis=actor=="ob0009_dbase";
                string stem=actor.Substring(0,6)+"_00";
                string key=(rider ? "uq/" : "ob/")+actor+"/";
                string src="chara/model_"+key;
                string anim="chara/motion_"+key+stem+"_";
                string dst=Path.Combine(folder,actor);
                Directory.CreateDirectory(dst);
                foreach (var ext in new[]{"trskl","trmsh","trmbf"})
                    File.WriteAllBytes(Path.Combine(dst,ext),source.Read(src+stem+"."+ext));
                foreach (var paint in new[]{"","_00","_01","_02","_03"})
                {
                    if (rider && paint!="") continue;
                    var path=src+stem+paint+".trmtr";
                    if (paint!="" && !source.Has(path)) continue;
                    var materials=source.Read(path);
                    File.WriteAllBytes(Path.Combine(dst,"trmtr"+paint),materials);
                    var model=TrinityModel.Load(ext=>ext=="trmtr" ? materials : File.ReadAllBytes(Path.Combine(dst,ext)));
                    foreach (string file in model.Surfaces.Values.SelectMany(s=>s.Maps)
                        .Where(m=>m.Key is "BaseColorMap" or "LayerMaskMap" or "BodyLayer" or "EmissionColorMap")
                        .Select(m=>m.Value.File).Distinct())
                    {
                        // Maps can point into the game's shared material folder.
                        // Only the hash is used as a local output name.
                        string asset=file.StartsWith("../../share/",StringComparison.Ordinal)
                            ? "chara/"+file.Substring(6) : src+file;
                        string texture=Path.Combine(dst,TrinityArchive.Hash(file).ToString("x16")+".bntx");
                        if (source.Has(asset) && !File.Exists(texture)) File.WriteAllBytes(texture,source.Read(asset));
                    }
                }
                void Motion(string file,string name,bool required)
                {
                    if (!required && !source.Has(anim+file+".tranm")) return;
                    var data=source.Read(anim+file+".tranm");
                    _=new TrinityMotion(data,true);
                    File.WriteAllBytes(Path.Combine(dst,name+".tranm"),data);
                    if (source.Has(anim+file+".tracm"))
                    {
                        var material=source.Read(anim+file+".tracm");
                        _=new TrinityBattleModel.MaterialClip(material);
                        File.WriteAllBytes(Path.Combine(dst,name+".tracm"),material);
                    }
                }
                bool smallFlags=actor=="ob0010_dflags";
                bool bodyTrack=rider || chassis || smallFlags || actor=="ob0011_dflagl";
                foreach (string side in smallFlags ? new[]{"_l","_r"} : new[]{""})
                {
                    bool ball=actor is "ob0020_dball" or "ob0021_dbalr";
                    string idle=rider ? "02613_adventwait01_loop" : ball ? "08330_battle_loop01" : "00001_battlewait01_loop";
                    Motion(idle+side,"idle"+side,bodyTrack || ball);
                    if (!bodyTrack)
                    {
                        if (!ball) Motion("08330_battle_loop01","attack",false);
                        continue;
                    }
                    string prefix=rider ? "0242" : "0042";
                    Motion(prefix+"0_attack03_start"+side,"start"+side,true);
                    Motion(prefix+"1_attack03_loop"+side,"loop"+side,true);
                    Motion(prefix+"2_attack03_end"+side,"end"+side,true);
                }
            }
        }

        internal static bool VioletMove(int id,HashSet<int> gen9) => GalarMove(id) || gen9.Contains(id) || RaidScenes.Is(id);

        /// <summary>only: writes the scenes of these ids (moves and RaidScenes) and nothing else, into a National Dex that has the rest (NatDexImport.Add).</summary>
        internal static void Write(TrinityArchive archive,string root,string dir,string template,Action<string> say,Func<bool> cancelled,HashSet<int> gen9,ImportSteps steps,Func<int,bool> only=null)
        {
            string folder=Path.Combine(dir,"Moves");
            Directory.CreateDirectory(folder);
            string[] scenes=steps.Do("scenes of Scarlet/Violet",()=>WriteScenes(archive,root,folder,say,cancelled,gen9,only)).Split('\t');
            if (scenes[0].Length==0) return;
            var timelines=scenes[0].Split(',').Select(int.Parse).ToArray();
            if (TrinityPresentation.CompileMove!=null)
            {
                int compiled=0;
                foreach (int id in timelines)
                {
                    if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                    NatDexImport.Progress?.Did("shaders 1",compiled,timelines.Length);
                    say($"Compiling move shaders {++compiled}/{timelines.Length}");
                    try { steps.Do("shaders "+id,()=>{ MoveBundleUpgrade.CompileMove(template,Path.Combine(folder,id.ToString(CultureInfo.InvariantCulture))); return null; }); }
                    catch (InvalidDataException ex) when (GalarMove(id) || RaidScenes.Is(id))
                    {
                        // A secondary presentation cannot invalidate the main import.
                        say($"SV alternate move {id} unavailable: {SourceFiles.Why(ex)}");
                    }
                }
            }
            else say("Move shader compiler absent. Original particle programs retained.");
            steps.Do("sounds of Scarlet/Violet",()=>{ WriteSounds(root,folder,scenes.Skip(1),say,cancelled); return null; });
        }

        // What the scenes share: the skeletons, the Starmobiles' attacks, the rim light.
        static void WriteShared(TrinityArchive archive,string folder,Action<string> say,Func<bool> cancelled,HashSet<int> gen9)
        {
            say($"SV battle locator skeletons: {WriteLocators(archive,folder,cancelled,say:say)}");
            if (gen9.Count>0 && archive.Has("chara/model_ob/ob0009_dbase/ob0009_00.trmdl"))
            {
                try { WriteStarmobile(archive,folder,cancelled); }
                catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException or KeyNotFoundException))
                {
                    if (SourceFiles.IsFile(ex)) SourceFiles.Left(say,"the Starmobiles' attacks",ex);
                    else SourceFiles.Skipped(say,$"Incomplete Starmobile media: {SourceFiles.Why(ex)}");
                }
            }
            try { say($"SV battle rim decay: {WriteBattleRim(archive,folder)}"); }
            catch (Exception ex) when (!SourceFiles.Stops(ex) && (ex is IOException or InvalidDataException or ArgumentException or OverflowException))
            {
                File.Delete(Path.Combine(folder,BattleRimFile));
                SourceFiles.Skipped(say,$"No SV battle rim decay: {SourceFiles.Why(ex)}");
            }
        }

        // The files of the moves' scenes. The moves that have one, then (behind tabs) the sound events they ask for.
        static string WriteScenes(TrinityArchive archive,string root,string folder,Action<string> say,Func<bool> cancelled,HashSet<int> gen9,Func<int,bool> only)
        {
            var select=only ?? (id=>VioletMove(id,gen9));
            if (only==null) WriteShared(archive,folder,say,cancelled,gen9);
            var events=new SortedSet<string>(StringComparer.Ordinal);
            var timelines=new HashSet<int>();
            var assets=new HashSet<ulong>();
            var scenes=new Dictionary<string,List<(string target,string resource)>>();
            int sequences=0, cues=0, particles=0, shaders=0;
            // Keep the original path hashes. A pack's representative filename
            // can be a model, texture or scene instead of its timeline.
            var damaged=new HashSet<int>();
            void Lost(int id,Exception e) { damaged.Add(id); SourceFiles.Left(say,$"the scene of move {id}",e); }
            foreach (var member in archive.Members(name => select(Move(name)),(name,e)=>Lost(Move(name),e)))
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                int id=Move(member.name);
                string target=Path.Combine(folder,id.ToString(CultureInfo.InvariantCulture));
                Directory.CreateDirectory(target);
                if (!assets.Add(member.hash)) throw new InvalidDataException("Duplicate move resource");
                string stem=Path.Combine(target,member.hash.ToString("x16"));
                string ext=".bin";
                if (IsTimeline(member.data))
                {
                    var timeline=new TrinityTimeline(member.data);
                    foreach (var cue in timeline.Events)
                        if (cue.Command is "Audio/PostEventAtObject" or "Audio/PostEventAtObjectLocation" ||
                            RaidScenes.Is(id) && cue.Command=="Audio/PostEventGlobal" && cue.Name("EventName").StartsWith("PLAY_",StringComparison.Ordinal))
                            events.Add(cue.Name("EventName"));
                    cues+=timeline.Events.Count;
                    timelines.Add(id);
                    sequences++;
                    ext=".trtml";
                }
                else if (member.data.AsSpan().StartsWith(ParticleMagic))
                {
                    // The shader variations and texture banks use relative
                    // pointers inside VFXB. Keep the container intact.
                    shaders+=ValidateShaders(member.data);
                    particles++;
                    ext=".ptcl";
                }
                else if (member.data.AsSpan().IndexOf(SceneObject)>=0)
                {
                    var bindings=new List<(string target,string resource)>();
                    foreach (var node in new TrinityTable(member.data).Children(4))
                        Bind(node,"",0,bindings);
                    scenes.Add(stem,bindings);
                    ext=".trsot";
                }
                File.WriteAllBytes(stem+ext,member.data);
            }
            for (int id=RaidScenes.First;id<=RaidScenes.End;id++)
            {
                if (!select(id)) continue;
                string raid=Path.Combine(folder,id.ToString(CultureInfo.InvariantCulture));
                if (!timelines.Contains(id) && id==RaidScenes.WildBreaks) { say("These files of Scarlet/Violet have no scene of a wild Pokémon's breaking crystal."); continue; }
                if (!timelines.Contains(id)) { if (damaged.Add(id)) SourceFiles.Skipped(say,$"No raid scene {RaidScenes.Timeline(id)}"); continue; }
                if (RaidScenes.CheerBindings(id) is {Count:>0} cheer) scenes.Add(Path.Combine(raid,"cheer"),cheer);
                // (by its beginning: on Windows GetDirectoryName writes each / of the path as \, and then no scene was found)
                foreach (string scene in scenes.Keys.Where(k=>k.StartsWith(raid+Path.DirectorySeparatorChar,StringComparison.Ordinal)).ToList())
                {
                    scenes[scene]=RaidScenes.Borrow(archive,raid,scenes[scene]);
                    foreach (var binding in scenes[scene]) assets.Add(TrinityArchive.Hash(binding.resource));
                }
            }
            // Resolve after the last pack. An effect can be shared across
            // scenes, and a scene can address one particle bank several times.
            foreach (var scene in scenes)
            {
                using var writer=new BinaryWriter(File.Create(scene.Key+".bindings"));
                writer.Write(scene.Value.Count);
                foreach (var binding in scene.Value)
                {
                    writer.Write(binding.target);
                    writer.Write(binding.resource);
                    writer.Write(Resolve(binding.resource,assets));
                }
            }
            foreach (int id in gen9.OrderBy(i=>i))
                if (select(id) && !timelines.Contains(id) && damaged.Add(id))
                    SourceFiles.Left(say,$"the scene of move {id}",SourceFiles.Absent($"the timeline of move {id} in {SourceFiles.Place(Path.Combine(root,"romfs/arc/data.trpfs"))}"));
            // (the game plays no scene of a move without its files)
            timelines.ExceptWith(damaged);
            foreach (int id in damaged)
            {
                string half=Path.Combine(folder,id.ToString(CultureInfo.InvariantCulture))+Path.DirectorySeparatorChar;
                foreach (string scene in scenes.Keys.Where(k=>k.StartsWith(half,StringComparison.Ordinal)).ToList()) scenes.Remove(scene);
                if (Directory.Exists(half)) Directory.Delete(half,true);
            }
            if (timelines.Count==0) return "";
            var models=scenes.Values.SelectMany(items=>items).Select(item=>item.resource)
                .Where(path=>path.EndsWith(".trmdl",StringComparison.Ordinal));
            if (timelines.Contains(856))
                try { say($"Order Up material programs: {OrderUpMaterials.Write(archive,Path.Combine(folder,"856"))}"); }
                catch (Exception e) when (SourceFiles.IsFile(e)) { SourceFiles.Left(say,"Tatsugiri's colours in the scene of move 856",e); }
            try { say($"SV model effect bindings: {PrepareEffects(archive,folder,models)}"); }
            catch (Exception e) when (SourceFiles.IsFile(e)) { SourceFiles.Left(say,"shaders of some move scenes",e); }
            say($"SV move resources: {assets.Count} files, {sequences} timelines, {cues} cues, {scenes.Count} scenes, {particles} particle banks, {shaders} shader programs.");
            return string.Join('\t',events.Prepend(string.Join(',',timelines.OrderBy(n=>n))));
        }

        static void WriteSounds(string root,string folder,IEnumerable<string> events,Action<string> say,Func<bool> cancelled)
        {
            string audio=Path.Combine(root,"romfs/audio/wwise/bin/Switch"), bank=Path.Combine(audio,"PM_SKILLS.bnk");
            if (!File.Exists(bank))
            {
                SourceFiles.Left(say,"sounds of Scarlet/Violet's moves",SourceFiles.Absent(SourceFiles.Place(bank)));
                return;
            }
            var skills=new NatDexVoice.Bank(bank);
            foreach (string file in new[]{"Stream.pck","SDC0.pck","SDC2.pck"})
                skills.Package(Path.Combine(audio,file),say,file=="Stream.pck" ? "some sounds of Scarlet/Violet's moves" : null);      // (SDC: the expansion's)
            string sounds=Path.Combine(folder,"Audio");
            Directory.CreateDirectory(sounds);
            int imported=0;
            var silent=new List<string>();
            foreach (string name in events)
            {
                if (cancelled?.Invoke()==true) throw new OperationCanceledException();
                (byte[] action,byte[] sound,byte[] media) source;
                try { source=skills.Skill(name); }
                catch (InvalidDataException e)
                {
                    // (a sound package that is not there was told; a name without a sound happens in the games)
                    if (SourceFiles.IsFile(e)) SourceFiles.Left(say,"some sounds of Scarlet/Violet's moves",e);
                    else silent.Add(name);
                    continue;
                }
                string stem=Path.Combine(sounds,NatDexVoice.Hash(name).ToString("x8"));
                File.WriteAllBytes(stem+".wem",source.media);
                File.WriteAllBytes(stem+".action",source.action);
                File.WriteAllBytes(stem+".sound",source.sound);
                imported++;
            }
            say($"SV move audio: {imported} original skill events.");
            if (silent.Count>0) say($"Without their sound: {silent.Count} skill events ({string.Join(", ",silent.Take(8))}{(silent.Count>8 ? ", ..." : "")}).");
        }
    }
}
