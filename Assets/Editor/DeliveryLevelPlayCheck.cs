using System.IO;
using UnityEditor;

// Keep the previous request name working while routing checks through the current pickup flow.
[InitializeOnLoad]
public static class DeliveryLevelPlayCheck
{
    const string Work="Library/DeliveryLevelWork";
    static DeliveryLevelPlayCheck(){EditorApplication.update+=Tick;}
    static void Tick()
    {
        string request=Work+"/PlayCheck.request",result=Work+"/PlayCheckResult.txt",forwarded=Work+"/PlayCheck.forwarded";
        if(!File.Exists(request)||File.Exists(result))return;
        if(!File.Exists(forwarded)||File.GetLastWriteTimeUtc(forwarded)<File.GetLastWriteTimeUtc(request)){
            var previous=Work+"/PickupQAResult.txt";
            if(File.Exists(previous))File.Copy(previous,Work+"/LegacyPreviousPickupQA.txt",true);
            if(File.Exists(previous))File.Delete(previous);
            File.WriteAllText(Work+"/PickupQA.request","Forwarded current first-level integration check");
            File.WriteAllText(forwarded,"Current parking/walking/counter flow");return;
        }
        if(File.Exists(Work+"/PickupQAResult.txt"))File.Copy(Work+"/PickupQAResult.txt",result,true);
    }
}
