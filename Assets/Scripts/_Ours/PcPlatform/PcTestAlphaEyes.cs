#if !SWITCH
// -pcinput command "alpha audit": do the eyes of every model turn red on a wild Alpha? By what is drawn, not by names. Our own.
//   alpha audit battle|field <from> <count>    the game's (and Luminescent's) models, by their place in the model table
//   alpha audit dexb|dexf <from> <count>       the National Dex import's rigs, as battlers or walking, by their place in its model folder
// Each model is drawn as an Alpha and, two frames later, without; the eye materials alone mark which pixels are eye. Written to the
// test's picture folder: al_audit_<kind>_<n>.png (pairs, plain left, Alpha right) and al_audit_<kind>.tsv, one line per model.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SmartPoint.AssetAssistant;
using UnityEngine;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static AlphaAudit audit;

        static bool AlphaAuditStep(string[] a)
        {
            if (audit == null)
            {
                audit = new GameObject("PcTestAlphaAudit").AddComponent<AlphaAudit>();
                audit.Begin(a[2], I(a[3]), I(a[4]));
            }
            if (!audit.Done) return false;
            Log("alpha audit " + a[2] + ": " + audit.Summary);
            Check(audit.Drawn > 0, "alpha audit " + a[2] + " " + a[3] + " " + a[4] + ": " + audit.Drawn + " models drawn");
            UnityEngine.Object.Destroy(audit.gameObject);
            audit = null;
            return true;
        }

        sealed class AlphaAudit : MonoBehaviour
        {
            const int Cell = 128, Columns = 8, Rows = 16, AtOnce = 6, Wide = 512;

            sealed class Item
            {
                public string Name, Bundle;
                public int Species = -1, Form, Frames, Slot;
                public bool Female;
                public AssetRequestOperation Op;
                public GameObject Go;
                public PcAlphaLook Look;
                public bool Loaded, Placed;
                public Color32[] Alpha, Ids;
                public Vector3 At, Toward;
                public Bounds Box;
                public float Size;
                public int Mask, Changed, Plain, Tries;
                public string Names, Kinds, Note;
            }

            readonly List<Item> waiting = new(), running = new();
            readonly List<string> lines = new();
            readonly Dictionary<string, int> bundles = new();
            string kind;
            float started;
            int from, places, written, sheets, redEnough, none;
            bool field, dex;
            Camera eye;
            RenderTexture target, wide;
            Texture2D read, readWide, sheet;
            Material mark;

            internal bool Done { get; private set; }
            internal int Drawn { get; private set; }
            internal string Summary => Drawn + " drawn, " + redEnough + " red, " + none + " without eye materials";

            internal void Begin(string what, int first, int count)
            {
                kind = what;
                started = Time.realtimeSinceStartup;
                from = first;
                field = what is "field" or "dexf";
                dex = what is "dexb" or "dexf";
                var catalog = GameData.DataManager.PokemonInfo.Catalog;
                var all = new List<Item>();
                if (dex)
                {
                    string folder = Path.Combine(Path.GetDirectoryName(PcMods.ModFilePath("NatDex/natdex.json")), "Models");
                    var files = Directory.GetFiles(folder, "*.ref");
                    Array.Sort(files, StringComparer.Ordinal);
                    foreach (string file in files)
                    {
                        var parts = Path.GetFileNameWithoutExtension(file).Split('_');
                        if (parts.Length != 2 || !int.TryParse(parts[0], out int species) || !int.TryParse(parts[1], out int look)) continue;
                        int form = PcConvert.SexLooks.Form(look);
                        var host = GameData.DataManager.GetPokemonCatalog((global::Pml.MonsNo)species, form, global::Pml.Sex.MALE, false)
                            ?? GameData.DataManager.GetPokemonCatalog((global::Pml.MonsNo)species, form, global::Pml.Sex.FEMALE, false)
                            ?? GameData.DataManager.GetPokemonCatalog((global::Pml.MonsNo)species, form, global::Pml.Sex.UNKNOWN, false);
                        if (host == null) { lines.Add(species + "_" + look + "\tno model entry"); continue; }
                        all.Add(new Item { Name = species + "_" + look, Bundle = host.AssetBundleName, Species = species, Form = form, Female = look != form });
                    }
                }
                else
                {
                    var seen = new HashSet<string>();
                    foreach (var c in catalog)
                        if (c != null && !string.IsNullOrEmpty(c.AssetBundleName) && seen.Add(c.AssetBundleName))
                            all.Add(new Item { Name = c.AssetBundleName, Bundle = c.AssetBundleName });
                }
                Log("alpha audit " + what + ": " + all.Count + " models in all");
                for (int i = first; i < all.Count && i < first + count; i++)
                {
                    all[i].Bundle = field ? global::Dpr.SubContents.Utils.GetPokemonAssetbundleName(all[i].Bundle) : global::Dpr.SubContents.Utils.GetBattlePokemonAssetbundleName(all[i].Bundle);
                    // (the table names a few models nobody shipped: one such request stops the loader)
                    string file = "AssetAssistant/Pokemon Database/" + all[i].Bundle;
                    if (AssetManager.defaultDownloadManifest.IsExist(all[i].Bundle)
                        && (File.Exists(Path.Combine(PcData.StreamingAssets, file)) || PcMods.ModFilePath(file) != null)) waiting.Add(all[i]);
                    else lines.Add(all[i].Name + "\tnot shipped");
                }
                transform.position = new Vector3(0f, -400f, 0f);
                eye = new GameObject("eye").AddComponent<Camera>();
                eye.transform.SetParent(transform, false);
                eye.enabled = false;
                eye.orthographic = true;
                eye.clearFlags = CameraClearFlags.SolidColor;
                eye.backgroundColor = new Color(.45f, .45f, .45f, 1f);
                eye.allowHDR = false;
                eye.allowMSAA = false;
                target = new RenderTexture(Cell, Cell, 24, RenderTextureFormat.ARGB32);
                eye.targetTexture = target;
                wide = new RenderTexture(Wide, Wide, 24, RenderTextureFormat.ARGB32);
                readWide = new Texture2D(Wide, Wide, TextureFormat.RGBA32, false);
                read = new Texture2D(Cell, Cell, TextureFormat.RGBA32, false);
                mark = new Material(Shader.Find("UI/Default")) { color = Color.green, mainTexture = Texture2D.whiteTexture, renderQueue = 4000 };
                Blank();
            }

            void Blank()
            {
                sheet = new Texture2D(Columns * Cell * 2, Rows * Cell, TextureFormat.RGBA32, false);
                sheet.SetPixels32(new Color32[sheet.width * sheet.height]);
                written = 0;
            }

            void Save()
            {
                if (written == 0) return;
                sheet.Apply();
                File.WriteAllBytes(Path.Combine(PcInput.ShotFolder, "al_audit_" + kind + "_" + from + "_" + sheets++ + ".png"), sheet.EncodeToPNG());
                Destroy(sheet);
                Blank();
            }

            void Update()
            {
                if (Done) return;
                if (waiting.Count > 0 && Time.realtimeSinceStartup - started > 230f)
                {
                    lines.Add("(out of time)\t" + waiting.Count + " left, from " + waiting[0].Name);
                    waiting.Clear();
                }
                while (running.Count < AtOnce && waiting.Count > 0)
                {
                    var item = waiting[0];
                    waiting.RemoveAt(0);
                    bundles.TryGetValue(item.Bundle, out int users);
                    bundles[item.Bundle] = users + 1;
                    item.Op = AssetManager.AppendAssetBundleRequest(item.Bundle, true, null, null);
                    AssetManager.DispatchRequests(null);
                    running.Add(item);
                }
                for (int i = running.Count - 1; i >= 0; i--)
                {
                    bool over;
                    try { over = Step(running[i]); }
                    catch (Exception e) { lines.Add(running[i].Name + "\tfailed: " + e.GetType().Name + " " + e.Message); over = true; }
                    if (!over) continue;
                    var item = running[i];
                    running.RemoveAt(i);
                    if (item.Go != null) { item.Go.SetActive(false); Destroy(item.Go); }
                    if (--bundles[item.Bundle] == 0 && item.Loaded) AssetManager.UnloadAssetBundle(item.Bundle);
                }
                if (running.Count > 0 || waiting.Count > 0) return;
                Save();
                File.WriteAllLines(Path.Combine(PcInput.ShotFolder, "al_audit_" + kind + "_" + from + ".tsv"), lines);
                Destroy(target);
                Destroy(read);
                Destroy(wide);
                Destroy(readWide);
                Destroy(mark);
                Destroy(sheet);
                Destroy(greenPixel);
                Done = true;
            }

            bool Step(Item item)
            {
                item.Frames++;
                if (item.Op != null)
                {
                    var request = item.Op.assetBundleRequest;
                    if (request != null && request.status < RequestStatus.Complete) return Late(item, 600, "still loading");
                    item.Op = null;
                    item.Loaded = request != null && request.status == RequestStatus.Complete;
                    GameObject prefab = null;
                    if (item.Loaded && request.cache?.loadedAssets != null)
                        foreach (var asset in request.cache.loadedAssets) if ((prefab = asset as GameObject) != null) break;
                    if (prefab == null) { lines.Add(item.Name + "\tno prefab in " + item.Bundle); return true; }
                    // the game's own behaviours stay asleep: only the model is wanted
                    var pen = new GameObject("pen");
                    pen.SetActive(false);
                    item.Go = Instantiate(prefab, pen.transform);
                    foreach (var behaviour in item.Go.GetComponentsInChildren<MonoBehaviour>(true)) if (behaviour != null) behaviour.enabled = false;
                    item.Go.transform.SetParent(transform, false);
                    item.Go.transform.localPosition = new Vector3(places++ % 24 * 200f + 400f, 0f, 0f);
                    item.Go.transform.localRotation = Quaternion.identity;
                    Destroy(pen);
                    if (!item.Go.activeSelf) item.Go.SetActive(true);
                    if (dex)
                    {
                        if (field) PcBattleModel.AttachField(item.Go, item.Species, item.Form, false, item.Female);
                        else PcBattleModel.Attach(item.Go, item.Species, item.Form, false, item.Female, () => 0, true);
                    }
                    item.Look = PcAlphaLook.Attach(item.Go);
                    item.Frames = 0;
                    return false;
                }
                if (item.Plain > 0)
                {
                    if (++item.Plain < 4) return false;
                    Finish(item);
                    return true;
                }
                PcBattleModel rig = null;
                if (dex)
                {
                    foreach (var model in item.Go.GetComponents<PcBattleModel>()) if (model.enabled) rig = model;
                    if (rig == null) { lines.Add(item.Name + "\tno rig"); return true; }
                    if (!rig.ActiveSkin || !PcBattleModel.IsPlaying(item.Species, item.Form, field)) return Late(item, 600, "rig not up");
                }
                // The colours come back from the card a few frames late; an imported eye opens with its first motion.
                if (item.Slot == 0) { item.Slot = item.Frames; return false; }
                int up = item.Frames - item.Slot;
                if (up < 24 || !item.Look.Settled && up < 200) return false;
                item.Note = up >= 200 ? "not settled" : "";
                bool? drawn = Draw(item);
                if (drawn == null) { item.Slot = item.Frames - 14; return false; }      // (blinking: again in ten frames)
                return !drawn.Value;
            }

            bool Late(Item item, int limit, string why)
            {
                if (item.Frames < limit) return false;
                lines.Add(item.Name + "\t" + why);
                return true;
            }

            Color32[] Shoot(bool large = false)
            {
                var into = large ? wide : target;
                var from = large ? readWide : read;
                PcUrpCameras.RenderInto(eye, into);
                var before = RenderTexture.active;
                RenderTexture.active = into;
                from.ReadPixels(new Rect(0, 0, into.width, into.height), 0, 0, false);
                RenderTexture.active = before;
                return from.GetPixels32();
            }

            // Marked green, and not green by itself.
            Color32[] Marked(List<(Renderer r, Material[] was, Material[] marked)> own, bool large)
            {
                var bare = Shoot(large);
                foreach (var o in own) o.r.sharedMaterials = o.marked;
                var ids = Shoot(large);
                foreach (var o in own) o.r.sharedMaterials = o.was;
                for (int i = 0; i < ids.Length; i++) if (Green(bare[i])) ids[i] = default;
                return ids;
            }

            static bool Green(Color32 c) => c.g > 110 && c.r < c.g * .5f && c.b < c.g * .5f;

            // BDSP's meshes carry vertex colours, which can hide the plain marker: the game's own material, all green and lit by itself.
            readonly List<Material> marks = new();
            Material Mark(Material of)
            {
                var made = new Material(of);
                marks.Add(made);
                if (greenPixel == null)
                {
                    greenPixel = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                    greenPixel.SetPixel(0, 0, Color.green);
                    greenPixel.Apply();
                }
                string slot = PcBattleModel.ColorSlot(made);
                if (slot != null) made.SetTexture(slot, greenPixel);
                made.DisableKeyword("USE_LAYER1");
                if (made.HasProperty("_EmissionMaskTex"))
                {
                    made.SetTexture("_EmissionMaskTex", Texture2D.whiteTexture);
                    made.EnableKeyword("USE_EMISSION_MASK_TEX");
                    made.SetFloat("_EmissionMaskUse", 1f);
                    made.SetFloat("_EmissionScale", 1f);
                    made.SetFloat("_EmissionMaskVal", 1.6f);
                }
                return made;
            }
            Texture2D greenPixel;

            void Aim(Bounds box, Vector3 toward, float size, Vector3 centre)
            {
                eye.transform.position = centre + toward * (box.extents.magnitude * 3f + 1f);
                eye.transform.rotation = Quaternion.LookRotation(-toward, Vector3.up);
                eye.orthographicSize = size;
                eye.nearClipPlane = .01f;
                eye.farClipPlane = box.extents.magnitude * 8f + 2f;
            }

            // The Alpha, from where its eyes are seen best. False: nothing to draw; null: they are not seen just now.
            bool? Draw(Item item)
            {
                var skins = new List<Renderer>();
                foreach (var r in item.Go.GetComponentsInChildren<Renderer>()) if (r.enabled && r is SkinnedMeshRenderer or MeshRenderer) skins.Add(r);
                if (skins.Count == 0) { lines.Add(item.Name + "\tnothing drawn"); return false; }
                var box = skins[0].bounds;
                eye.cullingMask = 0;
                foreach (var r in skins) { box.Encapsulate(r.bounds); eye.cullingMask |= 1 << r.gameObject.layer; }
                var names = new SortedSet<string>(StringComparer.Ordinal);
                var own = new List<(Renderer r, Material[] was, Material[] marked)>();
                foreach (var r in skins)
                {
                    var was = r.sharedMaterials;
                    var marked = (Material[])was.Clone();
                    bool any = false;
                    for (int i = 0; i < was.Length; i++)
                        if (was[i] != null && item.Look.Changes(was[i])) { marked[i] = dex ? mark : Mark(was[i]); any = true; names.Add(was[i].name); }
                    if (any) own.Add((r, was, marked));
                }
                Color32[] ids = null;
                Vector3 toward = item.Go.transform.forward, centre = box.center;
                float size = Mathf.Max(box.extents.x, box.extents.y) * 1.05f;
                int seen = 0;
                if (own.Count > 0)
                {
                    // from where most of the eye is seen, then closer
                    Vector3 best = toward;
                    foreach (var angle in new[] { (0f, 0f), (45f, 0f), (85f, 0f), (0f, 40f), (40f, 35f), (0f, -40f), (180f, 0f), (0f, 85f) })
                    {
                        var way = Quaternion.AngleAxis(angle.Item1, item.Go.transform.up) * Quaternion.AngleAxis(-angle.Item2, item.Go.transform.right) * item.Go.transform.forward;
                        Aim(box, way, size, centre);
                        int n = 0;
                        foreach (var c in Marked(own, true)) if (Green(c)) n++;
                        if (n > seen * 1.25f) { seen = n; best = way; }
                    }
                    if (seen < 12 && item.Tries++ < 12) return null;
                    toward = best;
                    for (int pass = 0; pass < 2 && seen > 0; pass++)
                    {
                        Aim(box, toward, size, centre);
                        ids = Marked(own, true);
                        int x0 = Wide, x1 = -1, y0 = Wide, y1 = -1;
                        for (int i = 0; i < ids.Length; i++)
                            if (Green(ids[i])) { x0 = Math.Min(x0, i % Wide); x1 = Math.Max(x1, i % Wide); y0 = Math.Min(y0, i / Wide); y1 = Math.Max(y1, i / Wide); }
                        if (x1 < 0) break;
                        float unit = size * 2f / Wide;
                        centre += eye.transform.right * (((x0 + x1 + 1) * .5f - Wide * .5f) * unit) + eye.transform.up * (((y0 + y1 + 1) * .5f - Wide * .5f) * unit);
                        size = Mathf.Max((Math.Max(x1 - x0, y1 - y0) + 1) * unit * .75f, size * .02f);
                    }
                    Aim(box, toward, size, centre);
                    ids = Marked(own, false);
                }
                else
                {
                    // nothing to go by: the upper front of it
                    centre += Vector3.up * box.extents.y * .35f;
                    size *= .7f;
                    Aim(box, toward, size, centre);
                }
                foreach (var made in marks) Destroy(made);
                marks.Clear();
                item.Alpha = Shoot();
                item.Ids = ids;
                (item.At, item.Toward, item.Box, item.Size, item.Mask) = (centre, toward, box, size, eye.cullingMask);
                (item.Names, item.Kinds, item.Changed) = (string.Join(",", names), item.Look.Kinds(), item.Look.Count);
                PcAlphaLook.Detach(item.Go);
                item.Plain = 1;
                return true;
            }

            void Finish(Item item)
            {
                eye.cullingMask = item.Mask;
                Aim(item.Box, item.Toward, item.Size, item.At);
                var plain = Shoot();
                var (alpha, ids) = (item.Alpha, item.Ids);
                int eyes = 0, red = 0, changed = 0, spill = 0, wasRed = 0;
                static bool Red(Color32 c) => c.r > 110 && c.g < c.r * .62f && c.b < c.r * .62f;
                for (int i = 0; i < alpha.Length; i++)
                {
                    int d = Math.Max(Math.Abs(alpha[i].r - plain[i].r), Math.Max(Math.Abs(alpha[i].g - plain[i].g), Math.Abs(alpha[i].b - plain[i].b)));
                    if (ids != null && Green(ids[i]))
                    {
                        eyes++;
                        if (d > 20) changed++;
                        if (Red(alpha[i])) red++;
                        if (Red(plain[i])) wasRed++;
                    }
                    else if (d > 20) spill++;
                }
                int column = written % Columns, row = Rows - 1 - written / Columns;
                sheet.SetPixels32(column * Cell * 2, row * Cell, Cell, Cell, plain);
                sheet.SetPixels32(column * Cell * 2 + Cell, row * Cell, Cell, Cell, alpha);
                lines.Add(string.Join("\t", item.Name, sheets + ":" + written, eyes, red, changed, wasRed, spill, item.Changed, item.Names, item.Kinds, item.Note));
                Drawn++;
                if (item.Names.Length == 0) none++;
                else if (red > 0) redEnough++;
                if (++written == Columns * Rows) Save();
            }
        }
    }
}
#endif
