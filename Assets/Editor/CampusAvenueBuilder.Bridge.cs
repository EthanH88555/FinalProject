using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public static partial class CampusAvenueBuilder
{
    // The road narrows over the lake, then fans out to two lanes beside the stop.
    // Distances use the same approach stations as TrafficBuilder's campus routes.
    const float DeckLane = HalfRoad;
    const float LandingLane = 7f, IslandTip = 256f, IslandEnd = XCwS0 - 1.6f;
    const float BusA0 = 265f, BusA1 = 307f, BusSplit = -3.5f;
    const float BusPlatformNear = -7.16f, BusPlatformFar = -9.12f, BusPlatformHeight = .15f;
    const float ApproachStart = 79f, LandingStart = 232f;

    // The cycle track bends out first. The west stop has a compact hatched nose, the east retains its long chevrons.
    // TrafficBuilder samples the same bend for the bicycles and their overtaking limit.
    const float SplitStart = 235f, SplitEnd = 249f;
    internal const float TrackEdge = -BusPlatformFar + .12f;
    internal static float BridgeSplitProgress(float a, bool east) => east ? Mathf.InverseLerp(LandingStart, IslandTip, a) :
        Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(SplitStart,SplitEnd,a));

    static float CycleEdge(float a) => Mathf.Lerp(DeckLane,TrackEdge,BridgeSplitProgress(a,false));

    static void EastApproach(MB mb)
    {
        void Line(float a,float b,float c,float d) => SlantedLine(mb,new(a,b),new(c,d),.15f);
        Line(LandingStart,DeckLane,IslandTip,LandingLane);
        Line(LandingStart,DeckLane,IslandTip,TrackEdge);
        for (float a=237;a<IslandTip-.5f;a+=1.3f)
        {
            float fraction=(a-LandingStart)/(IslandTip-LandingStart);
            float inside=Mathf.Lerp(DeckLane,LandingLane,fraction);
            float w=(TrackEdge-LandingLane)*fraction;
            Line(a,inside+.07f,a+.67f,inside+w/2);
            Line(a,inside+w-.08f,a+.67f,inside+w/2);
        }
    }

    static void WestApproach(MB mb)
    {
        const int side = -1;
        // One continuous line with shared cross sections, including the two tangent ends.
        for (float a=SplitStart; a<SplitEnd; a+=1f)
        {
            float b0=side*CycleEdge(a), b1=side*CycleEdge(a+1f);
            mb.Flat(white,new(){new(a,b0-.075f),new(a+1,b1-.075f),new(a+1,b1+.075f),new(a,b0+.075f)});
        }

        const float end = IslandTip-.22f;
        const float slope = (TrackEdge-LandingLane)/(end-SplitEnd);
        Strip(mb,white,SplitEnd,end,side*(TrackEdge-.075f),side*(TrackEdge+.075f));
        SlantedLine(mb,new(SplitEnd,side*TrackEdge),new(end,side*LandingLane),.15f);
        Strip(mb,white,end-.075f,end+.075f,side*LandingLane,side*TrackEdge);
        // Intersect the 45-degree stripes with the sloping inside of the triangle.
        for (float a=SplitEnd+1f; a<end-.1f; a+=.62f)
        {
            float span=(a-SplitEnd)*slope/(1f+slope);
            SlantedLine(mb,new(a,side*TrackEdge),new(a-span,side*(TrackEdge-span)),.22f);
        }
    }

    static void BridgeLines(MB mb)
    {
        foreach (int s in new[]{-1,1})
        {
            // From the southbound stop line north of the crosswalk; the red kerb line runs on to the crosswalk.
            const float lines=BridgeCw1+2.4f, kerb=BridgeCw1+.3f;
            Strip(mb,white,lines,s>0?LandingStart:SplitStart,s*(DeckLane-.075f),s*(DeckLane+.075f));
            Strip(mb,white,lines,LandingStart,s*(BikeOuter-.37f),s*(BikeOuter-.22f));
            Strip(mb,red,kerb,s>0?LandingStart:IslandEnd,s*(BikeOuter-.14f),s*(BikeOuter-.02f));
            if (s>0) EastApproach(mb); else WestApproach(mb);
            foreach (float b in new[]{7.06f,9.22f}) Strip(mb,yellow,IslandTip+.77f,IslandEnd-.77f,s*(b-.06f),s*(b+.06f));
        }
        // The bay tapers into the single southbound lane. No dashed divider across the bridge deck.
        var split = new Vector2(SplitStart,-DeckLane);
        var taper = new Vector2(BusA0,BusSplit)-split;
        var direction = taper.normalized;
        // Leave half a gap at the fork so the first dash stays clear of the solid line.
        for (float d=(DashStep-DashLen)/2; d+DashLen<=taper.magnitude; d+=DashStep)
            SlantedLine(mb,split+direction*d,split+direction*(d+DashLen),.15f);
        for (float a=204f; a+DashLen<=IslandEnd; a+=DashStep)
            Strip(mb,white,a,a+DashLen,3.425f,3.575f);
        for (float a=BusA1+DashStep-DashLen; a+DashLen<=IslandEnd; a+=DashStep)
            Strip(mb,white,a,a+DashLen,BusSplit-.075f,BusSplit+.075f);

        // Two bus spaces share the longitudinal double white line.
        foreach (float offset in new[]{-.11f,.11f})
            Strip(mb,white,BusA0,BusA1,BusSplit+offset-.07f,BusSplit+offset+.07f);
        foreach (float a in new[]{BusA0,(BusA0+BusA1)/2,BusA1})
            Strip(mb,white,a-.085f,a+.085f,-LandingLane,BusSplit+.18f);
        Strip(mb,white,BusA0,BusA1,-7,-6.87f);
        // Three groups of fine transverse bars as on the aerials. Leave the letters legible.
        foreach (float a in new[]{257f,274f,293f})
            for (int i=0;i<5;i++) Strip(mb,white,a+i*.51f,a+i*.51f+.14f,BusSplit+.21f,6.92f);
        ArrowShape(mb,new(319,1.82f),Vector2.right,false,true,false);
        ArrowShape(mb,new(319,5.23f),Vector2.right,false,false,true);
    }

    static void BusIsland(Transform root)
    {
        var kerb=LoadMaterial("Assets/Materials/Curb.mat");
        var tile=LoadMaterial("Assets/CCU_Gate_Additions/EntranceRefit/Materials/Gray_Stone_Slabs.mat");
        var grass=LoadMaterial("Assets/CCU_Gate_Additions/EntranceRefit/Materials/Garden_Lawn.mat");
        var island=new MB();
        var edging=new MB();
        var plants=new Solid(4);
        var rng=new System.Random(2314);
        var row=Child(root,"橋頭分隔島行道樹");
        var model=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree_CampusShade.prefab");
        const float inner=-BusPlatformNear, outer=-BusPlatformFar, r=(outer-inner)*.5f, center=inner+r;
        foreach (int s in new[]{-1,1})
        {
            var outline=new List<Vector2>();
            foreach (int end in new[]{-1,1})
            {
                float a=end<0?IslandTip+r:IslandEnd-r;
                Vector2 Arc(float angle,float radius) => new(a+end*radius*Mathf.Sin(angle),s*(center+end*radius*Mathf.Cos(angle)));
                for (int i=0;i<=14;i++)
                {
                    float angle=i*Mathf.PI/14;
                    outline.Add(Arc(angle,r));
                    if (i==0) continue;
                    float prev=(i-1)*Mathf.PI/14;
                    edging.Flat(yellow,new(){Arc(prev,r+.04f),Arc(angle,r+.04f),Arc(angle,r+.16f),Arc(prev,r+.16f)});
                }
            }
            island.Flat(s<0?tile:grass,outline,BusPlatformHeight);
            island.Wall(kerb,outline,BusPlatformHeight);
            foreach (float b in new[]{inner,outer-.12f})
                edging.Flat(kerb,OBox(new((IslandTip+IslandEnd)/2,s*(b+.06f)),Vector2.right,(IslandEnd-IslandTip)/2-r,.06f),.153f);

            foreach (var (a,b) in s<0?new[]{(257f,266f),(306f,IslandEnd-r)}:new[]{(257f,IslandEnd-r)})
            {
                if (s<0) edging.Flat(grass,OBox(new((a+b)/2,s*center),Vector2.right,(b-a)/2,.82f),.154f);
                var p=Point((a+b)/2,s*center,.15f);
                PlantBed(plants,new(p.x,p.z),new(Sin,Cos),(b-a)/2,.67f,p.y,
                    new BedStyle{height=.59f,lumps=.33f,cardSize=.46f,cards=14,flowers=0},rng);
            }
            int count=s<0?3:8;
            for (int i=0;i<count;i++)
            {
                float a=s<0 ? new[]{260f,309f,320f}[i] : Mathf.Lerp(260,320,i/(float)(count-1));
                string name=(s<0?"西":"東")+"_樹_"+i;
                var tree=row.Find(name);
                if (!tree) tree=((GameObject)PrefabUtility.InstantiatePrefab(model,row)).transform;
                tree.name=name;
                tree.SetPositionAndRotation(Point(a,s*center,.135f),Quaternion.Euler(0,R(rng,0,360),0));
                tree.localScale=Vector3.one*R(rng,.88f,1.09f);
            }
        }
        SetMesh(root,"公車站導流島","CampusBusIsland",island,collider:true);
        SetMesh(root,"橋面與月台收邊","CampusBridgeKerbs",edging);
        SetMesh(root,"橋頭島綠籬","CampusBridgePlants",plants.ToMesh("CampusBridgePlants"),BedMaterials(),false);
    }

    static void BridgeBikeMarkings(Transform root)
    {
        const string label = "自行車專用道";
        var symbols = new MB();
        foreach (int sign in new[]{-1,1})
        {
            foreach (float a in new[]{118f,181f})
            {
                float b = sign * BikeLaneC;
                var group = Child(root, $"{label}_{(sign > 0 ? "東" : "西")}_{a}");
                for (int i = 0; i < label.Length; i++)
                    RoadLetter(group, label[i], a + sign * (2.5f-i) * 2.95f, b, sign, new Vector2(2.2f, 1.55f));
                BikeSymbol(symbols, new Vector2(a + sign*10.25f,b), new Vector2(sign,0), arrow:false);
            }
        }
        // Side-view stencil across the lane, upright for riders heading south past the stop.
        const float symbolA = 240f;
        BikeSymbol(symbols,new(symbolA,-(CycleEdge(symbolA)+BikeOuter)*.5f),Vector2.down,arrow:false);
        // Reuse the old mesh and child so existing instances never draw both generations of paint.
        var previous = root.Find("東側自行車道方向箭頭");
        if (previous) previous.name = "橋面自行車符號";
        SetMesh(root,"橋面自行車符號","CampusBikeDirectionArrows",symbols);
    }

    // These loose objects predate the markings prefab. Do not disable arrows at the gate.
    public static int SwitchOffBridgePaint(UnityEngine.SceneManagement.Scene scene)
    {
        if (scene.path != ScenePath || Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode)
            throw new System.InvalidOperationException("請在主場景編輯模式更新橋面。");
        int count = 0;
        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != "CCU_Gate_Additions" && root.name != "CCU_CampusBridge_Additions") continue;
            foreach (var item in root.GetComponentsInChildren<MeshRenderer>())
            {
                if (item.name is not ("Cycle_Direction_Arrow" or "Cycle_Direction_Stem" or "White_Edge_North"
                    or "White_Edge_South" or "Double_Yellow_North" or "Double_Yellow_South")) continue;
                var p = item.bounds.center;
                var (a,b) = Local(new Vector2(p.x,p.z));
                if (a < ApproachStart || a > IslandTip || Mathf.Abs(b) > BikeOuter) continue;
                Undo.RecordObject(item.gameObject, "停用橋面舊標線");
                item.gameObject.SetActive(false);
                count++;
            }
        }
        return count;
    }
}
