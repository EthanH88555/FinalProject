using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering.Universal;

[InitializeOnLoad]
public static class CCUBridgeViews
{
    const string F="Assets/CCU_CampusBridge";
    static double next;
    static CCUBridgeViews(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(F+"/ViewPreviewReport.txt")){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||!File.Exists(F+"/BridgeBuildReport.txt"))return;
        if(SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity")return;
        EditorApplication.update-=Check;
        try{CapturePreviews();}catch(Exception e){File.WriteAllText(F+"/ViewPreviewReport.txt","FAILED: "+e);Debug.LogException(e);}
    }
    [MenuItem("Tools/CCU/Views/Bridge side")]
    public static void Side(){var v=SceneView.lastActiveSceneView;if(v==null)return;Selection.activeObject=null;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(1,-1,300),Quaternion.Euler(12,90,0),62);v.Repaint();}
    [MenuItem("Tools/CCU/Views/Central guard booth")]
    public static void Booth(){var v=SceneView.lastActiveSceneView;if(v==null)return;Selection.activeObject=null;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(0,1.5f,174),Quaternion.Euler(12,0,0),18);v.Repaint();}
    [MenuItem("Tools/CCU/Views/Avenue and bridge")]
    public static void Avenue(){var v=SceneView.lastActiveSceneView;if(v==null)return;Selection.activeObject=null;v.in2DMode=false;v.orthographic=false;v.LookAtDirect(new Vector3(3,1.5f,270),Quaternion.Euler(5,0,0),48);v.Repaint();}
    static void CapturePreviews(){
        string output=Path.GetFullPath("outputs/CCUBridgePreview");Directory.CreateDirectory(output);
        Capture(output+"/bridge-side.png",new Vector3(-88,17,289),new Vector3(1,-1.8f,300),58);
        Capture(output+"/central-booth.png",new Vector3(10,6,153),new Vector3(0,1.8f,177),57);
        Capture(output+"/bridge-avenue.png",new Vector3(4,2.9f,232),new Vector3(3.5f,2.1f,340),64);
        File.WriteAllText(F+"/ViewPreviewReport.txt","COMPLETE: three preview PNGs in "+output+". Temporary cameras removed; scene cameras and settings unchanged.");
        Side();Debug.Log("CCU_BRIDGE_PREVIEWS_COMPLETE");
    }
    static void Capture(string path,Vector3 pos,Vector3 target,float fov){
        var go=new GameObject("CCU_Temporary_Preview_Camera"){hideFlags=HideFlags.HideAndDontSave};
        var camera=go.AddComponent<Camera>();camera.enabled=false;camera.clearFlags=CameraClearFlags.Skybox;camera.backgroundColor=new Color(.55f,.65f,.7f);camera.nearClipPlane=.15f;camera.farClipPlane=1500;camera.fieldOfView=fov;
        var data=go.AddComponent<UniversalAdditionalCameraData>();data.renderPostProcessing=false;data.renderShadows=true;
        go.transform.position=pos;go.transform.LookAt(target);var rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32);rt.antiAliasing=1;rt.Create();camera.targetTexture=rt;camera.aspect=1600f/900;
        var old=RenderTexture.active;Texture2D tex=null;
        try{camera.Render();RenderTexture.active=rt;tex=new Texture2D(1600,900,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1600,900),0,0);tex.Apply();File.WriteAllBytes(path,tex.EncodeToPNG());}
        finally{RenderTexture.active=old;camera.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);if(tex!=null)UnityEngine.Object.DestroyImmediate(tex);UnityEngine.Object.DestroyImmediate(go);}
    }
}
