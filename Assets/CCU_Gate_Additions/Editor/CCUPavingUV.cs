using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUPavingUV
{
    const string F="Assets/CCU_Gate_Additions";
    static CCUPavingUV(){EditorApplication.delayCall+=Run;}
    static void Run(){
        if(File.Exists(F+"/PavingUVReport.txt"))return;
        if(EditorApplication.isCompiling||EditorApplication.isUpdating){EditorApplication.delayCall+=Run;return;}
        if(Application.isPlaying||SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists(F+"/GardenJunctionReport.txt"))return;
        var scene=SceneManager.GetActiveScene();var root=scene.GetRootGameObjects().First(g=>g.name=="CCU_Gate_Additions");
        var tile=AssetDatabase.LoadAssetAtPath<Material>("Assets/Materials/Sidewalk.mat");int count=0;
        foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true)){
            var r=filter.GetComponent<Renderer>();if(r==null||r.sharedMaterial!=tile||filter.sharedMesh==null||filter.sharedMesh.name!="Cube")continue;
            var mesh=Object.Instantiate(filter.sharedMesh);mesh.name="CCU_Paving_"+count;
            var vertices=mesh.vertices;var normals=mesh.normals;var uv=new Vector2[vertices.Length];
            for(int i=0;i<uv.Length;i++){var p=filter.transform.TransformPoint(vertices[i]);var normal=filter.transform.TransformDirection(normals[i]);uv[i]=Mathf.Abs(normal.y)>.5f?new Vector2(p.x,p.z):Mathf.Abs(normal.x)>.5f?new Vector2(p.z,p.y):new Vector2(p.x,p.y);}
            mesh.uv=uv;AssetDatabase.CreateAsset(mesh,F+"/Meshes/CCU_Paving_"+count+".asset");filter.sharedMesh=mesh;count++;
        }
        EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);File.WriteAllText(F+"/PavingUVReport.txt","COMPLETE: "+count+" generated paving slabs now use world-sized texture coordinates. Original materials and map objects untouched.");
        Debug.Log("CCU_PAVING_COMPLETE");
    }
}
