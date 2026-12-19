using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

static partial class DeliveryStoryPlayCheck
{
    static void InspectFacade()
    {
        var building = GameObject.Find("engBuilding").transform.Find("CCU_Engneering_Building1");
        var csv = new StringBuilder("object,material,ax,ay,az,bx,by,bz,cx,cy,cz\n");
        foreach (var filter in building.GetComponentsInChildren<MeshFilter>())
        {
            var mesh = filter.sharedMesh;
            var materials = filter.GetComponent<MeshRenderer>().sharedMaterials;
            var local = building.worldToLocalMatrix*filter.transform.localToWorldMatrix;
            var vertices = mesh.vertices;
            for (int sm=0; sm<mesh.subMeshCount; sm++)
            {
                var indices = mesh.GetTriangles(sm);
                for (int i=0; i<indices.Length; i+=3)
                {
                    Vector3 a=local.MultiplyPoint3x4(vertices[indices[i]]);
                    Vector3 b=local.MultiplyPoint3x4(vertices[indices[i+1]]);
                    Vector3 c=local.MultiplyPoint3x4(vertices[indices[i+2]]);
                    Vector3 p=(a+b+c)/3;
                    if (p.x<85 || p.x>93 || p.y<-.5f || p.y>8 || p.z<12 || p.z>43) continue;
                    string Point(Vector3 v) => $"{v.x:F4},{v.y:F4},{v.z:F4}";
                    csv.AppendLine($"{filter.name},{materials[sm].name},{Point(a)},{Point(b)},{Point(c)}");
                }
            }
        }
        File.WriteAllText(Work+"facade-triangles.csv",csv.ToString());
        RenderFacadeView(building,new Vector3(100,2.3f,16),new Vector3(89.5f,3.2f,24),"facade-left.png");
        RenderFacadeView(building,new Vector3(103,1.7f,28.5f),new Vector3(89.5f,3.1f,28.5f),"facade-front.png");
        RenderFacadeView(building,new Vector3(95f,1.9f,24),new Vector3(86.1f,2.25f,19.1f),"facade-left-window.png");
    }

    static void RenderFacadeView(Transform frame,Vector3 eye,Vector3 target,string filename)
    {
        var obj=new GameObject("Facade inspection") { hideFlags=HideFlags.HideAndDontSave };
        var camera=obj.AddComponent<Camera>();
        camera.transform.SetPositionAndRotation(frame.TransformPoint(eye),Quaternion.LookRotation(frame.TransformDirection(target-eye)));
        camera.fieldOfView=65;
        camera.nearClipPlane=.05f;
        var render=new RenderTexture(1100,850,24);
        var texture=new Texture2D(1100,850,TextureFormat.RGB24,false);
        var previous=RenderTexture.active;
        try
        {
            var request=new RenderPipeline.StandardRequest { destination=render };
            RenderPipeline.SubmitRenderRequest(camera,request);
            RenderTexture.active=render;
            texture.ReadPixels(new Rect(0,0,1100,850),0,0);
            texture.Apply();
            File.WriteAllBytes(Work+filename,texture.EncodeToPNG());
        }
        finally
        {
            RenderTexture.active=previous;
            Object.DestroyImmediate(texture);
            Object.DestroyImmediate(render);
            Object.DestroyImmediate(obj);
        }
    }
}
