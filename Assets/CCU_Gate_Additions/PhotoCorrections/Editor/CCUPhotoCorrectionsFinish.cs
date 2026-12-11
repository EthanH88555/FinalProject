using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUPhotoCorrectionsFinish
{
    const string Folder="Assets/CCU_Gate_Additions/PhotoCorrections";
    static double next;
    static CCUPhotoCorrectionsFinish(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Folder+"/FinalCheckReport.txt")){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists(Folder+"/PhotoCorrectionsReport.txt"))return;
        EditorApplication.update-=Check;
        try{CCUPhotoCorrections.Finish();File.WriteAllText(Folder+"/FinalCheckReport.txt","COMPLETE: left red-brick edge visible and restored; corridor, matching tower and missing-material checks passed.");}catch(Exception ex){File.WriteAllText(Folder+"/FinalCheckReport.txt","FAILED\n"+ex);Debug.LogException(ex);}
    }
}
