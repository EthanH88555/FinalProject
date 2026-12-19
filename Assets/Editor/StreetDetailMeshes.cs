using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static class StreetDetailMeshes
{
    const string SpherePath = "Assets/CCU_Gate_Additions/Meshes/StreetSphere.asset";
    const string FarPath = "Assets/Models/Traffic/StreetScooter_Far.asset";

    public static Mesh Sphere()
    {
        var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(SpherePath);
        if (mesh) return mesh;
        mesh = CCUGateGardenJunction.LowPolySphere(16, 9);
        mesh.name = "StreetSphere";
        AssetDatabase.CreateAsset(mesh, SpherePath);
        return mesh;
    }

    // Cluster nearby vertices separately for each material so paint never bleeds onto wheels.
    static Mesh Simplify(Mesh source)
    {
        var vertices = new List<Vector3>();
        var input = source.vertices;
        var output = new Mesh { name = "StreetScooter_Far", subMeshCount = source.subMeshCount };
        for (int part = 0; part < source.subMeshCount; part++)
        {
            var cells = new Dictionary<Vector3Int, int>();
            var triangles = new List<int>();
            int Index(int i)
            {
                var key = Vector3Int.RoundToInt(input[i] / .085f);
                if (cells.TryGetValue(key, out int existing)) return existing;
                cells.Add(key, vertices.Count);
                vertices.Add(input[i]);
                return vertices.Count - 1;
            }
            var indices = source.GetTriangles(part);
            for (int i = 0; i < indices.Length; i += 3)
            {
                int a = Index(indices[i]), b = Index(indices[i+1]), c = Index(indices[i+2]);
                if (a != b && a != c && b != c)
                {
                    triangles.Add(a);
                    triangles.Add(b);
                    triangles.Add(c);
                }
            }
            output.SetVertices(vertices);
            output.SetTriangles(triangles, part);
        }
        output.RecalculateNormals();
        output.RecalculateBounds();
        return output;
    }

    public static void Scooter(Transform body)
    {
        var near = body.GetComponent<MeshRenderer>();
        var mesh = Simplify(body.GetComponent<MeshFilter>().sharedMesh);
        var asset = AssetDatabase.LoadAssetAtPath<Mesh>(FarPath);
        if (!asset) AssetDatabase.CreateAsset(mesh, FarPath);
        else
        {
            EditorUtility.CopySerialized(mesh, asset);
            Object.DestroyImmediate(mesh);
            mesh = asset;
            EditorUtility.SetDirty(asset);
        }
        var child = body.Find("StreetScooter_Far");
        if (!child)
        {
            child = new GameObject("StreetScooter_Far", typeof(MeshFilter), typeof(MeshRenderer)).transform;
            child.SetParent(body, false);
        }
        child.GetComponent<MeshFilter>().sharedMesh = mesh;
        var far = child.GetComponent<MeshRenderer>();
        far.sharedMaterials = near.sharedMaterials;
        far.shadowCastingMode = ShadowCastingMode.Off;
        far.lightProbeUsage = LightProbeUsage.Off;
        far.reflectionProbeUsage = ReflectionProbeUsage.Off;
        if (!body.TryGetComponent(out LODGroup group)) group = body.gameObject.AddComponent<LODGroup>();
        group.SetLODs(new[] { new LOD(.04f, new Renderer[] { near }), new LOD(.009f, new Renderer[] { far }) });
        group.RecalculateBounds();
    }
}
