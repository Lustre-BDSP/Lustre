#if !SWITCH
// PC platform layer, tests: the field's drawn objects written to a file (PcTest `scenedump <name>`).
//
// For the survey of how the maps are built (which world objects can be scaled to suit full-size character models):
// per renderer its hierarchy path, mesh, whether it is merged into a static batch, its bounds (bottom, height, footprint), its
// scale, layer and materials; and the field characters' heights to compare with. Written as <shot folder>/<name>.tsv.
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace PcPlatform
{
    public static class PcSceneDump
    {
        public static string Write(string name)
        {
            // a plain file name only: the report stays in the run's shot folder (no folder, no rooted path, no "..")
            if (string.IsNullOrWhiteSpace(name) || name != System.IO.Path.GetFileName(name) || name == "." || name == ".."
                || name.IndexOfAny(System.IO.Path.GetInvalidFileNameChars()) >= 0 || name.IndexOfAny(new[] { '/', '\\', ':' }) >= 0)
                return "not written: '" + name + "' is not a plain file name";
            var ci = CultureInfo.InvariantCulture;
            var sb = new StringBuilder();
            sb.Append("zone\t").Append(PlayerWork.zoneID).Append('\n');
            var player = EntityManager.activeFieldPlayer;
            if (player != null)
                sb.Append("player\t").Append(player.transform.position.ToString("F3")).Append("\tgrid ").Append(player.gridPosition).Append('\n');
            foreach (var e in Object.FindObjectsByType<FieldCharacterEntity>())
            {
                var b = Bounds(e.transform, true);
                sb.Append("character\t").Append(e.name).Append('\t').Append(b.min.y.ToString("F3", ci)).Append('\t').Append(b.size.y.ToString("F3", ci)).Append('\n');
            }
            sb.Append("#path\tmesh\tstatic batch\tbottom y\theight\tsize x\tsize z\tcentre x\tcentre z\tlossy scale\tlayer\tmaterials\tcomponents of the root\n");
            var rows = new List<string>();
            foreach (var r in Object.FindObjectsByType<Renderer>())
            {
                if (r == null || !r.enabled || !r.gameObject.activeInHierarchy) continue;
                if (r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer) continue;
                if (r.GetComponentInParent<FieldCharacterEntity>() != null) continue;
                Mesh mesh = r is SkinnedMeshRenderer sk ? sk.sharedMesh : r.GetComponent<MeshFilter>()?.sharedMesh;
                var bd = r.bounds;
                var mats = new List<string>();
                foreach (var m in r.sharedMaterials) mats.Add(m != null ? m.name : "-");
                var root = r.transform.root;
                var comps = new List<string>();
                foreach (var c in root.GetComponents<Component>()) if (c != null && !(c is Transform)) comps.Add(c.GetType().Name);
                rows.Add(string.Join("\t", new[] {
                    Path(r.transform), mesh != null ? mesh.name + " (" + mesh.vertexCount + "v)" : "-", r.isPartOfStaticBatch ? "batched" : "",
                    bd.min.y.ToString("F3", ci), bd.size.y.ToString("F3", ci), bd.size.x.ToString("F2", ci), bd.size.z.ToString("F2", ci),
                    bd.center.x.ToString("F2", ci), bd.center.z.ToString("F2", ci), r.transform.lossyScale.ToString("F2"),
                    LayerMask.LayerToName(r.gameObject.layer), string.Join(",", mats), string.Join(",", comps) }));
            }
            rows.Sort(System.StringComparer.Ordinal);
            foreach (var row in rows) sb.Append(row).Append('\n');
            string file = System.IO.Path.Combine(PcInput.ShotFolder, name + ".tsv");
            System.IO.File.WriteAllText(file, sb.ToString());
            return file + " (" + rows.Count + " renderers)";
        }

        static Bounds Bounds(Transform t, bool skinnedOnly)
        {
            bool any = false; var b = new Bounds(t.position, Vector3.zero);
            foreach (var r in t.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || (skinnedOnly && !(r is SkinnedMeshRenderer))) continue;
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            return b;
        }

        static string Path(Transform t)
        {
            var parts = new List<string>();
            for (; t != null; t = t.parent) parts.Add(t.name);
            parts.Reverse();
            return string.Join("/", parts);
        }
    }
}
#endif
