// PC platform layer: read named model components from a local GFLXPACK.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.IO.Compression;
using System.Text;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)

namespace PcConvert
{
    internal sealed class GfPack
    {
        readonly byte[] data;
        readonly int table, count;
        readonly Dictionary<ulong,int> entries = new();
        readonly IKrakenDecoder decoder;
        internal readonly string Stem;
        readonly string file;

        internal GfPack(string path,IKrakenDecoder decoder)
        {
            this.decoder = decoder;
            file = path;
            Stem = Path.GetFileNameWithoutExtension(path);
            if (File.Length(path)>268435456) throw new InvalidDataException("Oversized model pack");
            data = File.ReadAllBytes(path);
            try
            {
                if (Encoding.ASCII.GetString(data,0,8)!="GFLXPACK") throw new InvalidDataException("Invalid model pack");
                count = BitConverter.ToInt32(data,16);
                int folders = BitConverter.ToInt32(data,20);
                table = Offset(24);
                if (count<0 || count>(data.Length-table)/24 || folders<0 || folders>(data.Length-40)/8)
                    throw new InvalidDataException("Invalid pack index");
                for (int i=0; i<folders; i++)
                {
                    int start = Offset(40+8*i);
                    int n = BitConverter.ToInt32(data,checked(start+8));
                    if (n<0 || n>count) throw new InvalidDataException("Invalid pack directory");
                    for (int j=0; j<n; j++)
                    {
                        int p = checked(start+16+16*j);
                        int id = BitConverter.ToInt32(data,p+8);
                        if ((uint)id>=count) throw new InvalidDataException("Invalid file index");
                        entries.TryAdd(BitConverter.ToUInt64(data,p),id);
                    }
                }
            }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(SourceFiles.Place(path),e); }
        }

        int Offset(int p) => checked((int)BitConverter.ToUInt64(data,p));
        /// <summary>The number of files, for packs read by content rather than by name (Sword/Shield's data_table).</summary>
        internal int Count => count;
        internal byte[] ReadAt(int id) => (uint)id<(uint)count ? Read(id) : throw new ArgumentOutOfRangeException(nameof(id));
        internal bool Has(string name) => entries.ContainsKey(TrinityArchive.Hash(name));
        internal byte[] Read(string name)
        {
            if (!entries.TryGetValue(TrinityArchive.Hash(name),out int id)) throw SourceFiles.Absent(name+" in "+SourceFiles.Place(file));
            return Read(id);
        }

        byte[] Read(int id)
        {
            try { return Unpack(id); }
            catch (Exception e) when (SourceFiles.Unreadable(e)) { throw SourceFiles.Damaged(SourceFiles.Place(file),e); }
        }

        byte[] Unpack(int id)
        {
            int p = table+id*24;
            int compression = BitConverter.ToUInt16(data,p+2);
            int size = BitConverter.ToInt32(data,p+4), length = BitConverter.ToInt32(data,p+8);
            int offset = Offset(p+16);
            if ((uint)size>67108864 || length<0 || length>data.Length-offset) throw new InvalidDataException("Invalid pack range");
            if (compression==2) return Lz4.Decode(data,offset,length,size);
            if (compression==3) return decoder.Decode(data.AsSpan(offset,length).ToArray(),size);
            if (compression==0) return data.AsSpan(offset,length).ToArray();
            if (compression!=1) throw new InvalidDataException("Unknown model compression");
            using var stream = new ZLibStream(new MemoryStream(data,offset,length),CompressionMode.Decompress);
            var raw = new byte[size];
            stream.ReadExactly(raw);
            return raw;
        }

        // Some packs retain only hashes for species-specific actions. Require
        // a skeletal header and moving tracks on this exact rig before accepting.
        internal IEnumerable<(byte[] raw,TrinityMotion clip)> OtherMotions(HashSet<ulong> consumed,TrinityModel model)
        {
            var bones=model.Bones.Select(b=>b.Name).ToHashSet();
            var visited=new HashSet<int>();
            foreach (var entry in entries)
            {
                if (consumed.Contains(entry.Key) || !visited.Add(entry.Value)) continue;
                int size=BitConverter.ToInt32(data,table+entry.Value*24+4);
                if (size<48 || size>8<<20) continue;
                byte[] raw=Read(entry.Value);
                TrinityMotion motion;
                try
                {
                    if ((uint)BitConverter.ToInt32(raw,0)>raw.Length-4) continue;
                    var root=new TrinityTable(raw);
                    var info=root.Table(0);
                    if (info.Int(1,1) is <2 or >4096 || info.Int(2,30) is <1 or >120 ||
                        !root.Has(1) || root.Table(1).Count(0)>4096) continue;
                    motion=new TrinityMotion(raw);
                }
                catch (Exception e) when (e is ArgumentException or InvalidDataException or IndexOutOfRangeException or OverflowException)
                { continue; }
                if (motion.Bones.Count==0 || motion.Bones.Keys.Count(bones.Contains)*2<motion.Bones.Count) continue;
                if (MotionVariants.BodyAction(motion)) yield return (raw,motion);
            }
        }

        readonly List<byte[]> textures = new();
        int scan;
        internal TrinityTexture Texture(string name)
        {
            string file = Path.GetFileName(name);
            if (Has(file)) return new TrinityTexture(Read(file));
            if (Has(file+".bntx")) return new TrinityTexture(Read(file+".bntx"));
            // A material can reference the internal texture name instead of the
            // file. Check BNTX names including the terminator to distinguish rare.
            var key = Encoding.UTF8.GetBytes(Path.GetFileNameWithoutExtension(file)+"\0");
            foreach (var bytes in textures)
                if (bytes.AsSpan().IndexOf(key)>=0) return new TrinityTexture(bytes);
            while (scan<count)
            {
                var bytes = Read(scan++);
                if (bytes.Length<4 || BitConverter.ToUInt32(bytes,0)!=0x58544e42) continue;
                textures.Add(bytes);
                if (bytes.AsSpan().IndexOf(key)>=0) return new TrinityTexture(bytes);
            }
            return null;
        }
    }
}
