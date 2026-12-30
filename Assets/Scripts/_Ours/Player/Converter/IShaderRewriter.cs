// PC platform layer: optional typed shader-object rewrite boundary.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Directory = PcConvert.PackFolders;

namespace PcConvert
{
    /// <summary>An owned converter implementation. It must preserve original Shader path IDs and compatible dependencies,
    /// produce the target engine's complete Shader type/tree state, and support concurrent calls on independent files.
    /// An unsupported program/interface must throw before the caller publishes its converted bundle. This seam does not
    /// imply that the general NVN/state conversion, cache identity or any particular backend is implemented.</summary>
    public interface IShaderRewriter
    {
        int Apply(SerializedFile file, string container, Dictionary<string, int> stats);
    }

    /// <summary>A writer that can leave out what it cannot convert (mod imports) instead of failing the bundle (shaders-6). Mod
    /// imports switch it on (ModImport); the game's own conversion at first start never does: there any failure is a converter
    /// bug and fails the bundle.</summary>
    public interface IShaderRewriterFallback
    {
        /// <summary>false (default, the game itself): any failure throws. true: the failing part is left out and listed.</summary>
        bool LeaveOutFailures { get; set; }
        /// <summary>One line per left-out part: bundle, shader, pass, stage, reason, and the replacement that drew it.</summary>
        IReadOnlyList<string> Failures { get; }
        /// <summary>The converted game's AssetAssistant folder: its shaders replace a mod's that fail as a whole.</summary>
        string BaseData { get; set; }
    }

    /// <summary>The shader writer first start and mod imports use. The shader converter sets Default at load
    /// (Lustre.ShaderConvert.Registration, [RuntimeInitializeOnLoadMethod(SubsystemRegistration)]); null: the uDPR shader
    /// pack, as before. Unity runs the methods of one load type in no set order, and the headless --prepare run starts at
    /// SubsystemRegistration too: Identity and Create run the registration themselves the first time (EnsureRegistered).</summary>
    public static class ShaderRewriters
    {
        public static Func<IShaderRewriter> Default;
        /// <summary>Written to data.json ("shaders"): a player whose writer differs converts again.</summary>
        public static string DefaultIdentity;
        /// <summary>The threads every shader writer's work runs on, when set (the first start: as many as the workers the memory
        /// allows, PcPrepare); null: the converting worker's own thread. A writer's Parallel loops take TaskScheduler.Current,
        /// whose MaximumConcurrencyLevel caps them, so both shader bundles together stay within that many threads, and a writer
        /// that keeps a compiler per thread keeps that many compilers at most.</summary>
        public static TaskScheduler Scheduler;

        /// <summary><paramref name="writer"/>'s Apply, on Scheduler when one is set (the calling worker waits for it).</summary>
        public static int Apply(IShaderRewriter writer, SerializedFile file, string container, Dictionary<string, int> stats)
            => OnScheduler(() => writer.Apply(file, container, stats));

        /// <summary>Shader work (a writer's Apply, a captured session's), on Scheduler when one is set (the calling worker waits).</summary>
        public static int OnScheduler(Func<int> work)
        {
            var scheduler = Scheduler;
            if (scheduler == null) return work();
            return Task.Factory.StartNew(work, CancellationToken.None,
                TaskCreationOptions.DenyChildAttach, scheduler).GetAwaiter().GetResult();       // (its exception as it is)
        }

        /// <summary>The identity of the writer a conversion run now uses: DefaultIdentity with a registered writer (never
        /// empty: "registered" when it names none), null with the pack. Phones have the same writer as computers, with the libraries of
        /// native/phones.</summary>
        public static string Identity => EnsureRegistered() == null ? DefaultIdentity : (string.IsNullOrEmpty(DefaultIdentity) ? "registered" : DefaultIdentity);

        /// <summary>Earlier writers that were proven to give the same output as this one, byte for byte (setup/data/shader_converter.json,
        /// same_output, says how). What they made stays as it is, under their own identity. Set with DefaultIdentity.</summary>
        public static string[] SameOutput;

        /// <summary>Data made by the writer of this identity (null: the pack) is what this player's writer would make.</summary>
        public static bool Current(string made) => made == Identity || Identity != null && made != null && SameOutput != null && SameOutput.Contains(made);

        /// <summary>Why the registered writer cannot work on this computer (it makes one small shader), or null. Set by its registration.</summary>
        public static Func<string> Check;

        /// <summary>Set once the converter's registration was looked for (tests set it to keep the writer they choose).</summary>
        static bool registrationProbed;
        /// <summary>Why the shader converter's registration failed, when it did (the shader pack is used then).</summary>
        public static string RegistrationError;

        /// <summary>Default, after running the shader converter's registration if it has not run yet (once per process).</summary>
        static Func<IShaderRewriter> EnsureRegistered()
        {
            if (Default == null && !registrationProbed)
            {
                registrationProbed = true;
                try
                {
                    var reg = typeof(ShaderRewriters).Assembly.GetType("Lustre.ShaderConvert.Registration", false);
                    reg?.GetMethod("Register", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public |
                                               System.Reflection.BindingFlags.NonPublic)?.Invoke(null, null);
                }
                catch (Exception e)
                {
                    RegistrationError = (e.InnerException ?? e).Message;    // (the converter's files without UnityEngine)
                    Console.Error.WriteLine("[ShaderRewriters] the shader converter's registration failed: " + RegistrationError);
                }
            }
            return Default;
        }

        static readonly ConditionalWeakTable<IShaderRewriter, object> made = new ConditionalWeakTable<IShaderRewriter, object>();
        static readonly object Made = new object();

        /// <summary>A writer from the registered default, or null (the pack). Its output is versioned by Identity, so it may
        /// resume or replace data it wrote before (ShaderRewriteOutputGuard lets it through).</summary>
        public static IShaderRewriter Create()
        {
            var w = EnsureRegistered()?.Invoke();
            if (w != null) made.GetValue(w, _ => Made);                  // (one idempotent call, safe when a factory returns a writer twice)
            return w;
        }

        /// <summary>This writer came from Create (the registered default).</summary>
        public static bool IsDefault(IShaderRewriter writer) => writer != null && made.TryGetValue(writer, out _);
    }

    /// <summary>The gpuProgramIDs the shader writer has given out for the prepared data (all data files and mods share them). Unity identifies a pass's GPU programs by
    /// that ID, so two different passes on one ID draw each other's programs, also when they sit in different bundles. The
    /// registry (a working file: 12-byte records, the ID and the pass's content hash) outlives the process,
    /// so a bundle converted in a later prepare or import (a stale-bundle rebuild, a re-import of one layer) avoids the IDs of
    /// every bundle converted before it. A pass whose hash is already recorded under an ID gets that ID again; one that finds
    /// its ID taken by other content probes further IDs made from its own hash (Unity7ShaderWriter.ProgramId), so the same data
    /// in the same order always gets the same IDs. Records are only ever added: an ID of a bundle since rebuilt or removed stays
    /// taken, which costs a probe at most. Without a registry file (the working files were deleted) the IDs in the converted
    /// bundles are read first and marked taken. Without Use (tools) the registry lives in the process only.</summary>
    public static class GpuProgramIds
    {
        public const string FileName = "shader numbers.bin";
        /// <summary>The owner of an ID read from an existing bundle: its content hash is not known, so no pass claims it.</summary>
        const ulong Unknown = 0;
        static Dictionary<int, ulong> used = new Dictionary<int, ulong>();
        static readonly object gate = new object();
        static string file;
        static FileStream log;

        static int holders;

        /// <summary>The conversions until the result is disposed share the registry of the data in DataPlaces; then the file is let go. One Lustre
        /// window at a time: what another one adds would not be in this one's memory, and two passes would get one ID.</summary>
        public static IDisposable Hold()
        {
            lock (gate) { Use(); holders++; }
            return new Holder();
        }

        sealed class Holder : IDisposable
        {
            bool done;
            public void Dispose()
            {
                lock (gate)
                {
                    if (done) return;
                    done = true;
                    if (--holders == 0) Release();
                }
            }
        }

        static void Use()
        {
            string path = Path.GetFullPath(Path.Combine(DataPlaces.Cache, FileName));
            lock (gate)
            {
                if (path == file) return;
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                var next = new Dictionary<int, ulong>();
                if (!File.Exists(path))
                {
                    // A partial seed must not look like a finished registry on retry.
                    string stage = path + "." + Guid.NewGuid().ToString("N");
                    try
                    {
                        using (var seed = new FileStream(stage, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            foreach (int id in ConvertedIds())
                                if (next.TryAdd(id, Unknown)) Append(seed, id, Unknown);
                        File.Move(stage, path);
                    }
                    finally { if (File.Exists(stage)) File.Delete(stage); }
                    if (next.Count > 0) Console.WriteLine($"[Shader convert] {FileName}: {next.Count} gpuProgramIDs of the data's converted bundles marked taken");
                }
                // Append mode forbids truncating an incomplete final record. Keep
                // the current registry active until the replacement is ready.
                FileStream stream;
                try { stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException x) when (SetupLock.HeldElsewhere(x)) { throw new IOException(SetupLock.Busy(DataPlaces.Data ?? DataPlaces.Cache)); }
                try
                {
                    if (stream.Length % 12 != 0) stream.SetLength(stream.Length - stream.Length % 12);
                    using (var reader = new BinaryReader(stream, System.Text.Encoding.UTF8, true))
                        while (stream.Position < stream.Length)
                            next.TryAdd(reader.ReadInt32(), reader.ReadUInt64());
                    log?.Dispose();
                    log = stream;
                    used = next;
                    file = path;
                }
                catch { stream.Dispose(); throw; }
            }
        }

        // back to a registry of this process only
        static void Release()
        {
            lock (gate) { log?.Dispose(); log = null; file = null; used.Clear(); }
        }

        /// <summary>Use for a bundle folder that belongs to the prepared data (the move, Mega and weather compiles); any other folder
        /// leaves the registry as it is.</summary>
        public static void UseFor(string bundleFolder)
        {
            if (DataPlaces.Cache == null) return;
            string full = Path.GetFullPath(bundleFolder);
            foreach (var place in new[] { DataPlaces.Data, DataPlaces.Mods, DataPlaces.Cache })
                if (place != null && full.StartsWith(Path.GetFullPath(place) + Path.DirectorySeparatorChar, StringComparison.Ordinal)) { Use(); return; }
        }

        /// <summary>Takes <paramref name="id"/> for a pass with this content hash: false when another pass holds it.</summary>
        public static bool Claim(int id, ulong hash)
        {
            if (hash == Unknown) hash = 1;
            lock (gate)
            {
                if (used.TryGetValue(id, out ulong owner)) return owner == hash;
                if (log != null)
                {
                    long start = log.Position;
                    try { Append(log, id, hash); log.Flush(); }
                    catch { log.SetLength(start); log.Position = start; throw; }
                }
                used.Add(id, hash);
                return true;
            }
        }

        static void Append(FileStream stream, int id, ulong hash)
        {
            var record = new byte[12];
            BitConverter.GetBytes(id).CopyTo(record, 0);
            BitConverter.GetBytes(hash).CopyTo(record, 4);
            stream.Write(record, 0, 12);
        }

        /// <summary>The gpuProgramIDs of the shader bundles the converter wrote: in every data file and mod the game's shaders bundle and
        /// all particle, water, panel and prism bundles.</summary>
        static IEnumerable<int> ConvertedIds()
        {
            var bundles = new List<string>();
            var roots = DataPlaces.Files(null, true);
            roots.AddRange(DataPlaces.ModFolders());
            foreach (string root in roots)
            {
                string game = Path.Combine(root, "AssetAssistant", "Dpr", "shaders");
                if (File.Exists(game)) bundles.Add(game);
                bundles.AddRange(Directory.GetFiles(root, "*.bundle", SearchOption.AllDirectories).Where(f =>
                    Array.IndexOf(new[] { "particles.bundle", "water.bundle", "panel.bundle", "prism.bundle" }, Path.GetFileName(f)) >= 0));
            }
            foreach (string bundle in bundles.OrderBy(x => x, StringComparer.Ordinal))
            {
                var ids = new List<int>();
                try
                {
                    foreach (var entry in UnityFs.Read(File.ReadAllBytes(bundle)).Entries)
                    {
                        if (entry.IsStream || !SerializedFile.LooksSerialized(entry.Data)) continue;
                        foreach (var o in SerializedFile.Read(entry.Data, entry.Name).TableOrder)
                        {
                            if (o.ClassId != 48) continue;
                            Dictionary<string, object> v;
                            try { v = TypeValue.ReadObject(o); } catch (TrailingBytesException x) { v = x.Value; }
                            if (!(v["m_ParsedForm"] is Dictionary<string, object> form)) continue;
                            foreach (var sub in (System.Collections.IEnumerable)form["m_SubShaders"])
                                foreach (var pass in (System.Collections.IEnumerable)((Dictionary<string, object>)sub)["m_Passes"])
                                    ids.Add(Convert.ToInt32(((Dictionary<string, object>)((Dictionary<string, object>)pass)["m_State"])["gpuProgramID"]));
                        }
                    }
                }
                catch (Exception e) when (e is InvalidDataException || e is ConvertException || e is IOException)
                {
                    Console.WriteLine($"[Shader convert] {FileName}: {bundle} unreadable ({e.Message}), its IDs are not marked");
                }
                foreach (int id in ids) yield return id;
            }
        }
    }
}
