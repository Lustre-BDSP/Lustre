// PC platform layer: a wild Alpha Pokemon's red eyes, on any model - BDSP's own, a converted one or an imported rig (PcBattleModel). NOT
// shipped code. The eye materials are the model's; their textures are recoloured from the model's own picture (AlphaEyes) and the
// recoloured part lights itself through the shader's emission mask, so it glows in the dark. Taken off again, everything is as before.
#if !SWITCH
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;

namespace PcPlatform
{
    public sealed class PcAlphaLook : MonoBehaviour
    {
        const string Layer="_L1Col0Tex", LayerKeyword="USE_LAYER1", Glow="_EmissionMaskTex", Unit="_PTex0", GlowKeyword="USE_EMISSION_MASK_TEX";
        const int Largest=1024;
        const float Every=.25f;     // a form change, a blink's or a petrified model's material swap is picked up this fast
        const float Strength=1.6f;

        sealed class Eye
        {
            internal Material Material, Original;       // Original: the renderer's own, replaced by a copy; null: changed in place
            internal readonly List<(Renderer renderer,int index)> Users=new();
            internal readonly List<Action> Undo=new();
            internal readonly List<Texture2D> Textures=new();
            internal string Kind="none";                // what was recoloured (tests)
        }

        readonly Dictionary<Material,Eye> eyes=new();
        readonly List<Renderer> renderers=new();
        readonly List<Material> materials=new();
        PcBattleModel rig;
        float next;
        int reading;
        bool looked;

        /// <summary>Eyes changed so far (tests).</summary>
        public int Count { get { int n=0; foreach (var eye in eyes.Values) if (eye.Textures.Count>0) n++; return n; } }

        /// <summary>The eye materials, and what else the model is drawn with (tests).</summary>
        public string Describe()
        {
            var names=new List<string>();
            foreach (var pair in eyes) if (pair.Key) names.Add(pair.Key.name+(pair.Value.Textures.Count>0 ? "*" : ""));
            var others=new SortedSet<string>(StringComparer.Ordinal);
            foreach (var skin in GetComponentsInChildren<SkinnedMeshRenderer>())
                foreach (var material in skin.sharedMaterials) if (material && !AlphaEyes.IsEye(material.name)) others.Add(material.name);
            return string.Join(" ",names)+" | "+string.Join(" ",others);
        }

        /// <summary>Every eye found so far has its colours (tests).</summary>
        public bool Settled => looked && reading==0;
        public bool Changes(Material material)
        {
            foreach (var eye in eyes.Values) if (eye.Material==material) return true;
            return false;
        }
        public string Kinds()
        {
            var kinds=new List<string>();
            foreach (var eye in eyes.Values) kinds.Add(eye.Kind);
            return string.Join(",",kinds);
        }

        public static PcAlphaLook Attach(GameObject owner)
        {
            if (!owner) return null;
            var look=owner.GetComponent<PcAlphaLook>();
            if (!look || !look.enabled) look=owner.AddComponent<PcAlphaLook>();
            return look;
        }

        public static void Detach(GameObject owner)
        {
            if (!owner) return;
            foreach (var look in owner.GetComponents<PcAlphaLook>())
            {
                if (!look.enabled) continue;
                look.enabled=false;
                look.Restore();
                Destroy(look);
            }
        }

        void Update()
        {
            if (Time.unscaledTime<next) return;
            next=Time.unscaledTime+Every;
            rig=null;
            foreach (var model in GetComponents<PcBattleModel>())
                if (model.enabled) { rig=model; break; }
            // An imported rig replaces the renderer's materials once its files are read.
            if (rig && !rig.ActiveSkin) return;
            looked=true;
            // An imported rig knows more than names: which shader draws a surface and which mesh it is.
            var known=rig ? rig.EyeMaterials : null;
            GetComponentsInChildren(true,renderers);
            foreach (var renderer in renderers)
            {
                if (renderer is not (SkinnedMeshRenderer or MeshRenderer)) continue;
                renderer.GetSharedMaterials(materials);
                bool changed=false;
                for (int i=0;i<materials.Count;i++)
                {
                    var material=materials[i];
                    if (!material || !(known!=null ? known.Contains(material.name) : AlphaEyes.IsEye(material.name)) || Ours(material)) continue;
                    bool own=rig && rig.Owns(material);
                    if (rig && !own) continue;      // the host model's slots draw nothing under an imported rig
                    if (!eyes.TryGetValue(material,out var eye))
                    {
                        // The rig animates its materials by reference: change those in place. A prefab's are shared by every
                        // Pokemon of the species: this one gets a copy.
                        eye=new Eye { Material=own ? material : new Material(material),Original=own ? null : material };
                        eyes.Add(material,eye);
                        Redden(eye,own && !rig.EyeSheet(material),own,own ? null : renderer,i);
                        if (own && rig.RedLight(material.name) is Action back) eye.Undo.Add(back);
                    }
                    if (own) continue;
                    eye.Users.Add((renderer,i));
                    materials[i]=eye.Material;
                    changed=true;
                }
                if (changed) renderer.SetSharedMaterials(materials);
            }
        }

        bool Ours(Material material)
        {
            foreach (var eye in eyes.Values) if (eye.Original && eye.Material==material) return true;
            return false;
        }

        // whole: the picture holds only the eyeball; sure: the material is an eye even where no eye is found in its picture (one plain colour)
        void Redden(Eye eye,bool whole,bool sure,Renderer renderer,int submesh)
        {
            var mat=eye.Material;
            // An eye of Ultra Sun that kept its program (PcUltraSurface): unit zero is its sheet, the others are light and coverage.
            bool program=mat.HasProperty(Unit);
            string slot=program ? Unit : PcBattleModel.ColorSlot(mat);
            var sheet=slot==null ? null : mat.GetTexture(slot);
            if (!sheet || SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null) return;
            var iris=mat.HasProperty(Layer) && mat.IsKeywordEnabled(LayerKeyword) ? mat.GetTexture(Layer) : null;
            var patch=sure ? whole ? default : rig.EyePatch(mat.name,program) : Patch(renderer,submesh,mat,slot,sheet);
            Read(sheet,(face,w,h)=>
            {
                byte[] holes=null;
                if (iris)
                {
                    holes=AlphaEyes.Holes(face);
                    int clear=0;
                    foreach (byte b in holes) if (b>127) clear++;
                    if (clear*200<holes.Length) holes=null;     // the layer is not what shows: a painted sheet after all
                }
                if (holes!=null) { eye.Kind="layer"; return (null,AlphaEyes.Mask(holes,w*h)); }
                var cover=whole ? null : AlphaEyes.Find(face,w,h,patch.corners,patch.mirrorU,patch.mirrorV,!sure);
                if (cover==null && !whole && (!sure || rig.Handheld)) return (null,null);
                eye.Kind=cover==null ? "whole" : "sheet";
                AlphaEyes.Redden(face,cover);
                return (face,AlphaEyes.Mask(cover,w*h));
            },(face,mask,w,h)=>
            {
                if (face!=null) Set(eye,slot,sheet,face,w,h);
                else if (mask!=null)        // the eyeball is the layer under the sheet
                    Read(iris,(ball,iw,ih)=>
                    {
                        AlphaEyes.Redden(ball,null);
                        return (ball,null);
                    },(ball,_,iw,ih)=>Set(eye,Layer,iris,ball,iw,ih));
                if (mask==null || !mat.HasProperty(Glow)) return;
                var before=mat.GetTexture(Glow);
                bool on=mat.IsKeywordEnabled(GlowKeyword);
                float use=mat.GetFloat("_EmissionMaskUse"),scale=mat.GetFloat("_EmissionScale"),value=mat.GetFloat("_EmissionMaskVal");
                eye.Undo.Add(()=>
                {
                    mat.SetTexture(Glow,before);
                    if (!on) mat.DisableKeyword(GlowKeyword);
                    mat.SetFloat("_EmissionMaskUse",use);
                    mat.SetFloat("_EmissionScale",scale);
                    mat.SetFloat("_EmissionMaskVal",value);
                });
                var map=Make(mask,w,h,true,sheet);
                eye.Textures.Add(map);
                mat.SetTexture(Glow,map);
                mat.EnableKeyword(GlowKeyword);
                mat.SetFloat("_EmissionMaskUse",1);
                mat.SetFloat("_EmissionScale",1);
                mat.SetFloat("_EmissionMaskVal",Strength);
            });
        }

        // The part of the picture that submesh shows (as PcBattleModel.EyePatch); null where its mesh cannot be read.
        static (float[] corners,bool mirrorU,bool mirrorV) Patch(Renderer renderer,int submesh,Material mat,string slot,Texture sheet)
        {
            var mesh=renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.TryGetComponent<MeshFilter>(out var filter) ? filter.sharedMesh : null;
            if (!mesh || !mesh.isReadable || submesh>=mesh.subMeshCount || mesh.GetTopology(submesh)!=MeshTopology.Triangles) return default;
            var uv=new List<Vector2>();
            var triangles=new List<int>();
            mesh.GetUVs(0,uv);
            mesh.GetTriangles(triangles,submesh);
            if (uv.Count==0) return default;
            Vector2 scale=mat.GetTextureScale(slot),offset=mat.GetTextureOffset(slot);
            var corners=new float[triangles.Count*2];
            for (int i=0;i<triangles.Count;i++)
            {
                var at=Vector2.Scale(uv[triangles[i]],scale)+offset;
                (corners[2*i],corners[2*i+1])=(at.x,at.y);
            }
            return (corners,sheet.wrapModeU==TextureWrapMode.Mirror,sheet.wrapModeV==TextureWrapMode.Mirror);
        }

        void Set(Eye eye,string slot,Texture before,byte[] rgba,int w,int h)
        {
            var mat=eye.Material;
            var picture=Make(rgba,w,h,false,before);
            eye.Textures.Add(picture);
            eye.Undo.Add(()=>mat.SetTexture(slot,before));
            mat.SetTexture(slot,picture);
        }

        static Texture2D Make(byte[] rgba,int w,int h,bool linear,Texture like)
        {
            var made=new Texture2D(w,h,TextureFormat.RGBA32,true,linear) { name=like.name+" alpha",wrapModeU=like.wrapModeU,wrapModeV=like.wrapModeV,
                filterMode=like.filterMode,anisoLevel=like.anisoLevel };
            made.SetPixelData(rgba,0);
            made.Apply(true,true);
            return made;
        }

        // The game's textures are on the GPU only: a copy comes back, the work on it is a worker thread's, the result is used here.
        void Read(Texture source,Func<byte[],int,int,(byte[] picture,byte[] mask)> work,Action<byte[],byte[],int,int> use)
        {
            int shrink=1;
            while (Mathf.Max(source.width,source.height)/shrink>Largest) shrink*=2;
            int w=Mathf.Max(1,source.width/shrink),h=Mathf.Max(1,source.height/shrink);
            reading++;
            var copy=RenderTexture.GetTemporary(w,h,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
            Graphics.Blit(source,copy);
            AsyncGPUReadback.Request(copy,0,TextureFormat.RGBA32,request=>
            {
                RenderTexture.ReleaseTemporary(copy);
                if (!this || !enabled || request.hasError) { reading--; return; }
                var bytes=request.GetData<byte>().ToArray();
                Finish(Task.Run(()=>work(bytes,w,h)),(picture,mask)=>use(picture,mask,w,h),source.name);
            });
        }

        async void Finish(Task<(byte[] picture,byte[] mask)> task,Action<byte[],byte[]> use,string name)
        {
            try
            {
                var (picture,mask)=await task;      // (Unity's own context: back on the main thread)
                if (this && enabled) use(picture,mask);
            }
            catch (Exception e) { Debug.LogWarning("[Alpha] "+name+": "+e.Message); }
            finally { reading--; }
        }

        void Restore()
        {
            foreach (var eye in eyes.Values)
            {
                if (eye.Original)
                {
                    foreach (var (renderer,index) in eye.Users)
                    {
                        if (!renderer) continue;
                        renderer.GetSharedMaterials(materials);
                        if (index>=materials.Count || materials[index]!=eye.Material) continue;
                        materials[index]=eye.Original;
                        renderer.SetSharedMaterials(materials);
                    }
                    Destroy(eye.Material);
                }
                else if (eye.Material)
                    for (int i=eye.Undo.Count-1;i>=0;i--) eye.Undo[i]();
                foreach (var texture in eye.Textures) Destroy(texture);
            }
            eyes.Clear();
        }

        void OnDestroy()
        {
            if (enabled) Restore();
        }
    }
}
#endif
