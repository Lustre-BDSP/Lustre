// PC platform layer: stage Primal Reversion around a live battler.
#if !SWITCH
using System.Collections.Generic;
using System.IO;
using System.Linq;
using PcConvert;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcPlatform
{
    public sealed partial class PcMegaSequence
    {
        sealed class Reversion
        {
            public bool Sea, Appealed, Bond;
            public int Frame;
            public readonly List<(PcPrimalWeather.Layer layer, int start, int end)> Banks = new();
        }

        Reversion reversion;

        void LoadReversion(int species, int layer,UltraEffects.ZScene scene=null)
        {
            // Battle Bond, Ultra Burst, the Z-Power scenes and Ultra Sun's Primal Reversion.
            if (species is not (658 or 800 or 382 or 383)) throw new System.InvalidOperationException("No Ultra Sun scene for species "+species);
            var r = reversion = new Reversion { Sea = species == 382, Bond = species is 658 or 800 };
            byte[] Read(int id) => scene?.Bank(id) ?? File.ReadAllBytes(PcMods.ModFilePath("Mega/Weather/" + id + ".bin"));
            var shader = Shader.Find("UI/Default");
            // bank: the file the emitter came from, when the layout keys it by Kyogre's matching bank.
            void Add(UltraWeather.Image image, UltraWeather.Emitter source, int id, int start, int end, int bank=0)
            {
                var sprite=source?.Program!=null && particleShaders
                    ? particleShaders.LoadAsset<Shader>("sprite_"+(bank==0 ? id : bank)+"_"+source.Program.Index) : null;
                if (typeCut!=null && !sprite) throw new InvalidDataException("Missing elemental sprite program "+id);
                if (!r.Bond && !sprite) throw new InvalidDataException("Missing Primal Reversion sprite program "+(bank==0 ? id : bank));
                if (sprite && !sprite.isSupported) throw new InvalidDataException("Unsupported Battle Bond material");
                var texture = Own(new Texture2D(image.Width, image.Height, TextureFormat.RGBA32, false, true));
                var pixels = image.Rgba;
                if (source != null && !sprite)
                    for (int i = 0; i < pixels.Length; i += 4)
                    {
                        // A scrolling mask is not a complete billboard. Fade its
                        // boundary per atlas cell so the quad never shows through.
                        float u = Mathf.Repeat((i/4 % image.Width + .5f)*source.Columns/image.Width, 1)*2 - 1;
                        float v = Mathf.Repeat((i/4 / image.Width + .5f)*source.Rows/image.Height, 1)*2 - 1;
                        float edge = source.MirrorU || source.MirrorV ? 1 : Mathf.SmoothStep(1, 0, (u*u+v*v-.38f)/.62f);
                        pixels[i+3] = (byte)(pixels[i]*pixels[i+3]*edge/255);
                        pixels[i] = pixels[i+1] = pixels[i+2] = 255;
                    }
                texture.LoadRawTextureData(pixels);
                texture.wrapModeU = source?.MirrorU==true ? TextureWrapMode.Mirror : TextureWrapMode.Clamp;
                texture.wrapModeV = source?.MirrorV==true ? TextureWrapMode.Mirror : TextureWrapMode.Clamp;
                texture.Apply(false, true);
                var node = new GameObject("Reversion", typeof(MeshFilter), typeof(MeshRenderer)) { layer = layer };
                node.transform.SetParent(stage.transform, false);
                var geometry = Own(new Mesh());
                geometry.MarkDynamic();
                node.GetComponent<MeshFilter>().sharedMesh = geometry;
                var material = Own(new Material(sprite ? sprite : shader) { renderQueue = source == null ? 3170 : 3140 });
                if (sprite)
                {
                    // Subtractive smoke cuts the background before its lit face.
                    // Do not let camera distance reorder overlapping emitters.
                    if (id is >=3881 and <=3885)
                        material.renderQueue=((source.Program.Blend&255)==2 ? 3000 : 3100)+(id-3881)*15+source.Index;
                    // Composite the continuous spray above the backdrop, below the shell.
                    if (id==3882) material.renderQueue=3210+source.Index;
                    // The narrow shaft remains visible in front of the smoke bank.
                    if (id==3881 && source.Facing==8) material.renderQueue=3225+source.Index;
                    if (id==3885) material.renderQueue=3240+source.Index;
                    if (id==3876) material.renderQueue=3250+source.Index;
                    if (id is 1421 or 1425) material.renderQueue=3090;
                    // The subtractive name shadows darken the scene underneath
                    // the flare. Unity otherwise sorts coplanar draws by bounds.
                    if (id==3887 && (source.Program.Blend&255)==2) material.renderQueue=3139;
                    material.SetTexture("_Water0",texture);
                    if (typeCut!=null && QualitySettings.activeColorSpace==ColorSpace.Linear)
                        material.SetVector("_Flow2",new Vector4(0,0,0,1));
                    if (source.Mask!=null)
                    {
                        var m=source.Mask;
                        var mask=Own(new Texture2D(m.Width,m.Height,TextureFormat.RGBA32,false,true));
                        mask.LoadRawTextureData(m.Rgba);
                        mask.wrapModeU=source.MirrorMaskU ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
                        mask.wrapModeV=source.MirrorMaskV ? TextureWrapMode.Mirror : TextureWrapMode.Repeat;
                        mask.Apply(false,true);
                        material.SetTexture("_Water1",mask);
                    }
                    for (int i=0;i<6;i++)
                    {
                        // Stage 0's draw-time white is already in Stages[0,3] (UltraWeather.SpriteProgram).
                        int k=source.Program.Stages[i,3];
                        material.SetVector(stageProperties[i],(Color)new Color32((byte)k,(byte)(k>>8),(byte)(k>>16),(byte)(k>>24)));
                    }
                }
                else material.mainTexture=texture;
                var renderer = node.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = material;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                renderer.receiveShadows = false;
                r.Banks.Add((new PcPrimalWeather.Layer { Source = source, Geometry = geometry,
                    Id = id, Surface = material, Sprite = sprite != null }, start, end));
                planes.Add(node.transform);
            }

            if (zGesture)
            {
                if (typeCut==null) foreach (var cue in new[]{(4122,1,110),(3861,101,166),(3862,146,260),(4115,151,171),
                    (4121,200,272),(4126,216,318),(4125,234,299),(1462,265,494),(3864,310,475),(3864,380,475),(3866,360,407),(3863,360,459)})
                    foreach (var e in UltraWeather.Particles(Read(cue.Item1),particleShaders!=null))
                        Add(e.Texture,e,cue.Item1,cue.Item2,cue.Item3);
                foreach (var cue in zEvents.Where(k=>k.Code==50))
                {
                    // The launch lines end with the outbound camera. Carrying
                    // the last simulation tick into the reverse shot sweeps
                    // screen-sized strips over the defender for a single frame.
                    int until=cue.End;
                    if (cue.Args[0]==3874)
                        foreach (var cut in zEvents)
                            if (cut.Code==34 && cut.Start>cue.Start && cut.Start<until) until=cut.Start;
                    if (cue.Args[0]==3875)
                        foreach (var cut in zEvents)
                            if (cut.Code==42 && cut.Start>cue.Start && cut.Start<until) until=cut.Start;
                    // A type gesture can play the same bank twice. Layers
                    // have independent clocks and read the same source data.
                    var emitters=zPrepared!=null && zPrepared.Particles.TryGetValue(cue.Args[0],out var prepared)
                        ? prepared : UltraWeather.Particles(Read(cue.Args[0]),true);
                    foreach (var e in emitters)
                    {
                        Add(e.Texture,e,cue.Args[0],zOffset+cue.Start,zOffset+until);
                        var added=r.Banks[r.Banks.Count-1].layer;
                        zParticles.Add(added,cue);
                        // A screen-space bank (code 50 Args[3] 1) lays its emitters on one plane, where
                        // Unity's distance sort is a tie: draw them in the bank's order, as the 3DS does. Clangorous
                        // Soulblaze's 4008 puts its dark plate (#0) under the speed lines (#1-#3); drawn last it hid them.
                        if (cue.Args[3]==1 && added.Surface.renderQueue==3140) added.Surface.renderQueue+=e.Index;
                    }
                }
                return;
            }
            if (r.Bond)
            {
                foreach (var cue in bondScene?.Particles.ToArray() ?? new[] { (1426,5,26), (1420,30,54), (1421,60,128),
                    (1425,72,152), (1422,128,190), (1424,135,167), (1423,141,193) })
                    foreach (var e in UltraWeather.Particles(Read(cue.Item1),particleShaders!=null))
                        Add(e.Texture,e,cue.Item1,cue.Item2,cue.Item3);
                return;
            }
            // The two field sequences use matching groups eight entries apart.
            foreach (var cue in new[] { (1407,0,88), (1408,0,88), (1406,89,130), (1410,110,162),
                (1411,154,256), (1405,154,256), (1409,154,284), (1404,154,284) })
            {
                int bank=cue.Item1+(r.Sea ? 0 : 8);
                foreach (var e in UltraWeather.Particles(Read(bank),true))
                    Add(e.Texture, e, cue.Item1, cue.Item2, cue.Item3, bank);
            }
        }

        readonly List<Transform> planes = new();

        int ReversionTick(int tick)
        {
            // In both cut-ins the charge lasts about four seconds,
            // then the camera stays low through the roar and recovery.
            tick = tick < 240 ? tick*308/240 : tick+68;
            int f = reversion.Frame = tick / 2;
            // Exchange the skin behind the shell. Keep the replacement hidden
            // through the charge and start the appeal before the shell breaks.
            if (f >= 35 && swap != null)
            {
                ApplyChange();
                foreach (var renderer in GetComponentsInChildren<Renderer>())
                    if (renderer.enabled && !renderer.forceRenderingOff)
                    {
                        hidden.Add(renderer);
                        renderer.forceRenderingOff = true;
                    }
            }
            if (!reversion.Appealed && f >= (reversion.Sea ? 134 : 142))
            {
                GetComponents<PcBattleModel>().FirstOrDefault(m => m.enabled)?.PlayAppeal(!reversion.Sea);
                reversion.Appealed = true;
            }
            if (f >= 154 && hidden.Count != 0) ShowActor();
            // Fit the local Z-A shell and impact to the 285-frame staging.
            if (f < 35) return tick * sequence.Hide / 35;
            if (f < 154) return 2*sequence.Hide + (tick-70)*(sequence.Reveal-sequence.Hide)/119;
            return 2*sequence.Reveal + (tick-308)*(sequence.Duration-sequence.Reveal)/131;
        }


        void ShowActor()
        {
            foreach (var renderer in hidden) if (renderer) renderer.forceRenderingOff = false;
            hidden.Clear();
        }

        Vector3 PrimalEye(out Vector3 aim, out float fov)
        {
            int f = reversion.Frame;
            float approach = Mathf.SmoothStep(0,1,(f-83)/55f);
            float reveal = Mathf.SmoothStep(0,1,(f-146)/12f);
            float recover = Mathf.SmoothStep(0,1,(f-226)/43f);
            float widen = Mathf.SmoothStep(0,1,(f-157)/30f);
            aim = anchor;
            if (reversion.Bond)
            {
                aim = center;
                if (bondScene!=null)
                {
                    float unit=SceneUnit;
                    var origin=new Vector3(center.x,floor,center.z);
                    var shot=bondScene.Eye(shotFrame,battleCamera.fieldOfView,(center.y-floor)/unit);
                    var shake=bondScene.Shake(shotFrame);
                    var bondOffset=Vector3.up*shake.y+direction*shake.z+Vector3.Cross(direction,Vector3.up)*shake.x;
                    aim=origin+(Vector3.up*shot.target+bondOffset)*unit;
                    fov=shot.lens;
                    return origin+(direction*shot.distance+Vector3.up*shot.elevation+bondOffset)*unit;
                }
                float zoom = Mathf.SmoothStep(0,1,(f-56)/72f);
                float back = Mathf.SmoothStep(0,1,(f-126)/10f);
                fov = 42 - 6*zoom + 8*back;
                return Orbit(aim, radius*(4.4f-1.2f*zoom+1.1f*back), -8+11*zoom,
                    32-46*Mathf.SmoothStep(0,1,f/128f),direction);
            }
            if (reversion.Sea)
            {
                // The fins sweep across the view. Frame their full span from
                // the front rather than swinging past the leading edge.
                float dive = Mathf.SmoothStep(0,1,(f-172)/45f);
                float distance = Mathf.Lerp(Mathf.Lerp(6.7f,3.6f,approach),7.6f,reveal);
                fov = Mathf.Lerp(50,38,approach) + 16*reveal;
                aim.y += radius*reveal*(.32f-.67f*dive);
                return aim + direction*(distance*radius) + Vector3.up*(radius*reveal*(.5f*dive-.4f));
            }
            float length = Mathf.Lerp(Mathf.Lerp(4.2f,2.1f,approach),Mathf.Lerp(3.9f,4.35f,widen),reveal);
            aim.y += radius*(.92f-.18f*widen-.29f*recover)*reveal;
            // Keep the eye in front of the opposing battle position on small stages.
            fov = Mathf.Lerp(42,35,approach) + 7*reveal + 4*widen;
            var offset = Quaternion.AngleAxis(-9*widen-9*recover,Vector3.up)*direction*(length*radius);
            var eye = aim+offset;
            eye.y = Mathf.Lerp(anchor.y,Mathf.Max(floor+.12f,anchor.y-radius*.69f),reveal);
            return eye;
        }

        // Emitter positions at past ticks for the layer being drawn (follow type 1), keyed by tick.
        readonly Dictionary<int,Vector3> birthOrigins=new();

        void DrawReversion(Quaternion view,Vector3 eye=default,Vector3 forward=default)
        {
            int frame = reversion.Frame;
            for (int j = 0; j < planes.Count; j++)
            {
                var (layer, start, end) = reversion.Banks[j];
                var plane = planes[j];
                bool active = frame >= start && frame < end;
                plane.gameObject.SetActive(active);
                if (!active) continue;
                plane.localRotation = view;
                plane.localPosition = view * Vector3.forward * radius * (layer.Id == 0 ? .92f : .65f);
                float unit=0;
                // Elemental banks below are positioned by AttackTransform.
                // A called attack has no staged trainer waist to read.
                if (zGesture && typeCut==null)
                {
                    plane.position=layer.Id switch {
                        4121 or 4126=>zCenter+Vector3.up*(frame>=240 ? -.8f : layer.Id==4121 ? .1f : 0),
                        1462 or 3864=>zCenter,
                        4122=>wrist,3862=>waist,4115=>trainer.ZAnchor("Origin"),
                        _=>trainer.ZAnchor("Waist")
                    };
                    unit=.01f*(layer.Id switch {
                        4121=>frame>=240 ? 2 : .8f,4126=>frame>=240 ? 2 : .5f,1462=>2.5f,
                        4122=>.2f,3861=>Mathf.Lerp(.4f,1,Mathf.InverseLerp(122,157,frame)),4115=>.65f,_=>1f});
                    // Sequence 1010 command 57, in the same scene units as
                    // the imported command 50 effects. The lens sets coverage.
                    if (layer.Id==4125) unit=.01f*.03f;
                    if (layer.Id==3866) unit=.01f*Mathf.Lerp(.03f,.05f,Mathf.InverseLerp(392,406,frame));
                    if (layer.Id==3863) unit=.01f*Mathf.Lerp(.08f,.05f,Mathf.InverseLerp(429,457,frame));
                }
                if (bondScene!=null)
                {
                    unit=SceneUnit;
                    if (bondScene.ScreenDepth.TryGetValue(layer.Id,out float depth))
                    {
                        float distance=Mathf.Max(depth*unit,2*battleCamera.nearClipPlane);
                        plane.rotation=Quaternion.LookRotation(-forward,Vector3.up);
                        plane.position=eye+forward*distance;
                        unit=distance/depth;
                    }
                    else if (bondScene.Attachments.TryGetValue(layer.Id,out int node) && node==0)
                        plane.position=new Vector3(center.x,floor,center.z);
                    else plane.position=center;
                    if (layer.Source.Facing==2)
                        plane.rotation=Quaternion.AngleAxis(90,Vector3.right);
                    if (bondScene.Burst && bondScene.Height.TryGetValue(layer.Id,out var height))
                        plane.position+=Vector3.up*(unit*height);
                    unit*=bondScene.ParticleScale(layer.Id,frame);
                }
                zParticles.TryGetValue(layer,out var attack);
                var discRotation=Quaternion.identity;
                var attackRotation=Quaternion.identity;
                float discScale=1;
                if (attack!=null)
                {
                    var pose=AttackTransform(attack,frame-zOffset);
                    attackRotation=pose.rotation;
                    if (layer.Id==3871)
                    {
                        discRotation=Quaternion.Inverse(view)*pose.rotation;
                        discScale=Mathf.Max(.001f,pose.scale.x);
                    }
                    plane.position=pose.position;
                    unit=pose.scale.x*.01f;
                    if (layer.Id==3879 && attack.Args[3]==2) plane.position=ZOrigin+Vector3.up;
                    if (layer.Source.Facing==2) plane.rotation=pose.rotation*Quaternion.Euler(90,0,0);
                }
                layer.Begin();
                birthOrigins.Clear();
                var e = layer.Source;
                if (e == null) throw new InvalidDataException("Scene layer "+layer.Id+" has no emitter");
                {
                    // Each ray is a whole bank. All its emitters share the
                    // instance rotation and scale, even when their births differ.
                    int copies=layer.Id==3864 ? (start==310 ? 10 : 6) : 1;
                    for (int copy=0;copy<copies;copy++)
                    {
                        int offset=copy*(start==310 ? 120 : 60)/copies;
                        int now = frame - start - offset;
                        if (now<0) break;
                        int last=now;
                        if (zGesture)
                        {
                            int stopFrame=layer.Id switch {4122=>92,3861=>156,3862=>236,4126=>286,3863=>444,_=>end};
                            if (attack!=null)
                            {
                                stopFrame=end;
                                foreach (var key in attack.Keys)
                                    if (key.Code==51) stopFrame=zOffset+key.Start;
                            }
                            last=Mathf.Min(last,stopFrame-start-1);
                        }
                        if (bondScene!=null && bondScene.StopEmission.TryGetValue(layer.Id,out int stop))
                            last=Mathf.Min(last,stop-start-1);
                        int first = Mathf.Max(e.First, now - e.Life + 1);
                        first += (e.Interval - (first - e.First)%e.Interval)%e.Interval;
                        for (int at = first; at <= last && at < e.End; at += e.Interval)
                            for (int n = 0; n < (zGesture ? e.Births(at) : e.Rate); n++)
                            {
                                int seed = (j*19 + at*7 + n*53 + copy*97);
                                int life = e.Life - (seed % (e.Variation+1));
                                int age = now - at;
                                if (age >= life) continue;
                                float t = age/(float)life;
                                if (bondScene!=null || zGesture)
                                {
                                    // Point emitters stay on their anchor. For radial
                                    // emitters integrate the per-tick speed multiplier
                                    // directly, including particles born on skipped ticks.
                                    float theta=seed*2.39996323f;
                                    float steps=e.Drag==1 ? age : (1-Mathf.Pow(e.Drag,age))/(1-e.Drag);
                                    Vector2 axis=new Vector2(Mathf.Sin(theta),Mathf.Cos(theta));
                                    Vector2 extent=e.Volume==0 ? Vector2.zero :
                                        new Vector2(e.ExtentX,e.Volume is 2 or 3 or 14 ? e.ExtentZ : e.ExtentY);
                                    // The title uses a line emitter. Its span is
                                    // stored in Z, while X and Y are unit thickness.
                                    if (attack!=null && e.Volume==13)
                                    {
                                        float alongLine=Mathf.Repeat(seed*.61803399f,1)-.5f;
                                        extent=new Vector2(e.ExtentZ*alongLine,0);
                                    }
                                    float velocity=1+e.VelocityVariation*(Mathf.Repeat(seed*.61803399f,1)*2-1);
                                    float gravity=e.Drag==1 ? age*(age-1)*.5f : (age-steps)/(1-e.Drag);
                                    var pos=(attack!=null && e.Volume==13 ? extent : Vector2.Scale(axis,extent))+steps*velocity*(axis*e.RadialSpeed+Vector2.up*(e.Speed*e.Direction))
                                        +Vector2.up*(e.Gravity*gravity);
                                    // Horizontal discs orbit in XZ. Treating Z as
                                    // screen Y put the orbit through the trainer's face.
                                    float depth=0;
                                    if (layer.Id is 3861 or 3862 && e.Volume is 3 or 7)
                                    {
                                        float verticalTravel=steps*velocity*e.Speed*e.Direction+e.Gravity*gravity;
                                        float radial=steps*velocity*e.RadialSpeed;
                                        depth=axis.y*(e.ExtentZ+radial);
                                        pos.y=verticalTravel;
                                        if (e.Volume==7)
                                        {
                                            float y=Mathf.Repeat(seed*.381966f,1)*2-1;
                                            float radius=Mathf.Sqrt(1-y*y);
                                            pos.x*=radius;
                                            depth*=radius;
                                            pos.y+=y*(e.ExtentY+radial);
                                        }
                                    }
                                    if (attack!=null && e.Volume is 8 or 9)
                                    {
                                        // Cylinder volumes (8 the wall, 9 filled: eft volume types) stand on the emitter's Y
                                        // axis: a horizontal ring of ExtentX by ExtentZ, ExtentY above and below, the emitter's
                                        // own translation, and the launch away from the volume's centre. Laid flat in the view
                                        // instead, the Guardian of Alola dust drew a round veil over the giant.
                                        float r=e.Volume==8 ? 1 : 1-e.Fill*Mathf.Repeat(seed*.2763932f,1);
                                        float h=Mathf.Repeat(seed*.1180340f,1)*2-1;
                                        var spawn=new Vector3(axis.x*e.ExtentX*r,h*e.ExtentY,axis.y*e.ExtentZ*r);
                                        var drift=steps*velocity*(spawn.normalized*e.RadialSpeed+Vector3.up*(e.Speed*e.Direction))
                                            +Vector3.up*(e.Gravity*gravity);
                                        var placed=Quaternion.Inverse(plane.rotation)*(attackRotation*
                                            (spawn+new Vector3(-e.Translation.x,e.Translation.y,e.Translation.z)+drift));
                                        pos=new Vector2(placed.x,placed.y);
                                        depth=placed.z;
                                    }
                                    if (layer.Id==3871)
                                    {
                                        // The disc is horizontal in emitter space. Transform it
                                        // into the shot only after applying its authored rotation.
                                        float r=Mathf.Sqrt(Mathf.Repeat(seed*.75487767f,1));
                                        var projected=discRotation*new Vector3(axis.x*e.ExtentX*r,
                                            // The disc scales the spawn area. Speed is in scene units per tick.
                                            (steps*velocity*e.Speed*e.Direction+e.Gravity*gravity)/discScale,axis.y*e.ExtentZ*r);
                                        depth=projected.z;
                                        pos=new Vector2(projected.x,projected.y);
                                        theta=0;
                                        axis=Vector2.up;
                                    }
                                    var dims=e.Size(t);
                                    float scale=1-e.SizeVariation*Mathf.Repeat(seed*.75487767f,1);
                                    float roll=e.Angle-e.AngleRange*Mathf.Repeat(seed*.5698403f,1)+age*e.Spin;
                                    if (layer.Id==3864)
                                    {
                                        int instance=start+copy;
                                        theta=instance*2.39996323f;
                                        axis=new Vector2(Mathf.Sin(theta),Mathf.Cos(theta));
                                        scale*=(.2f+.3f*Mathf.Repeat(instance*.75487767f,1)
                                            +(start==310 && start+offset>=360 ? .3f : 0))*(1+Mathf.Min(now,40)/40f);
                                    }
                                    float alpha=Mathf.Clamp01(e.Opacity(t));
                                    if (bondScene!=null && bondScene.StopEmission.TryGetValue(layer.Id,out int fade) && frame>=fade && end>fade)
                                        alpha*=(end-frame)/(float)(end-fade);
                                    // Palette choices must not depend on draw order.
                                    int birth=e.Index*19+at*7+n*53;
                                    var rgb=e.TintAt(age,life,birth,bank:layer.Id);
                                    if (attack!=null && layer.Id==3866) alpha*=.38f;
                                    // Keep the collecting streaks visible above the stacked
                                    // glow sprites and the short-lived impact bloom.
                                    if (layer.Id==3870 && e.Volume==0) alpha*=.10f;
                                    if (layer.Id==3870 && e.Index==1) alpha*=.15f;
                                    if (layer.Id==3876)
                                    {
                                        if (e.Facing==0) alpha*=e.Index is 7 or 8 ? .43f : .19f;
                                        if (e.Facing==4) scale*=.70f;
                                    }
                                    if (layer.Id==3870 && e.Index==7) alpha*=.21f;
                                    if (layer.Id==3869) alpha*=.4f;
                                    if (layer.Id==3882 && e.Facing==0) alpha*=.69f;
                                    if (layer.Id==3881 && e.Facing==8) scale*=1.22f;
                                    if (layer.Id==3881 && e.Facing==2) alpha*=.56f;
                                    if (layer.Id==3884)
                                    {
                                        // Preserve the gold wash into the late ground wave.
                                        float late=Mathf.InverseLerp(1270,1350,frame);
                                        rgb.r=Mathf.Min(1,rgb.r*1.18f);
                                        rgb.g*=Mathf.Lerp(1.28f,.85f,late);
                                        rgb.b*=.12f;
                                        float wash=Mathf.SmoothStep(0,1,Mathf.InverseLerp(1253,1265,frame));
                                        alpha*=e.Index==0 ? Mathf.Lerp(.77f,.58f,late) : Mathf.Lerp(.23f,.43f,wash);
                                    }
                                    if (layer.Id==3883 && e.Facing==0) alpha*=.75f;
                                    if (layer.Id==3885) scale*=1.25f;
                                    if (layer.Id==3880) alpha*=.53f;
                                    if (layer.Id==3861) alpha*=e.Facing==0 ? .12f : e.Facing==3 ? .08f : .42f;
                                    if (layer.Id==4115) alpha*=.28f+.72f*UltraWeather.TrainerFlash(frame);
                                    if (layer.Id==3862 && e.Facing==0)
                                    {
                                        if (e.Volume==7) scale*=1.12f;
                                        else
                                        {
                                            float flash=Mathf.InverseLerp(154,166,frame)*Mathf.InverseLerp(190,173,frame);
                                            alpha*=Mathf.Lerp(.18f,1,flash);
                                        }
                                    }
                                    if (layer.Id==3883 && (e.Program.Blend&255)==2) alpha*=.25f;
                                    if (layer.Id==3883 && e.Volume==6)
                                    {
                                        // Project the spherical cloud in depth instead of laying
                                        // every particle along the same circular outline.
                                        float z=Mathf.Repeat(seed*.381966f,1)*2-1;
                                        depth=z*pos.magnitude;
                                        pos*=Mathf.Sqrt(1-z*z);
                                        alpha*=.42f;
                                    }
                                    // Follow type 1 (UltraWeather.Emitter.Follow): the particle keeps the emitter's placement
                                    // from its birth tick, so smoke and dust stay where they were emitted as the source moves.
                                    if (attack!=null && e.Follow==1)
                                    {
                                        if (!birthOrigins.TryGetValue(frame-zOffset-age,out var origin))
                                            birthOrigins.Add(frame-zOffset-age,origin=AttackTransform(attack,frame-zOffset-age).position);
                                        // A screen emitter moves in the fixed +Z view, not
                                        // the changing world camera. Undo the sprite Y flip
                                        // for offsets expressed in that view's coordinates.
                                        bool screen=attack.Args[3]==1;
                                        var delta=Quaternion.Inverse(screen ? trainer.Facing : plane.rotation)*(origin-plane.position)/unit;
                                        if (screen && typeCut!=null) delta.y=-delta.y;
                                        pos+=new Vector2(delta.x,delta.y);
                                        depth+=delta.z;
                                    }
                                    var tint=new Color(rgb.r,rgb.g,rgb.b,alpha);
                                    if (layer.Id==3871)
                                    {
                                        // The moving camera crosses the disc. Fade nearby
                                        // sprites before perspective enlarges them over the shot.
                                        var lens=battleCamera.transform;
                                        float distance=Vector3.Dot(plane.position-lens.position,lens.forward);
                                        float near=battleCamera.nearClipPlane;
                                        float lensFade=Mathf.InverseLerp(near,Mathf.Max(near,distance*.6f),distance+depth*unit);
                                        tint.a*=lensFade;
                                        scale*=lensFade;
                                        if (e.Index==3) scale*=.16f;
                                        else if (e.Index==0) { tint.a*=.04f; scale*=.33f; }
                                        else tint.a*=.28f;
                                    }
                                    // A streak's origin is near its inner edge. Centring
                                    // the quad instead paints across the entire subject.
                                    bool stretched=e.Facing==3 || (attack!=null && e.Facing==4) || (layer.Id==3864 && e.Facing==1);
                                    // Inward streaks trail away from the center.
                                    if (layer.Id==3875 && e.Volume==14)
                                    {
                                        // The radius on the short side of the ellipse is
                                        // smaller. Point each trail back along its radius.
                                        float radius=pos.magnitude;
                                        axis=-pos.normalized;
                                        theta=Mathf.Atan2(axis.x,axis.y);
                                        pos+=axis*UltraWeather.Emitter.RayTravel(radius,dims.y*scale,e.PivotY,steps*e.Speed*velocity);
                                    }
                                    else if ((layer.Id is 3866 or 3870 or 3876) && e.RadialSpeed<0) { axis=-axis; theta+=Mathf.PI; }
                                    Vector2 along=stretched ? axis : Vector2.up;
                                    pos+=along*(dims.y*scale*e.PivotY);
                                    if (layer.Id==3862 && frame<240 && e.Volume==7 && e.ExtentX>0)
                                    {
                                        // Carry the light motes from the trainer to the
                                        // charge socket. Retain the emitter's spread and lifetime.
                                        float pull=Mathf.Clamp01((frame-174)/10f);
                                        Vector3 local=Quaternion.Inverse(plane.rotation)*(zCenter-plane.position);
                                        Vector3 path=local*(t*t*pull);
                                        // The flow narrows as it approaches the receiving socket.
                                        float spread=Mathf.Lerp(1,.35f,pull);
                                        pos.x*=spread;
                                        depth*=spread;
                                        pos.y=Mathf.Lerp(pos.y,axis.y*e.ExtentY*spread,pull);
                                        pos+=new Vector2(path.x,path.y)/unit;
                                        depth+=path.z/unit;
                                    }
                                    layer.Quad(pos*unit,new Vector2(dims.x,dims.y)*(unit*scale),tint,e.Tile(age,seed),
                                        stretched ? -theta : roll,age,seed,life,birth,depth*unit,
                                        layer.Id==3871 && stretched ? Quaternion.Inverse(view)*Vector3.up : default);
                                    continue;
                                }
                                float angle = seed * 2.39996f + t;
                                float travel = e.Speed * age * .01f;
                                if (layer.Id == 1406) travel = 1-t;
                                if (layer.Id == 1408) travel = t;
                                var p = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (travel * radius);
                                if (layer.Id == 1409) p.y -= radius*.7f;
                                var size = new Vector2(e.Width, e.Height) * (.008f * radius);
                                float rise = Mathf.Min(1, 2*t), fall = Mathf.Max(0, 2*t-1);
                                float opacity = Mathf.Clamp01(e.Alpha + e.Rise*rise + e.Fall*fall);
                                var color = new Color(e.Red, e.Green, e.Blue, opacity * .52f);
                                if (!reversion.Bond)
                                {
                                    // Ultra Sun's Primal sprites: the converted program with the emitter's own
                                    // colour, opacity and size envelope.
                                    int spriteBirth = e.Index*19 + at*7 + n*53;
                                    var rgb = e.TintAt(age, life, spriteBirth, bank: layer.Id);
                                    color = new Color(rgb.r, rgb.g, rgb.b, Mathf.Clamp01(e.Opacity(t)));
                                    var dims = e.Size(t);
                                    size = new Vector2(dims.x, dims.y) * (.008f * radius);
                                    layer.Quad(p, size, color, e.Tile(age, seed), -angle, age, seed, life, spriteBirth);
                                    continue;
                                }
                                // The two sequences share the charge mask. Tint the
                                // light with its matching jewel on the land variant.
                                if (reversion.Bond)
                                {
                                    float distance = layer.Id switch {
                                        1426 => 0, 1420 => .8f, 1421 => .95f, 1425 => 1.6f*(1-t),
                                        1422 => 2.6f*t, _ => 1+2*t
                                    };
                                    p = new Vector2(Mathf.Sin(angle),Mathf.Cos(angle))*distance*radius;
                                    if (layer.Id == 1420) p.y = floor-anchor.y + t*radius;
                                    if (layer.Id == 1426) size = Vector2.one*radius*3;
                                    color.a *= Mathf.Clamp01((end-frame)/5f);
                                }
                                layer.Quad(p, size, color, seed%(e.Columns*e.Rows), -angle);
                            }
                    }
                }
                layer.Upload();
            }
        }
    }
}
#endif
