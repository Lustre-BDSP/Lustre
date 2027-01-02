// PC platform layer: a gimmick's files parsed ahead on worker threads.
// Lustre (no source value): the Unity-free half of a Mega Evolution's or a Terastallization's start - its particle banks, the
// trainer's gesture data, the activation's scene, orb, crystal maps and sounds, the evolved form's model and motions - is parsed
// on worker threads from the moment the battle knows it may come (the move list offers the gimmick: Mega.MegaUi; the Mega scene
// starts: its form change), so the frame a scene starts in only makes Unity objects. Each result is taken once by the code that
// would otherwise parse it there; a miss, or a parse that failed, parses at that point as before (and fails there as before).
// Results not taken are dropped when a scene unloads (the battle ends).
#if !SWITCH
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using PcConvert;
using UnityEngine;
using UnityEngine.SceneManagement;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    internal static class PcPrewarm
    {
        static readonly Dictionary<string,Task> started=new(StringComparer.Ordinal);
        static bool hooked;
        static int generation;
        [ThreadStatic] static int? parsingGeneration;

        /// <summary>From the main thread, before the first Start of a battle.</summary>
        internal static void Hook()
        {
            if (hooked) return;
            hooked=true;
            SceneManager.sceneUnloaded+=_=>{ lock (started) { generation++; started.Clear(); } };
        }

        /// <summary>Starts work under key on a worker thread unless it was started already (any thread).</summary>
        internal static void Start<T>(string key,Func<T> work)
        {
            lock (started)
            {
                // A Tera scene schedules bank, sound and image work after its
                // own parse. Don't refill a cleared cache after a scene change.
                int scene=generation;
                if (parsingGeneration is int parent && parent!=scene || started.ContainsKey(key)) return;
                started.Add(key,Task.Run(()=>
                {
                    var previous=parsingGeneration;
                    parsingGeneration=scene;
                    try { return work(); }
                    finally { parsingGeneration=previous; }
                }));
            }
        }

        // Keep the immutable index for every battler until the scene unloads.
        // Form, sex and type are resolved on the battle thread after a form change.
        internal static IReadOnlyDictionary<string,TrinityTable> GemRows(string path)
        {
            lock (started)
                if (started.TryGetValue("tera placement:"+path,out var work) &&
                    work is Task<IReadOnlyDictionary<string,TrinityTable>> { IsCompletedSuccessfully:true } ready)
                    return ready.Result;
            return TeraMedia.IndexGems(File.ReadAllBytes(path));
        }

        internal static bool Pending(string key)
        {
            lock (started) return started.TryGetValue(key,out var task) && !task.IsCompleted;
        }

        /// <summary>The result of the work under key, once (waiting for it if it still runs); false when none was started or
        /// it failed.</summary>
        internal static bool Take<T>(string key,out T result)
        {
            result=default;
            Task task;
            lock (started)
                if (!started.Remove(key,out task)) return false;
            try
            {
                result=((Task<T>)task).GetAwaiter().GetResult();
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Prewarm] "+key+": "+e.Message);
                return false;
            }
        }

        // An ordinary move may use the field grade even when the player
        // never enables Terastallization. Keep the decoded table through
        // both turns of a charge and release, and clear it on scene unload.
        internal static void PrewarmGrade(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return;
            Hook();
            Start("svgrade:"+path,()=>SvColorLut.Build(File.ReadAllBytes(path)));
        }

        internal static bool GradeReady(string path,out float[] pixels)
        {
            lock (started)
            {
                if (started.TryGetValue("svgrade:"+path,out var task) &&
                    task is Task<float[]> { IsCompletedSuccessfully:true } ready)
                {
                    pixels=ready.Result;
                    return true;
                }
            }
            pixels=null;
            return false;
        }

        internal static string Bank(string file) => "ptcl:"+Path.GetFullPath(file);
        internal static string Sound(string file) => "wem:"+Path.GetFullPath(file);
        internal static string Image(string file) => "image:"+Path.GetFullPath(file);

        /// <summary>A particle bank's parse (PcMegaSequence.ParseBank) under Bank(file).</summary>
        internal static void ParseBank(string file)
        {
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return;
            Start(Bank(file),()=>PcMegaSequence.ParseBankFile(file));
        }

        /// <summary>A sound decoded to the samples AudioClip.SetData takes, under Sound(file).</summary>
        internal static (int rate,int channels,float[] samples) DecodeSound(string file) =>
            DecodeSound(File.ReadAllBytes(file),Path.GetExtension(file)==".wav");

        internal static (int rate,int channels,float[] samples) DecodeSound(byte[] data,bool wave)
        {
            var (rate,channels,pcm)=wave
                ? NatDexMoveMedia.Wave(data) : NatDexVoice.DecodeChannels(data);
            return (rate,channels,Array.ConvertAll(pcm,x=>x/32768f));
        }

        internal static void ParseSound(string file)
        {
            if (File.Exists(file)) Start(Sound(file),()=>DecodeSound(file));
        }

        internal static void ParseImage(string file)
        {
            if (File.Exists(file)) Start(Image(file),()=>new TrinityTexture(File.ReadAllBytes(file)));
        }

        internal static TrinityTexture TakeImage(string file) =>
            Take(Image(file),out TrinityTexture image) ? image : new TrinityTexture(File.ReadAllBytes(file));
    }

    public sealed partial class PcMegaSequence
    {
        public static void PrewarmTrainer(GameObject trainer)
        {
            try { PcMegaTrainer.PrewarmOutfit(trainer); }
            catch (Exception e) { Debug.LogWarning("[Trainer] Outfit prefetch: " + e.Message); }
        }

        // The elemental crystal selects the same trainer scene for status,
        // physical and special moves. A called attack gets its own entry
        // once its marker names the move, without another trainer rig.
        internal sealed class ZCutAssets
        {
            internal readonly UltraEffects.ZScene Scene;
            internal readonly Vector3 Origin;
            internal readonly byte[] Ring;
            internal readonly TrinityModel Rig;
            internal readonly Dictionary<string,UltraWeather.Image> Images;
            internal readonly TrinityMotion Motion;
            internal readonly string SoundPath;
            internal readonly float[] Sound;
            internal readonly Dictionary<int,float[][]> Cameras=new();
            internal readonly Dictionary<int,UltraWeather.Emitter[]> Particles=new();
            internal readonly Dictionary<int,(TrinityModel model,Dictionary<string,UltraWeather.Image> images,
                Dictionary<string,UltraWeather.WaterProgram> programs,int[] ranks)> Models=new();

            internal ZCutAssets(string archive,string ring,int type,int player,string sound,bool called)
            {
                using var reader=new BinaryReader(File.OpenRead(archive));
                var scene=Scene=new UltraEffects.ZScene(reader,622+2*type);
                var plan=new UltraEffects.ZTimeline(scene.Trainer,scene.Attack,!called,called);
                if (!called)
                {
                    Ring=File.ReadAllBytes(ring);
                    (Rig,Images)=UltraWeather.WaterMesh(Ring,false);
                }
                foreach (var (code,id) in plan.PrewarmBanks())
                {
                    switch (code)
                    {
                        case 161:
                            var pack=UltraEffects.PackSlot(scene.Bank(id),0x4350,player);
                            if (called) Origin=PcMegaTrainer.CalledOrigin(pack);
                            else Motion=AlolaMotion.Read(pack,Rig);
                            break;
                        case 41: case 42: case 43:
                            Cameras[id]=UltraEffects.TrainerCamera(scene.Bank(id));
                            break;
                        case 50: Particles[id]=UltraWeather.Particles(scene.Bank(id),true); break;
                        case 69 when id!=5909: Models[id]=DecodeWaterModel(scene.Bank(id),true); break;
                    }
                }
                if (!called && Motion==null) throw new InvalidDataException("Missing elemental Z gesture");
                if (!string.IsNullOrEmpty(sound))
                {
                    using var mix=File.OpenRead(sound);
                    SoundPath=sound;
                    Sound=UltraEffects.ReadZGestureAudio(mix,plan.Duration,plan.StartTick);
                }
            }
        }

        static string ZGestureKey(string archive,string ring,int type,int player,bool called) =>
            $"Z cut:{called}:{type}:{player}:{archive}:{ring}";

        public static void PrewarmZGesture(int type,int player)=>PrewarmTypeCut(type,player,false);

        public static void PrewarmCalledZ(int move,int player)
        {
            if (move is >=622 and <=657) PrewarmTypeCut((move-622)/2,player,true);
        }

        static void PrewarmTypeCut(int type,int player,bool called)
        {
            if ((uint)type>=18 || (uint)player>1) return;
            try
            {
                string archive=PcMods.ModFilePath("Mega/Weather/zscenes.bin");
                string ring=PcMods.ModFilePath("Mega/Weather/zring"+player+".bin");
                if (string.IsNullOrEmpty(archive) || string.IsNullOrEmpty(ring)) return;
                PcPrewarm.Hook();
                string sound=PcMods.ModFilePath("Mega/Weather/"+UltraEffects.ZSoundName(622+2*type));
                PcPrewarm.Start(ZGestureKey(archive,ring,type,player,called),()=>new ZCutAssets(archive,ring,type,player,sound,called));
            }
            catch (Exception e) { Debug.LogWarning("[Mega view] Z prewarm: "+e.Message); }
        }

        ZCutAssets zPrepared;

        /// <summary>Mega.MegaUi: the move list offers Mega Evolution (or Primal Reversion) to this battler. Its scene's banks and
        /// the trainer's gesture data are parsed ahead (PcPrewarm).</summary>
        public static void PrewarmMega(int species,bool gesture)
        {
            try
            {
                PcPrewarm.Hook();
                string bundle=Resolve("particles.bundle");
                if (bundle==null) return;
                // Every bank a Mega scene of this species can load: the shared shell, impact, ring and finale banks, and the
                // Primal banks of its own species only.
                string own="pm"+species.ToString("D4",System.Globalization.CultureInfo.InvariantCulture);
                foreach (string name in Directory.EnumerateFiles(Path.GetDirectoryName(bundle),"*.ptcl").Select(Path.GetFileName))
                    if (!name.Contains("_pm") || name.Contains(own)) PcPrewarm.ParseBank(Resolve(name));
                if (gesture && Resolve("hands.trskl")!=null)
                    PcPrewarm.Start(TrainerKey,()=>new TrinityTrainer(file=>File.ReadAllBytes(PcMods.ModFilePath("Mega/Presentation/"+file))));
            }
            catch (Exception e) { Debug.LogWarning("[Mega view] prewarm: "+e.Message); }
        }

        const string TrainerKey="mega trainer";

        internal static TrinityTrainer MegaTrainerSource() =>
            PcPrewarm.Take(TrainerKey,out TrinityTrainer source) ? source
                : new TrinityTrainer(file=>File.ReadAllBytes(PcMods.ModFilePath("Mega/Presentation/"+file)));

        internal static (TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,(TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],
            Dictionary<ulong,TrinityTexture>) ParseBankFile(string file) => ParseBank(file);

        /// <summary>A bank parsed ahead (PcPrewarm.ParseBank), or parsed now.</summary>
        static (TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,(TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],
            Dictionary<ulong,TrinityTexture>) TakeBank(string file) =>
            PcPrewarm.Take(PcPrewarm.Bank(file),out (TrinityParticles,Dictionary<ulong,TrinityParticles.Shape>,
                (TrinityParticles.ShaderStage vertex,TrinityParticles.ShaderStage fragment)[],Dictionary<ulong,TrinityTexture>) bank)
                ? bank : ParseBank(file);

        static string TeraSceneKey(string folder,int type,bool brief,bool water,bool floating,bool toss,bool mask,bool turtle) =>
            $"tera scene:{folder}|{type}|{brief}|{water}|{floating}|{toss}|{mask}|{turtle}";
        static string TeraShellKey(string folder,int type) => $"tera shell:{folder}|{type}";

        /// <summary>NatDex.TeraWildBattle: one that is Terastallized from the first picture stands in this battle. Its crown's banks and its crystal's maps are
        /// parsed ahead.</summary>
        public static void PrewarmCrown(int type,int species)
        {
            try { PrewarmCrownFiles(type,species); }
            catch (Exception e) { Debug.LogWarning("[Prewarm] Tera crown: "+e.Message); }
        }

        // The folder of the crown's files; null: this import has none.
        static string PrewarmCrownFiles(int type,int species)
        {
            PcPrewarm.Hook();
            string crown=PcMods.ModFilePath("NatDex/Tera/particles.bundle");
            if (string.IsNullOrEmpty(crown) || type<0) return null;
            string crownFolder=Path.GetDirectoryName(crown);
            string table=Path.Combine(crownFolder,TeraMedia.FileName(TeraMedia.GemTable));
            if (File.Exists(table))
                PcPrewarm.Start("tera placement:"+table,()=>TeraMedia.IndexGems(File.ReadAllBytes(table)));
            bool terapagos=TeraMedia.TerapagosScene(type,species);
            string Bank(string part) => Path.Combine(crownFolder,TeraMedia.FileName(part));
            bool mask=TeraMedia.MaskScene(type,species) && File.Exists(Bank(TeraMedia.MaskTimeline));
            if (mask) PcPrewarm.Start(MaskKey(crownFolder,type),()=>LoadMask(crownFolder,type));
            var parts=new List<string>{TeraMedia.Crown(type,mask),TeraMedia.Prism(type,mask),TeraMedia.Parts(type,mask),
                TeraMedia.Vanish(type,terapagos,mask),TeraMedia.Debris(type)};
            if (!terapagos && !mask) parts.Add(TeraMedia.Core(type));
            parts.AddRange(TeraMedia.Appear(type,terapagos,mask));
            parts.AddRange(TeraFaintLayers.Resources().Where(p=>p.EndsWith(".ptcl",StringComparison.Ordinal)));
            parts.AddRange(TeraFaintRecall.Resources());
            if ((uint)type<18 && File.Exists(Bank(TeraHit.Bank(type)))) parts.Add(TeraHit.Bank(type));
            foreach (string part in parts) PcPrewarm.ParseBank(Bank(part));
            string light=Bank(TeraMedia.StarLight);
            PcPrewarm.PrewarmGrade(light);
            PcPrewarm.Start(TeraShellKey(crownFolder,type),()=>CrystalMaps(crownFolder,type));
            return crownFolder;
        }

        /// <summary>NatDex.TeraCommands: the move list offers Terastallization of this battler into type. The crown's and the
        /// activation's banks, the activation's scene, orb maps and sounds, and the crystal's maps are parsed ahead.
        /// full: Violet's full cut with the trainer; trainer: a trainer model to throw the orb.</summary>
        public static void PrewarmTera(GameObject user,int type,int species,bool full,bool trainer)
        {
            try
            {
                string crownFolder=PrewarmCrownFiles(type,species);
                string scene=PcMods.ModFilePath("NatDex/TeraScene/particles.bundle");
                if (crownFolder==null || string.IsNullOrEmpty(scene)) return;
                bool terapagos=TeraMedia.TerapagosScene(type,species);
                bool mask=TeraMedia.MaskScene(type,species) && File.Exists(Path.Combine(crownFolder,TeraMedia.FileName(TeraMedia.MaskTimeline)));
                string folder=Path.GetDirectoryName(scene);
                string hitSound=TeraScene.SoundFile(folder,TeraHit.Audio);
                if (File.Exists(hitSound)) PcPrewarm.ParseSound(hitSound);
                bool orbs=Directory.EnumerateFiles(folder,"*.orb").Any();
                bool opening=full && trainer && orbs, toss=!full && trainer && orbs;
                if (opening)
                    PcPrewarm.Start("recall trainer:"+folder,()=>new TeraFaintActions.Trainer(
                        name=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(name)))));
                var model=user ? user.GetComponents<PcBattleModel>().FirstOrDefault(m=>m.enabled) : null;
                bool water=model && model.MoveStance==1, floating=model && model.MoveStance==2;
                bool maskCut=mask && File.Exists(Path.Combine(folder,TeraMedia.FileName(TeraScene.MaskTimeline)));
                bool turtleCut=terapagos && File.Exists(Path.Combine(folder,TeraMedia.FileName(TeraScene.TurtleTimeline)));
                PcPrewarm.Start(TeraSceneKey(folder,type,!opening,water,floating,toss,maskCut,turtleCut),()=>
                {
                    byte[] Read(string name)=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(name)));
                    var cut=new TeraScene(Read,type,!opening,water,floating,toss,maskCut,turtleCut);
                    var script=opening || toss ? new TeraScene.Trainer(Read,cut.Track) : null;
                    foreach (string bank in cut.Banks.Values) PcPrewarm.ParseBank(Path.Combine(folder,TeraMedia.FileName(bank)));
                    foreach (var cue in cut.Track.Events.Where(c=>c.Command=="Audio/PostEventAtObject"))
                        PcPrewarm.ParseSound(TeraScene.SoundFile(folder,cue.Name("EventName")));
                    if (script!=null)
                        foreach (var surface in script.Ball.Surfaces.Values)
                            foreach (var map in surface.Maps.Values)
                                PcPrewarm.ParseImage(Path.Combine(folder,TeraMedia.FileName(TeraScene.Trainer.OrbDir+map.File)));
                    return (cut,script);
                });
            }
            catch (Exception e) { Debug.LogWarning("[Tera] prewarm: "+e.Message); }
        }

        /// <summary>The crystal's shell (its maps and values) and its four maps, decoded.</summary>
        static (TeraMedia.Shell shell,Dictionary<string,TrinityTexture> maps) CrystalMaps(string folder,int type)
        {
            byte[] Read(string path)=>File.ReadAllBytes(Path.Combine(folder,TeraMedia.FileName(path)));
            var shell=new TeraMedia.Shell(Read,type);
            var maps=new Dictionary<string,TrinityTexture>(StringComparer.Ordinal);
            foreach (string slot in new[]{"NormalMap","EmissionColorMap","EmissionNormalMap","FresnelNoiseMap"})
                maps.Add(slot,new TrinityTexture(Read(shell.Maps[slot])));
            return (shell,maps);
        }
    }
}
#endif
