using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Runs only on an explicit local request; no scene or test inventory is saved.
[InitializeOnLoad]
public static class DeliveryPolishPlayCheck
{
    const string Work="Library/DeliveryLevelWork";const string Key="CCU.DeliveryPolishQA";
    static double next;
    static DeliveryPolishPlayCheck(){EditorApplication.update+=Tick;}
    static void Check(bool condition,string name){if(!condition)throw new Exception(name);}
    static void Phase(int n){SessionState.SetInt(Key,n);SessionState.SetFloat(Key+"time",(float)EditorApplication.timeSinceStartup);}
    static float Elapsed=>(float)EditorApplication.timeSinceStartup-SessionState.GetFloat(Key+"time",0);
    static void Tick()
    {
        if(EditorApplication.timeSinceStartup<next)return;next=EditorApplication.timeSinceStartup+.05;
        if(!File.Exists(Work+"/PolishQA.request")||File.Exists(Work+"/PolishQAResult.txt"))return;
        try {
            int stage=SessionState.GetInt(Key,0);
            if(stage==0){
                if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isUpdating||EditorApplication.isCompiling)return;
                if(!File.Exists(Work+"/BuildResult.txt")||!File.ReadAllText(Work+"/BuildResult.txt").StartsWith("PASS"))return;
                var profile=AssetDatabase.LoadAssetAtPath<VolumeProfile>("Assets/Settings/WorldVolumeProfile.asset");
                Check(profile.TryGet<Bloom>(out var bloom)&&bloom.intensity.value==0,"riding bloom disabled");
                Phase(1);EditorApplication.isPlaying=true;return;
            }
            if(Elapsed>90)throw new Exception("Polish check timed out at stage "+stage);
            if(!Application.isPlaying)return;
            var level=DeliveryLevel.Instance;if(!level)return;
            var inventory=UnityEngine.Object.FindAnyObjectByType<DeliveryInventoryUI>();
            var pause=UnityEngine.Object.FindAnyObjectByType<PauseMenu>();if(pause&&PauseMenu.IsPaused&&!DeliveryInventoryUI.IsOpen)pause.Resume();
            if(stage==1&&level.Run.State==DeliveryRunState.Riding){
                Check(level.config.vehicles==130&&level.config.pedestrians==80,"difficulty config");
                Check(TrafficSystem.Instance.ActiveVehicles>=20&&TrafficSystem.Instance.ActivePedestrians>=30,"visible active traffic");
                var game=EditorWindow.GetWindow(Type.GetType("UnityEditor.GameView,UnityEditor"));game.position=new Rect(20,40,980,600);game.Focus();
                level.Bike.GetComponent<Rigidbody>().position=new Vector3(7,0.03f,-190);level.Bike.GetComponent<Rigidbody>().rotation=Quaternion.identity;
                level.Bike.StopForDelivery();Phase(2);
            }
            else if(stage==2&&Elapsed>1.2f){
                ScreenCapture.CaptureScreenshot("C:/Users/User/Documents/UnityBackups/Level1Planning/polish-riding.png");Phase(3);
            }
            else if(stage==3&&Elapsed>.2f){
                var db=TreasureDatabase.Load();Check(inventory&&inventory.CatalogueCount==db.treasures.Length,"all item cards built");
                for(int i=0;i<5;i++)Check(TreasureInventory.Add(db.treasures[i],TreasureSource.Debug),"equip test item");
                Check(!TreasureInventory.Add(db.treasures[5],TreasureSource.Debug),"equipment limited to five");
                inventory.Open();Check(DeliveryInventoryUI.IsOpen&&Time.timeScale==0,"catalogue opens and pauses");
                Check(inventory.VisibleOwnedCount==5,"five visible equipment slots");
                SessionState.SetFloat(Key+"clock",level.Run.Seconds);Phase(4);
            }
            else if(stage==4&&Elapsed>1){
                foreach(var graphic in inventory.GetComponentsInChildren<TreasureIcon>()){
                    var mesh=graphic.canvasRenderer.GetMesh();Check(mesh&&mesh.vertexCount>0&&!graphic.canvasRenderer.cull,"item icon mesh visible");UnityEngine.Object.Destroy(mesh);
                }
                Check(Mathf.Abs(level.Run.Seconds-SessionState.GetFloat(Key+"clock",0))<.1f,"inventory freezes timer");
                ScreenCapture.CaptureScreenshot("C:/Users/User/Documents/UnityBackups/Level1Planning/polish-inventory.png");Phase(5);
            }
            else if(stage==5&&Elapsed>.2f){
                inventory.Close();Check(!DeliveryInventoryUI.IsOpen&&Time.timeScale==1,"inventory resumes");TreasureInventory.Clear();Phase(6);
            }
            else if(stage==6&&Elapsed>.25f){
                Check(!PauseMenu.IsPaused,"inventory close must not open pause menu");
                int meals=level.Run.Meals;level.Impact(DeliveryImpact.Car,null);
                Check(level.Run.Meals==meals-3,"car impact damage");
                Check(level.Bike.GetComponent<DeliveryImpactEffects>().BurstCount==1,"collision burst");
                Check(level.Bike.GetComponent<DeliveryImpactEffects>().ActiveSparks==32,"32 visible car sparks emitted");
                level.Impact(DeliveryImpact.Car,null);Check(level.Bike.GetComponent<DeliveryImpactEffects>().BurstCount==1,"no repeated impact FX while invulnerable");Phase(7);
            }
            else if(stage==7&&Elapsed>.12f){
                ScreenCapture.CaptureScreenshot("C:/Users/User/Documents/UnityBackups/Level1Planning/polish-collision.png");Phase(8);
            }
            else if(stage==8&&Elapsed>.25f){
                File.WriteAllText(Work+"/PolishQAResult.txt","PASS\nRiding bloom off; increased active traffic; all 21 catalogue cards; five visible equipment slots; inventory pauses and resumes; impact damage, particle burst and invulnerability verified.\nActive traffic: "+TrafficSystem.Instance.ActiveVehicles+" vehicles / "+TrafficSystem.Instance.ActivePedestrians+" pedestrians\n");
                SessionState.SetInt(Key,0);EditorApplication.isPlaying=false;
            }
        }catch(Exception e){File.WriteAllText(Work+"/PolishQAResult.txt","FAILED\n"+e);Debug.LogException(e);SessionState.SetInt(Key,0);EditorApplication.isPlaying=false;}
    }
}

