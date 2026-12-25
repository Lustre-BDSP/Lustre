// AnimationClips in Unity 7's layout (2026-11-21). The Switch's (2019.4) clips keep their muscle clip as fields (m_MuscleClip);
// Unity 7 keeps it as one blob (m_MuscleClipSize + m_MuscleClipBlob: a 32-byte header - an 8-byte pointer Unity fills when loaded,
// 0 when stored; the body size; a hash - then the ClipMuscleConstant in its memory layout) and converts every older clip when it
// loads ("AnimationClip ... was built by an older version of Unity ... loads more slowly" - 5-7 thousand per hour of play). The
// blob is Unity's own: the player loads the converted bundle once and hands over what it built (PcPlatform.PcClipBlobs), this
// writes the clips again with it in our layout (the script pack's "classes" 74), and Unity uses them as they are.
// All or nothing per type entry (every object of a type entry shares one tree; each entry has its own): a clip without a blob,
// or two clips of one key with different data anywhere in the bundle (the capture keeps one blob per key, so it cannot tell
// whose it is), leave that entry's clips as they were - converted at load, as before.
using System;
using System.Collections.Generic;

namespace PcConvert
{
    public static class ClipUpgrade
    {
        public const int AnimationClip = 74;
        /// <summary>Time spent in Upgrade, summed over all threads (Stopwatch ticks): reading the bundle, rewriting the clips,
        /// writing the bundle (the clip pass logs where its time goes).</summary>
        public static long ReadTicks, RewriteTicks, WriteTicks;

        /// <summary>The 2019.4-layout clips of a converted file (what an upgrade would rewrite).</summary>
        public static int OldClips(SerializedFile sf)
        {
            int n = 0;
            foreach (var o in sf.TableOrder)
                if (o.ClassId == AnimationClip && o.Type.Tree != null && o.Type.Tree.Child("m_MuscleClip") != null) n++;
            return n;
        }

        /// <summary>A converted bundle with its clips in our layout, or null when nothing changed. blobs: clip name -> the
        /// blob Unity built for it (header + body, the pointer zeroed).</summary>
        public static byte[] Upgrade(byte[] bundle, Dictionary<string, byte[]> blobs, ScriptPack pack, Dictionary<string, int> stats, string container)
        {
            byte[] hashes = null;
            var tree = pack != null ? pack.ClassTree(AnimationClip, out hashes) : null;
            if (tree == null || blobs == null || blobs.Count == 0) return null;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var a = UnityFs.Read(bundle);
            long t1 = System.Diagnostics.Stopwatch.GetTimestamp();
            System.Threading.Interlocked.Add(ref ReadTicks, t1 - t0);
            bool changed = false;
            // first every clip's key across the bundle's files: a key two different clips share is ambiguous
            var files = new List<(ArchiveEntry e, SerializedFile sf, List<(int ti, List<SerializedObject> objs, List<string> keys)> entries)>();
            var firstData = new Dictionary<string, byte[]>();
            var ambiguous = new HashSet<string>();
            foreach (var e in a.Entries)
            {
                if (e.IsStream) continue;
                var sf = SerializedFile.Read(e.Data, e.Name);
                var entries = new List<(int, List<SerializedObject>, List<string>)>();
                for (int ti = 0; ti < sf.Types.Count; ti++)
                {
                    var st = sf.Types[ti];
                    if (st.ClassId != AnimationClip || st.Tree == null || st.Tree.Child("m_MuscleClip") == null) continue;
                    var objs = new List<SerializedObject>();
                    foreach (var o in sf.TableOrder) if (o.TypeIndex == ti) objs.Add(o);
                    var keys = new List<string>(objs.Count);
                    foreach (var o in objs)
                    {
                        string key = ProbeKey(o, st.Tree);
                        keys.Add(key);
                        if (key == null) continue;
                        if (!firstData.TryGetValue(key, out var had)) firstData[key] = o.Data;
                        else if (!((ReadOnlySpan<byte>)had).SequenceEqual(o.Data)) ambiguous.Add(key);
                    }
                    entries.Add((ti, objs, keys));
                }
                files.Add((e, sf, entries));
            }
            firstData = null;
            foreach (var (e, sf, entries) in files)
            {
                bool fileChanged = false;
                foreach (var (ti, objs, keys) in entries)
                {
                    var st = sf.Types[ti];
                    bool all = true;
                    foreach (var key in keys) if (key == null || !blobs.ContainsKey(key) || ambiguous.Contains(key)) all = false;
                    if (!all) { Stats.Add(stats, "clips kept (no blob or a repeated name)", objs.Count); continue; }
                    var raws = new List<byte[]>(objs.Count);
                    for (int i = 0; i < objs.Count; i++)
                    {
                        byte[] blob = blobs[keys[i]];
                        byte[] raw;
                        try { raw = Transcode(objs[i], st.Tree, tree, blob, sf.BigEndianData); }
                        catch (ConvertException) { raw = SlowRewrite(objs[i], tree, blob, sf.BigEndianData); Stats.Add(stats, "clips by the slow path"); }
                        if (Verify)
                        {
                            var slow = SlowRewrite(objs[i], tree, blob, sf.BigEndianData);
                            if (!((ReadOnlySpan<byte>)slow).SequenceEqual(raw)) { Stats.Add(stats, "clips where the fast and slow paths differ"); raw = slow; }
                        }
                        raws.Add(raw);
                    }
                    st.Tree = tree;
                    if (hashes != null && hashes.Length >= 32) { st.OldTypeHash = new byte[16]; Mem.Copy(hashes, 16, st.OldTypeHash, 0, 16); }
                    for (int i = 0; i < objs.Count; i++) objs[i].Data = raws[i];
                    Stats.Add(stats, "clips upgraded", objs.Count);
                    fileChanged = true;
                }
                if (fileChanged) { e.Data = sf.Write(); changed = true; }
            }
            long t2 = System.Diagnostics.Stopwatch.GetTimestamp();
            System.Threading.Interlocked.Add(ref RewriteTicks, t2 - t1);
            if (!changed) return null;
            var outb = a.Write();
            System.Threading.Interlocked.Add(ref WriteTicks, System.Diagnostics.Stopwatch.GetTimestamp() - t2);
            return outb;
        }

        // Clips are matched to blobs by name and what the blob says about the clip (a file may hold several "Take 001"): the stop
        // time (bits), the streamed / dense / constant data sizes and the value-array delta's length. The blob's places (version
        // 2, Unity 7000.0.0a20; checked on 406 clips, 2026-11-21): the clip's offset pointer @0x610 (relative to itself), the
        // stop time @0x61C, the delta's count @0x950; in the clip: streamed count +0, dense samples +0x28, constant count +0x38.
        static string Key(string name, float stop, long streamed, long dense, long constant, long delta) =>
            name + "|" + BitConverter.SingleToInt32Bits(stop) + ":" + streamed + ":" + dense + ":" + constant + ":" + delta;

        /// <summary>The matching key of a blob Unity built for a clip of this name (null when the blob is not laid out as known).</summary>
        public static string BlobKey(string name, byte[] b)
        {
            if (b == null || b.Length < 0x958 + 8) return null;
            long cp = 0x610 + BitConverter.ToInt64(b, 0x610);
            if (cp < 0 || cp > b.Length - 0x3C) return null;
            return Key(name, BitConverter.ToSingle(b, 0x61C), BitConverter.ToUInt32(b, (int)cp), BitConverter.ToUInt32(b, (int)cp + 0x28),
                BitConverter.ToUInt32(b, (int)cp + 0x38), BitConverter.ToUInt32(b, 0x950));
        }

        static int Count(object v) => v is System.Collections.ICollection c ? c.Count : -1;

        static object Get(object d, string k) => d is Dictionary<string, object> m && m.TryGetValue(k, out var v) ? v : null;

        /// <summary>The same key from a clip's 2019.4 fields (null when they are not there).</summary>
        public static string ObjectKey(Dictionary<string, object> clip)
        {
            if (!(clip.TryGetValue("m_Name", out var nm) && nm is string name)) return null;
            var mc = Get(clip, "m_MuscleClip");
            var c = Get(Get(mc, "m_Clip"), "data") ?? Get(mc, "m_Clip");
            var stopV = Get(mc, "m_StopTime");
            if (c == null || stopV == null) return null;
            return Key(name, (float)Convert.ToDouble(stopV), Count(Get(Get(c, "m_StreamedClip"), "data")), Count(Get(Get(c, "m_DenseClip"), "m_SampleArray")),
                Count(Get(Get(c, "m_ConstantClip"), "data")), Count(Get(mc, "m_ValueArrayDelta")));
        }

        /// <summary>LUSTRE_CLIP_VERIFY=1: every clip also through the slow path (TypeValue read + rebuild + write), the bytes compared.</summary>
        public static readonly bool Verify = PcPlatform.PcEnvironment.Get("CLIP_VERIFY") == "1";

        /// <summary>The 2019 clip in our layout, the old way: every field as a value, rebuilt, written (the reference for Transcode).</summary>
        static byte[] SlowRewrite(SerializedObject o, TypeNode tree, byte[] blob, bool big)
        {
            Dictionary<string, object> old;
            try { old = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { old = x.Value; }
            old.Remove("m_MuscleClip");
            var value = (Dictionary<string, object>)ScriptPack.Rebuild(old, tree, null, "", null);
            value["m_MuscleClipSize"] = (long)(blob.Length - 32);
            value["m_MuscleClipBlob"] = blob;
            return TypeValue.WriteObject(value, tree, big);
        }

        // ------------------------------------------------------------------ the fast path: bytes, not values
        // Reading a clip as values (a Dictionary per struct, a boxed number per field) for 16 thousand clips took 1343 s of the 15
        // workers' time in the 2026-11-21 prepare - IL2CPP's one allocation lock. The two layouts differ in three places only
        // (m_MuscleClip -> m_MuscleClipSize + m_MuscleClipBlob; three fields more per generic binding; m_DiscreteCurves), so the
        // clip is copied by spans: a subtree of the same shape in both trees as its bytes (when it lands at the same offset mod 4 -
        // alignment counts from the object's start), others field by field; m_MuscleClip is skipped, noting what the key needs.

        sealed class Probe { public float Stop; public long Streamed = -1, Dense = -1, Constant = -1, Delta = -1; public string Name; }

        static int PrimSize(string t)
        {
            switch (t)
            {
                case "SInt8": case "UInt8": case "char": case "bool": return 1;
                case "short": case "SInt16": case "unsigned short": case "UInt16": return 2;
                case "int": case "SInt32": case "unsigned int": case "UInt32": case "Type*": case "float": return 4;
                case "long long": case "SInt64": case "unsigned long long": case "UInt64": case "FileSize": case "double": return 8;
                case "string": return -1;
                case "TypelessData": return -2;
                default: return 0;
            }
        }

        static void Advance(BinReader r, long n)
        {
            if (n < 0 || r.Pos + n > r.End) throw new ConvertException("clip read past the end");
            r.Pos += (int)n;
        }

        static void Note(Probe pr, string path, long count)
        {
            if (pr == null) return;
            switch (path)
            {
                case "m_MuscleClip/m_Clip/data/m_StreamedClip/data": case "m_MuscleClip/m_Clip/m_StreamedClip/data": pr.Streamed = count; break;
                case "m_MuscleClip/m_Clip/data/m_DenseClip/m_SampleArray": case "m_MuscleClip/m_Clip/m_DenseClip/m_SampleArray": pr.Dense = count; break;
                case "m_MuscleClip/m_Clip/data/m_ConstantClip/data": case "m_MuscleClip/m_Clip/m_ConstantClip/data": pr.Constant = count; break;
                case "m_MuscleClip/m_ValueArrayDelta": pr.Delta = count; break;
            }
        }

        static string Child(string path, string name) => path.Length == 0 ? name : path + "/" + name;

        /// <summary>Past one value of n, as TypeValue.Read would read it (the same alignment), allocating nothing. The path (for
        /// the probe's notes) only when there is a probe: built for every field it was 1.4 GB of strings per 2,200 clips - the
        /// phone's clip pass spent 257 s of its workers' time in this rewrite (2026-11-29).</summary>
        static void Skip(TypeNode n, BinReader r, Probe pr, string path)
        {
            bool align = n.Aligned;
            int ps = PrimSize(n.Type);
            if (ps > 0)
            {
                if (pr != null && path == "m_MuscleClip/m_StopTime") pr.Stop = r.F32();
                else Advance(r, ps);
            }
            else if (ps == -1)
            {
                int len = r.S32();
                if (pr != null && path == "m_Name" && len >= 0 && len <= r.End - r.Pos) pr.Name = System.Text.Encoding.UTF8.GetString(r.Data, r.Pos, len);
                Advance(r, len); r.Align(4);
            }
            else if (ps == -2) Advance(r, r.S32());
            else if (n.Type == "pair") { Skip(n.Children[0], r, pr, path); Skip(n.Children[1], r, pr, path); }
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                int size = r.S32();
                if (size < 0) throw new ConvertException("negative array length");
                Note(pr, path, size);
                var sub = n.Children[0].Children[1];
                if (sub.Aligned) SkipArray(sub, r, size);
                else
                {
                    int es = PrimSize(sub.Type);
                    if (es > 0) Advance(r, (long)es * size);
                    else for (int i = 0; i < size; i++) Skip(sub, r, null, path);
                }
            }
            else if (pr == null) foreach (var c in n.Children) Skip(c, r, null, null);
            else foreach (var c in n.Children) Skip(c, r, pr, Child(path, c.Name));
            if (align) r.Align(4);
        }

        /// <summary>As TypeValue.ReadArray: the elements of an array whose element type is aligned, one align at the end.</summary>
        static void SkipArray(TypeNode n, BinReader r, int size)
        {
            bool align = n.Aligned;
            int ps = PrimSize(n.Type);
            if (ps == -1) for (int i = 0; i < size; i++) { Advance(r, r.S32()); r.Align(4); }
            else if (ps == -2) for (int i = 0; i < size; i++) Advance(r, r.S32());
            else if (ps > 0) Advance(r, (long)ps * size);
            else if (n.Type == "pair") for (int i = 0; i < size; i++) { Skip(n.Children[0], r, null, ""); Skip(n.Children[1], r, null, ""); }
            else if (n.IsArray)
            {
                if (n.Children[0].Aligned) align = true;
                var sub = n.Children[0].Children[1];
                for (int i = 0; i < size; i++)
                {
                    int m = r.S32();
                    if (sub.Aligned) SkipArray(sub, r, m); else for (int j = 0; j < m; j++) Skip(sub, r, null, "");
                }
            }
            else for (int i = 0; i < size; i++) foreach (var c in n.Children) Skip(c, r, null, "");
            if (align) r.Align(4);
        }

        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, string> shapes =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, string>();

        static string Shape(TypeNode n) => shapes.GetValue(n, x =>
        {
            var sb = new System.Text.StringBuilder();
            sb.Append(x.Type).Append(' ').Append(x.Name).Append(x.Aligned ? "@" : "").Append('(');
            foreach (var c in x.Children) sb.Append(Shape(c)).Append(',');
            return sb.Append(')').ToString();
        });

        /// <summary>The matching key of a 2019-layout clip, from its bytes (null when it cannot be read).</summary>
        static string ProbeKey(SerializedObject o, TypeNode old)
        {
            try
            {
                var r = new BinReader(o.Data, o.File.BigEndianData);
                var pr = new Probe();
                foreach (var c in old.Children) Skip(c, r, pr, c.Name);
                if (pr.Name == null || pr.Streamed < 0 || pr.Dense < 0 || pr.Constant < 0 || pr.Delta < 0) return null;
                return Key(pr.Name, pr.Stop, pr.Streamed, pr.Dense, pr.Constant, pr.Delta);
            }
            catch (ConvertException) { return null; }
        }

        /// <summary>The 2019 clip in our layout, by spans (see above).</summary>
        static byte[] Transcode(SerializedObject o, TypeNode old, TypeNode tree, byte[] blob, bool big)
        {
            var r = new BinReader(o.Data, o.File.BigEndianData);
            var w = new BinWriter(o.Data.Length + blob.Length + 256, big);
            // the root by its children: the old ones' spans first (read order), then written in our order
            var spans = new Dictionary<string, (TypeNode node, int start)>();
            foreach (var c in old.Children) { spans[c.Name] = (c, r.Pos); Skip(c, r, null, null); }
            if (r.Pos != r.End) throw new ConvertException("clip with trailing bytes");
            foreach (var c in tree.Children)
            {
                if (c.Name == "m_MuscleClipSize") { TypeValue.Write((long)(blob.Length - 32), c, w); continue; }
                if (c.Name == "m_MuscleClipBlob") { TypeValue.Write(blob, c, w); continue; }
                if (spans.TryGetValue(c.Name, out var s)) { r.Pos = s.start; Copy(s.node, c, r, w); }
                else TypeValue.Write(ZeroOf(c), c, w);
            }
            if (tree.Aligned) w.Align(4);
            return w.ToArray();
        }

        [ThreadStatic] static int[] starts;
        [ThreadStatic] static int stackTop;

        // n's children -> the index of old's child of the same name (the last one, as a name -> span dictionary had it), or -1
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, Tuple<TypeNode, int[]>> nameMaps =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, Tuple<TypeNode, int[]>>();

        static int[] NameMap(TypeNode old, TypeNode n)
        {
            if (nameMaps.TryGetValue(old, out var hit) && ReferenceEquals(hit.Item1, n)) return hit.Item2;
            var map = new int[n.Children.Count];
            for (int j = 0; j < map.Length; j++)
            {
                map[j] = -1;
                for (int i = 0; i < old.Children.Count; i++) if (old.Children[i].Name == n.Children[j].Name) map[j] = i;
            }
            nameMaps.AddOrUpdate(old, Tuple.Create(n, map));
            return map;
        }

        // a field our layout adds: its zero value, made once per node (TypeValue.Write only reads it)
        static readonly System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, object> zeros =
            new System.Runtime.CompilerServices.ConditionalWeakTable<TypeNode, object>();

        static object ZeroOf(TypeNode c) => zeros.GetValue(c, ScriptPack.Zero);

        /// <summary>One value of old, written as n: its bytes when the shapes match and the offset agrees mod 4, else by parts.</summary>
        static void Copy(TypeNode old, TypeNode n, BinReader r, BinWriter w)
        {
            int start = r.Pos;
            if (Shape(old) == Shape(n))
            {
                Skip(old, r, null, null);
                if ((start - r.Start) % 4 == w.Length % 4) { w.Bytes(r.Data, start, r.Pos - start); return; }
                r.Pos = start;
            }
            int ps = PrimSize(old.Type);
            bool composite = ps == 0 && old.Type != "pair" && !old.IsArray && n.Children.Count > 0 && !n.IsArray && n.Type != "pair";
            if (old.IsArray && n.IsArray && !old.Children[0].Children[1].Aligned && !n.Children[0].Children[1].Aligned)
            {
                bool alignOld = old.Aligned || old.Children[0].Aligned, alignNew = n.Aligned || n.Children[0].Aligned;
                int size = r.S32();
                w.S32(size);
                var so = old.Children[0].Children[1];
                var sn = n.Children[0].Children[1];
                for (int i = 0; i < size; i++) Copy(so, sn, r, w);
                if (alignOld) r.Align(4);
                if (alignNew) w.Align(4);
                return;
            }
            if (composite)
            {
                // each old child's start on this thread's offset stack, then n's children from them (by the cached name map;
                // a dictionary per struct here - a generic binding's, thousands per clip - was the next-largest allocation)
                int k = old.Children.Count, at = stackTop;
                if (starts == null) starts = new int[256];
                if (at + k > starts.Length) Array.Resize(ref starts, Math.Max(starts.Length * 2, at + k));
                stackTop = at + k;
                try
                {
                    for (int i = 0; i < k; i++) { starts[at + i] = r.Pos; Skip(old.Children[i], r, null, null); }
                    int after = r.Pos;
                    var map = NameMap(old, n);
                    for (int j = 0; j < n.Children.Count; j++)
                    {
                        var c = n.Children[j];
                        int oi = map[j];
                        if (oi >= 0) { r.Pos = starts[at + oi]; Copy(old.Children[oi], c, r, w); }
                        else TypeValue.Write(ZeroOf(c), c, w);
                    }
                    r.Pos = after;
                }
                finally { stackTop = at; }
                if (old.Aligned) r.Align(4);
                if (n.Aligned) w.Align(4);
                return;
            }
            // anything else (a primitive at another offset, a changed type): as a value
            var v = TypeValue.Read(old, r);
            TypeValue.Write(ScriptPack.Rebuild(v, n, null, "", null), n, w);
        }

        /// <summary>A blob Unity handed over, checked (header: the body size; the type is the muscle clip's) and stored as Unity
        /// stores one (the pointer zeroed). Null when it does not look right.</summary>
        public static byte[] Stored(byte[] blob)
        {
            if (blob == null || blob.Length < 32) return null;
            uint body = (uint)(blob[8] | blob[9] << 8 | blob[10] << 16 | blob[11] << 24);
            if (body != blob.Length - 32) return null;
            var b = (byte[])blob.Clone();
            for (int i = 0; i < 8; i++) b[i] = 0;
            return b;
        }
    }
}
