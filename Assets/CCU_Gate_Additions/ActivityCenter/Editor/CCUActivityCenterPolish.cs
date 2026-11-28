using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUActivityCenterPolish
{
    const string Folder="Assets/CCU_Gate_Additions/ActivityCenter";
    static double next;
    static CCUActivityCenterPolish(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Folder+"/FinalPolishReport.txt")){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists(Folder+"/ActivityCenterBuildReport.txt"))return;
        EditorApplication.update-=Check;
        try{CCUActivityCenterBuilder.Polish();File.WriteAllText(Folder+"/FinalPolishReport.txt","COMPLETE: appearance, left-turn route and closed lake boundaries checked.");}catch(Exception e){File.WriteAllText(Folder+"/FinalPolishReport.txt","FAILED\n"+e);Debug.LogException(e);}
    }
}
