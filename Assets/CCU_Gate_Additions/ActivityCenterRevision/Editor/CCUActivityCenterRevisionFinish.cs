using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUActivityCenterRevisionFinish
{
    const string F="Assets/CCU_Gate_Additions/ActivityCenterRevision";
    static double next;
    static CCUActivityCenterRevisionFinish(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(F+"/FinalRevisionReport.txt")){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists(F+"/ReferenceRevisionReport.txt"))return;
        if(!SceneManager.GetActiveScene().GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).Any(t=>t.name=="CCU_ActivityCenter_ReferenceRevision"))return;
        EditorApplication.update-=Check;
        try{CCUActivityCenterReferenceRevision.Finish();File.WriteAllText(F+"/FinalRevisionReport.txt","COMPLETE: left wall, building orientation, independent canopy, half-hexagonal frontage, paths and curved lake barriers validated.");}catch(Exception e){File.WriteAllText(F+"/FinalRevisionReport.txt","FAILED\n"+e);Debug.LogException(e);}
    }
}
