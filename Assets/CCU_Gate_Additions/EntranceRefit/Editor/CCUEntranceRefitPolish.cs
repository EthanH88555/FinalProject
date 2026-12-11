using System;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;

[InitializeOnLoad]
public static class CCUEntranceRefitPolish
{
    const string Report="Assets/CCU_Gate_Additions/EntranceRefit/FinalPolishReport.txt";
    static double next;
    static CCUEntranceRefitPolish(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(File.Exists(Report)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(SceneManager.GetActiveScene().path!="Assets/Scenes/FirstPerson_CCU_Gate.unity"||!File.Exists("Assets/CCU_Gate_Additions/EntranceRefit/EntranceRefitReport.txt"))return;
        EditorApplication.update-=Check;
        try{CCUEntranceRefit.Polish();File.WriteAllText(Report,"COMPLETE: junction seams, paving consistency, and parking curb ramps checked.");}catch(Exception ex){File.WriteAllText(Report,"FAILED: "+ex);Debug.LogException(ex);}
    }
}
