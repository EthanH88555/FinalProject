using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>Walk-in a咖 interior built inside its existing storefront, using the supplied photo as a reference.</summary>
public sealed partial class DeliveryStory
{
    const float CafeFloor = .15f;
    const float DoorX = 16.12f, DoorHalf = .78f;
    Transform cafeFrame, cafeInterior;
    MeshFilter cafeFilter;
    Mesh cafeOriginal, cafeCut;
    readonly List<Material> cafeMaterials = new();
    Pedestrian cafeClerk;
    float clerkGreeting;

    Vector3 CafeEntrance => cafeFrame ? cafeFrame.TransformPoint(new Vector3(DoorX,CafeFloor,0)) : new Vector3(35.88f,CafeFloor,-7.6f);
    Vector3 CafeCounter => cafeFrame ? cafeFrame.TransformPoint(new Vector3(16.10f,CafeFloor,6.23f)) : CafeEntrance + Vector3.back*6.23f;

    void OpenCafe()
    {
        if (cafeInterior) return;
        var store = GameObject.Find("a咖美食_阿梅簡餐");
        cafeFrame = store ? store.transform : null;
        if (!cafeFrame)
        {
            cafeFrame = new GameObject("a咖室內定位").transform;
            cafeFrame.SetPositionAndRotation(new Vector3(52,0,-7.6f),Quaternion.Euler(0,180,0));
        }
        cafeInterior = new GameObject("a咖室內與玻璃門面").transform;
        cafeInterior.SetParent(cafeFrame,false);
        CutOpaqueFront();

        Material cream = CafeMaterial("暖奶油牆",new(.80f,.61f,.40f));
        Material floor = CafeMaterial("米灰磁磚",new(.58f,.49f,.37f));
        Material grout = CafeMaterial("磁磚縫",new(.42f,.36f,.29f));
        Material white = CafeMaterial("白色鋁框",new(.83f,.87f,.85f));
        Material wood = CafeMaterial("深木餐桌",new(.29f,.135f,.056f));
        Material black = CafeMaterial("深灰椅面",new(.055f,.06f,.052f));
        Material steel = CafeMaterial("櫃台不鏽鋼",new(.50f,.48f,.40f));
        Material menu = CafeMaterial("店內黑板",new(.09f,.105f,.085f));
        Material yellow = CafeMaterial("黃色招牌",new(.95f,.72f,.09f),true);
        Material lamp = CafeMaterial("暖色燈管",new(1,.87f,.60f),true);
        Material glass = CafeMaterial("透明玻璃",new(.67f,.80f,.78f,.14f));
        glass.SetFloat("_Surface",1);
        glass.SetFloat("_SrcBlend",(float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        glass.SetFloat("_DstBlend",(float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        glass.SetFloat("_ZWrite",0);
        glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        glass.renderQueue = 3000;

        CafeBox("地磚",new(16.02f,.10f,4.07f),new(7.46f,.10f,8.14f),floor);
        for (int i=1;i<12;i++)
            CafeBox("地磚縱縫",new(12.32f+i*.62f,.152f,4.07f),new(.014f,.003f,8.14f),grout);
        for (int i=1;i<13;i++)
            CafeBox("地磚橫縫",new(16.02f,.152f,i*.62f),new(7.46f,.003f,.014f),grout);
        CafeBox("左牆",new(12.27f,1.57f,4.06f),new(.13f,2.84f,8.12f),cream,true);
        CafeBox("右牆",new(19.79f,1.57f,4.06f),new(.13f,2.84f,8.12f),cream,true);
        CafeBox("廚房後牆",new(16.03f,1.57f,8.16f),new(7.60f,2.84f,.14f),cream,true);
        CafeBox("奶油色天花",new(16.03f,2.99f,4.06f),new(7.58f,.10f,8.12f),cream);
        CafeBox("黑門墊",new(DoorX,.155f,.86f),new(1.34f,.012f,1.15f),black);
        CafeFront(white,glass,lamp,menu);

        for (int row=0;row<3;row++)
        {
            CafeTable(13.93f,1.92f+row*1.65f,wood,black);
            CafeTable(18.12f,1.92f+row*1.65f,wood,black);
        }
        CafeBox("取餐櫃台木面",new(16.08f,.65f,7.15f),new(3.95f,1,.73f),wood,true);
        CafeBox("取餐櫃台金屬檯面",new(16.08f,1.17f,7.15f),new(4.04f,.08f,.80f),steel);
        CafeBox("結帳螢幕",new(15.10f,1.37f,7.16f),new(.33f,.30f,.12f),black);
        CafeBox("取餐袋",new(16.47f,1.32f,6.94f),new(.31f,.28f,.16f),cream);
        CafeBox("取餐區菜單",new(16.05f,2.05f,8.045f),new(4.15f,1.05f,.06f),menu);
        CafeText("a咖牛排　取餐櫃檯\n香煎豬排套餐",new(16.05f,2.08f,8),.23f,new Color(1,.89f,.64f));
        CafeBox("黃色直式燈箱",new(12.35f,1.56f,-.37f),new(.70f,1.83f,.18f),yellow);
        CafeText("a咖美食\n平價牛排",new(12.35f,1.85f,-.47f),.108f,new Color(.13f,.10f,.035f));
        CafeBox("取餐窗口",new(13.80f,2.05f,8.035f),new(1.08f,.6f,.08f),steel);
        CafeBox("牆邊收納架",new(18.77f,.68f,7.78f),new(1.28f,1.04f,.40f),wood,true);
        CafeBox("餐具盒",new(18.70f,1.28f,7.74f),new(.44f,.15f,.20f),steel);
        PlaceCafeClerk();
        for (int i=0;i<2;i++)
        {
            float z = 2.24f+i*3.88f;
            CafeBox("暖白燈管",new(16.04f,2.87f,z),new(2.40f,.075f,.16f),lamp);
            var light = new GameObject("店內暖光").AddComponent<Light>();
            light.transform.SetParent(cafeInterior,false);
            light.transform.localPosition = new Vector3(16.04f,2.66f,z);
            light.type = LightType.Point;
            light.color = new Color(1,.78f,.49f);
            light.intensity = 4.2f;
            light.range = 5.3f;
            light.shadows = LightShadows.None;
        }
    }

    void PlaceCafeClerk()
    {
        var cast = Resources.Load<GateEntranceCast>("GateEntranceCast");
        if (!cast || !cast.right) return;
        // Copy just the non-colliding character from the cast. The shared traffic prefab is also used on the road.
        cafeClerk = Instantiate(cast.right,cafeInterior,false);
        cafeClerk.name = "a咖櫃檯店員";
        cafeClerk.transform.SetLocalPositionAndRotation(new(16.20f,CafeFloor,7.76f),Quaternion.Euler(0,180,0));
        cafeClerk.transform.localScale = Vector3.one;
        var apron = CafeMaterial("店員深紅圍裙",new(.42f,.093f,.068f));
        var badge = CafeMaterial("店員圍裙名牌",new(.92f,.74f,.43f));
        var uniform = cafeClerk.model;
        CafeBox("圍裙前片",new(0,1.151f,.133f),new(.29f,.39f,.036f),apron,parent:uniform);
        CafeBox("圍裙肩帶左",new(-.081f,1.345f,.115f),new(.031f,.15f,.034f),apron,parent:uniform);
        CafeBox("圍裙肩帶右",new(.081f,1.345f,.115f),new(.031f,.15f,.034f),apron,parent:uniform);
        CafeBox("圍裙名牌",new(.069f,1.275f,.157f),new(.093f,.04f,.014f),badge,parent:uniform);
    }

    void UpdateCafeClerk()
    {
        if (!cafeClerk || (cafeClerk.transform.position-transform.position).sqrMagnitude > 36f*36f) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime,.05f);
        cafeClerk.Animate(0,dt);
        clerkGreeting = Mathf.Max(0,clerkGreeting-dt);
        if (!walkCamera) return;
        Vector3 customer = cafeClerk.transform.InverseTransformPoint(walkCamera.transform.position);
        if (customer.z <= 0 || customer.sqrMagnitude > 4f*4f) return;
        float nod = Mathf.Sin(clerkGreeting/.62f*Mathf.PI);
        float yaw = Mathf.Clamp(Mathf.Atan2(customer.x,customer.z)*Mathf.Rad2Deg,-24,24);
        cafeClerk.head.localRotation = Quaternion.Euler(4f+12f*nod,yaw,0);
        cafeClerk.foreR.localRotation = Quaternion.Euler(-10f-26f*nod,0,0);
    }

    void CafeFront(Material white,Material glass,Material lamp,Material menu)
    {
        float[] posts = {12.29f,13.42f,14.52f,DoorX-DoorHalf,DoorX+DoorHalf,17.95f,18.92f,19.77f};
        for (int i=0;i<posts.Length;i++)
        {
            CafeBox("白色窗框",new(posts[i],1.48f,.12f),new(.083f,2.66f,.115f),white,true);
            if (i == 3 || i == posts.Length-1) continue;
            float mid = (posts[i]+posts[i+1])*.5f, width = posts[i+1]-posts[i]-.075f;
            CafeBox("白色下窗板",new(mid,.46f,.13f),new(width,.59f,.09f),white,true);
            CafeBox("窗玻璃",new(mid,1.74f,.128f),new(width,1.94f,.016f),glass,true);
        }
        CafeBox("白色門面上框",new(16.03f,2.73f,.12f),new(7.52f,.095f,.13f),white);
        CafeBox("門面長燈",new(16.03f,2.95f,-.26f),new(5.85f,.105f,.11f),lamp);
        CafeBox("營業中牌",new(17.45f,1.70f,.07f),new(.72f,.31f,.025f),white);
        CafeText("營業中",new(17.45f,1.70f,.05f),.105f,new Color(.59f,.15f,.11f));
        CafeBox("門邊菜單",new(14.95f,1.38f,.06f),new(.48f,.72f,.027f),menu);
        CafeText("a咖牛排\n香煎豬排",new(14.95f,1.38f,.036f),.083f,Color.white);
    }

    void CafeTable(float x,float z,Material wood,Material black)
    {
        CafeBox("木餐桌",new(x,.89f,z),new(1.42f,.085f,.90f),wood,true);
        CafeBox("餐巾紙盒",new(x+.46f,.998f,z-.23f),new(.24f,.13f,.12f),black);
        for (int i=-1;i<=1;i+=2)
        {
            CafeBox("桌腳",new(x+i*.56f,.50f,z),new(.073f,.70f,.72f),black);
            CafeBox("黑椅座",new(x+i*.43f,.58f,z+.66f),new(.41f,.067f,.39f),black,true);
            CafeBox("黑椅背",new(x+i*.43f,.86f,z+.85f),new(.41f,.50f,.065f),black,true);
            CafeBox("椅腳",new(x+i*.43f,.35f,z+.66f),new(.052f,.40f,.30f),black);
        }
    }

    Material CafeMaterial(string name,Color color,bool luminous = false)
    {
        var shader = Shader.Find("Universal Render Pipeline/Lit");
        if (!shader) shader = Shader.Find("Standard");
        var material = new Material(shader) {name = name, color = color};
        material.SetFloat("_Smoothness",.2f);
        if (luminous)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor",color*.9f);
        }
        cafeMaterials.Add(material);
        return material;
    }

    void CafeBox(string name,Vector3 center,Vector3 scale,Material material,bool solid = false,Transform parent = null)
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent ? parent : cafeInterior,false);
        go.transform.localPosition = center;
        go.transform.localScale = scale;
        go.GetComponent<MeshRenderer>().sharedMaterial = material;
        if (!solid) go.GetComponent<BoxCollider>().enabled = false;
    }

    void CafeText(string text,Vector3 local,float worldSize,Color color)
    {
        var words = new GameObject(text.Split('\n')[0]).AddComponent<TextMeshPro>();
        words.transform.SetParent(cafeInterior,false);
        words.transform.localPosition = local;
        words.transform.localScale = Vector3.one*worldSize*.20f;
        words.rectTransform.sizeDelta = new Vector2(19,6);
        words.alignment = TextAlignmentOptions.Center;
        words.font = view.Font;
        words.fontSize = 8;
        words.color = color;
        words.text = text;
    }

    void CutOpaqueFront()
    {
        cafeFilter = cafeFrame.GetComponent<MeshFilter>();
        if (!cafeFilter || !cafeFilter.sharedMesh || !cafeFilter.sharedMesh.isReadable) return;
        cafeOriginal = cafeFilter.sharedMesh;
        cafeCut = Instantiate(cafeOriginal);
        cafeCut.name = "a咖門面網格";
        Vector3[] vertices = cafeOriginal.vertices;
        bool CafePane(Vector3 p) => p.x >= 12.15f && p.x <= 19.86f && p.z >= .10f && p.z <= .27f && p.y <= 2.83f;
        for (int sub=0;sub<cafeOriginal.subMeshCount;sub++)
        {
            int[] tris = cafeOriginal.GetTriangles(sub);
            var kept = new List<int>(tris.Length);
            for (int i=0;i<tris.Length;i+=3)
            {
                if (CafePane(vertices[tris[i]]) && CafePane(vertices[tris[i+1]]) && CafePane(vertices[tris[i+2]])) continue;
                kept.Add(tris[i]); kept.Add(tris[i+1]); kept.Add(tris[i+2]);
            }
            if (kept.Count != tris.Length) cafeCut.SetTriangles(kept,sub,false);
        }
        cafeFilter.sharedMesh = cafeCut;
    }

    bool InCafe(Vector3 p)
    {
        if (!cafeFrame) return false;
        var local = cafeFrame.InverseTransformPoint(p);
        return local.x > 12.34f && local.x < 19.71f && local.z > .14f && local.z < 8.06f;
    }

    bool CafeAllowsStep(Vector3 from,Vector3 to)
    {
        if (!cafeFrame) return true;
        if (!InCafe(from) && !InCafe(to)) return true;
        Vector3 a = cafeFrame.InverseTransformPoint(from), b = cafeFrame.InverseTransformPoint(to);
        if ((a.z > .14f) != (b.z > .14f)) return Mathf.Abs(b.x-DoorX) < DoorHalf-.23f;
        return InCafe(to);
    }

    bool NearCafeDoor(Vector3 point)
    {
        if (!cafeFrame) return false;
        var local = cafeFrame.InverseTransformPoint(point);
        return Mathf.Abs(local.x-DoorX) < DoorHalf-.23f && local.z > -.55f && local.z < .7f;
    }

    Vector3 WalkSurface(Vector3 p)
    {
        if (!InCafe(p)) return Ground(p);
        p.y = CafeEntrance.y;
        return p;
    }

    bool IsCafeShell(Collider c)
    {
        if (c.transform == cafeFrame) return true;
        var bounds = c.bounds;
        return !c.transform.IsChildOf(cafeInterior) && bounds.size.x > 7.5f && bounds.size.z > 5f &&
            bounds.Contains(CafeEntrance+Vector3.back*1f+Vector3.up*.9f);
    }

    void CloseCafe()
    {
        if (cafeFilter && cafeOriginal) cafeFilter.sharedMesh = cafeOriginal;
        if (cafeCut) Destroy(cafeCut);
        if (cafeInterior) { cafeInterior.gameObject.SetActive(false); Destroy(cafeInterior.gameObject); }
        if (cafeFrame && cafeFrame.name == "a咖室內定位") Destroy(cafeFrame.gameObject);
        foreach (var material in cafeMaterials) if (material) Destroy(material);
        cafeMaterials.Clear();
        cafeFrame = cafeInterior = null;
        cafeClerk = null;
        clerkGreeting = 0;
        cafeCut = cafeOriginal = null;
    }
}
