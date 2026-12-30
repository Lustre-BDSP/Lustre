// Unity serialized files (the CAB-... entries of a bundle, .assets files), formats 17-21: the Switch build's (2019.4,
// format 21) layout, read and written. Written as UnityPy writes it (the layout the Unity 7000 player loaded in the
// probes): big-endian header, little-endian metadata, objects in path-ID order with their data 8-aligned.
using System;
using System.Collections.Generic;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    public sealed class SerializedType
    {
        public int ClassId;
        public bool IsStripped;
        public short ScriptTypeIndex = -1;
        public byte[] ScriptId, OldTypeHash;
        public TypeNode Tree;
        public int[] TypeDependencies = Array.Empty<int>();
        public string ClassName, NameSpace, AssemblyName;      // ref types only

        public bool HasScriptId(bool isRef) => (isRef && ScriptTypeIndex >= 0) || ClassId == 114;

        internal static SerializedType Read(BinReader r, int version, bool hasTree, bool isRef)
        {
            var t = new SerializedType { ClassId = r.S32(), IsStripped = r.Bool(), ScriptTypeIndex = r.S16() };
            if (t.HasScriptId(isRef)) t.ScriptId = r.Bytes(16);
            t.OldTypeHash = r.Bytes(16);
            if (hasTree)
            {
                t.Tree = TypeNode.ReadBlob(r, version);
                if (version < 21) { }                            // (formats 17-20 end the type at its tree)
                else if (isRef) { t.ClassName = r.CString(); t.NameSpace = r.CString(); t.AssemblyName = r.CString(); }
                else
                {
                    int n = r.S32();
                    t.TypeDependencies = new int[n];
                    for (int i = 0; i < n; i++) t.TypeDependencies[i] = r.S32();
                }
            }
            return t;
        }

        internal void Write(BinWriter w, int version, bool hasTree, bool isRef)
        {
            w.S32(ClassId); w.Bool(IsStripped); w.S16(ScriptTypeIndex);
            if (HasScriptId(isRef)) w.Bytes(ScriptId);
            w.Bytes(OldTypeHash);
            if (!hasTree) return;
            Tree.WriteBlob(w, version);
            if (version < 21) return;                           // (formats 17-20 end the type at its tree)
            if (isRef) { w.CString(ClassName); w.CString(NameSpace); w.CString(AssemblyName); }
            else { w.S32(TypeDependencies.Length); foreach (var d in TypeDependencies) w.S32(d); }
        }
    }

    public sealed class SerializedObject
    {
        public long PathId;
        public int TypeIndex;
        public byte[] Data;
        public SerializedFile File;
        public SerializedType Type => File.Types[TypeIndex];
        public int ClassId => Type.ClassId;
    }

    public sealed class FileIdentifier
    {
        public string TempEmpty = "", Path;
        public byte[] Guid = new byte[16];
        public int Type;
        /// <summary>The CAB name a bundle path names ("archive:/CAB-x/CAB-x" -> "CAB-x"), or the path's last part.</summary>
        public string FileName => Path.Substring(Path.LastIndexOf('/') + 1);
    }

    public sealed class SerializedFile
    {
        public string Name;
        public int Version;
        public bool BigEndianData;
        public byte[] Reserved = new byte[3];
        public string UnityVersion;
        public int TargetPlatform;
        public bool HasTypeTree;
        public List<SerializedType> Types = new List<SerializedType>();
        public SortedDictionary<long, SerializedObject> Objects = new SortedDictionary<long, SerializedObject>();
        /// <summary>Objects in the order of the file's object table (the order conversions process them in).</summary>
        public List<SerializedObject> TableOrder = new List<SerializedObject>();
        public List<(int fileIndex, long pathId)> ScriptTypes = new List<(int, long)>();
        public List<FileIdentifier> Externals = new List<FileIdentifier>();
        public List<SerializedType> RefTypes = new List<SerializedType>();
        public string UserInformation = "";

        public static bool LooksSerialized(byte[] d)
        {
            if (d.Length < 48) return false;
            var r = new BinReader(d, true);
            r.U32(); r.U32();
            uint v = r.U32();
            return v >= 9 && v <= 30;
        }

        /// <summary>Writes another target platform into a file's bytes (nothing else of a file depends on it).</summary>
        public static void SetPlatform(byte[] d, int platform)
        {
            var h = new BinReader(d, true) { Pos = 8 };
            uint version = h.U32();
            if (version < 17 || version > 21) throw new ConvertException("serialized format " + version);
            h.Pos = 16;
            bool big = h.Bool();
            var r = new BinReader(d, big) { Pos = 20 };
            r.CString();
            var at = new Span<byte>(d, (int)r.Pos, 4);
            if (big) System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(at, platform);
            else System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(at, platform);
        }

        public static SerializedFile Read(byte[] d, string name)
        {
            var h = new BinReader(d, true);
            uint metaSize = h.U32(), fileSize = h.U32();
            var f = new SerializedFile { Name = name, Version = (int)h.U32() };
            uint dataOffset = h.U32();
            if (f.Version < 17 || f.Version > 21)
                throw new ConvertException($"{name}: serialized format {f.Version} (this reader knows 17-21; 28 is Unity 7000's)");
            f.BigEndianData = h.Bool();
            f.Reserved = h.Bytes(3);
            var r = new BinReader(d, f.BigEndianData) { Pos = h.Pos };
            f.UnityVersion = r.CString();
            f.TargetPlatform = r.S32();
            f.HasTypeTree = r.Bool();
            int nt = r.S32();
            for (int i = 0; i < nt; i++) f.Types.Add(SerializedType.Read(r, f.Version, f.HasTypeTree, false));
            int no = r.S32();
            var spans = new List<(long pid, uint start, uint size, int ti)>(no);
            for (int i = 0; i < no; i++)
            {
                r.Align(4);
                long pid = r.S64();
                uint start = r.U32(), size = r.U32();
                int ti = r.S32();
                spans.Add((pid, start, size, ti));
            }
            int ns = r.S32();
            for (int i = 0; i < ns; i++) { int fi = r.S32(); r.Align(4); f.ScriptTypes.Add((fi, r.S64())); }
            int ne = r.S32();
            for (int i = 0; i < ne; i++)
                f.Externals.Add(new FileIdentifier { TempEmpty = r.CString(), Guid = r.Bytes(16), Type = r.S32(), Path = r.CString() });
            if (f.Version >= 20)
            {
                int nr = r.S32();
                for (int i = 0; i < nr; i++) f.RefTypes.Add(SerializedType.Read(r, f.Version, f.HasTypeTree, true));
            }
            f.UserInformation = r.CString();
            foreach (var s in spans)
            {
                long at = dataOffset + (long)s.start;
                if (at + s.size > d.Length) throw new ConvertException($"{name}: object {s.pid} past the end of the file");
                var data = new byte[s.size];
                Mem.Copy(d, (int)at, data, 0, (int)s.size);
                var so = new SerializedObject { PathId = s.pid, TypeIndex = s.ti, Data = data, File = f };
                f.Objects[s.pid] = so;
                f.TableOrder.Add(so);
            }
            return f;
        }

        public byte[] Write()
        {
            // the objects go straight into the file (their offsets first): a converted file used to cost its size four times
            // over here - the objects, a growing data buffer, the file, and its copy (prepare's peak memory, 2026-11-21)
            var meta = new BinWriter(4096, BigEndianData);
            long dataLength = 0;
            meta.CString(UnityVersion);
            meta.S32(TargetPlatform);
            meta.Bool(HasTypeTree);
            meta.S32(Types.Count);
            foreach (var t in Types) t.Write(meta, Version, HasTypeTree, false);
            meta.S32(Objects.Count);
            foreach (var o in Objects.Values)                 // path-ID order
            {
                meta.Align(4);
                meta.S64(o.PathId);
                meta.U32((uint)dataLength);
                meta.U32((uint)o.Data.Length);
                meta.S32(o.TypeIndex);
                dataLength += o.Data.Length;
                dataLength += (8 - dataLength % 8) % 8;
            }
            if (dataLength > int.MaxValue) throw new ConvertException("serialized file larger than 2 GB");
            meta.S32(ScriptTypes.Count);
            foreach (var s in ScriptTypes) { meta.S32(s.fileIndex); meta.Align(4); meta.S64(s.pathId); }
            meta.S32(Externals.Count);
            foreach (var e in Externals) { meta.CString(e.TempEmpty); meta.Bytes(e.Guid); meta.S32(e.Type); meta.CString(e.Path); }
            if (Version >= 20)
            {
                meta.S32(RefTypes.Count);
                foreach (var t in RefTypes) t.Write(meta, Version, HasTypeTree, true);
            }
            meta.CString(UserInformation);

            int headerSize = 20;
            int dataOffset = headerSize + meta.Length;
            dataOffset += (16 - dataOffset % 16) % 16;
            var w = new BinWriter(dataOffset + (int)dataLength, true);
            w.U32((uint)meta.Length);
            w.U32((uint)(dataOffset + dataLength));
            w.U32((uint)Version);
            w.U32((uint)dataOffset);
            w.Bool(BigEndianData);
            w.Bytes(Reserved);
            w.Bytes(meta.Span);
            w.Align(16);
            foreach (var o in Objects.Values)                 // (dataOffset is 16-aligned: 8-aligned here = 8-aligned in the data)
            {
                w.Bytes(o.Data);
                w.Align(8);
            }
            return w.Detach();
        }

        public void Add(SerializedObject o)
        {
            if (Objects.ContainsKey(o.PathId)) throw new ConvertException($"{Name}: path ID {o.PathId} already used");
            o.File = this;
            Objects[o.PathId] = o;
            TableOrder.Add(o);
        }

        /// <summary>1-based file ID of the external whose file name is `fileName`, or 0.</summary>
        public int ExternalIndex(string fileName)
        {
            for (int i = 0; i < Externals.Count; i++) if (Externals[i].FileName == fileName) return i + 1;
            return 0;
        }

        public string ExternalFileName(int fileId) => fileId == 0 ? Name : Externals[fileId - 1].FileName;
    }
}
