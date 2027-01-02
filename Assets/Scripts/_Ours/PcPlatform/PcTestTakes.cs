#if !SWITCH
// -pcinput command "takes": what every model makes of its extra takes (Player/PcPlatform/PcTakesCheck.cs).
//   takes dexb|dexf <from> <count> [poses]      the National Dex import's models as battlers or on the field, by their place in its model folder
//   takes battle|field <from> <count> [poses]   the game's own models that have such takes, by their place in the model table
// "hold": nothing that was loaded is let go (the graphics memory grows by every model). Without it the unused is thrown away every 20 models.
// Written to the test's picture folder: takes_<kind>_<from>.tsv, and with "poses" takes_<kind>_<from>.bin. The log has the milliseconds.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using SmartPoint.AssetAssistant;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static TakesCheck takes;

        static bool TakesStep(string[] a)
        {
            if (takes == null)
            {
                takes = new GameObject("PcTestTakes").AddComponent<TakesCheck>();
                takes.Begin(a[1], I(a[2]), I(a[3]), Array.IndexOf(a, "poses") > 0);
                takes.hold = Array.IndexOf(a, "hold") > 0;
            }
            if (!takes.Done) return false;
            Check(takes.Models > 0 && takes.Failed == 0, "takes " + a[1] + ": " + takes.Models + " models, " + takes.Failed + " failed, " + takes.Milliseconds + " ms of work");
            UnityEngine.Object.Destroy(takes.gameObject);
            takes = null;
            return true;
        }

        sealed class TakesCheck : MonoBehaviour
        {
            readonly List<(string name, string bundle, string file, string lively)> waiting = new();
            readonly System.Diagnostics.Stopwatch busy = new();
            string[] lines;
            string kind, into;
            int at, from;
            bool field;
            internal bool hold, full;
            AsyncOperation cleaning;
            AssetRequestOperation op;
            Task work;
            long spent;

            internal bool Done { get; private set; }
            internal int Models, Failed;
            internal long Milliseconds => spent / TimeSpan.TicksPerMillisecond + busy.ElapsedMilliseconds;

            internal void Begin(string what, int first, int count, bool poses)
            {
                kind = what;
                from = first;
                field = what is "field" or "dexf";
                into = Path.Combine(PcInput.ShotFolder, "takes_" + kind + "_" + from);
                if (poses) PcTakesCheck.Poses = new FileStream(into + ".bin", FileMode.Create);
                PcTakesCheck.Begin();
                if (what is "dexb" or "dexf")
                {
                    string folder = Path.Combine(Path.GetDirectoryName(PcMods.ModFilePath("NatDex/natdex.json")), "Models");
                    var files = Directory.GetFiles(folder, "*.ref");
                    Array.Sort(files, StringComparer.Ordinal);
                    files = files.Skip(first).Take(count).ToArray();
                    lines = new string[files.Length];
                    var lively = files.Select(f => field ? Lively(Path.GetFileNameWithoutExtension(f)) : null).ToArray();
                    void One(int i)
                    {
                        var parts = Path.GetFileNameWithoutExtension(files[i]).Split('_');
                        long began = System.Diagnostics.Stopwatch.GetTimestamp();
                        try { lines[i] = PcTakesCheck.Model(files[i], field, int.Parse(parts[0]), int.Parse(parts[1]), lively[i]); }
                        catch (Exception e) { lines[i] = Problem(files[i], e); }
                        System.Threading.Interlocked.Add(ref spent, (long)((System.Diagnostics.Stopwatch.GetTimestamp() - began) * (double)TimeSpan.TicksPerSecond / System.Diagnostics.Stopwatch.Frequency));
                        System.Threading.Interlocked.Increment(ref Models);
                    }
                    work = Task.Run(() => Parallel.For(0, files.Length, new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, SystemInfo.processorCount / 2) }, One));
                    return;
                }
                var seen = new HashSet<string>();
                foreach (var c in GameData.DataManager.PokemonInfo.Catalog)
                {
                    if (c == null || string.IsNullOrEmpty(c.AssetBundleName) || !seen.Add(c.AssetBundleName)) continue;
                    string file = PcMotionVariants.FileFor((int)c.MonsNo, c.FormNo), lively = field ? Lively((int)c.MonsNo + "_" + c.FormNo) : null;
                    string bundle = field ? global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(c.AssetBundleName) : global::Dpr.SubContents.Utils.GetBattlePokemonAssetbundleName(c.AssetBundleName);
                    // (the table names a few models nobody shipped: one such request stops the loader)
                    if (file == null && lively == null || !AssetManager.defaultDownloadManifest.IsExist(bundle)) continue;
                    string path = "AssetAssistant/Pokemon Database/" + bundle;
                    if (File.Exists(Path.Combine(PcData.StreamingAssets, path)) || PcMods.ModFilePath(path) != null) waiting.Add((kind + " " + c.AssetBundleName, bundle, file, lively));
                }
                waiting.RemoveRange(0, Math.Min(first, waiting.Count));
                if (waiting.Count > count) waiting.RemoveRange(count, waiting.Count - count);
                lines = new string[waiting.Count];
            }

            static string Lively(string name) => PcMods.ModFilePath("NatDex/Lively/" + name + ".llively");

            string Problem(string what, Exception e)
            {
                System.Threading.Interlocked.Increment(ref Failed);
                return what + "\tfailed: " + e.GetType().Name + " " + e.Message + "\n";
            }

            void Update()
            {
                if (Done) return;
                if (work != null) { if (work.IsCompleted) Finish(); return; }
                if (full)                       // (a frame later: the last model is gone only then)
                {
                    full = false;
                    GC.Collect();
                    cleaning = Resources.UnloadUnusedAssets();
                }
                if (cleaning != null)
                {
                    if (!cleaning.isDone) return;
                    cleaning = null;
                }
                if (op == null)
                {
                    if (at >= waiting.Count) { Finish(); return; }
                    op = AssetManager.AppendAssetBundleRequest(waiting[at].bundle, true, null, null);
                    AssetManager.DispatchRequests(null);
                    return;
                }
                var request = op.assetBundleRequest;
                if (request != null && request.status < RequestStatus.Complete) return;
                var (name, bundle, file, lively) = waiting[at];
                op = null;
                // (asleep: none of the model's own behaviours starts)
                var pen = new GameObject("pen");
                pen.SetActive(false);
                try
                {
                    GameObject prefab = null;
                    if (request?.cache?.loadedAssets != null)
                        foreach (var asset in request.cache.loadedAssets) if ((prefab = asset as GameObject) != null) break;
                    if (prefab == null) throw new InvalidDataException("no prefab in " + bundle);
                    var go = Instantiate(prefab, pen.transform);
                    var clips = go.GetComponentInChildren<BaseEntity>(true).GetAnimationPlayer().clips;
                    busy.Start();
                    lines[at] = PcTakesCheck.Native(name, go, go.GetComponentInChildren<Animator>(true).transform, clips, file, lively);
                }
                catch (Exception e) { lines[at] = Problem(name, e); }
                busy.Stop();
                Models++;
                at++;
                Destroy(pen);
                if (request != null && request.status == RequestStatus.Complete) AssetManager.UnloadAssetBundle(bundle);
                // (unloading a bundle leaves its textures and meshes; the game lets go of them after every battle and every 20 places)
                full = !hold && (at % 20 == 0 || at == waiting.Count);
            }

            void Finish()
            {
                PcTakesCheck.End();
                if (work?.Exception != null) { Failed++; Log("takes: " + work.Exception); }
                System.IO.File.WriteAllText(into + ".tsv", string.Concat(lines));
                Done = true;
            }
        }
    }
}
#endif
