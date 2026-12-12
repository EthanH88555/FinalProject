using System;
using System.IO;
using System.Linq;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.TextCore.LowLevel;

/// <summary>Builds the first-level configuration, font and runtime prefab only; never rebuilds map objects.</summary>
[InitializeOnLoad]
public static class DeliveryLevelBuilder
{
    const string Work="Library/DeliveryLevelWork";
    const string ConfigPath="Assets/Resources/LevelOneConfig.asset";
    const string FontPath="Assets/Delivery/Fonts/LevelOne SDF.asset";
    static DeliveryLevelBuilder(){EditorApplication.update+=Check;}
    static void Check()
    {
        if(!File.Exists(Work+"/Build.request")||File.Exists(Work+"/BuildResult.txt"))return;
        if(Application.isPlaying||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.isCompiling||EditorApplication.isUpdating)return;
        try{Build();}catch(Exception e){File.WriteAllText(Work+"/BuildResult.txt","FAILED\n"+e);Debug.LogException(e);}
    }
    [MenuItem("Tools/第一關/建立大吃取餐戰")]
    public static void Build()
    {
        if(Application.isPlaying)throw new Exception("請先離開 Play 模式。");
        Directory.CreateDirectory(Work);Directory.CreateDirectory("Assets/Delivery/Fonts");Directory.CreateDirectory("Assets/Delivery/Materials");
        var config=AssetDatabase.LoadAssetAtPath<DeliveryLevelConfig>(ConfigPath);
        if(!config){config=ScriptableObject.CreateInstance<DeliveryLevelConfig>();AssetDatabase.CreateAsset(config,ConfigPath);}
        var scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
        if(scene.path!="Assets/Scenes/FirstPerson_CCU_Gate.unity")throw new Exception("請先開啟 FirstPerson_CCU_Gate 場景。");
        var all=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
        string PathOf(Transform t)=>t.parent?PathOf(t.parent)+"/"+t.name:t.name;
        DeliveryLevelConfig.Shop Shop(string name,string model,Vector3 point,Vector3 door){
            var found=all.Where(t=>t.name==model&&t.gameObject.activeInHierarchy).ToArray();
            if(found.Length!=1)throw new Exception("找不到唯一店家："+model);
            var hits=Physics.RaycastAll(point+Vector3.up*4,Vector3.down,8,~0,QueryTriggerInteraction.Ignore);
            if(hits.Length==0)throw new Exception("取餐位置沒有地面："+name);
            var cafe=name.Contains("a咖");
            return new DeliveryLevelConfig.Shop {displayName=name,sourceObjectPath=PathOf(found[0]),pickupPoint=point,storefrontPoint=door,
                counterPoint=cafe?new Vector3(36,.15f,-5.7f):new Vector3(19.25f,.15f,point.z),counterForward=cafe?Vector3.forward:Vector3.left,radius=3.5f};
        }
        Physics.SyncTransforms();
        config.shops=new[]{Shop("七里香","七里香",new Vector3(8.75f,.02f,26.5f),new Vector3(19.8f,.15f,26.5f)),
            Shop("阿湯哥湯包","阿湯哥_鹽酥雞",new Vector3(8.75f,.02f,17.3f),new Vector3(19.8f,.15f,17.3f)),
            Shop("a咖美食","a咖美食_阿梅簡餐",new Vector3(36,.15f,-6),new Vector3(36,.15f,-7.5f))};
        config.timeLimit=60;config.pickupSeconds=1.2f;config.stopSpeedKmh=8;
        config.vehicles=130;config.pedestrians=80;config.carMaxKmh=42;config.scooterMaxKmh=45;config.scooterShare=.6f;config.bicycleShare=.2f;
        var font=AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(FontPath);
        if(!font){
            var source=AssetDatabase.LoadAssetAtPath<Font>("Assets/Delivery/Fonts/LevelOne.otf");
            if(!source)throw new Exception("缺少第一關中文字型。");
            font=TMP_FontAsset.CreateFontAsset(source,36,6,GlyphRenderMode.SDFAA,1024,1024,AtlasPopulationMode.Dynamic,true);
            font.name="LevelOne";AssetDatabase.CreateAsset(font,FontPath);
            string chars=File.ReadAllText("Assets/Delivery/Fonts/LevelOne-chars.txt");
            font.TryAddCharacters(chars,out string missing);
            if(!string.IsNullOrWhiteSpace(missing))throw new Exception("第一關字型缺字："+missing);
            font.atlasPopulationMode=AtlasPopulationMode.Static;
            AssetDatabase.AddObjectToAsset(font.material,font);
            foreach(var tex in font.atlasTextures)if(tex&&!AssetDatabase.Contains(tex))AssetDatabase.AddObjectToAsset(tex,font);
            EditorUtility.SetDirty(font);
        }
        else {
            font.atlasPopulationMode=AtlasPopulationMode.Dynamic;
            var serializedFont=new SerializedObject(font);
            serializedFont.FindProperty("m_SourceFontFile").objectReferenceValue=AssetDatabase.LoadAssetAtPath<Font>("Assets/Delivery/Fonts/LevelOne.otf");
            serializedFont.ApplyModifiedPropertiesWithoutUndo();
            font.ClearFontAssetData();
            font.TryAddCharacters(File.ReadAllText("Assets/Delivery/Fonts/LevelOne-chars.txt"),out string missing);
            if(!string.IsNullOrWhiteSpace(missing))throw new Exception("第一關字型缺字："+missing);
            font.atlasPopulationMode=AtlasPopulationMode.Static;
            foreach(var tex in font.atlasTextures)if(tex&&!AssetDatabase.Contains(tex))AssetDatabase.AddObjectToAsset(tex,font);
        }
        font.fallbackFontAssetTable=new System.Collections.Generic.List<TMP_FontAsset>{AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/NotoSansTC-Bold-Treasure SDF.asset")};
        if(!font.HasCharacter('\u3000'))throw new Exception("第一關字型缺少全形空白，請重新產生字型子集。");
        EditorUtility.SetDirty(font);
        config.font=font;config.markerSprite=AssetDatabase.LoadAssetAtPath<Sprite>("Assets/UI/Minimap/MinimapCircle.png");
        const string materialPath="Assets/Delivery/Materials/PickupMarker.mat";
        var mat=AssetDatabase.LoadAssetAtPath<Material>(materialPath);
        if(!mat){mat=new Material(Shader.Find("Universal Render Pipeline/Unlit")){name="PickupMarker"};mat.SetColor("_BaseColor",new Color(.1f,.85f,.65f));AssetDatabase.CreateAsset(mat,materialPath);}
        config.markerMaterial=mat;
        const string impactPath="Assets/Delivery/Materials/CrashSparks.mat";
        var impact=AssetDatabase.LoadAssetAtPath<Material>(impactPath);
        if(!impact){impact=new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit")){name="CrashSparks"};impact.SetColor("_BaseColor",new Color(1,.55f,.1f));AssetDatabase.CreateAsset(impact,impactPath);}
        config.impactMaterial=impact;
        const string keeperPath="Assets/Delivery/Prefabs/Shopkeeper.prefab";
        Directory.CreateDirectory("Assets/Delivery/Prefabs");
        if(!AssetDatabase.LoadAssetAtPath<GameObject>(keeperPath)){
            var keeper=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Pedestrian.prefab"));
            try{
                keeper.name="Pickup_Shopkeeper";
                foreach(var c in keeper.GetComponentsInChildren<Collider>())UnityEngine.Object.DestroyImmediate(c);
                foreach(var rb in keeper.GetComponentsInChildren<Rigidbody>())UnityEngine.Object.DestroyImmediate(rb);
                UnityEngine.Object.DestroyImmediate(keeper.GetComponent<Pedestrian>());
                PrefabUtility.SaveAsPrefabAsset(keeper,keeperPath);
            }finally{UnityEngine.Object.DestroyImmediate(keeper);}
        }
        config.shopkeeperPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(keeperPath);EditorUtility.SetDirty(config);
        var go=new GameObject("LevelOneSystem");
        try{go.AddComponent<DeliveryLevel>().config=config;PrefabUtility.SaveAsPrefabAsset(go,"Assets/Resources/LevelOneSystem.prefab");}
        finally{UnityEngine.Object.DestroyImmediate(go);}
        AssetDatabase.SaveAssets();
        VerifyRules();
        File.WriteAllText(Work+"/BuildResult.txt","PASS\nFirst-level prefab/config/font built. Map scene not saved or rebuilt.\nShops: "+string.Join(", ",config.shops.Select(s=>s.displayName))+"\nRule checks passed: damage, invulnerability, loss, timeout, win, car guard, shield.\n");
        Debug.Log("DELIVERY_LEVEL_ONE_BUILD_PASS");
    }
    [MenuItem("Tools/第一關/檢查核心規則")]
    public static void VerifyRules()
    {
        void Require(bool ok,string name){if(!ok)throw new Exception("第一關規則檢查失敗："+name);}
        var r=new DeliveryRun();r.Start(10,60);Require(r.Hit(DeliveryImpact.Car,1,false,false)&&r.Meals==7,"car damage");
        Require(!r.Hit(DeliveryImpact.Car,1.1f,false,false)&&r.Meals==7,"invulnerability");
        r.Hit(DeliveryImpact.Scooter,3,false,false);Require(r.Meals==5,"scooter damage");
        r.Hit(DeliveryImpact.PedestrianOrBicycle,5,false,false);Require(r.Meals==4,"pedestrian damage");
        r.Start(3,60);Require(!r.Hit(DeliveryImpact.Car,1,false,true)&&r.Meals==3&&r.CarGuardUsed,"fatal car guard");
        r.Hit(DeliveryImpact.Car,5,false,true);Require(r.State==DeliveryRunState.Lost&&r.Meals==0&&!r.Win(),"guard once and cannot win after loss");
        r.Start(10,60);r.Tick(60);Require(r.State==DeliveryRunState.Lost&&!r.Win(),"timeout");
        r.Start(10,60);Require(r.Win()&&!r.Win(),"win only once");
        r.Start(10,60,1);Require(!r.Hit(DeliveryImpact.Car,1,false,false)&&r.Shields==0&&r.Meals==10,"shield");
        r.Start(10,60);Require(!r.Hit(DeliveryImpact.Car,1,true,false)&&r.Meals==10,"dodge");
    }
}
