// Clean-room implementation of MeshNormalSmoother.Add(Mesh) and MeshNormalSmoother.Bake(), written only from
// the clean-room batch 9 spec, the clean-room batch 9 spec and
// its interface.

public partial class MeshNormalSmoother
{
    /// <summary>Files every triangle corner of the mesh under its rounded position with the face normal; lists the mesh when it has triangles.</summary>
    public static void Add(global::UnityEngine.Mesh mesh)
    {
        int[] triangles = mesh.triangles;
        global::UnityEngine.Vector3[] vertices = mesh.vertices;

        // An incomplete tail triple throws IndexOutOfRangeException when reached (shipped); the mesh is then not listed.
        for (int i = 0; i < triangles.Length; i += 3)
        {
            int index0 = triangles[i];
            int index1 = triangles[i + 1];
            int index2 = triangles[i + 2];
            global::UnityEngine.Vector3 v0 = vertices[index0];
            global::UnityEngine.Vector3 v1 = vertices[index1];
            global::UnityEngine.Vector3 v2 = vertices[index2];
            global::UnityEngine.Vector3 faceNormal = global::SmartPoint.Mathematics.FastMath.CalculateFaceNormal(in v0, in v1, in v2);

            AddCorner(mesh, index0, in v0, faceNormal);
            AddCorner(mesh, index1, in v1, faceNormal);
            AddCorner(mesh, index2, in v2, faceNormal);
        }

        // A mesh added twice is listed twice (shipped); an empty triangle array adds nothing.
        if (triangles.Length != 0)
        {
            _meshes.Add(mesh);
        }

        // One corner: existing shared vertex gets it through Add, else a fresh shared vertex is stored under the key.
        static void AddCorner(global::UnityEngine.Mesh m, int vertexIndex, in global::UnityEngine.Vector3 position, global::UnityEngine.Vector3 normal)
        {
            global::MeshNormalSmoother.VectorKey key = new global::MeshNormalSmoother.VectorKey(in position);
            if (_vertexLookup.TryGetValue(key, out global::MeshNormalSmoother.SharedVertex shared))
            {
                shared.Add(m, vertexIndex, normal);
            }
            else
            {
                _vertexLookup.Add(key, new global::MeshNormalSmoother.SharedVertex(m, vertexIndex, normal));
            }
        }
    }

    /// <summary>Writes the averaged normals into every listed mesh, then empties the registration state.</summary>
    public static void Bake()
    {
        foreach (global::UnityEngine.Mesh mesh in _meshes)
        {
            global::UnityEngine.Vector3[] originalNormals = mesh.normals;
            global::UnityEngine.Vector3[] vertices = mesh.vertices;
            global::UnityEngine.Vector3[] newNormals = new global::UnityEngine.Vector3[vertices.Length];

            foreach (global::MeshNormalSmoother.SharedVertex shared in _vertexLookup.Values)
            {
                global::System.Collections.Generic.List<int> indices = shared.GetIndicesByMesh(mesh);
                if (indices == null)
                {
                    continue;
                }

                // Works on a copy: the shared vertex's composite normal stays unchanged.
                global::UnityEngine.Vector3 normal = shared.compositeNormal;
                global::SmartPoint.Mathematics.Vector3Ext.FastNormalize(ref normal);
                if (global::SmartPoint.Mathematics.Vector3Ext.FastLength(in normal) >= global::UnityEngine.Vector3.kEpsilon)
                {
                    foreach (int index in indices)
                    {
                        newNormals[index] = normal;
                    }
                }
                else
                {
                    // Too small or NaN: the mesh's original normal at that index (throws when the mesh has fewer normals; shipped).
                    foreach (int index in indices)
                    {
                        newNormals[index] = originalNormals[index];
                    }
                }
            }

            // Vertices no triangle uses keep the zero normal (shipped).
            mesh.normals = newNormals;
        }

        Clear();
    }
}
