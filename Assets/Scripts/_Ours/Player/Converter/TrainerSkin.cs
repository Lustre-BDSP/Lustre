// PC platform layer: read an outfit for the temporary trainer rig.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using File = PcConvert.PackFiles;                 // (also files inside Lustre data files)
using Row = System.Collections.Generic.Dictionary<string, object>;

namespace PcConvert
{
    // The battle bundle discards CPU vertices after upload. Read its converted
    // copy on demand, leaving both the bundle and the shared Unity mesh intact.
    internal sealed class TrainerSkin
    {
        internal readonly float[] Positions, Normals, Tangents, UV, Weights;
        internal readonly int[] Joints;
        internal readonly int[][] Submeshes;
        internal readonly byte[] Colors;

        internal static string PrefetchKey(string path, string name) => "outfit:" + path + "|" + name;

        internal static string BundleName(string name)
        {
            const string suffix = "_baseSkin";
            if (!name.EndsWith(suffix, StringComparison.Ordinal))
                throw new InvalidDataException("Unknown outfit");
            string key = name.Substring(0, name.Length - suffix.Length);
            if (key.Length == 0 || key.Any(c => !char.IsLetterOrDigit(c) && c != '_'))
                throw new InvalidDataException("Invalid trainer resource name");
            return key;
        }

        public static TrainerSkin Read(string path, string meshName)
        {
            var bundle = UnityFs.Read(File.ReadAllBytes(path));
            foreach (var entry in bundle.Entries)
            {
                if (entry.IsStream || !SerializedFile.LooksSerialized(entry.Data)) continue;
                var file = SerializedFile.Read(entry.Data, entry.Name);
                foreach (var obj in file.Objects.Values)
                {
                    if (obj.ClassId != 43 || obj.Type.Tree == null) continue;
                    var row = TypeValue.ReadObject(obj);
                    if (row["m_Name"] as string == meshName) return new TrainerSkin(row,bundle);
                }
            }
            throw new InvalidDataException("Missing trainer mesh");
        }

        static int Number(Row row, string key) => Convert.ToInt32(row[key]);

        internal static byte[] VertexBytes(Row mesh,UnityFs bundle)
        {
            var inline=(byte[])((Row)mesh["m_VertexData"])["m_DataSize"];
            if (inline.Length!=0 || !mesh.TryGetValue("m_StreamData",out var value)) return inline;
            var stream=(Row)value;
            long size=Convert.ToInt64(stream["size"]);
            if (size==0) return inline;
            long offset=Convert.ToInt64(stream["offset"]);
            string name=Path.GetFileName((string)stream["path"]);
            var source=bundle?.Entries.FirstOrDefault(e=>e.IsStream && Path.GetFileName(e.Name)==name)?.Data;
            if (source==null || offset<0 || size<0 || offset>source.Length-size)
                throw new InvalidDataException("Missing or truncated trainer vertex stream");
            return source.AsSpan((int)offset,(int)size).ToArray();
        }

        internal TrainerSkin(Row mesh,UnityFs bundle=null)
        {
            var layout = (Row)mesh["m_VertexData"];
            var data = VertexBytes(mesh,bundle);
            int n = Number(layout, "m_VertexCount");
            if (n <= 0 || n > 1000000) throw new InvalidDataException("Invalid trainer vertex count");
            var channels = ((List<object>)layout["m_Channels"]).Cast<Row>().ToArray();
            var strides = new int[16];
            var starts = new int[16];
            int Width(int format) => format switch {
                0 or 10 or 11 => 4, 1 or 4 or 5 or 8 or 9 => 2, 2 or 3 or 6 or 7 => 1,
                _ => throw new InvalidDataException("Unsupported trainer vertex format")
            };
            foreach (var channel in channels)
            {
                int components = Number(channel, "dimension") & 15;
                if (components == 0) continue;
                int stream = Number(channel, "stream");
                int end = Number(channel, "offset") + components * Width(Number(channel, "format"));
                if ((uint)stream >= strides.Length) throw new InvalidDataException("Invalid trainer stream");
                strides[stream] = Math.Max(strides[stream], end);
            }
            int total = 0;
            for (int i = 0; i < strides.Length; i++)
            {
                starts[i] = total;
                int end = checked(total + n * strides[i]);
                if (strides[i] != 0 && end > data.Length) throw new InvalidDataException("Missing trainer vertices");
                total = checked(end + 15) & ~15;
            }
            float[] ReadChannel(int index, int count)
            {
                if (index >= channels.Length || (Number(channels[index], "dimension") & 15) != count)
                    throw new InvalidDataException("Missing trainer vertex channel");
                var channel = channels[index];
                int stream = Number(channel, "stream"), format = Number(channel, "format");
                int start = starts[stream] + Number(channel, "offset");
                var result = new float[n * count];
                for (int i = 0; i < n; i++)
                    for (int j = 0; j < count; j++)
                    {
                        int p = start + i * strides[stream] + j * Width(format);
                        result[i * count + j] = format switch {
                            0 => BitConverter.ToSingle(data, p),
                            1 => TrinityModel.Half(BitConverter.ToUInt16(data, p)),
                            2 => data[p] / 255f,
                            6 => data[p],
                            8 => BitConverter.ToUInt16(data, p),
                            10 => BitConverter.ToUInt32(data, p),
                            _ => throw new InvalidDataException("Unsupported trainer vertex channel")
                        };
                    }
                return result;
            }
            Positions = ReadChannel(0, 3);
            Normals = ReadChannel(1, 3);
            Tangents = ReadChannel(2, 4);
            Colors = ReadChannel(3, 4).Select(x => (byte)Math.Round(x * 255)).ToArray();
            UV = ReadChannel(4, 2);
            Weights = ReadChannel(12, 4);
            Joints = ReadChannel(13, 4).Select(x => checked((int)x)).ToArray();
            var indices = (byte[])mesh["m_IndexBuffer"];
            int width = Number(mesh, "m_IndexFormat") == 0 ? 2 : 4;
            Submeshes = ((List<object>)mesh["m_SubMeshes"]).Cast<Row>().Select(row =>
            {
                int offset = Number(row, "firstByte"), count = Number(row, "indexCount");
                int first = Number(row, "baseVertex");
                if (offset < 0 || offset > indices.Length || count < 0 || count % 3 != 0 || count > (indices.Length - offset) / width)
                    throw new InvalidDataException("Invalid trainer triangle count");
                int[] result = new int[count];
                for (int i = 0; i < count; i++, offset += width)
                {
                    int value = checked(first + (width == 2 ? BitConverter.ToUInt16(indices, offset) : BitConverter.ToInt32(indices, offset)));
                    if ((uint)value >= n) throw new InvalidDataException("Invalid trainer index");
                    result[i] = value;
                }
                return result;
            }).ToArray();
        }
    }
}
