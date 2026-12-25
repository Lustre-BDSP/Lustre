// PC platform layer: Barry's battle-size model in Luminescent Platinum is shown without its Pokétch.
//
// Luminescent gives him long sleeves and lays the watch on the cuff, with two strap bars that end halfway round it. Watch and cuff are the
// same orange, so in the opening the bars and the screen look as if they came through the sleeve. The import leaves their
// triangles empty (three times the same corner: nothing is drawn); the sleeve below is whole. Every size, vertex and other triangle stays.
// It is this one mesh, known by its numbers and the checksum of its triangles: another version of the mod is left as it is.
using System;
using System.Collections.Generic;
using System.Security.Cryptography;

namespace PcConvert
{
    public static class BarryWatch
    {
        /// <summary>The model's bundle, below AssetAssistant.</summary>
        public const string Bundle = "Characters/persons/battle/tr0002_00";
        const int Mesh = 43;                       // (Unity's class number)

        /// <summary>A mesh and the parts of it that are not drawn: runs of its 16-bit indices, three for a triangle.</summary>
        internal sealed class Part
        {
            public string Name, Sha256;
            public int Vertices, Indices;
            public (int first, int count)[] Hidden;
        }

        internal static readonly Part Watch = new Part
        {
            Name = "tr0002_00_baseSkin", Vertices = 7721, Indices = 36942,
            Sha256 = "86d2dffb46f2709e283609022788745890827bd7c29a2e9c82666fc4b5ee2b94",
            Hidden = new[] { (19263, 156), (23448, 180) }       // the strap bars, the watch
        };

        /// <summary>The converted bundle `rel` of Luminescent without the watch; any other bundle as it came.</summary>
        public static byte[] Hide(string rel, byte[] bundle, Action<string> log) =>
            string.Equals(rel, Bundle, StringComparison.OrdinalIgnoreCase) ? Hide(bundle, Watch, log) : bundle;

        internal static byte[] Hide(byte[] bundle, Part part, Action<string> log)
        {
            var archive = UnityFs.Read(bundle);
            foreach (var e in archive.Entries)
            {
                if (e.IsStream) continue;
                foreach (var o in SerializedFile.Read(e.Data, e.Name).TableOrder)
                {
                    if (o.ClassId != Mesh || o.Type.Tree == null) continue;
                    var mesh = TypeValue.ReadObject(o);
                    if (!(mesh["m_IndexBuffer"] is byte[] indices) || !Is(mesh, indices, part)) continue;
                    // in the file's own bytes, so that nothing else of it is written anew
                    int at = e.Data.AsSpan().IndexOf(indices);
                    if (at < 0) continue;
                    foreach (var (first, count) in part.Hidden)
                        for (int i = first; i < first + count; i += 3)
                        {
                            var corner = e.Data.AsSpan(at + i * 2, 2);
                            corner.CopyTo(e.Data.AsSpan(at + i * 2 + 2, 2));
                            corner.CopyTo(e.Data.AsSpan(at + i * 2 + 4, 2));
                        }
                    log?.Invoke("Barry's battle model: the Pokétch on his sleeve is not drawn");
                    return archive.Write();
                }
            }
            log?.Invoke("Barry's battle model is not the one of Luminescent Platinum 2.2F: left as it is");
            return bundle;
        }

        static bool Is(Dictionary<string, object> mesh, byte[] indices, Part part)
        {
            if ((string)mesh["m_Name"] != part.Name || Convert.ToInt32(mesh["m_IndexFormat"]) != 0 || indices.Length != part.Indices * 2) return false;
            if (Convert.ToInt32(((Dictionary<string, object>)mesh["m_VertexData"])["m_VertexCount"]) != part.Vertices) return false;
            using var sha = SHA256.Create();
            return BitConverter.ToString(sha.ComputeHash(indices)).Replace("-", "").ToLowerInvariant() == part.Sha256;
        }
    }
}
