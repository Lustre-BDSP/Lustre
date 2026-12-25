// PC platform layer: the Scarlet/Violet move timelines' screen effects - radial blur and chromatic aberration (Title/PostEffect/
// RadialBlurEnable/Param, ChromaticAberationEnable/Param, and the Global light record's PfxRadialBlur* and PfxChromaticAberration* keys set through
// Light/SetDirectApplierFloat). The readings are documented findings of Violet's handlers and post programs
// as follows:
// - an Enable cue switches the effect on for its span (as the feedback blur's, TrinityTimeline.FeedbackTrack);
// - a Param cue eases each value it names from the value the effect has when the cue starts to the cue's value, with the cue's
//   EasingType, over the cue; a value the cue does not name stays as it is;
// - the light record starts with Intensity 0.1, Offset 0, Position (0.5, 0.5) for the radial blur (Violet's light defaults)
//   and nothing for the aberration; the radial blur takes 10 samples (no light record of the dump sets another count);
// - EnableTarget makes the blur's centre the Target actor's NodeName node projected to the screen, every frame;
// - the radial blur: d = uv - centre; w = clamp(|d * (aspect, 1)| / max(Offset, 0.001), 0, 1); the blurred colour is the mean
//   of N taps at centre + d * (1 - i * w * Intensity / N), i = 0..N-1, drawn over the picture with alpha w. With Offset 0
//   (w = 1) that is BDSP's own radial blur with intensity -Intensity / N and N samples;
// - the aberration (in the source's tone mapping): p = uv * 2 - 1, e = clamp(|p| - Offset, 0, 1) * sign(p) per axis; red is
//   read at p - e * kr, green at p - e * kg, blue at p, with kr = Intensity * 0.01 * 1.0290 / (1 - Offset) and
//   kg = Intensity * 0.01 * 0.5936 / (1 - Offset).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace PcConvert
{
    internal sealed class SvScreenPost
    {
        internal const int BlurSamples = 10;
        // The radial target's size divisor is 2.
        // Only Blur divides its viewport by that field, truncating dimensions
        // to integers. Composite keeps the full viewport.
        internal static int BlurExtent(int pixels) => Math.Max(1,pixels/2);
        // Both half-size programs hold the Switch's 16:9. The full-size blur takes the picture's own shape.
        internal static bool HalfBlur(float aspect) => Math.Abs(aspect-16f/9)<.02f;
        internal const float BlurIntensity0 = .1f, Centre0 = .5f;
        internal const float RedScale = 1.0290f, GreenScale = .5936f;

        /// <summary>The effects' values on one frame. CentreTarget/CentreNode: the actor node the centre follows (the caller
        /// projects it; CentreFrom and CentreWeight ease towards it), else Centre.</summary>
        internal struct Frame
        {
            public bool Blur, Aberration;
            public float BlurIntensity, BlurOffset, AberrationIntensity, AberrationOffset;
            public float CentreX, CentreY;
            public string CentreTarget, CentreNode;
            public float CentreFromX, CentreFromY, CentreWeight;
            public bool Any => Blur || Aberration;
        }

        sealed class Ramp
        {
            public int Start, End, Ease;
            public float? From;
            public float To;
        }

        sealed class CentreKey
        {
            public int Start, End, Ease;
            public float? X, Y;                  // explicit position (source space: y down), when Target is null
            public string Target, Node;
        }

        readonly List<(int start, int end)> blurOn = new(), aberrationOn = new();
        readonly Dictionary<string, List<Ramp>> ramps = new(StringComparer.Ordinal);
        CentreKey activeCentre;
        (float x,float y) centreOrigin;
        readonly List<CentreKey> centres = new();

        internal bool Active => HasBlur || HasAberration;
        internal bool HasAberration => aberrationOn.Count != 0 || ramps.ContainsKey("PfxChromaticAberrationEnable");
        internal bool HasBlur => blurOn.Count != 0 || ramps.ContainsKey("PfxRadialBlurEnable");

        internal SvScreenPost() { }

        internal SvScreenPost(IEnumerable<TrinityTimeline.Cue> ordered,SvStarProfile profile=null)
        {
            if (profile!=null)
                foreach (var entry in profile.Initial) StarRamp(entry.Key,-1,0,0,null,entry.Value);
            foreach (var cue in ordered)
            {
                switch (cue.Command)
                {
                    case "Title/PostEffect/RadialBlurEnable":
                        if (cue.Flag("Enable")) blurOn.Add((cue.Start, cue.End));
                        break;
                    case "Title/PostEffect/ChromaticAberationEnable":
                        if (cue.Flag("Enable")) aberrationOn.Add((cue.Start, cue.End));
                        break;
                    case "Title/PostEffect/RadialBlurParam":
                        AddRamp("bi", cue, cue.OptionalScalar("Intensity"));
                        AddRamp("bo", cue, cue.OptionalScalar("Offset"));
                        if (cue.OptionalFlag("EnableTarget") == true)
                            centres.Add(new CentreKey { Start = cue.Start, End = cue.End, Ease = cue.OptionalEase,
                                Target = cue.OptionalName("Target") ?? "DEF", Node = cue.OptionalName("NodeName") ?? "" });
                        else if (cue.OptionalScalar("PositionX").HasValue || cue.OptionalScalar("PositionY").HasValue)
                            centres.Add(new CentreKey { Start = cue.Start, End = cue.End, Ease = cue.OptionalEase,
                                X = cue.OptionalScalar("PositionX"), Y = cue.OptionalScalar("PositionY") });
                        break;
                    case "Title/PostEffect/ChromaticAberationParam":
                        AddRamp("ai", cue, cue.OptionalScalar("Intensity"));
                        AddRamp("ao", cue, cue.OptionalScalar("Offset"));
                        break;
                    case "Light/SetDirectApplierFloat" when cue.OptionalName("Name") == "Global":
                        string key = cue.OptionalName("AttributeName");
                        if (key is "PfxBloomStarEnable" or "PfxBloomStarIntensity" or "PfxBloomStarPower" or
                            "PfxBloomStarThreshold" or "PfxBloomStarAngle" or "PfxBloomStarScale")
                        {
                            if (cue.Flag("ChangeEndParameter"))
                                StarRamp(key,cue.Start,cue.End,cue.OptionalEase,
                                    cue.Flag("ChangeBeginParameter") ? cue.Scalar("BeginParamater") : null,cue.Scalar("EndParamater"));
                            break;
                        }
                        // The faint uses the field light throughout. Its enable
                        // ramp returns to zero at the end of each effect.
                        if (profile!=null && profile.Initial.ContainsKey(key ?? ""))
                        {
                            if (cue.Flag("ChangeEndParameter"))
                                FieldRamp(key,cue.Start,cue.End,cue.OptionalEase,
                                    cue.Flag("ChangeBeginParameter") ? cue.Scalar("BeginParamater") : null,cue.Scalar("EndParamater"));
                            break;
                        }
                        string field = key switch { "PfxRadialBlurIntensity"=>"bi", "PfxRadialBlurOffset"=>"bo", "PfxRadialBlurPositionX"=>"bx",
                            "PfxRadialBlurPositionY"=>"by", "PfxChromaticAberrationIntensity"=>"ai", "PfxChromaticAberrationOffset"=>"ao", _=>null };
                        var windows = key switch { "PfxRadialBlurEnable"=>blurOn, "PfxChromaticAberrationEnable"=>aberrationOn, _=>null };
                        if (field == null && windows == null) break;
                        // (the timeline spells both parameter names this way)
                        float? from = cue.OptionalFlag("ChangeBeginParameter") == true ? cue.OptionalScalar("BeginParamater") : null;
                        float to = cue.OptionalFlag("ChangeEndParameter") == true ? cue.OptionalScalar("EndParamater") ?? 0 : 0;
                        if (windows == null) Add(field, cue.Start, cue.End, cue.OptionalEase, from, to);
                        else if (from > 0 || to > 0) windows.Add((cue.Start, cue.End));
                        break;
                }
            }
        }

        void AddRamp(string field, TrinityTimeline.Cue cue, float? to)
        {
            if (to is float value) Add(field, cue.Start, cue.End, cue.OptionalEase, null, value);
        }

        void Add(string field, int start, int end, int ease, float? from, float to)
        {
            if (!ramps.TryGetValue(field, out var list)) ramps[field] = list = new List<Ramp>();
            list.Add(new Ramp { Start = start, End = end, Ease = ease, From = from, To = to });
        }

        internal void StarRamp(string field,int start,int end,int ease,float? from,float to)
        {
            if (end<=start || !float.IsFinite(from??0) || !float.IsFinite(to))
                throw new InvalidDataException("Invalid star light key");
            Add(field,start,end,ease,from,to);
        }

        internal float Star(string field,int frame) => Value(field,frame);

        // The offset has two coincident zero-duration setters. They write
        // immediately, before the first timed ramp reads its initial value.
        internal void FieldRamp(string field,int start,int end,int ease,float? from,float to)
        {
            if (end<start || !float.IsFinite(from??0) || !float.IsFinite(to))
                throw new InvalidDataException("Invalid screen light key");
            Add(field,start,end,ease,from,to);
        }

        static float Start(string field) => field switch { "bi" => BlurIntensity0, "bx" or "by" => Centre0, _ => 0 };

        float Value(string field, int frame) =>
            ramps.TryGetValue(field, out var list) ? Value(field, list, list.Count, frame) : Start(field);

        // the value from the first `count` ramps (a ramp without a start value starts from the value the ones before it give
        // when it begins)
        static float Value(string field, List<Ramp> list, int count, int frame)
        {
            for (int i = count - 1; i >= 0; i--)
            {
                var k = list[i];
                if (frame < k.Start) continue;
                if (frame >= k.End || k.End - k.Start <= 1) return k.To;
                float from = k.From ??= Value(field, list, i, k.Start);
                return from + (k.To - from) * TrinityTimeline.Ease(k.Ease, k.Start, k.End, frame);
            }
            return Start(field);
        }

        static bool On(List<(int start, int end)> windows, int frame)
        {
            foreach (var (start, end) in windows)
                if (frame >= start && frame < end) return true;
            return false;
        }

        /// <summary>The effects on `frame`. The centre is in Unity viewport space (y up); `previous` is the centre the blur had on
        /// the previous frame drawn (the start of an eased centre move).</summary>
        internal Frame Sample(int frame, (float x, float y) previous)
        {
            var f = new Frame { Blur = On(blurOn, frame), Aberration = On(aberrationOn, frame) };
            if (f.Blur)
            {
                f.BlurIntensity = Math.Max(0, Value("bi", frame));
                f.BlurOffset = Math.Max(0, Value("bo", frame));
                f.CentreX = f.CentreFromX = previous.x;
                f.CentreY = f.CentreFromY = previous.y;
                f.CentreWeight = 1;
                for (int i = centres.Count - 1; i >= 0; i--)
                {
                    var k = centres[i];
                    if (frame < k.Start) continue;
                    // Hold the cue's starting viewport point, including for a moving actor target.
                    if (activeCentre!=k)
                    {
                        activeCentre=k;
                        centreOrigin=previous;
                    }
                    f.CentreX=f.CentreFromX=centreOrigin.x;
                    f.CentreY=f.CentreFromY=centreOrigin.y;
                    f.CentreWeight = k.End - k.Start <= 1 ? 1 : TrinityTimeline.Ease(k.Ease, k.Start, k.End, frame);
                    if (k.Target != null)
                    {
                        f.CentreTarget = k.Target;
                        f.CentreNode = k.Node;
                    }
                    else
                    {
                        // the source's screen positions run top down; the viewport's bottom up
                        if (k.X.HasValue) f.CentreX += (k.X.Value - centreOrigin.x) * f.CentreWeight;
                        if (k.Y.HasValue) f.CentreY += (1 - k.Y.Value - centreOrigin.y) * f.CentreWeight;
                    }
                    break;
                }
                // the light record's own position keys (no timeline has them and a Param cue's centre)
                if (centres.Count==0 && (ramps.ContainsKey("bx") || ramps.ContainsKey("by")))
                {
                    f.CentreX=f.CentreFromX=Value("bx",frame);
                    f.CentreY=f.CentreFromY=1-Value("by",frame);
                }
            }
            if (ramps.ContainsKey("PfxRadialBlurEnable"))
            {
                f.Blur=Value("PfxRadialBlurEnable",frame)>0;
                f.BlurIntensity=Math.Max(0,Value("PfxRadialBlurIntensity",frame));
                f.BlurOffset=Math.Max(0,Value("PfxRadialBlurOffset",frame));
                f.CentreX=Value("PfxRadialBlurPositionX",frame);
                f.CentreY=1-Value("PfxRadialBlurPositionY",frame);
            }
            if (ramps.ContainsKey("PfxChromaticAberrationEnable"))
            {
                f.AberrationIntensity=Math.Max(0,Value("PfxChromaticAberrationIntensity",frame));
                f.AberrationOffset=Math.Clamp(Value("PfxChromaticAberrationOffset",frame),0,.999f);
                f.Aberration=Value("PfxChromaticAberrationEnable",frame)>0 && f.AberrationIntensity>0;
            }
            else if (f.Aberration)
            {
                f.AberrationIntensity = Math.Max(0, Value("ai", frame));
                f.AberrationOffset = Math.Clamp(Value("ao", frame), 0, .999f);
                if (f.AberrationIntensity <= 0) f.Aberration = false;
            }
            if (f.Blur && f.BlurIntensity <= 0) f.Blur = false;
            return f;
        }

        /// <summary>The aberration's per-axis shifts of red and green and the threshold (the source's constant block row).</summary>
        internal static (float red, float green, float threshold) Aberration(float intensity, float offset)
        {
            float s = intensity * .01f / (1 - offset);
            return (s * RedScale, s * GreenScale, offset);
        }
    }

    // OutDead's outdoor light-applier controls direct radiance by material
    // category, and image-based lighting across categories. Keep the arena's
    // base radiance and probe, applying only the change relative to spl_01.
    internal sealed class SvFaintLighting
    {
        internal const string Mask="dir_0",Ball="dir_4",Shell="dir_6";
        const string Probe="Global";
        readonly SvScreenPost ramps=new();
        // spl_01's own values: a cue may start on tick 0, so the ramps cannot say them
        readonly Dictionary<string,float> reference=new();

        internal SvFaintLighting(float mask,float ball,float shell,float probe)
        {
            void Seed(string key,float initial)
            {
                if (!(initial>0)) throw new InvalidDataException("Invalid faint lighting reference");
                reference.Add(key,initial);
                ramps.FieldRamp(key,-1,0,0,null,initial);
            }
            Seed(Mask,mask);
            Seed(Ball,ball);
            Seed(Shell,shell);
            Seed(Probe,probe);
        }

        internal static SvFaintLighting Read(byte[] light,TrinityTimeline track)
        {
            var groups=new TrinityTable(light).Children(1).ToArray();
            float ReadValue(string group,string field)=>BitConverter.Int32BitsToSingle(
                groups.Only(g=>g.Text(0)==group).Children(3).Only(p=>p.Text(0)==field).Int(1));
            var result=new SvFaintLighting(ReadValue(Mask,"Intensity"),ReadValue(Ball,"Intensity"),
                ReadValue(Shell,"Intensity"),ReadValue(Probe,"IBLWeight"));
            foreach (var cue in track.Events.Where(c=>c.Target=="outdoor_env.lightapplier").OrderBy(c=>c.Start))
            {
                if (cue.Command=="Light/ResetDirectApplier")
                    result.Reset(cue.Start,cue.End,cue.OptionalEase);
                if (cue.Command!="Light/SetDirectApplierFloat") continue;
                string key=cue.Name("Name");
                if (key is not (Mask or Ball or Shell or Probe) ||
                    cue.Name("AttributeName")!=(key==Probe ? "IBLWeight" : "Intensity") ||
                    !cue.Flag("ChangeEndParameter")) continue;
                result.Ramp(key,cue.Start,cue.End,cue.OptionalEase,
                    cue.Flag("ChangeBeginParameter") ? cue.Scalar("BeginParamater") : null,cue.Scalar("EndParamater"));
            }
            return result;
        }

        internal void Ramp(string key,int start,int end,int ease,float? from,float to)=>
            ramps.FieldRamp(key,start,end,ease,from,to);

        internal void Reset(int start,int end,int ease)
        {
            foreach (string key in new[]{Mask,Ball,Shell,Probe})
                Ramp(key,start,end,ease,null,reference[key]);
        }

        internal (float direct,float probe) Sample(string category,int tick)
        {
            float Ratio(string key)=>ramps.Star(key,tick)/reference[key];
            return tick<0 ? (1f,1f) : (Ratio(category),Ratio(Probe));
        }
    }

    // Violet's character light is independent of the screen-effect toggle. Read
    // the base rim from the same spl_01 bank the import already keeps for stars.
    internal sealed class SvRimProfile
    {
        readonly (float r,float g,float b,float alpha) color;
        readonly float power;
        internal readonly float Decay;

        internal SvRimProfile((float,float,float,float) color,float power,float decay)
        {
            this.color=color;
            this.power=power;
            Decay=decay;
        }

        internal static SvRimProfile Read(byte[] light)
        {
            var rim=new TrinityTable(light).Children(1).Only(g=>g.Text(0)=="rim_6" && g.Text(1)=="Rim");
            float Scalar(string name)=>(float)rim.Children(3).Only(k=>k.Text(0)==name).Floats(1,1)[0];
            // Use the direct light. BDSP does not supply Violet's deferred shadow
            // mask. The selected bank's shadow rim also has zero opacity.
            var c=rim.Children(4).Only(k=>k.Text(0)=="Color").Floats(1,4);
            float power=Scalar("Power"),decay=Scalar("Decay");
            if (power is not (>=0 and <=100) || decay is not (>=0 and <=1) || c.Any(v=>!double.IsFinite(v)))
                throw new InvalidDataException("Invalid Violet character rim");
            return new SvRimProfile(((float)c[0],(float)c[1],(float)c[2],(float)c[3]),power,decay);
        }

        // Violet sets colour, power and intensity. RimBlend/ResetRim change
        // only OverrideRimWeight. system/light blends
        // the packed override with the original light before evaluating Fresnel.
        internal (float r,float g,float b,float alpha,float power) Sample(
            float r,float g,float b,float alpha,float exponent,float intensity,float weight)
        {
            float t=TrinityTimeline.RimScalar(Math.Clamp(weight,0,1));
            float Mix(float a,float b)=>a*(1-t)+b*t;
            float gain=TrinityTimeline.RimScalar(intensity);
            float Channel(float background,float value)=>Mix(background,TrinityTimeline.RimChannel(value)*gain);
            return (Channel(color.r,r),Channel(color.g,g),Channel(color.b,b),
                Mix(color.alpha,TrinityTimeline.RimChannel(alpha)),Mix(power,TrinityTimeline.RimScalar(exponent)));
        }
    }

    // Violet's Global light block supplies the non-animated controls. The two draw lists
    // have room for six directions but only the selected pairs are enabled.
    internal sealed class SvStarProfile
    {
        internal readonly int Count,Level;
        internal readonly float Fade,R,G,B;
        internal readonly bool BloomEnabled;
        internal readonly float BloomIntensity,BloomThreshold,BloomIntensityMax,KernelScale;
        internal readonly Dictionary<string,float> Initial=new();
        internal SvStarProfile(byte[] light)
        {
            var global=new TrinityTable(light).Children(1).Only(g=>g.Text(0)=="Global" && g.Text(1)=="Global");
            float Read(string name)=>BitConverter.Int32BitsToSingle(global.Children(3).Only(k=>k.Text(0)==name).Int(1));
            (BloomEnabled,BloomIntensity,BloomThreshold,BloomIntensityMax,KernelScale)=SvBloom.Controls(Read);
            Count=(int)Read("PfxBloomStarCount");
            Level=(int)Read("PfxBloomStarSampleLevel");
            Fade=Read("PfxBloomStarFade");
            foreach (var name in new[]{"Power","Threshold","Angle","Intensity","Scale"})
            {
                string key="PfxBloomStar"+name;
                float value=Read(key);
                if (!float.IsFinite(value)) throw new InvalidDataException("Invalid star light default");
                Initial.Add(key,value);
            }
            foreach (string key in new[]{"PfxRadialBlurEnable","PfxRadialBlurIntensity","PfxRadialBlurOffset",
                "PfxRadialBlurPositionX","PfxRadialBlurPositionY","PfxChromaticAberrationEnable",
                "PfxChromaticAberrationIntensity","PfxChromaticAberrationOffset"})
                Initial.Add(key,Read(key));
            var color=global.Children(4).Only(k=>k.Text(0)=="PfxBloomStarColor").Floats(1,4);
            R=(float)Math.Clamp(color[0],0,1);
            G=(float)Math.Clamp(color[1],0,1);
            B=(float)Math.Clamp(color[2],0,1);
            if (Count is <1 or >6 || Level is <0 or >2 || !float.IsFinite(Fade+R+G+B) || Fade<0)
                throw new InvalidDataException("Invalid bloom star profile");
        }

        // Resolve the option bits from the supplied trsha rather than assuming program order.
        internal int[] Variants(byte[] definition,int count)
        {
            var shader=new TrinityTable(definition);
            if (count<=0 || shader.Count(4)!=count) throw new InvalidDataException("Invalid star variation count");
            var keys=shader.Elements(4,4);
            int Index(int pass,int direction,int step)
            {
                uint key=0;
                foreach (var field in shader.Children(3))
                {
                    int value=field.Text(0) switch {
                        "PassType"=>pass, "BloomStarIndex"=>direction, "BloomStarPassIndex"=>step,
                        "BloomStarSampleLevel"=>Level, _=>throw new InvalidDataException("Unknown star option")
                    };
                    int shift=field.U8(5);
                    if (shift>30 || ((value<<shift)&~field.Int(6))!=0) throw new InvalidDataException("Invalid star option");
                    key|=(uint)(value<<shift);
                }
                for (int i=0;i<count;i++) if (BitConverter.ToUInt32(keys,i*4)==key) return i;
                throw new InvalidDataException("Missing star shader variant");
            }
            var variants=new int[1+Count*2];
            variants[0]=Index(0,0,0);
            for (int i=0;i<Count;i++)
                for (int step=0;step<2;step++) variants[1+2*i+step]=Index(1,i,step);
            return variants;
        }
    }

    // spl_01 has neither an external grading texture nor a TonemapMode
    // override. Violet starts at None and runs combine_lut v0
    // before the final display transfer. Its axes are logarithmic, with
    // blue slices, red columns and green rows.
    internal static class SvColorLut
    {
        internal const int Size=32;

        internal static float[] Build(byte[] light)
        {
            var global=new TrinityTable(light).Children(1).Only(g=>g.Text(0)=="Global" && g.Text(1)=="Global");
            var scalars=global.Children(3).ToDictionary(p=>p.Text(0),p=>BitConverter.Int32BitsToSingle(p.Int(1)),StringComparer.Ordinal);
            if (scalars.ContainsKey("PfxTonemapMode") || scalars.GetValueOrDefault("PfxEyeAdaptationEnable")>0)
                return null;
            var vectors=global.Children(4).Where(p=>p.Text(0).StartsWith("PfxCg",StringComparison.Ordinal))
                .ToDictionary(p=>p.Text(0),p=>p.Floats(1,4),StringComparer.Ordinal);
            return Build(scalars["PfxCgShadowIntensity"],scalars["PfxCgHighlightIntensity"],vectors);
        }

        internal static float[] Build(float shadowIntensity,float highlightIntensity,Dictionary<string,double[]> vectors)
        {
            float Component(double x)
            {
                if (!double.IsFinite(x)) throw new InvalidDataException("Non-finite colour grade");
                // Violet accepts a tenth of overshoot. Its strict comparisons
                // use float boundaries, even though Floats widened the input.
                return x<-.1f ? 0 : x>1.1f ? 1 : (float)x;
            }
            // Here c3[57..76] combine
            // the global and per-band RGB controls and their master weights.
            float Adjust(string field,string band,int channel)
            {
                var a=vectors["PfxCg"+field+"Global"];
                var b=vectors["PfxCg"+field+band];
                float x=Component(a[channel]), y=Component(b[channel]);
                float u=Component(a[3]), v=Component(b[3]);
                return field=="Offset" ? x+y+u+v : x*y*(u*v);
            }
            float shadow=Component(shadowIntensity);
            float highlight=Component(highlightIntensity);
            if (shadow<=0 || highlight<=0) return null;

            // The supplied light has neutral saturation in all bands. This
            // makes the nine channel curves separable before the luma mix.
            var axis=new float[Size];
            for (int i=0;i<Size;i++)
                axis[i]=(MathF.Pow(2,(i/(Size-1f)-.386036009f)*13.6054821f)-.047996f)*.18f;
            var curves=new float[9,Size];
            string[] bands={"Shadow","Midtone","Highlight"};
            for (int band=0;band<3;band++)
            for (int c=0;c<3;c++)
            {
                string name=bands[band];
                if (Adjust("Saturation",name,c)!=1) return null;
                float contrast=Adjust("Contrast",name,c), gamma=Adjust("Gamma",name,c);
                if (gamma<=0 || contrast<=0) return null;
                float gain=Adjust("Gain",name,c), offset=Adjust("Offset",name,c);
                for (int i=0;i<Size;i++)
                {
                    float x=MathF.Max(axis[i],0);
                    float contrasted=MathF.Pow(x/.18f,contrast)*.18f;
                    curves[3*band+c,i]=MathF.Pow(contrasted,1/gamma)*gain+offset;
                }
            }
            static float Smooth(float t)
            {
                t=Math.Clamp(t,0,1);
                return t*t*(3-2*t);
            }
            var result=new float[Size*Size*Size*4];
            int dst=0;
            for (int b=0;b<Size;b++)
            for (int g=0;g<Size;g++)
            for (int r=0;r<Size;r++)
            {
                float y=.299f*axis[r]+.587f*axis[g]+.114f*axis[b];
                float aboveShadow=Smooth(y/shadow);
                float high=Smooth((y+highlight-1)/highlight);
                for (int c=0;c<3;c++)
                {
                    int i=c==0 ? r : c==1 ? g : b;
                    result[dst++]=curves[c,i]*(1-aboveShadow)+curves[3+c,i]*(aboveShadow-high)+curves[6+c,i]*high;
                }
                result[dst++]=1;
            }
            return result;
        }
    }

    // Violet's bloom and display curve on Scarlet/Violet move frames: the Scarlet/Violet move look option (mega.svlook, a
    // Lustre extension, on by default) draws them through the battle glow passes (ParticleShaderWriter.Bloom, PcSvPost.cs) instead of
    // BDSP's bloom. The values are Violet's light-block defaults (its constructor):
    // PfxBloomIntensity 0.1, PfxBloomThreshold 0, PfxBloomIntensityMax 100, TMScale 1 and TMScaleForEffect 1, TMMinBrightness 0 /
    // TMMaxBrightness 1 (the meter then never changes the gain, so no meter pass), and the tone curve built from the direct
    // parameters x0 = y0 = 0.1088, x1 = y1 = 0.99999, W = sqrt 2, no overshoot, gamma 1. Those are the user parameters
    // ToeStrength 0, ToeLength 0.5, ShoulderStrength 0, ShoulderLength 0.5, ShoulderAngle 0, Gamma 1 through the Hable
    // CalcDirectParamsFromUser that Violet's light reader and Z-A share (ZaPostChain.Curve; without an overshoot both curve
    // variants are the same): the identity up to 1, then 1.
    // Moves and crowns with an imported Global record use its bloom controls instead. SvScreenPost reads
    // the separate BloomStar controls on faint timelines. The coverage report
    // notes other overrides. BattleBloom accumulates the levels before running the star passes.
    internal static class SvBloom
    {
        internal const string Pass = "svbloom";
        internal const int Passes = 4;
        // Violet has its own first intensity and threshold, and zero in
        // c3[90].xy, including the tap spacing, until a light sets BlurRadius.
        internal const float Intensity = .1f, Threshold = 0, IntensityMax = 100, KernelScale = 0;

        // The same Global light drives the move and crown passes. Violet's
        // handlers write c3[55] and
        // half the blur radius in c3[90].x. A radius of zero still contributes
        // bloom through the successively smaller levels.
        internal static (bool enabled,float intensity,float threshold,float max,float kernel) Controls(Func<string,float> read)
        {
            float Control(string name,float max)
            {
                float value=read(name);
                if (!float.IsFinite(value)) throw new InvalidDataException("Invalid bloom light control "+name);
                return value<-.1f ? 0 : value>max+.1f ? max : value;
            }
            return (read("PfxBloomEnable")>0,Control("PfxBloomIntensity",2),Control("PfxBloomThreshold",10),
                Control("PfxBloomIntensityMax",200),Control("BlurRadius",2)*.5f);
        }

        // (the light keys Violet's bloom and tone curve read; a timeline naming one would override a default)
        internal static readonly string[] Keys = { "PfxBloom", "PfxToe", "PfxShoulder", "PfxTonemap", "TMScale", "TMMin", "TMMax",
            "TMChangeSpeed", "PfxEyeAdaptation" };

        internal static float[] Curve() => ZaPostChain.Curve(0, .5f, 0, .5f, 0, 1, 0);

        /// <summary>A Scarlet/Violet bundle: a NatDex/Moves/&lt;id&gt; move or the Tera folders (crown, activation scene).</summary>
        internal static bool Applies(string moveBundle)
        {
            const string prefix = "lustre-move-";
            if (moveBundle == null || !moveBundle.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string name = moveBundle.Substring(prefix.Length);
            return name is "Tera" or "TeraScene" || name.Length > 0 && name.Length <= 5 && int.TryParse(name,
                System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);
        }
    }
}
