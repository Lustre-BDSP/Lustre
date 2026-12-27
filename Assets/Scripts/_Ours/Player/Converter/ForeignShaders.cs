// PC platform layer: a mod's shaders that were not built for the Switch (Dechibified Platinum 2.0.0 has Unity's Standard, built for Android, on two outfits' hat and metal). Our code.
//
// They hold no program the shader writer can read. It draws a mod's pass that lost its programs with a plain lit surface (the shader's own texture and colour), so such a shader reaches it as one
// whose passes have none: the other device's programs are taken out here. On the Switch such a part is not drawn as meant either: this departs from it on purpose.
// (Here and not in the writer: the writer's identity decides whether everybody's game is converted again, and nothing of the game's own changes.)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace PcConvert
{
    /// <summary>Mod imports: the shader writer, behind the preparation of shaders of other devices.</summary>
    public sealed class ForeignShaders : IShaderRewriter
    {
        const uint Switch = 19;
        static readonly string[] Stages = { "progVertex", "progFragment", "progGeometry", "progHull", "progDomain", "progRayTracing" };
        // an lz4 segment of four zero bytes: a table of no entries
        static readonly byte[] NoEntries = { 0x40, 0, 0, 0, 0 };

        readonly IShaderRewriter writer;
        public ForeignShaders(IShaderRewriter writer) { this.writer = writer; }

        public int Apply(SerializedFile file, string container, Dictionary<string, int> stats)
        {
            foreach (var o in file.TableOrder.Where(o => o.ClassId == 48 && o.Type.Tree != null))
            {
                var v = TypeValue.ReadObject(o);
                if (!TakeOut(v)) continue;
                o.Data = TypeValue.WriteObject(v, o.Type.Tree, file.BigEndianData);
                Stats.Add(stats, "shaders_of_other_devices");
            }
            return writer.Apply(file, container, stats);
        }

        /// <summary>Takes the programs out of a shader that has none for the Switch; false: it has some (or is no such shader), nothing changed.</summary>
        internal static bool TakeOut(Dictionary<string, object> shader)
        {
            if (!(shader.TryGetValue("platforms", out var p) && p is IList platforms) || platforms.Count == 0) return false;
            foreach (var x in platforms) if (Convert.ToUInt32(x) == Switch) return false;
            if (!(shader["m_ParsedForm"] is Dictionary<string, object> form)) return false;
            foreach (Dictionary<string, object> sub in (IList)form["m_SubShaders"])
                foreach (Dictionary<string, object> pass in (IList)sub["m_Passes"])
                    foreach (string stage in Stages)
                        if (pass.TryGetValue(stage, out var s) && s is Dictionary<string, object> programs) programs["m_SubPrograms"] = new List<object>();
            List<object> One(object x) => new List<object> { x };
            shader["platforms"] = One(Switch);
            shader["offsets"] = One(One(0u));
            shader["compressedLengths"] = One(One((uint)NoEntries.Length));
            shader["decompressedLengths"] = One(One(4u));
            shader["compressedBlob"] = NoEntries.ToArray();
            return true;
        }
    }
}
