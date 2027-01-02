// One Switch asset bundle -> a bundle our player (Unity 7000, Universal Render Pipeline) loads. The C# port of
// converter/udpr_convert/bundle.py (itself adapted from uDPRE's converter, MIT, u2-bot). What changes:
//  - the target platform of every serialized file; the file stays format 21 and the player upgrades the 2019.4 objects;
//  - texture data (Textures), mesh streams, a new .resS per serialized file;
//  - Shader objects: ours from the shader pack, Switch path IDs kept;
//  - MonoBehaviours of scripts whose layout changed: rebuilt in our layout from the script pack;
//  - the URP data rules of setup/stages/shaders.py (BlendUV1 map materials; Receive Shadows off -> rendering-layer bit 31).
// Bundle and CAB names stay the Switch ones. Converted and unconverted bundles of one reference chain must not be mixed.
using System;
using System.Collections.Generic;

namespace PcConvert
{
    public sealed class ConvertContext
    {
        public int Platform = 24;                       // 24 Linux, 19 Windows, 2 macOS, 9 iOS, 13 Android
        public bool GpuHasAstc;                         // keep ASTC textures as they are (phones, tablets)
        public bool GpuHasBc = true;                    // false: BC textures -> ETC2 / EAC (GPUs without BC: phones, iPhones)
        /// <summary>Transcoded textures kept by their source bytes for the conversion's other copies (TextureCache), or null.</summary>
        public TextureCache TextureCache;
        public ShaderPack Shaders;
        /// <summary>Optional owned shader writer. Null preserves the existing pack route; callers must supply a thread-safe implementation.</summary>
        public IShaderRewriter ShaderRewriter;
        public ScriptPack Scripts;
        /// <summary>Switch shader names of the shader containers: CAB name -> path ID -> name.</summary>
        public Dictionary<string, Dictionary<long, string>> ShaderNames = new Dictionary<string, Dictionary<long, string>>();
        /// <summary>The game's shaders, counted while they are converted; null: nobody asks.</summary>
        public ShaderCount ShaderCount;
        /// <summary>MonoScripts of other bundles: (CAB name, path ID) -> (script key, class).</summary>
        public Dictionary<(string, long), (string key, string cls)> ScriptIndex = new Dictionary<(string, long), (string, string)>();
        /// <summary>Or on demand: the MonoScripts of the file with this CAB name (null when unknown). Must be thread-safe.</summary>
        public Func<string, Dictionary<(string, long), (string key, string cls)>> ScriptsOfFile;
        public Func<string, long, string> ComponentScript; // callback targets outside the current bundle
        /// <summary>Optional: keeps the Switch type trees of Unity's classes as the bundles are read (ResourcesBundle needs them).</summary>
        public ClassTrees ClassTrees;
        /// <summary>Grade the native Pokémon colour bundles (TrinityHomeGrade.CommonModel) to HOME's colours. Off for the game's own
        /// data, whose textures keep their format; on only for the separate copies the "HOME colours" option uses (PcMods.HomeColorsDir).</summary>
        public bool HomeColors;

        /// <summary>This context with HomeColors on (everything else shared: the same shaders, scripts, caches).</summary>
        public ConvertContext WithHomeColors()
        {
            var c = (ConvertContext)MemberwiseClone();
            c.HomeColors = true;
            return c;
        }
    }

    public static class BundleConverter
    {
        const int Switch = 38;
        const string MapStandard = "Delphis/Map/Standard", CascadeFallback = "_CASCADE_BLENDUV0";
        const int CascadeBlendUV1 = 4;
        const uint ReceiveOffBit = 0x80000000u;
        static readonly HashSet<string> CascadeKeywords = new HashSet<string>
            { "_CASCADE_SINGLE", "_CASCADE_MULTI", "_CASCADE_BLENDUV0", "_CASCADE_EMISSION", "_CASCADE_MASK", "_CASCADE_SINGLE_SPEC" };
        static readonly HashSet<int> UnhandledStreamClasses = new HashSet<int> { 83, 329, 187, 117, 171, 188 };   // Audio/Video clip, Texture2DArray/3D, Sparse, CubemapArray

        sealed class StreamFile
        {
            readonly BinWriter w = new BinWriter(1 << 16);
            public int Length => w.Length;
            public int Add(byte[] d) { w.Align(16); int o = w.Length; w.Bytes(d); return o; }
            public byte[] Bytes() => w.ToArray();
        }

        sealed class StreamSource
        {
            readonly Dictionary<string, byte[]> sources;
            readonly Dictionary<string, List<(long off, long size)>> used = new Dictionary<string, List<(long, long)>>();
            public StreamSource(Dictionary<string, byte[]> s) { sources = s; }
            /// <summary>Mods: data a stream path names that is in no file (Coronet Platinum's pm0128_13 / 14 name a CAB found in no
            /// bundle - broken on the Switch too) reads as null instead of failing the bundle.</summary>
            public bool Lenient;

            public byte[] Read(Dictionary<string, object> sd)
            {
                long size = Convert.ToInt64(sd["size"]);
                if (size == 0) return Array.Empty<byte>();
                string path = (string)sd["path"];
                string name = path.Substring(path.LastIndexOf('/') + 1);
                if (!sources.TryGetValue(name, out var src))
                {
                    if (Lenient) return null;
                    throw new ConvertException($"stream path {path} names no known stream file");
                }
                long off = Convert.ToInt64(sd["offset"]);
                if (off + size > src.Length) throw new ConvertException($"stream {name} range {off}+{size} beyond its {src.Length} bytes");
                if (!used.TryGetValue(name, out var l)) used[name] = l = new List<(long, long)>();
                l.Add((off, size));
                var b = new byte[size];
                Mem.Copy(src, (int)off, b, 0, (int)size);
                return b;
            }

            public string Uncovered()
            {
                foreach (var kv in sources)
                {
                    var ranges = used.TryGetValue(kv.Key, out var l) ? l : new List<(long, long)>();
                    ranges.Sort();
                    long covered = 0, end = 0;
                    foreach (var (off, size) in ranges)
                        if (off + size > end) { covered += off + size - Math.Max(off, end); end = off + size; }
                    long gap = kv.Value.Length - covered;
                    if (gap > 16 * (ranges.Count + 1)) return $"{kv.Key}: {gap} bytes";
                }
                return null;
            }
        }

        /// <summary>The object's value and the zero bytes after its type tree's end (Luminescent's rebuilt meshes).</summary>
        static (Dictionary<string, object> v, byte[] tail) ReadTree(SerializedObject o, Dictionary<string, int> stats)
        {
            try { return (TypeValue.ReadObject(o), Array.Empty<byte>()); }
            catch (TrailingBytesException x)
            {
                var body = TypeValue.WriteObject(x.Value, o.Type.Tree, o.File.BigEndianData);
                int tailLen = o.Data.Length - body.Length;
                bool ok = tailLen > 0 && tailLen <= 16 && body.AsSpan().SequenceEqual(o.Data.AsSpan(0, body.Length));
                for (int i = body.Length; ok && i < o.Data.Length; i++) ok = o.Data[i] == 0;
                if (!ok) throw;
                Stats.Add(stats, "zero_tails");
                var tail = new byte[tailLen];
                return (x.Value, tail);
            }
        }

        static void Save(SerializedObject o, Dictionary<string, object> v, byte[] tail)
        {
            var body = TypeValue.WriteObject(v, o.Type.Tree, o.File.BigEndianData);
            if (tail.Length == 0) { o.Data = body; return; }
            var d = new byte[body.Length + tail.Length];
            Mem.Copy(body, 0, d, 0, body.Length);
            o.Data = d;
        }

        /// <summary>A fallback's bytes go into the serialized file's own stream (outStream): its stream path then names that stream,
        /// whatever stream it named before (a mod texture pointing into a stream file the mod left out).</summary>
        static void PointAtOwnStream(Dictionary<string, object> sd, string ownRes)
        {
            string path = (string)sd["path"];
            if (path.Substring(path.LastIndexOf('/') + 1) == ownRes) return;
            sd["path"] = "archive:/" + ownRes.Substring(0, ownRes.Length - ".resS".Length) + "/" + ownRes;
        }

        // Wait for the entire local palette before grading eye and mouth
        // sheets. A serialized file may list the face before the body.
        sealed class ModelColors
        {
            public readonly Dictionary<string,TrinityTexture> Maps = new();
            public readonly List<Action> Writes = new();
        }

        static void ConvertTexture(ModelColors colors, SerializedObject o, StreamSource streams, StreamFile outStream, string ownRes, ConvertContext ctx, Dictionary<string, int> stats)
        {
            var (t, tail) = ReadTree(o, stats);
            var sd = t.TryGetValue("m_StreamData", out var sdo) ? (Dictionary<string, object>)sdo : null;
            bool streamed = sd != null && Convert.ToInt64(sd["size"]) > 0;
            byte[] data = streamed ? streams.Read(sd) : (byte[])t["image data"] ?? Array.Empty<byte>();
            if (data == null)
            {
                // its data is nowhere (a mod's broken texture): a 4 x 4 transparent texture in its place
                Stats.Add(stats, "missing_stream");
                int n = t.TryGetValue("m_ImageCount", out var ic0) ? Math.Max(1, Convert.ToInt32(ic0)) : 1;
                var empty = new byte[64 * n];
                t["m_Width"] = 4; t["m_Height"] = 4; t["m_MipCount"] = 1; t["m_TextureFormat"] = Textures.RGBA32;
                t["m_CompleteImageSize"] = 64; t["m_PlatformBlob"] = Array.Empty<byte>();
                t["image data"] = Array.Empty<byte>(); sd["offset"] = (ulong)outStream.Add(empty); sd["size"] = (uint)empty.Length;
                PointAtOwnStream(sd, ownRes);
                Save(o, t, tail);
                return;
            }
            int images = t.TryGetValue("m_ImageCount", out var ic) ? Math.Max(1, Convert.ToInt32(ic)) : 1;
            int fmt0 = Convert.ToInt32(t["m_TextureFormat"]);
            int tw = Convert.ToInt32(t["m_Width"]), th = Convert.ToInt32(t["m_Height"]), tm = Convert.ToInt32(t["m_MipCount"]);
            if (colors != null && o.ClassId == 28 && images == 1 &&
                t.TryGetValue("m_Name",out var texName) && texName is string name && TrinityHomeGrade.IsAlbedo(name) &&
                Textures.Albedo(fmt0,tw,th,tm,data) is byte[] rgba)
            {
                // Retail colour maps use ASTC and DXT5. Decode on mobile too, including
                // every mip, and leave normal, ambient and emission maps alone.
                colors.Maps.Add(name,new TrinityTexture(tw,th,rgba));
                colors.Writes.Add(() =>
                {
                    t["m_TextureFormat"] = Textures.RGBA32;
                    t["m_CompleteImageSize"] = rgba.Length;
                    t["m_PlatformBlob"] = Array.Empty<byte>();
                    if (streamed)
                    {
                        t["image data"] = Array.Empty<byte>();
                        sd["offset"] = (ulong)outStream.Add(rgba);
                        sd["size"] = (uint)rgba.Length;
                        PointAtOwnStream(sd,ownRes);
                    }
                    else t["image data"] = rgba;
                    Save(o,t,tail);
                    Stats.Add(stats,"decoded");
                    Stats.Add(stats,"home_colors");
                });
                return;
            }
            int fmt; byte[] nd; string kind;
            // a BC / crunched texture transcoded before in this conversion (the same bytes in another bundle): its result again
            var cache = !ctx.GpuHasBc && (Bc.Handles(fmt0) || fmt0 == 28 || fmt0 == 29) && TextureCache.Worth(tw, th) ? ctx.TextureCache : null;
            string key = cache != null ? TextureCache.Key(fmt0, tw, th, tm, images, data) : null;
            if (cache != null && cache.TryGet(key, out fmt, out nd)) kind = "transcoded";
            else
            {
                (fmt, nd, kind) = Textures.Convert(fmt0, tw, th, tm, images, data, ctx.GpuHasAstc, ctx.GpuHasBc);
                if (cache != null && kind == "transcoded") cache.Put(key, fmt, nd);
            }
            Stats.Add(stats, kind);
            bool hasBlob = t.TryGetValue("m_PlatformBlob", out var pb) && ((System.Collections.IList)pb).Count > 0;
            if (kind == "copy")
            {
                if (streamed)
                {
                    sd["offset"] = (ulong)outStream.Add(nd); sd["size"] = (uint)nd.Length;
                    t["m_PlatformBlob"] = Array.Empty<byte>();
                    Save(o, t, tail);
                }
                else if (hasBlob) { t["m_PlatformBlob"] = Array.Empty<byte>(); Save(o, t, tail); }
                return;
            }
            t["m_TextureFormat"] = fmt;
            t["m_CompleteImageSize"] = nd.Length / images;
            t["m_PlatformBlob"] = Array.Empty<byte>();
            if (streamed) { t["image data"] = Array.Empty<byte>(); sd["offset"] = (ulong)outStream.Add(nd); sd["size"] = (uint)nd.Length; }
            else t["image data"] = nd;
            Save(o, t, tail);
        }

        static void ConvertStreamObject(SerializedObject o, StreamSource streams, StreamFile outStream, string ownRes, Dictionary<string, int> stats)
        {
            var (t, tail) = ReadTree(o, stats);
            if (!t.TryGetValue("m_StreamData", out var sdo)) return;
            var sd = (Dictionary<string, object>)sdo;
            if (Convert.ToInt64(sd["size"]) == 0) return;
            var data = streams.Read(sd);
            if (data == null) { Stats.Add(stats, "missing_stream"); data = new byte[Convert.ToInt64(sd["size"])]; PointAtOwnStream(sd, ownRes); }
            sd["offset"] = (ulong)outStream.Add(data); sd["size"] = (uint)data.Length;
            Save(o, t, tail);
            Stats.Add(stats, "streams");
        }

        static string MaterialShaderName(SerializedFile sf, Dictionary<string, object> t, ConvertContext ctx, Dictionary<long, string> local)
        {
            var sh = (Dictionary<string, object>)t["m_Shader"];
            int fid = Convert.ToInt32(sh["m_FileID"]);
            long pid = Convert.ToInt64(sh["m_PathID"]);
            if (pid == 0) return null;
            if (fid == 0) return local.TryGetValue(pid, out var n) ? n : null;
            return ctx.ShaderNames.TryGetValue(sf.Externals[fid - 1].FileName, out var names) && names.TryGetValue(pid, out var nm) ? nm : null;
        }

        static void FixMaterial(SerializedObject o, ConvertContext ctx, Dictionary<long, string> local, Dictionary<string, int> stats)
        {
            var (t, tail) = ReadTree(o, stats);
            if (MaterialShaderName(o.File, t, ctx, local) != MapStandard) return;
            var props = (Dictionary<string, object>)t["m_SavedProperties"];
            double cascade = -1;
            foreach (object[] kv in (System.Collections.IList)props["m_Floats"])
                if ((string)kv[0] == "_Cascade") cascade = Convert.ToDouble(kv[1]);
            if ((int)cascade != CascadeBlendUV1) return;
            if (t.TryGetValue("m_ShaderKeywords", out var kwo))
            {
                var kws = new List<string>(((string)kwo).Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries));
                foreach (var k in kws) if (CascadeKeywords.Contains(k)) return;
                kws.Add(CascadeFallback);
                t["m_ShaderKeywords"] = string.Join(" ", kws);
            }
            else throw new ConvertException("material without m_ShaderKeywords (a newer layout)");
            Save(o, t, tail);
            Stats.Add(stats, "blenduv1_materials");
        }

        static void FixRenderer(SerializedObject o, Dictionary<string, int> stats)
        {
            var (t, tail) = ReadTree(o, stats);
            if (!t.TryGetValue("m_ReceiveShadows", out var rs) || Convert.ToInt32(rs) != 0 || !t.TryGetValue("m_RenderingLayerMask", out var mo)) return;
            uint mask = Convert.ToUInt32(mo);
            if ((mask & ReceiveOffBit) != 0) return;
            t["m_RenderingLayerMask"] = mask | ReceiveOffBit;
            Save(o, t, tail);
            Stats.Add(stats, "receive_off_renderers");
        }

        static Dictionary<string, byte[]> ConvertSerialized(SerializedFile sf, Dictionary<string, byte[]> sources, string ownRes, string container,
            ConvertContext ctx, Dictionary<string, int> stats, bool strictStreams, Dictionary<(string, long), (string, string)> bundleScripts,
            Func<string, long, string> targetScript, IShaderBundleRewriteSession sourceRewrite, int sourceMemberOrdinal)
        {
            if (sf.TargetPlatform != Switch) throw new ConvertException($"{container}: target platform {sf.TargetPlatform}, expected Switch ({Switch})");
            sf.TargetPlatform = ctx.Platform;
            var local = new Dictionary<long, string>();
            bool hasShaders = false;
            var sourceNames = sourceRewrite as IShaderBundleSourceNameProvider;
            foreach (var o in sf.TableOrder)
            {
                if (o.ClassId != 48) continue;
                string name;
                if (sourceNames != null)
                {
                    name = sourceNames.GetRequiredSourceShaderName(sourceMemberOrdinal, o.PathId);
                    if (string.IsNullOrEmpty(name) || name.Length > 16384 || name.IndexOf('\0') >= 0)
                        throw new ConvertException($"{container}: captured Shader name is unavailable or invalid for member {sourceMemberOrdinal}, path {o.PathId}");
                }
                else name = ShaderPack.ShaderName(o);
                local[o.PathId] = name;
                hasShaders = true;
                Stats.Add(stats, "shader_objects");                             // (mod.json records how many a mod converted)
            }
            var streams = new StreamSource(sources) { Lenient = !strictStreams };
            var outStream = new StreamFile();
            var model = TrinityHomeGrade.CommonModel(container);
            var packed = TrinityHomeGrade.PackedModel(container);
            var colors = ctx.HomeColors && (model.HasValue || packed.HasValue) ? new ModelColors() : null;
            foreach (var o in new List<SerializedObject>(sf.TableOrder))
            {
                var tree = o.Type.Tree;
                if (tree == null) throw new ConvertException($"{container}: no type tree");
                string tn = tree.Type;
                int cid = o.ClassId;
                long t0 = Now();
                if (cid == 28 || cid == 89) { ConvertTexture(colors, o, streams, outStream, ownRes, ctx, stats); Spent(2, t0); continue; }
                else if (cid == 43) ConvertStreamObject(o, streams, outStream, ownRes, stats);
                else if (cid == 21) FixMaterial(o, ctx, local, stats);
                else if (tn.EndsWith("Renderer", StringComparison.Ordinal) && tn != "CanvasRenderer") FixRenderer(o, stats);
                else if (UnhandledStreamClasses.Contains(cid)) throw new ConvertException($"{container}: {tn} objects are not handled yet");
                Spent(3, t0);
            }
            if (colors != null && colors.Maps.Count > 0)
            {
                if (model.HasValue) TrinityHomeGrade.ApplyCommon(model.Value,colors.Maps);
                else TrinityHomeGrade.ApplyPacked(packed.Value,colors.Maps);
                foreach (var write in colors.Writes) write();
            }
            long ts = Now();
            if (ctx.Scripts != null)
            {
                var index = new Dictionary<(string, long), (string, string)>(ctx.ScriptIndex);
                foreach (var kv in bundleScripts) index[kv.Key] = kv.Value;
                ctx.Scripts.Apply(sf, index, stats, ctx.ScriptsOfFile, targetScript);
            }
            Spent(4, ts); ts = Now();
            if (hasShaders)
            {
                IShaderRewriter shaderWriter = ctx.ShaderRewriter ?? ctx.Shaders;
                if (shaderWriter == null) throw new ConvertException($"{container}: holds Shader objects and no shader pack was given");
                if (sourceRewrite != null) ShaderRewriters.OnScheduler(() => sourceRewrite.Apply(sf, sourceMemberOrdinal, stats));
                else
                {
                    ctx.ShaderCount?.Begin(container, sf);
                    try { ShaderRewriters.Apply(shaderWriter, sf, container, stats); }   // (on the first start's shader threads)
                    catch { ctx.ShaderCount?.Failed(container); throw; }
                    ctx.ShaderCount?.Finished(container);
                }
            }
            Spent(5, ts);
            int clips = ClipUpgrade.OldClips(sf);
            if (clips > 0) Stats.Add(stats, "clips", clips);                    // (the bundle goes to the clip upgrade)
            if (strictStreams)
            {
                var gap = streams.Uncovered();
                if (gap != null) throw new ConvertException($"{container}: stream data no converted object accounts for: {gap}");
            }
            var res = new Dictionary<string, byte[]>();
            if (sources.ContainsKey(ownRes) || outStream.Length > 0) res[ownRes] = outStream.Bytes();
            return res;
        }

        /// <summary>What a bundle's AssetBundle object says about it: its name, the bundles it needs and its asset paths.</summary>
        public sealed class BundleInfo
        {
            public string Name;
            public List<string> Dependencies = new List<string>(), AssetPaths = new List<string>();
        }

        /// <summary>The AssetBundle object (class 142) of a bundle (the file's bytes), or null: what the game's manifest (Dpr.bin)
        /// records for it. A data mod that ADDS bundles (a new species' models) ships no manifest of its own; the importer keeps
        /// this for each of its bundles (ModImport, Lustre/bundles.json) and the player adds the ones the game's manifest lacks
        /// (PcModsBundles.AddBundleRecords).</summary>
        public static BundleInfo ReadBundleInfo(byte[] bundle)
        {
            foreach (var e in UnityFs.Read(bundle).Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                foreach (var o in sf.TableOrder)
                {
                    if (o.ClassId != 142 || o.Type.Tree == null) continue;
                    var (t, _) = ReadTree(o, new Dictionary<string, int>());
                    object n;
                    if (!t.TryGetValue("m_AssetBundleName", out n) || string.IsNullOrEmpty(Convert.ToString(n))) t.TryGetValue("m_Name", out n);
                    var info = new BundleInfo { Name = Convert.ToString(n) };
                    if (t.TryGetValue("m_Dependencies", out var d) && d is System.Collections.IList dl)
                        foreach (var x in dl) info.Dependencies.Add(Convert.ToString(x));
                    if (t.TryGetValue("m_Container", out var c) && c is System.Collections.IList cl)
                        foreach (var kv in cl) if (kv is object[] p && p.Length > 0) info.AssetPaths.Add(Convert.ToString(p[0]));
                    return string.IsNullOrEmpty(info.Name) ? null : info;
                }
            }
            return null;
        }

        /// <summary>Where the conversion's time goes, summed over all threads (Stopwatch ticks; 2026-11-29, the phone's first start):
        /// see TimeNames. PcPrepare logs them after the convert step.</summary>
        public static readonly long[] Ticks = new long[9];
        public static readonly string[] TimeNames = { "unpack", "read objects", "textures", "other objects", "scripts", "shaders", "write objects", "pack", "bundles with clips (whole)" };
        static long Now() => System.Diagnostics.Stopwatch.GetTimestamp();
        static void Spent(int i, long since) => System.Threading.Interlocked.Add(ref Ticks[i], Now() - since);
        public static string TimeSummary()
        {
            double f = System.Diagnostics.Stopwatch.Frequency;
            var parts = new List<string>();
            for (int i = 0; i < Ticks.Length; i++) parts.Add($"{TimeNames[i]} {Ticks[i] / f:F1} s");
            return string.Join(", ", parts);
        }

        /// <summary>Converts one Switch bundle (the file's bytes) -> the new bundle's bytes. container: its path under
        /// AssetAssistant. strictStreams = false for mod bundles (mod tools leave replaced texture data behind).</summary>
        public static byte[] ConvertBundle(byte[] src, string container, ConvertContext ctx, Dictionary<string, int> stats, bool strictStreams = true)
            => ConvertBundleCore(src, container, ctx, stats, strictStreams, false, out _, out _);

        /// <summary>Explicit developer handoff only. Requires a session completion/result provider; no empty fallback,
        /// registry polling, publication, backend selection or shared ConvertContext mutation.</summary>
        public static PreparedBundleConversion ConvertBundleWithPreparedResult(byte[] src, string container, ConvertContext ctx, Dictionary<string, int> stats, bool strictStreams = true)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (stats == null) throw new ArgumentNullException(nameof(stats));
            ConvertBundleCore(src, container, ctx, stats, strictStreams, true, out var prepared, out var ownedConverted);
            return new PreparedBundleConversion(ownedConverted, prepared);
        }

        static byte[] ConvertBundleCore(byte[] src, string container, ConvertContext ctx, Dictionary<string, int> stats, bool strictStreams, bool takePrepared, out PreparedShaderArtifacts prepared, out byte[] preparedConverted)
        {
            prepared = null;
            preparedConverted = null;
            string originalHash = takePrepared ? PreparedShaderArtifacts.Hash(src ?? throw new ArgumentNullException(nameof(src))) : null;
            // each copy is let go as soon as it is used (prepare's peak memory: IL2CPP's collector scans stacks conservatively, so a
            // local that still points at an array keeps it alive)
            // Only an explicitly selected source-bound writer captures. It must copy/own any retained input.
            // Capture precedes parsing/mutation; disposal spans parsing, all members and final archive serialization.
            using IShaderBundleRewriteSession sourceRewrite =
                (ctx.ShaderRewriter ?? ctx.Shaders) is IShaderBundleSourceCapture sourceCapture
                    ? sourceCapture.CaptureSource(src, container)
                        ?? throw new ConvertException($"{container}: shader source capture returned no session")
                    : null;
            if (takePrepared)
            {
                if (!(sourceRewrite is IShaderBundleRewriteCompletion) || !(sourceRewrite is IShaderBundlePreparedResultProvider))
                    throw new ConvertException($"{container}: this explicit handoff requires a completion/result-provider session");
                if (PreparedShaderArtifacts.Hash(src) != originalHash) throw new ConvertException($"{container}: source capture mutated original archive bytes");
            }
            long tBundle = Now(), t0 = tBundle;
            var a = UnityFs.Read(src);
            src = null;
            Spent(0, t0); t0 = Now();
            if (a.Repaired) Stats.Add(stats, "repaired_block_table");
            var sfs = new List<(ArchiveEntry e, SerializedFile sf, int sourceOrdinal)>();
            var sources = new Dictionary<string, byte[]>();
            for (int sourceOrdinal = 0; sourceOrdinal < a.Entries.Count; sourceOrdinal++)
            {
                var e = a.Entries[sourceOrdinal];
                if (e.IsStream) { if (!e.Name.EndsWith(".resS", StringComparison.Ordinal)) throw new ConvertException($"{container}: archive entry {e.Name} not handled yet"); sources[e.Name] = e.Data; }
                else sfs.Add((e, SerializedFile.Read(e.Data, e.Name), sourceOrdinal));
                e.Data = null;                                          // (the objects are copies; the streams are in sources)
            }
            Spent(1, t0);
            if (ctx.ClassTrees != null) foreach (var (_, sf, _) in sfs) ctx.ClassTrees.Capture(sf);    // (before the conversion changes them)
            if (sfs.Count == 0) throw new ConvertException($"{container}: no serialized file in the bundle");
            var bundleScripts = new Dictionary<(string, long), (string, string)>();
            foreach (var (_, sf, _) in sfs) foreach (var kv in ScriptPack.MonoScripts(sf)) bundleScripts[kv.Key] = kv.Value;
            var components = new Dictionary<(string, long), (string file, long id)>();
            if (ctx.Scripts?.MigratesAnimation == true)
                foreach (var (_, sf, _) in sfs) ScriptPack.IndexComponents(sf, components);
            string TargetScript(string file, long id) =>
                components.TryGetValue((file, id), out var pointer)
                    ? ScriptPack.FindScript(pointer, bundleScripts, ctx.ScriptIndex, ctx.ScriptsOfFile).key
                    : ctx.ComponentScript?.Invoke(file, id);

            var newStreams = new Dictionary<string, byte[]>();
            for (int i = 0; i < sfs.Count; i++)
            {
                var (e, sf, sourceOrdinal) = sfs[i];
                var mine = new Dictionary<string, byte[]>();
                if (sources.TryGetValue(e.Name + ".resS", out var r)) { mine[e.Name + ".resS"] = r; sources.Remove(e.Name + ".resS"); }
                r = null;
                foreach (var kv in ConvertSerialized(sf, mine, e.Name + ".resS", container, ctx, stats, strictStreams, bundleScripts, TargetScript, sourceRewrite, sourceOrdinal)) newStreams[kv.Key] = kv.Value;
                mine = null;
                t0 = Now();
                e.Data = sf.Write();
                Spent(6, t0);
                sfs[i] = (e, null, sourceOrdinal);
                sf = null;
            }
            foreach (var e in a.Entries)
                if (e.IsStream)
                {
                    if (newStreams.TryGetValue(e.Name, out var d))
                        e.Data = d;
                    else if (sources.TryGetValue(e.Name, out var orphan))
                    {
                        // a stream no serialized file of the archive is named for: nothing can point into it (Reformed Platinum's
                        // fc0003_00 / fc_darach carry one named after the CAB they had before; their textures are inline) - as it was
                        e.Data = orphan;
                        Stats.Add(stats, "orphan_streams");
                    }
                    else throw new ConvertException($"{container}: stream entry {e.Name} without its serialized file");
                }
            // a serialized file whose archive had no stream entry but now writes one (a mod's missing-stream fallbacks): add it
            foreach (var kv in newStreams)
                if (!a.Entries.Exists(x => x.Name == kv.Key)) a.Entries.Add(new ArchiveEntry { Name = kv.Key, Flags = 0, Data = kv.Value });
            t0 = Now();
            var packed = a.Write();
            Spent(7, t0);
            if (stats.TryGetValue("clips", out int nc) && nc > 0) Spent(8, tBundle);
            string convertedHash = takePrepared ? PreparedShaderArtifacts.Hash(packed) : null;
            if (sourceRewrite is IShaderBundleRewriteCompletion completion) completion.Complete(packed);
            if (takePrepared)
            {
                if (PreparedShaderArtifacts.Hash(packed) != convertedHash) throw new ConvertException($"{container}: completion mutated converted archive bytes");
                // Allocate the result's private archive copy before the provider consumes its registry ticket.
                byte[] ownedConverted = (byte[])packed.Clone();
                var result = ((IShaderBundlePreparedResultProvider)sourceRewrite).TakePreparedArtifacts();
                if (result == null) throw new ConvertException($"{container}: result provider returned no prepared artifacts");
                result.RequireMatches(originalHash, convertedHash);
                if (PreparedShaderArtifacts.Hash(packed) != convertedHash) throw new ConvertException($"{container}: result provider mutated converted archive bytes");
                prepared = result;
                preparedConverted = ownedConverted;
            }
            return packed;
        }
    }
}
