// Owned Shader-object envelope writer using the player's existing type-tree and LZ4 codecs. NOT game code.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using PcConvert;

namespace Lustre.Shaders
{
    public sealed class ShaderObjectWriter
    {
        public readonly TypeNode Tree;
        public readonly Dictionary<string, object> Value;
        const int SegmentLimit = 16 * 1024 * 1024;
        static void Need(bool value, string message) { if (!value) throw new InvalidDataException(message); }
        public ShaderObjectWriter(byte[] bytes, TypeNode tree)
        {
            Tree = tree; var reader = new BinReader(bytes);
            Value = TypeValue.Read(tree, reader) as Dictionary<string, object>;
            Need(Value != null && reader.Offset == bytes.Length, "Shader object does not match its engine type tree");
        }
        public byte[] Write() => TypeValue.WriteObject(Value, Tree, false);
        static IList List(object value) => value as IList ?? throw new InvalidDataException("Shader array is not a list");
        public List<byte[]> ReadVulkanEntries()
        {
            var platforms = List(Value["platforms"]); int platform = -1;
            for (int i = 0; i < platforms.Count; i++) if (Convert.ToUInt32(platforms[i]) == 18) { Need(platform < 0, "Duplicate Vulkan platform"); platform = i; }
            Need(platform >= 0, "No Vulkan shader platform");
            var offsets = List(List(Value["offsets"])[platform]);
            var sizes = List(List(Value["compressedLengths"])[platform]);
            var unpacked = List(List(Value["decompressedLengths"])[platform]);
            Need(offsets.Count > 0 && offsets.Count == sizes.Count && offsets.Count == unpacked.Count, "Inconsistent shader platform segments");
            byte[] blob = Value["compressedBlob"] as byte[] ?? throw new InvalidDataException("Shader blob is not bytes");
            var segments = new List<byte[]>();
            for (int i = 0; i < offsets.Count; i++)
            {
                int offset = checked(Convert.ToInt32(offsets[i])), size = checked(Convert.ToInt32(sizes[i])), length = checked(Convert.ToInt32(unpacked[i]));
                Need(offset >= 0 && size > 0 && offset <= blob.Length - size && length > 0, "Shader segment outside blob");
                segments.Add(Lz4.Decode(blob, offset, size, length));
            }
            var index = new BinReader(segments[0]); int count = index.S32();
            Need(count >= 0 && (long)count * 12 + 4 == segments[0].Length, "Invalid shader entry table");
            var result = new List<byte[]>(count);
            for (int i = 0; i < count; i++)
            {
                int offset = checked((int)index.U32()), size = checked((int)index.U32()), segment = checked((int)index.U32());
                Need(segment >= 0 && segment < segments.Count && offset >= 0 && size >= 0 && offset <= segments[segment].Length - size,
                    "Shader entry outside platform segment");
                var data = new byte[size]; Array.Copy(segments[segment], offset, data, 0, size); result.Add(data);
            }
            return result;
        }
        public void ReplaceVulkanEntries(IReadOnlyList<byte[]> entries)
        {
            Need(entries != null && entries.Count > 0 && entries.Count <= 100000, "Invalid shader entry list");
            var index = new BinWriter(4 + entries.Count * 12, false); index.U32((uint)entries.Count);
            var segments = new List<byte[]>(); var payload = new MemoryStream();
            for (int i = 0; i < entries.Count; i++)
            {
                byte[] entry = entries[i]; Need(entry != null && entry.Length >= 8 && (entry.Length & 3) == 0 && entry.Length <= SegmentLimit,
                    "Invalid shader entry bytes");
                if (payload.Length > 0 && payload.Length + entry.Length > SegmentLimit)
                {
                    segments.Add(payload.ToArray()); payload = new MemoryStream();
                }
                index.U32((uint)payload.Length); index.U32((uint)entry.Length); index.U32((uint)(segments.Count + 1));
                payload.Write(entry, 0, entry.Length);
            }
            if (payload.Length > 0) segments.Add(payload.ToArray()); segments.Insert(0, index.ToArray());
            var offsets = new uint[segments.Count]; var compressed = new uint[segments.Count]; var lengths = new uint[segments.Count];
            var blob = new MemoryStream();
            for (int i = 0; i < segments.Count; i++)
            {
                byte[] raw = segments[i], packed = Lz4.Encode(raw, 0, raw.Length);
                offsets[i] = checked((uint)blob.Length); compressed[i] = (uint)packed.Length; lengths[i] = (uint)raw.Length;
                blob.Write(packed, 0, packed.Length);
            }
            Value["platforms"] = new uint[] { 18 };
            Value["offsets"] = new List<object> { offsets };
            Value["compressedLengths"] = new List<object> { compressed };
            Value["decompressedLengths"] = new List<object> { lengths };
            Value["stageCounts"] = new uint[] { 1 };
            Value["compressedBlob"] = blob.ToArray();
        }
    }
}
