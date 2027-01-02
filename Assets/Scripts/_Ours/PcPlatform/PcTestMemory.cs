#if !SWITCH
// -pcinput command "mem": mem [label] [list]: the memory of this moment in the log. The managed heap, Unity's allocations, the process's resident
// memory, the graphics memory the driver counts for this process, and how many textures, meshes and materials there are. "list" also names
// what there is more of than at the "mem ... list" before: what a model left behind shows here. mem held targets|materials|textures|meshes <name>:
// for each of that name (- for none) the way from a static field to it, so who keeps it; "nobody" goes with the next UnloadUnusedAssets.
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PcPlatform
{
    public static partial class PcTest
    {
        static Dictionary<string, int> memoryBefore = new Dictionary<string, int>();

        static void MemoryReport(string[] a)
        {
            string resident = "?";
            try
            {
                foreach (var line in System.IO.File.ReadAllLines("/proc/self/status"))
                    if (line.StartsWith("VmRSS:") || line.StartsWith("VmHWM:")) resident = (resident == "?" ? "" : resident + ", ") + line.Replace("\t", " ").Trim();
            }
            catch (Exception) { }
            if (a.Length > 3 && a[1] == "held") { MemoryHeld(a[2], string.Join(" ", a.Skip(3))); return; }
            bool list = a.Length > 2 && a[a.Length - 1] == "list";
            var now = new Dictionary<string, int>();
            string Count<T>(string what) where T : UnityEngine.Object
            {
                var all = Resources.FindObjectsOfTypeAll<T>();
                if (list)
                    foreach (var one in all)
                    {
                        string name = what + " " + one.name;
                        now[name] = now.TryGetValue(name, out int n) ? n + 1 : 1;
                    }
                return all.Length + " " + what;
            }
            Log("mem" + (a.Length > 1 ? " " + a[1] : "") + ": managed " + (GC.GetTotalMemory(false) >> 20) + " MB, unity allocated "
                + (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() >> 20) + " MB, reserved "
                + (UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() >> 20) + " MB, " + resident + ", GCs " + GC.CollectionCount(0)
                + ", graphics " + GraphicsMemory() + " MB, " + Count<Texture2D>("textures") + ", " + Count<RenderTexture>("targets") + ", "
                + Count<Mesh>("meshes") + ", " + Count<Material>("materials") + ", " + Count<AnimationClip>("clips") + ", " + Count<GameObject>("objects"));
            if (!list) return;
            var more = now.Select(p => (p.Key, more: p.Value - (memoryBefore.TryGetValue(p.Key, out int n) ? n : 0))).Where(p => p.more > 0)
                .OrderByDescending(p => p.more).ThenBy(p => p.Key, StringComparer.Ordinal).ToList();
            if (memoryBefore.Count > 0) Log("mem more (" + more.Sum(p => p.more) + "): " + string.Join(", ", more.Take(150).Select(p => p.more + " " + p.Key)));
            memoryBefore = now;
        }

        sealed class ByReference : IEqualityComparer<object>
        {
            bool IEqualityComparer<object>.Equals(object x, object y) => ReferenceEquals(x, y);
            int IEqualityComparer<object>.GetHashCode(object x) => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(x);
        }

        static void MemoryHeld(string kind, string name)
        {
            const System.Reflection.BindingFlags Own = System.Reflection.BindingFlags.DeclaredOnly | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
            var type = kind == "targets" ? typeof(RenderTexture) : kind == "materials" ? typeof(Material) : kind == "meshes" ? typeof(Mesh) : typeof(Texture2D);
            var wanted = new HashSet<UnityEngine.Object>(Resources.FindObjectsOfTypeAll(type).Where(o => o.name == (name == "-" ? "" : name)));
            int all = wanted.Count, found = 0;
            var from = new Dictionary<object, (object owner, string field)>(new ByReference());
            var next = new Queue<object>();
            var fields = new Dictionary<Type, System.Reflection.FieldInfo[]>();
            void See(object it, object owner, string field)
            {
                if (it == null || it is string || it is Type || it is System.Reflection.MemberInfo || it is System.Reflection.Assembly || it.GetType().IsPrimitive || it.GetType().IsPointer || it is System.Reflection.Pointer) return;
                if (!it.GetType().IsValueType && from.ContainsKey(it)) return;
                from[it] = (owner, field);
                next.Enqueue(it);
                if (!(it is UnityEngine.Object o) || !wanted.Remove(o)) return;
                var way = new List<string>();
                for (object at = it; at != null && way.Count < 40; at = from[at].owner) way.Add(from[at].field);
                way.Reverse();
                if (found++ < 30) Log("mem held: " + string.Join(" > ", way));
            }
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                // (ours, the game's and the packages': reading Unity's or .NET's own static fields starts parts of them that were never in use)
                string its = assembly.GetName().Name;
                if (!new[] { "Assembly-CSharp", "Lustre", "SmartPoint", "UnityEngine.UI", "Unity.", "DOTween" }.Any(x => its.StartsWith(x, StringComparison.Ordinal))) continue;
                Type[] types;
                try { types = assembly.GetTypes(); } catch (Exception) { continue; }
                foreach (var t in types)
                {
                    if (t.ContainsGenericParameters) continue;
                    foreach (var f in t.GetFields(Own | System.Reflection.BindingFlags.Static))
                        if (!f.IsLiteral && !f.FieldType.IsPrimitive && !f.FieldType.IsPointer && !f.FieldType.IsByRefLike)
                            try { See(f.GetValue(null), null, t.Name + "." + f.Name); } catch (Exception) { }
                }
            }
            while (next.Count > 0 && wanted.Count > 0 && from.Count < 20000000)
            {
                var it = next.Dequeue();
                var t = it.GetType();
                if (it is Array list)
                {
                    var of = t.GetElementType();
                    if (of.IsPrimitive || of.IsPointer || of == typeof(string) || list.Rank != 1) continue;
                    for (int i = 0; i < list.Length; i++) See(list.GetValue(i), it, "[" + i + "]");
                    continue;
                }
                if (!fields.TryGetValue(t, out var own))
                {
                    var some = new List<System.Reflection.FieldInfo>();
                    for (var b = t; b != null; b = b.BaseType)
                        some.AddRange(b.GetFields(Own | System.Reflection.BindingFlags.Instance).Where(f => !f.FieldType.IsPrimitive && !f.FieldType.IsPointer && !f.FieldType.IsEnum && f.FieldType != typeof(string) && !f.FieldType.IsByRefLike));
                    fields[t] = own = some.ToArray();
                }
                foreach (var f in own) try { See(f.GetValue(it), it, t.Name + "." + f.Name); } catch (Exception) { }
            }
            Log("mem held " + kind + " " + name + ": " + all + ", " + found + " kept by a static field, " + wanted.Count + " by nobody found (" + from.Count + " objects looked at)");
        }

        /// <summary>This process's graphics memory in MB as Linux's driver counts it, -1 where it cannot be read.</summary>
        static long GraphicsMemory()
        {
            var clients = new Dictionary<string, long>();
            try
            {
                foreach (var file in System.IO.Directory.GetFiles("/proc/self/fdinfo"))
                {
                    string id = null;
                    long size = -1;
                    try
                    {
                        foreach (var line in System.IO.File.ReadAllLines(file))
                            if (line.StartsWith("drm-client-id:")) id = line.Substring(14).Trim();
                            else if (line.StartsWith("drm-memory-vram:")) size = long.Parse(line.Substring(16).Replace("KiB", "").Trim());
                    }
                    catch (Exception) { }
                    if (id != null && size >= 0) clients[id] = size;
                }
            }
            catch (Exception) { }
            return clients.Count == 0 ? -1 : clients.Values.Sum() >> 10;
        }
    }
}
#endif
