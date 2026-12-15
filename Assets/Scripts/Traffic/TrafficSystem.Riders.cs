using System.Collections.Generic;
using UnityEngine;

public partial class TrafficSystem
{
    // Shared by lunch parking and crashes. Never edit the original imported meshes.
    readonly Dictionary<Mesh, Mesh> emptyFrames = new();
    readonly Dictionary<Mesh, Mesh> helmetedBodies = new();

    internal Mesh EmptyFrame(Mesh source, int outfit)
    {
        if (emptyFrames.TryGetValue(source, out var frame)) return frame;
        frame = Instantiate(source);
        frame.name = source.name + "_NoRider";
        frame.SetTriangles(System.Array.Empty<int>(), outfit);
        emptyFrames.Add(source, frame);
        return frame;
    }

    void ReleaseRiderMeshes()
    {
        foreach (var mesh in emptyFrames.Values) if (mesh) Destroy(mesh);
        foreach (var mesh in helmetedBodies.Values) if (mesh) Destroy(mesh);
        emptyFrames.Clear();
        helmetedBodies.Clear();
    }

    void DressRider(Pedestrian person, TrafficVehicle vehicle)
    {
        foreach (var slot in vehicle.colorSlots)
        {
            if (slot.palette != TrafficPalette.Outfit || !slot.renderer) continue;
            slot.renderer.GetSharedMaterials(materialScratch);
            Material outfit = materialScratch[slot.index];
            foreach (var target in person.colorSlots)
            {
                if (!target.renderer) continue;
                target.renderer.GetSharedMaterials(materialScratch);
                materialScratch[target.index] = outfit;
                target.renderer.SetSharedMaterials(materialScratch);
            }
            return;
        }
    }

    internal Pedestrian CreateRider(TrafficVehicle vehicle)
    {
        if (!pedestrianPrefab) return null;
        var person = Instantiate(pedestrianPrefab, vehicle.transform.position, vehicle.transform.rotation);
        person.name = "Detached rider";
        // The ten joint bodies handle ground contact. A second pedestrian trigger
        // would register the same crash as another delivery hit.
        person.GetComponent<CapsuleCollider>().enabled = false;
        if (person.hairLong) person.hairLong.SetActive(false);
        DressRider(person, vehicle);
        if (vehicle.electric || vehicle.scooter)
        {
            foreach (var skin in person.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                var source = skin.sharedMesh;
                if (!helmetedBodies.TryGetValue(source, out var mesh))
                {
                    mesh = HelmetedBody(source, System.Array.IndexOf(skin.bones, person.head), vehicle);
                    helmetedBodies.Add(source, mesh);
                }
                skin.sharedMesh = mesh;
            }
        }
        return person;
    }

    // tm_core.py: the outfit atlas is 4x2. Remove the walking model's day pack
    // and copy the original helmet shell, peak and straps to the head bone.
    static Mesh HelmetedBody(Mesh source, int head, TrafficVehicle vehicle)
    {
        var vertices = new List<Vector3>(source.vertices);
        var normals = new List<Vector3>(source.normals);
        var uv = new List<Vector2>(source.uv);
        var weights = new List<BoneWeight>(source.boneWeights);
        var triangles = new List<int>();
        var indices = source.triangles;
        for (int i = 0; i < indices.Length; i += 3)
        {
            int a = indices[i];
            var point = vertices[a];
            bool bag = uv[a].y > .5f && uv[a].x > .75f;
            bool pocket = point.z < -.16f && point.y > 1 && point.y < 1.4f && Mathf.Abs(point.x) < .13f;
            if (bag || pocket) continue;
            triangles.Add(a); triangles.Add(indices[i+1]); triangles.Add(indices[i+2]);
        }

        // Undo the riding pose defined by rider_bike / rider_scooter in tm_vehicles.py.
        var centre = (vehicle.scooter ? new Vector3(0,.955f,-.22f) : new Vector3(0,1.05f,-.25f))
            + Quaternion.Euler(vehicle.scooter ? 24 : 20,0,0) * new Vector3(0,.69f,.02f);
        var upright = Quaternion.Euler(vehicle.scooter ? 8 : 5,0,0);
        var original = vehicle.body.GetComponent<MeshFilter>().sharedMesh;
        int slot = System.Array.Find(vehicle.colorSlots,
            s => s.palette == TrafficPalette.Outfit && s.renderer.transform == vehicle.body).index;
        var points = original.vertices;
        var tex = original.uv;
        var directions = original.normals;
        var mapped = new Dictionary<int,int>();
        foreach (int index in original.GetTriangles(slot))
        {
            var cell = tex[index];
            if (cell.y < .5f || cell.x < .25f || cell.x > .75f || points[index].y < 1.4f) continue;
            if (!mapped.TryGetValue(index, out int dest))
            {
                dest = vertices.Count;
                mapped.Add(index, dest);
                vertices.Add(new Vector3(0,1.59f,.02f) + upright * (points[index] - centre));
                normals.Add(upright * directions[index]);
                uv.Add(cell);
                weights.Add(new BoneWeight { boneIndex0 = head, weight0 = 1 });
            }
            triangles.Add(dest);
        }
        var result = new Mesh { name = source.name + "_Helmet" };
        result.SetVertices(vertices);
        result.SetNormals(normals);
        result.SetUVs(0, uv);
        result.SetTriangles(triangles, 0);
        result.bindposes = source.bindposes;
        result.boneWeights = weights.ToArray();
        return result;
    }
}
