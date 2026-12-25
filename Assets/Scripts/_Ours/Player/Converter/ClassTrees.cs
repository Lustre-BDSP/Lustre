// Type trees of Unity's own classes (every class but MonoBehaviour), as the Switch build (Unity 2019.4) wrote them into its
// bundles. resources.assets carries no type trees; ResourcesBundle gives its objects these. They are collected while the
// bundles are converted (ConvertContext.ClassTrees: one tree per class and Unity version, the first seen) and kept in
// <data>/Lustre/class_trees.bin, so a later start can build the Resources bundle without reading the bundles again. Scan reads
// bundles for the classes still missing (a conversion resumed from an older player).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    public sealed class ClassTrees
    {
        const string Magic = "LCT1";
        const int BlobVersion = 21;
        readonly ConcurrentDictionary<string, (byte[] hash, byte[] blob)> map = new ConcurrentDictionary<string, (byte[], byte[])>();

        public int Count => map.Count;

        static string Key(string unityVersion, int classId) => unityVersion + ":" + classId;

        /// <summary>Keeps the trees of this file's classes not seen yet (thread-safe; MonoBehaviour trees are the scripts').</summary>
        public void Capture(SerializedFile sf)
        {
            if (sf == null || !sf.HasTypeTree || sf.Version != BlobVersion) return;
            foreach (var t in sf.Types)
            {
                if (t.ClassId == 114 || t.Tree == null || t.IsStripped || t.OldTypeHash == null) continue;
                string k = Key(sf.UnityVersion, t.ClassId);
                if (map.ContainsKey(k)) continue;
                var w = new BinWriter(4096);
                t.Tree.WriteBlob(w, BlobVersion);
                map.TryAdd(k, ((byte[])t.OldTypeHash.Clone(), w.ToArray()));
            }
        }

        public bool Has(string unityVersion, int classId) => map.ContainsKey(Key(unityVersion, classId));

        /// <summary>A fresh copy of the tree (callers may change it), or null.</summary>
        public TypeNode Tree(string unityVersion, int classId, out byte[] hash)
        {
            hash = null;
            if (!map.TryGetValue(Key(unityVersion, classId), out var e)) return null;
            hash = (byte[])e.hash.Clone();
            return TypeNode.ReadBlob(new BinReader(e.blob), BlobVersion);
        }

        public List<int> Missing(string unityVersion, IEnumerable<int> classIds)
        {
            var l = new List<int>();
            foreach (var c in classIds) if (!Has(unityVersion, c) && !l.Contains(c)) l.Add(c);
            return l;
        }

        public void Save(string path)
        {
            var w = new BinWriter(1 << 16);
            w.Bytes(Encoding.ASCII.GetBytes(Magic));
            var keys = new List<string>(map.Keys);
            keys.Sort(StringComparer.Ordinal);
            w.S32(keys.Count);
            foreach (var k in keys)
            {
                var (hash, blob) = map[k];
                w.CString(k);
                w.Bytes(hash);
                w.S32(blob.Length);
                w.Bytes(blob);
            }
            File.WriteAllBytes(path + ".part", w.ToArray());
            File.Move(path + ".part", path, true);                          // (one replace: the old file stays until it succeeds)
        }

        /// <summary>The trees kept by an earlier conversion; an empty set when there is no file or it does not read.</summary>
        public static ClassTrees Load(string path)
        {
            var c = new ClassTrees();
            if (!File.Exists(path)) return c;
            try
            {
                var r = new BinReader(File.ReadAllBytes(path));
                if (Encoding.ASCII.GetString(r.Bytes(4)) != Magic) return c;
                int n = r.S32();
                for (int i = 0; i < n; i++)
                {
                    string k = r.CString();
                    var hash = r.Bytes(16);
                    var blob = r.Bytes(r.S32());
                    // a row whose tree does not read stays missing, so the scan finds that class again
                    try { if (blob.Length == 0 || TypeNode.ReadBlob(new BinReader(blob), BlobVersion) == null) continue; }
                    catch (Exception) { continue; }
                    c.map[k] = (hash, blob);
                }
            }
            catch (Exception) { return new ClassTrees(); }
            return c;
        }

        /// <summary>Reads bundles (largest first is up to the caller) until the classes asked for are all found; the ones still
        /// missing after all of them are returned.</summary>
        public List<int> Scan(IEnumerable<string> bundles, string unityVersion, IEnumerable<int> classIds, Func<bool> cancelled = null)
        {
            var missing = Missing(unityVersion, classIds);
            foreach (var path in bundles)
            {
                if (missing.Count == 0 || (cancelled != null && cancelled())) break;
                UnityFs a;
                try { a = UnityFs.Read(File.ReadAllBytes(path)); } catch (Exception) { continue; }
                foreach (var e in a.Entries)
                {
                    if (e.IsStream) continue;
                    try { Capture(SerializedFile.Read(e.Data, e.Name)); } catch (Exception) { }
                }
                missing = Missing(unityVersion, missing);
            }
            return missing;
        }
    }
}
