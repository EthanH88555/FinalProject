using System;
using System.IO;
using UnityEngine;
using UnityEditor;

// Keep all resources from this refinement below the originally requested additions folder.
[InitializeOnLoad]
public static class CCUEntranceRefitOrganizer
{
    const string Source="Assets/CCU_EntranceRefit";
    const string Destination="Assets/CCU_Gate_Additions/EntranceRefit";
    static double next;
    static CCUEntranceRefitOrganizer(){EditorApplication.update+=Check;}
    static void Check(){
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+1;
        if(AssetDatabase.IsValidFolder(Destination)){EditorApplication.update-=Check;return;}
        if(EditorApplication.isCompiling||EditorApplication.isUpdating||Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode)return;
        if(!File.Exists(Source+"/FinalPolishReport.txt"))return;
        EditorApplication.update-=Check;
        var error=AssetDatabase.MoveAsset(Source,Destination);
        if(!string.IsNullOrEmpty(error))throw new Exception("CCU resource organization failed: "+error);
        File.WriteAllText(Destination+"/OrganizationReport.txt","COMPLETE: refinement resources moved with Unity AssetDatabase, preserving every GUID and scene reference. Destination: "+Destination);
        Debug.Log("CCU_ENTRANCE_RESOURCES_ORGANIZED");
    }
}
