// The converted shaders of a bundle that is not done yet, kept among the working files. The game's shader bundle is one job of many minutes, and a phone
// ends an app that is not in front: the next start takes what is here and converts only the rest. Deleted with its folder once the bundles are done.
//
// It stands before the shader writer and gives it one shader of the file at a time, in the file's order. A kept one is named by a hash of all the writer
// gets for it and of the writer and build, and carries its own checksum. The numbers of its GPU programs are in the registry (GpuProgramIds), which is
// written down before the shader is finished: without that file nothing kept is taken (Open).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace PcConvert
{
    public sealed class KeptShaders : IShaderRewriter
    {
        /// <summary>The folder among the working files.</summary>
        public const string Folder = "shaders";
        const string Programs = "shader_programs";

        readonly IShaderRewriter writer;
        readonly string dir;
        readonly byte[] identity;
        /// <summary>How many shaders came from the folder, and how many were converted.</summary>
        public int Taken, Made;

        KeptShaders(IShaderRewriter writer, string dir, string identity) { this.writer = writer; this.dir = dir; this.identity = Encoding.UTF8.GetBytes(identity); }

        /// <summary>Before the registry of the program numbers is opened: without it what was kept is of no use.</summary>
        public static void Check()
        {
            if (!File.Exists(Path.Combine(DataPlaces.Cache, GpuProgramIds.FileName))) Clear();
        }

        /// <summary>The writer with the folder behind it. identity: the writer's and the build's, everything that decides what it makes of a shader.</summary>
        public static IShaderRewriter Open(IShaderRewriter writer, string identity) =>
            writer == null ? null : new KeptShaders(writer, DataPlaces.Work(Folder), identity);

        public static void Clear()
        {
            string dir = Path.Combine(DataPlaces.Cache, Folder);
            try { if (Directory.Exists(dir)) Directory.Delete(dir, true); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { }       // (room only: a name says what a file is for)
        }

        public int Apply(SerializedFile file, string container, Dictionary<string, int> stats)
        {
            var shaders = file.TableOrder.Where(o => o.ClassId == 48).ToList();
            if (shaders.Count < 2 || shaders.Any(o => o.TypeIndex != shaders[0].TypeIndex))       // (one alone: the bundle itself is kept)
            {
                int n = writer.Apply(file, container, stats);
                Interlocked.Add(ref Made, n);
                return n;
            }
            int type = shaders[0].TypeIndex, done = 0;
            byte[] source = Source(file, type, container);
            SerializedType made = null;
            foreach (var o in shaders)
            {
                string kept = Path.Combine(dir, Name(source, o));
                // (the last one is always converted: the writer also gives the file its shader type)
                if (o != shaders[shaders.Count - 1] && Take(kept, out byte[] data, out int programs))
                {
                    o.Data = data;
                    Count(stats, "shaders_converted", 1);
                    Count(stats, Programs, programs);
                    Interlocked.Increment(ref Taken);
                    done++;
                    continue;
                }
                // a file with this shader alone: the writer changes the type as well, which the next one still needs as it was
                var alone = new SerializedFile
                {
                    Name = file.Name, Version = file.Version, BigEndianData = file.BigEndianData, Reserved = file.Reserved, UnityVersion = file.UnityVersion,
                    TargetPlatform = file.TargetPlatform, HasTypeTree = file.HasTypeTree, Types = new List<SerializedType>(file.Types), Objects = file.Objects,
                    ScriptTypes = file.ScriptTypes, Externals = file.Externals, RefTypes = file.RefTypes, UserInformation = file.UserInformation,
                };
                alone.Types[type] = made = Copy(file.Types[type]);
                var one = new SerializedObject { PathId = o.PathId, TypeIndex = type, Data = o.Data, File = alone };
                alone.TableOrder.Add(one);
                var counted = new Dictionary<string, int>();
                done += writer.Apply(alone, container, counted);
                o.Data = one.Data;
                foreach (var c in counted) Count(stats, c.Key, c.Value);
                Interlocked.Increment(ref Made);
                Keep(kept, one.Data, counted.TryGetValue(Programs, out int n) ? n : 0);
            }
            var whole = file.Types[type];
            whole.Tree = made.Tree;
            whole.OldTypeHash = made.OldTypeHash;
            whole.TypeDependencies = made.TypeDependencies;
            return done;
        }

        static void Count(Dictionary<string, int> stats, string key, int n) { if (stats != null) stats[key] = (stats.TryGetValue(key, out int had) ? had : 0) + n; }

        static SerializedType Copy(SerializedType t) => new SerializedType
        {
            ClassId = t.ClassId, IsStripped = t.IsStripped, ScriptTypeIndex = t.ScriptTypeIndex, ScriptId = t.ScriptId, OldTypeHash = t.OldTypeHash, Tree = t.Tree,
            TypeDependencies = t.TypeDependencies, ClassName = t.ClassName, NameSpace = t.NameSpace, AssemblyName = t.AssemblyName,
        };

        // what all shaders of the file have in common
        byte[] Source(SerializedFile file, int type, string container)
        {
            var w = new BinWriter(4096);
            w.Bytes(identity);
            w.CString(container ?? "");
            w.CString(file.Name ?? "");
            w.CString(file.UnityVersion ?? "");
            w.S32(file.TargetPlatform);
            w.S32(file.BigEndianData ? 1 : 0);
            w.Bytes(file.Types[type].OldTypeHash ?? Array.Empty<byte>());
            foreach (var x in file.Externals) w.CString(x.Path ?? "");
            using var sha = SHA256.Create();
            return sha.ComputeHash(w.ToArray());
        }

        static string Name(byte[] source, SerializedObject o)
        {
            using var sha = SHA256.Create();
            sha.TransformBlock(source, 0, source.Length, null, 0);
            sha.TransformBlock(BitConverter.GetBytes(o.PathId), 0, 8, null, 0);
            sha.TransformFinalBlock(o.Data, 0, o.Data.Length);
            return BitConverter.ToString(sha.Hash).Replace("-", "").ToLowerInvariant();
        }

        // a kept file: SHA-256 of the rest, the number of programs, the shader's bytes
        static bool Take(string path, out byte[] data, out int programs)
        {
            data = null; programs = 0;
            try
            {
                if (!File.Exists(path)) return false;
                byte[] all = File.ReadAllBytes(path);
                if (all.Length < 36) return false;
                using var sha = SHA256.Create();
                if (!sha.ComputeHash(all, 32, all.Length - 32).AsSpan().SequenceEqual(all.AsSpan(0, 32))) return false;
                programs = BitConverter.ToInt32(all, 32);
                data = all.AsSpan(36).ToArray();
                return true;
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return false; }
        }

        static void Keep(string path, byte[] data, int programs)
        {
            var all = new byte[36 + data.Length];
            BitConverter.GetBytes(programs).CopyTo(all, 32);
            data.CopyTo(all, 36);
            using var sha = SHA256.Create();
            sha.ComputeHash(all, 32, all.Length - 32).CopyTo(all, 0);
            // (it only saves time after a stop: without room for it the conversion goes on)
            try { File.WriteAllBytes(path + ".part", all); File.Delete(path); File.Move(path + ".part", path); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { try { File.Delete(path + ".part"); } catch (Exception x) when (x is IOException || x is UnauthorizedAccessException) { } }
        }
    }
}
