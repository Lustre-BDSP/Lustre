// PC platform layer: prepare and install a National Dex mod from the start menu, from the first-start screen (an automatic
// update from the remembered dump folders) and headless (--prepare).
// The remembered folders (a Lustre extension, PcNatDexSources) live in settings.ini beside the game: written after a
// finished import while natdex_remember_dumps is not 0, removed by Forget. They are never logged; the log says only whether a
// saved folder is there and matches.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using PcConvert;

namespace PcPlatform
{
    public sealed class PcNatDexJob
    {
        public static readonly string[] Titles = PcNatDexSources.Titles;
        public volatile string Progress = "Opening local sources…";
        public string Summary, Problem;
        /// <summary>How far it is, game by game.</summary>
        public readonly NatDexProgress Parts = new NatDexProgress();
        public volatile bool Finished, Installing;
        /// <summary>The import finished and the layer is installed.</summary>
        public volatile bool Installed;
        volatile bool cancelled;
        readonly string[] paths;
        readonly string work, from;
        /// <summary>It was stopped or failed, and what was finished is kept: an import of the same games goes on from there.</summary>
        public bool Kept { get; private set; }
        /// <summary>Why it does not go on from the one that was stopped before (PcNatDexKept.Dropped), or null.</summary>
        public readonly string Anew;
        readonly ModImport importer;
        readonly ISet<int> species;
        readonly bool automatic;

        public static bool Image(int slot) => PcNatDexSources.Image(slot);
        /// <summary>Tests: only these species (--natdex-species), else null.</summary>
        internal static ISet<int> Few => PcNatDexSources.TrySpecies(PcArgs.Get("--natdex-species"),out var some) ? some : null;
        public static bool Accepts(string path) => PcNatDexSources.Accepts(path);
        public static string Folder(int slot,string path) => PcNatDexSources.Folder(slot,path);

        public PcNatDexJob(string[] sources,ModImport target,ISet<int> species=null,bool automatic=false)
        {
            species??=Few;
            paths=(string[])sources.Clone();
            importer=target;
            this.species=species;
            this.automatic=automatic;
            from=PcNatDexKept.Of(paths,species);
            work=PcNatDexKept.Take(from);
            Anew=PcNatDexKept.Dropped;
        }

        /// <summary>The importer this job installs with (its phase and progress while Installing).</summary>
        public ModImport Importer => importer;

        /// <summary>The chosen games whose copy is not up to date, and what they lack.</summary>
        public static List<NatDexContents.Older> Older(string[] paths) => NatDexContents.Of(paths,new Kraken());

        /// <summary>Which of these Pokemon would be missing after an import of these games (NatDexImport.Absent).</summary>
        public static HashSet<(int species,int form)> Absent(IEnumerable<(int species,int form)> asked,string[] paths) => NatDexImport.Absent(asked,paths,new Kraken(),Few);

        public void Cancel()
        {
            cancelled=true;
            importer.Cancel();
        }

        void Report(string message)
        {
            if (cancelled) throw new OperationCanceledException();
            message=PcNatDexSources.Redact(message,paths);
            if (message.StartsWith("National Dex added",StringComparison.Ordinal)) Summary=message;
            if (message.StartsWith("Prepared ",StringComparison.Ordinal) && message.Contains("Mega and Primal rules"))
                Summary+="\n"+message;
            Progress=message;
            UnityEngine.Debug.Log("[National Dex] "+message);
        }

        public void Run()
        {
            IDisposable held=null, registry=null;
            PcStageLog.Begin(StageName,importer.Workers);
            try
            {
                // (the whole job, not the installing alone: the build gives out shader numbers too, and another window's import would not know them)
                held=SetupLock.TryTake(importer.DataRoot,out string busy);
                if (held==null) { Problem=busy; return; }
                registry=GpuProgramIds.Hold();
                // A crash or forced exit must not trap the next launch in the same conversion.
                // Remember clears the marker in the same write as the successful source list.
                if (automatic && !PcNatDexSources.BeginUpdate())
                    throw new IOException("Cannot record the pending update in settings.ini. Check that the settings folder is writable.");
                Directory.CreateDirectory(work);
                string output=Path.Combine(work,PcNatDexKept.Output);
                long there=File.Exists(output) ? new FileInfo(output).Length : 0;
                string space=species==null || species.Count==0 ? PcPhoneWays.NoRoom(work,DataDisk.NationalDex(paths)-there) : null;
                if (space!=null) throw new IOException(space);
                PcNatDexKept.Note(work,paths,from);
                NatDexImport.Stage=name=>PcStageLog.Next("National Dex: "+name);
                NatDexImport.Progress=Parts;
                var decoder=new Kraken();
                if (!string.IsNullOrEmpty(paths[1]) || !string.IsNullOrEmpty(paths[3]) || !string.IsNullOrEmpty(paths[4]))
                    decoder.Require();   // (Scarlet/Violet, Legends: Arceus, Z-A: stops, naming the file)
                string whole=PcNatDexKept.Whole(output);      // (it was ended while it was installed)
                if (whole!=null)
                {
                    Summary=whole;
                    // (what is installed can be another one now than when it was made. Without the fact its installing had begun: it was looked at then, and lies differently)
                    if (DataPlaces.Fact(output,ImportSteps.Whole)!=null) NatDexImport.ValidateReplacement(LayerDir(),output,automatic);
                    PackFiles.Close(output);
                }
                else Build(output,decoder);
                Report("Installing National Dex…");
                Installing=true;
                importer.Run(output,ours:true);
                if (importer.Now==ModImport.Phase.Done)
                {
                    lock (importer.Errors) if (importer.Warnings.Remove(ModImport.AfterRestart)) Summary+="\n"+ModImport.AfterRestart;
                    Installed=true;
                    Remember(paths);
                }
            }
            catch (OperationCanceledException) { Problem=Cancelled; }
            catch (Exception e)
            {
                Problem=PcNatDexSources.Redact(SourceFiles.Sentence(e),paths);
                PcStageLog.Failure(e.GetType().Name+": "+PcNatDexSources.Redact(e.Message,paths),e.StackTrace);
            }
            finally
            {
                if (Installed || useless) PcNatDexKept.Throw(work); else Kept=PcNatDexKept.Keep(work);
                if (automatic && !Installed && (Problem==Cancelled || importer.Now==ModImport.Phase.Cancelled))
                    PcSettingsIni.Remove(PcNatDexSources.FailedKey);
                registry?.Dispose();
                held?.Dispose();
                NatDexImport.Stage=null;
                NatDexImport.Progress=null;
                PcStageLog.End(Installed ? "done" : Problem==Cancelled ? "stopped by the player" : "FAILED: "+(Problem ?? importer.Status));
                Finished=true;
            }
        }

        /// <summary>The import's name in the memory log.</summary>
        public const string StageName="the National Dex";
        const string Cancelled="Import cancelled.";
        bool useless;                                           // (these games give nothing: nothing to go on from)

        void Build(string output,Kraken decoder)
        {
            int count=NatDexImport.Build(paths[0],paths[1],paths[4],output,decoder,Report,species,paths[2],paths[3],
                paths[5],null,paths[7],paths[6],paths[8],paths[9],()=>cancelled,PcArgs.Get("--natdex-home-blueprints"),PcData.Root,complete:automatic,from:from);
            if (useless=count==0) throw new InvalidDataException("No usable models. Check your source selections. "+Progress);
            NatDexImport.ValidateReplacement(LayerDir(),output,automatic);
            // (what could not be read of the games: told at the end as well, the lines on the way pass quickly)
            var losses=SourceFiles.Losses(5);
            foreach (string line in losses.Take(4)) Summary+="\n"+PcNatDexSources.Redact(line,paths);
            if (losses.Count>4) Summary+=$"\n{losses.Count-4} more files could not be read.";
            Summary+="\nFull source and coverage report in NatDex/report.txt inside the installed mod.";
            ImportSteps.Settle(PackFiles.Mount(output),Summary);
        }

        // ------------------------------------------------------------------ the remembered dump folders (Lustre extension)

        /// <summary>natdex_remember_dumps (settings.ini, default on): a finished import keeps its dump folders. Off forgets them.</summary>
        public static bool RememberOn
        {
            get => PcSettingsIni.Get(PcNatDexSources.RememberKey) != "0";
        }

        /// <summary>Switches RememberOn; off removes the folders in the same write. False: the settings file could not be changed, and
        /// what was saved is still there.</summary>
        public static bool SetRemember(bool on)
        {
            bool written=PcSettingsIni.Replace(on ? Array.Empty<string>() : PcNatDexSources.AllKeys,
                "# National Dex (Lustre extension): 1 remembers the dump folders of a finished import, to update the layer " +
                "at start; 0 does not", PcNatDexSources.RememberKey+"="+(on ? "1" : "0"));
            UnityEngine.Debug.Log("[National Dex] "+(!written ? "the settings file could not be changed: remembering dump folders stays as it was"
                : on ? "dump folders are remembered" : "dump folders are not remembered, the saved ones were removed"));
            return written;
        }

        /// <summary>The Luminescent an import takes by itself (PcNatDexSources.Luminescent), null when it has to be selected.</summary>
        public static string Luminescent() => PcNatDexSources.Luminescent(LumiOriginals.Installed(),PcMods.SourceOf(LumiOriginals.Id));

        /// <summary>Keeps the folders of a finished import (slots it did not use are removed, and Luminescent when it is found without),
        /// unless remembering is off.</summary>
        public static void Remember(string[] sources)
        {
            if (!RememberOn || PcTarget.Other) return;
            var set=new List<string>();
            int kept=0;
            for (int i=Luminescent()==null ? 0 : 1;i<PcNatDexSources.Titles.Length;i++)
            {
                // (a phone's chooser: Android's copy goes when the import is done, and an iPhone forgets the right to read it)
                if (PcTarget.Phone && i<sources.Length && sources[i]!=null && (PcPickedCopy.IsCopy(sources[i]) || !(sources[i]+"/").StartsWith(PcPaths.UserDir+"/",StringComparison.Ordinal))) continue;
                string usable=PcNatDexSources.Usable(i,i<sources.Length ? sources[i] : null);
                string entry=usable==null ? null : PcNatDexSources.Encode(PcNatDexSources.Identity(i,usable),usable);
                if (entry!=null) { set.Add(PcNatDexSources.SettingKey(i)+"="+entry); kept++; }
            }
            if (!PcSettingsIni.Replace(PcNatDexSources.AllKeys,
                "# National Dex dump folders saved locally. Use Forget saved folders on the National Dex page to remove them.", set.ToArray()))
                throw new IOException("The layer was installed, but Lustre could not save the source folders. Check settings.ini and select the folders again.");
            UnityEngine.Debug.Log("[National Dex] remembered "+kept+" dump folder(s) in the local settings");
        }

        /// <summary>Removes the remembered folders (and the failed-update mark). False: the settings file could not be changed, and they
        /// are still in it.</summary>
        public static bool Forget()
        {
            bool removed=PcSettingsIni.Remove(new List<string>(PcNatDexSources.AllKeys).ToArray());
            UnityEngine.Debug.Log(removed ? "[National Dex] the saved dump folders were removed from the local settings"
                : "[National Dex] the saved dump folders could NOT be removed: settings.ini could not be written");
            return removed;
        }

        public static bool AnySaved()
        {
            for (int i=0;i<PcNatDexSources.Titles.Length;i++)
                if (!string.IsNullOrEmpty(PcSettingsIni.Get(PcNatDexSources.SettingKey(i)))) return true;
            return false;
        }

        /// <summary>The saved folders that still match, per slot (null elsewhere): the National Dex page starts with them.</summary>
        public static string[] SavedMatching()
        {
            var r=new string[PcNatDexSources.Titles.Length];
            if (!RememberOn) return r;
            for (int i=0;i<r.Length;i++)
            {
                string v=PcSettingsIni.Get(PcNatDexSources.SettingKey(i));
                if (PcNatDexSources.Check(i,v)==PcNatDexSources.State.Matches) PcNatDexSources.Decode(v,out _,out r[i]);
            }
            return r;
        }

        /// <summary>The installed National Dex layer (PcNatDexSources.InstalledLayer).</summary>
        public static string LayerDir()
        {
            return PcNatDexSources.InstalledLayer();
        }

        /// <summary>The plan of this start (Hold / headless); the start menu shows its Ask / Notice message.</summary>
        public static PcNatDexSources.Plan StartPlan;

        /// <summary>What to do about the installed layer at this start (PcNatDexSources.Assess); logs the saved folders' state
        /// without their paths (log: false when the caller prints plan.Log itself).</summary>
        public static PcNatDexSources.Plan Plan(bool automatic=true,bool log=true)
        {
            string layer=LayerDir();
            int installed=NatDexImport.CountedVersion(layer,NatDexImport.LayerVersion(layer));
            var plan=PcNatDexSources.Assess(installed,NatDexImport.OutputVersion,
                installed<NatDexImport.OutputVersion ? NatDexImport.StaleSince(installed,layer) : null,
                PcSettingsIni.Get,automatic,NatDexImport.NeedsCurlTable(layer,installed),Luminescent());
            if (plan.What!=PcNatDexSources.Action.Nothing) plan.Changes=NatDexImport.ChangesSince(installed,layer);
            if (log && plan.What!=PcNatDexSources.Action.Nothing)
            {
                UnityEngine.Debug.Log("[National Dex] layer output version "+installed+", this player writes "+NatDexImport.OutputVersion+
                    ": "+plan.What+(RememberOn ? "" : " (remembering dump folders is off)"));
                foreach (var line in plan.Log) UnityEngine.Debug.Log("[National Dex]   "+line);
            }
            StartPlan=plan;
            return plan;
        }

        /// <summary>The Luminescent importer for a National Dex layer; null with the reason when Luminescent is not installed.</summary>
        public static ModImport NewImporter(out string problem)
        {
            var import=PcPrepare.ModImporter("luminescent",out problem);
            if (import!=null && import.ForBase=="luminescent") return import;
            problem??="Install Luminescent Platinum first.";
            return null;
        }
    }
}
