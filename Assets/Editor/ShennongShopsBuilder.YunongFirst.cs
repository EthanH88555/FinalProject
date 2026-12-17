using System.Linq;
using UnityEditor;
using UnityEngine;

// West from the Shennong pavement to the lane at x -106.3. Shop-local +x points west.
public static partial class ShennongShopsBuilder
{
    static void BuildYunongFirstStreet(Transform street)
    {
        YunongPaving(street);
        YunongParking(street);
        var row = Group("南側店面", street);
        var gold = C(0xFFDA75);
        var ink = C(0x312D33);
        const float front = 55.65f;
        Bld Shop(string name, float east, float west, float depth, float eave, Material roof, params Seg[] bays)
        {
            var building = NewBuildingX(row, name, -1, west, east, depth, -front);
            if (Mathf.Abs(bays.Sum(s => s.W) - building.L) > .01f)
                throw new System.InvalidOperationException(name + " 開間總寬不符");
            building.Mb.Box(concrete,0,0,0,building.L,Walk,depth);
            return RowBody(building, depth, eave, Roof.Gable, roof, wallCream, bays);
        }

        Shop("橙堡", -32, -42, 14, 3.65f, roofGreen,
            new Seg { W=5, Front=Front.Shutter, ShutterMat=beigeTile },
            new Seg { W=5, Front=Front.Shutter, ShutterMat=beigeTile, Extra=(b,a,z) =>
            {
                var m=b.Mb;
                FlatAwning(m,0,10,3.27f,1.5f,.26f,wallWhite,valance:.14f);
                m.Box(brick,4.83f,Walk,-.08f,5.17f,3.2f,.1f);
                m.Box(wallWhite,2.2f,2.95f,-1.58f,7.8f,4.32f,-1.4f);
                m.TriFacing(wallWhite,new(2.2f,4.31f,-1.58f),new(5,5.05f,-1.58f),new(7.8f,4.31f,-1.58f),Vector3.back);
                Text(b,"橙 堡",new(5.5f,3.98f,-1.63f),new(3.45f,.91f),C(0x225039));
                Text(b,"Orange",new(5.7f,3.31f,-1.63f),new(2.5f,.43f),ink);
                for(int i=0;i<25;i++)
                {
                    float angle = (49+i*10.5f)*Mathf.Deg2Rad;
                    m.Push(Matrix4x4.TRS(new(3.62f+.96f*Mathf.Cos(angle),3.99f+.84f*Mathf.Sin(angle),-1.66f),
                        Quaternion.Euler(0,0,angle*Mathf.Rad2Deg),Vector3.one));
                    m.Box(signOrange,-.058f,-.107f,-.06f,.058f,.107f,.06f);
                    m.Pop();
                }
                m.Box(leaf,3.68f,4.76f,-1.69f,4.19f,4.96f,-1.6f);
                Deck(b,5.3f,9.85f);
                for(int i=0;i<6;i++) Plant(m,6.4f+.61f*i,-2.12f,.65f+.19f*(i%3),roofRust);
            }});
        Shop("伊卓島",-42,-47.5f,13,3.8f,roofBlue,
            new Seg { W=5.5f, Front=Front.Glass, Wall=wallWhite, Extra=(b,a,z)=>{
                var m=b.Mb;
                FlatAwning(m,.03f,z,4,1.38f,.55f,roofBlue);
                Board(b,roofBlue,"伊 卓 島",Color.white,.05f,2.79f,z-.05f,3.51f,-1.43f,pad:.04f);
                ShutterDoor(m,.22f,z-.22f,1.69f,2.8f,-.1f);
                m.Box(signBlue,.45f,Walk,-.54f,z-.45f,.22f,0);
                Plant(m,.46f,-.86f,1.45f); Plant(m,1.2f,-.85f,.8f);
                MenuStand(b,1.99f,-1.4f,"咖啡",signTeal);
            }});
        Shop("橘色咖啡店",-47.5f,-53.5f,13,3.7f,roofGrey,
            new Seg { W=6, Front=Front.Glass, Wall=signOrange, Extra=(b,a,z)=>{
                var m=b.Mb;
                m.Box(signOrange,.24f,2.32f,-.12f,z-.24f,2.77f,.12f);
                for(float x=.32f;x<z-.2f;x+=1.34f)m.Box(signOrange,x,Walk,-.09f,x+.08f,2.35f,.08f);
                Deck(b,.12f,z-.2f);
                m.Box(steel,.05f,2.75f,-1.99f,z-.05f,2.85f,0);
                Board(b,signOrange,"i 嘎嗶   Café",Color.white,.1f,2.85f,z-.1f,4.06f,-.12f,
                    Matrix4x4.Translate(new(0,0,-1.87f)),pad:.18f);
                Plant(m,.5f,-2.15f,1.34f); Plant(m,5.52f,-2.24f,.84f);
            }});
        Shop("簡單瘦",-54.4f,-65.4f,15.4f,3.56f,wallWhite,
            new Seg { W=6.1f, Front=Front.Glass, Awning=Awn.Flat,AwnA=trim, AwnDepth=1.55f, Extra=(b,a,z)=>{
                Board(b,signWhite,"簡單瘦  健身餐",ink,.4f,3.39f,8.13f,4.88f,-.24f,pad:.32f);
                foreach(float x in new[]{.6f,7.6f}) {
                    b.Mb.Box(awnGreen,x,3.74f,-.28f,x+.24f,4.49f,-.24f);
                    b.Mb.Box(signOrange,x-.09f,3.88f,-.3f,x+.34f,4.2f,-.27f);
                }
                for(int j=0;j<8;j++) b.Mb.Box(wood,.33f+j*.69f,Walk,-.16f,.92f+j*.69f,.61f,-.05f);
                Plant(b.Mb,.73f,-.6f);
            }},
            new Seg { W=4.9f, Front=Front.Shutter, Awning=Awn.Striped,AwnA=darkTile,AwnB=awnWhite,AwnDepth=2.15f });
        Shop("順傑電動車",-65.4f,-74.4f,14.8f,3.72f,roofGrey,
            new Seg { W=9, Front=Front.HalfShutter, Extra=(b,a,z)=>{
                Canopy(b,z,2.45f);
                Board(b,signRed,"KENDA",Color.white,.1f,3.54f,2.82f,4.38f,-.21f);
                Board(b,signWhite,"建大輪胎",ink,2.82f,3.54f,5.38f,4.38f,-.21f);
                var frame=Matrix4x4.Translate(new(0,0,-2.4f));
                Board(b,awnBlack,"順傑 電動車",gold,2.31f,3.63f,8.83f,4.94f,-.15f,frame);
                Board(b,awnBlack,"維修   買賣   電池   改裝",Color.white,2.31f,3.01f,8.83f,3.63f,-.15f,frame);
                Blade(b,z-.24f,"順傑\n電動車",gold);
                for(int j=0;j<3;j++)b.Mb.Box(counterTan,7.5f,Walk+.3f*j,-1.4f,8.3f,Walk+.3f*(j+1),-.86f);
            }});
        Shop("和義",-74.4f,-80.4f,12,3.52f,roofGreen,
            new Seg { W=6, Front=Front.Shutter, Extra=(b,a,z)=>{
                Canopy(b,z,2.15f);
                Board(b,signNavy,"和 義   日式料理",Color.white,.15f,3.17f,z-.15f,4.45f,-.25f,Matrix4x4.Translate(new(0,0,-2.06f)));
                Deck(b,.2f,5.8f);
                Plant(b.Mb,5.36f,-2.09f,1.2f);
            }});
        Shop("YES CHICKEN",-80.4f,-86.4f,14,3.82f,roofGrey,
            new Seg { W=6, Front=Front.Open, Wall=signYellow, Extra=(b,a,z)=>{
                Canopy(b,z,1.83f);
                // Air conditioner grille and the small colour menu panels inside the takeaway window.
                b.Mb.Box(trim,.15f,Walk,-1.18f,1.25f,1.1f,-.69f);
                for(int i=0;i<10;i++) b.Mb.Box(steel,.26f,.26f+i*.075f,-1.20f,1.14f,.3f+i*.075f,-1.18f);
                for(int i=0;i<4;i++) {
                    float x=1.67f+.96f*i;
                    b.Mb.Box(i%2==0?signYellow:signRed,x,2.14f,.08f,x+.92f,2.7f,.19f);
                    for(int j=0;j<3;j++) b.Mb.Box(awnWhite,x+.09f,2.23f+j*.12f,.065f,x+.72f,2.265f+j*.12f,.08f);
                }
                Board(b,awnBlack,"YES CHICKEN",gold,.1f,3.73f,5.9f,4.9f,-.2f,Matrix4x4.Translate(new(0,0,-1.8f)));
                Board(b,awnBlack,"厚切雞排   定食套餐   紅茶冰",gold,.1f,3.13f,5.9f,3.73f,-.2f,Matrix4x4.Translate(new(0,0,-1.8f)));
                Blade(b,.33f,"YES\nCHICKEN\n厚切雞排\n紅茶冰",gold);
                Board(b,signYellow,"厚切雞排",ink,.33f,.23f,1.63f,2.68f,-.16f,vertical:true);
                MenuStand(b,4.69f,-1.47f,"套餐",signRed);
                Plant(b.Mb,5.55f,-1.93f,1.2f);
            }});
        Shop("曉品屋",-86.4f,-93.7f,14.8f,3.34f,wallWhite,
            new Seg { W=7.3f, Front=Front.HalfShutter, Extra=(b,a,z)=>{
                Canopy(b,z,2);
                Board(b,panelPink,"曉 品 屋",ink,.65f,3.76f,5.57f,4.96f,-.17f,Matrix4x4.Translate(new(0,0,-1.94f)));
                Board(b,panelPink,"歐式餐飲早點",ink,.65f,3.18f,5.57f,3.76f,-.17f,Matrix4x4.Translate(new(0,0,-1.94f)));
                Board(b,signYellow,"曉品屋",C(0xA62225),6.24f,.27f,7,2.56f,-.1f,
                    Matrix4x4.Translate(new(0,0,-1.98f)),vertical:true);
                MenuStand(b,2.5f,-1.42f,"早餐",roofRust);
                for(int i=0;i<5;i++) Plant(b.Mb,.4f+i*.87f,-2.17f,.6f+.21f*(i%3),brick);
            }});
        Shop("西端角店",-93.7f,-102.3f,14,3.58f,roofGreen,
            new Seg { W=8.6f,Front=Front.Glass,Wall=wood,Awning=Awn.Flat,AwnA=awnBlack,Sign="Guns & Roses Bar",SignMat=wood,Plants=3 });
        var tea=NewBuildingX(row,"田邊茶舖",1,-161,-146,5.5f,115.6f);
        tea.Mb.Box(concrete,0,0,0,tea.L,Walk,tea.D);
        RowBody(tea,5.5f,3.2f,Roof.Lean,roofGreen,wallCream,new[]{
            new Seg {W=6.3f,Front=Front.Open,Sign="Thank You Tea",SignMat=awnGreen},
            new Seg {W=8.7f,Front=Front.Shutter}});
    }

    static void Deck(Bld b, float a, float z)
    {
        var m=b.Mb;
        m.Box(wood,a,Walk,-1.8f,z,.29f,0);
        for(float x=a;x<z-.13f;x+=.21f)
            if(x<a+.82f||x>z-1.77f)m.Box(wood,x,.29f,-1.82f,x+.13f,1.03f,-1.73f);
        m.Box(wood,z-.11f,.29f,-1.79f,z,1.04f,0);
    }

    static void Canopy(Bld b,float width,float depth)
    {
        var m=b.Mb;
        m.Corrugated(trim,new(0,3.13f,-depth),Vector3.right,width,new(0,.24f,depth),depth,Vector3.up,.17f,.025f,true);
        foreach(float x in new[]{.12f,width-.2f})m.Box(steel,x,Walk,-depth,x+.075f,3.18f,-depth+.075f);
        m.Box(roofGrey,0,2.99f,-depth,width,3.13f,-depth+.09f);
        m.Box(awnWhite,.65f,2.94f,-depth+.27f,width-.65f,3,-depth+.34f);
    }

    static void Blade(Bld b,float x,string label,Color col)
    {
        const float depth=1.68f;
        foreach(int side in new[]{-1,1})
        {
            var frame=Matrix4x4.TRS(new(x,0,-1.85f),Quaternion.Euler(0,90*side,0),Vector3.one);
            Board(b,awnBlack,label,col,-depth/2,2.82f,depth/2,5.56f,-.095f,frame);
        }
        foreach(float y in new[]{3.15f,4.52f})b.Mb.Box(steel,x-.04f,y,-1.1f,x+.04f,y+.075f,.24f);
    }

    static void MenuStand(Bld b,float x,float z,string label,Material band)
    {
        var m=b.Mb;
        m.Box(wood,x-.37f,Walk,z,x+.37f,1.43f,z+.08f);
        m.Box(wallWhite,x-.33f,.34f,z-.02f,x+.33f,1.4f,z);
        Board(b,band,label,Color.white,x-.34f,1.11f,x+.34f,1.4f,-.04f,Matrix4x4.Translate(new(0,0,z)),pad:.03f);
        for(int j=0;j<4;j++)
        {
            float y=.42f+j*.17f;
            m.Box(j%2==0?signOrange:awnGreen,x-.26f,y,z-.03f,x-.11f,y+.12f,z-.02f);
            m.Box(darkTile,x-.065f,y+.03f,z-.03f,x+.23f,y+.06f,z-.02f);
        }
    }

    // Join the road to the brick walk without a vertical face across the lane.
    static void BrickApproach(Transform street)
    {
        var m = new MB { WorldUV = true };
        m.Box(plazaPaving,-42,0,55.65f,-34.5f,Walk,58.6f);
        const float south=58.6f, north=64.6f;
        Vector3 prevS=new(-46,.02f,south), prevN=new(-46,.02f,north);
        for(int i=1;i<=9;i++)
        {
            float x=i==9 ? -34.5f : -46+i*.5f;
            float y=Mathf.SmoothStep(.02f,Walk,i/8f);
            Vector3 nextS=new(x,y,south), nextN=new(x,y,north);
            m.QuadFacing(plazaPaving,prevS,prevN,nextN,nextS,Vector3.up);
            m.QuadFacing(plazaPaving,prevN,new(prevN.x,0,north),new(x,0,north),nextN,Vector3.forward);
            prevS=nextS;
            prevN=nextN;
        }
        Solid(street,"磚道基座",m);
    }

    static void YunongPaving(Transform street)
    {
        // The lane changes from asphalt to a brick pedestrian approach by the soy-milk shop.
        GroundRect(street,"店前騎樓",concrete,-102.5f,-42,55.65f,58.6f,Walk);
        BrickApproach(street);
        GroundRect(street,"磚道銜接",plazaPaving,-34.5f,-32,55.65f,57.3f);
        GroundRect(street,"路尾碎石",lotGravel,-45,-42,64.6f,66.7f,.035f);
        GroundRect(street,"公園西側碎石",lotGravel,-42,-34.5f,64.6f,69.7f);
        GroundRect(street,"機車格柏油",lotAsphalt,-101.8f,-45,64.6f,66.7f,.02f);
        GroundRect(street,"牆邊土帶",parkSoil,-102.5f,-42,66.7f,69.7f,.035f);
        GroundRect(street,"田邊土路",parkSoil,-162.25f,-110,114.5f,123.2f,.04f);
        GroundRect(street,"停車場西側土帶",parkSoil,-104.7f,-102.5f,69.7f,93.3f,.04f);

        var pavers=new MB();
        void Pave(float x0,float x1,float z0,float z1)
        {
            int n=Mathf.RoundToInt((x1-x0)/.32f), rows=Mathf.RoundToInt((z1-z0)/.23f);
            for(int j=0;j<rows;j++)
            for(int i=0;i<n;i++)
            {
                float x=Mathf.Lerp(x0,x1,i/(float)n)+.009f, z=Mathf.Lerp(z0,z1,j/(float)rows)+.008f;
                float u=Mathf.Lerp(x0,x1,(i+1f)/n)-.009f, v=Mathf.Lerp(z0,z1,(j+1f)/rows)-.008f;
                var mat=(i+2*j)%7<2 ? roofRust : (i*7+j)%4==0 ? plazaPaving : concrete;
                const float y=Walk+.004f;
                pavers.QuadFacing(mat,new(x,y,z),new(x,y,v),new(u,y,v),new(u,y,z),Vector3.up);
            }
        }
        Pave(-65.4f,-42,55.65f,58.6f);
        Pave(-42,-34.5f,55.65f,64.6f);
        Pave(-34.5f,-32,55.65f,57.3f);
        Pave(-34.5f,-16.5f,57.3f,61.52f);
        Solid(street,"紅灰交錯鋪磚",pavers,false);

        var fence=new MB();
        fence.Box(concrete,-102.5f,.03f,68.15f,-42,.79f,68.4f);
        fence.Box(stone,-102.5f,.79f,68.11f,-42,.87f,68.44f);
        for(int i=0;i<=30;i++)
        {
            float x=-102.49f+i*2.01f;
            fence.Box(steel,x,.87f,68.2f,x+.105f,1.65f,68.31f);
        }
        foreach(float h in new[]{1.13f,1.51f})fence.Box(steel,-102.5f,h,68.22f,-42,h+.085f,68.31f);
        fence.Box(concrete,-102.75f,0,68.15f,-102.5f,1.03f,93.45f);
        Solid(street,"停車場矮牆與欄杆",fence);
        var shrubs=new MB();
        // Keep a clear strip between the west wall and the field access lane.
        for(float x=-81.7f;x< -56.2f;x+=.59f)
        {
            float z=R(66.98f,67.98f);
            for(int i=0;i<4;i++)
            {
                float dx=R(-.18f,.18f);
                shrubs.TriFacing(i%2==0?leaf:hedge,new(x-.08f,.036f,z),new(x+.08f,.036f,z),
                    new(x+dx,R(.14f,.36f),z+.05f),Vector3.back);
            }
        }
        foreach(var (a,b) in new[]{(-102f,-82f),(-56f,-42.1f)})
        {
            shrubs.Box(hedge,a,.04f,67,b,1.62f,68.12f);
            for(float x=a+.29f;x<b-.26f;x+=.42f)
            {
                shrubs.Push(Matrix4x4.TRS(new(x,R(1.19f,1.56f),67.45f),Quaternion.Euler(R(-18,18),R(0,90),14),Vector3.one));
                shrubs.Box(x%2 < -1 ? hedge : leaf,-.35f,-.32f,-.44f,.35f,.4f,.44f);
                shrubs.Pop();
            }
        }
        Solid(street,"矮牆綠籬",shrubs,false);
        var seats=new MB();
        foreach(float x in new[]{-39.3f,-29.3f,-19.3f})
        {
            foreach(float side in new[]{-1,1})
            {
                float z=64.4f+side*1.05f;
                seats.Box(granite,x-1.14f,.56f,z-.24f,x+1.14f,.72f,z+.24f);
                foreach(float dx in new[]{-.79f,.79f})seats.Box(concrete,x+dx-.14f,Walk,z-.19f,x+dx+.14f,.56f,z+.19f);
                seats.Box(granite,x+side*.92f-.22f,.56f,63.6f,x+side*.92f+.22f,.72f,65.2f);
            }
        }
        Solid(street,"樹下回字石椅",seats);
        Place(treePf,street,new(-39.3f,Walk,64.4f),25,1.01f);
    }

    static void YunongParking(Transform street)
    {
        var paint=new MB();
        // Gravel bays on either side of the middle drive. Keep the existing white stall paint visible.
        foreach(var (a,b) in new[]{(93.55f,97.99f),(103.1f,112.95f)})
            Paint(paint,lotGravel,new(-90.94f,(a+b)*.5f),new(-63.56f,(a+b)*.5f),b-a,Walk+.003f);
        Paint(paint,lotGravel,new(-102.36f,81.5f),new(-97.36f,81.5f),12.5f,.026f);
        // The stalls have a continuous street-side line, with no line through the dirt verge.
        Paint(paint,lineWhite,new(-101.8f,64.66f),new(-45,64.66f),.1f,.033f);
        for(int i=0;i<=50;i++)
        {
            float x=Mathf.Lerp(-101.75f,-45.05f,i/50f);
            Paint(paint,lineWhite,new(x,64.66f),new(x,66.68f),.083f,.033f);
        }
        for(int i=0;i<=5;i++)
        {
            float z=75.25f+2.5f*i;
            Paint(paint,lineWhite,new(-102.36f,z),new(-97.36f,z),.1f,.034f);
        }
        Paint(paint,lineWhite,new(-97.36f,75.25f),new(-97.36f,87.75f),.1f,.034f);
        Solid(street,"裕農一街機車格與西側車位",paint,false);

        var scooters=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Scooter.prefab");
        var bike=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/CCU_Gate_Additions/EntranceRefit/Prefabs/Static_Bicycle.prefab");
        int index=0;
        var colours=new[]{steel,greyTile,signNavy,wallCream,awnBlack,signRed,darkTile,roofBlue};
        void ParkScooter(Vector3 point,float angle)
        {
            var vehicle=(GameObject)PrefabUtility.InstantiatePrefab(scooters,street);
            vehicle.transform.localPosition=point;
            vehicle.transform.localRotation=Quaternion.Euler(0,angle,0);
            var colour=colours[index++%colours.Length];
            foreach(var r in vehicle.GetComponentsInChildren<MeshRenderer>())
            {
                if(r.name!="Body"&&r.name!="Shield"&&r.name!="Floor") continue;
                var mats=r.sharedMaterials;
                mats[0]=colour;
                r.sharedMaterials=mats;
                PrefabUtility.RecordPrefabInstancePropertyModifications(r);
            }
        }
        foreach(int i in new[]{3,4,5,10,17,19,30,31,32,36,42,44,45,46})
            ParkScooter(new(-101.75f+1.134f*(i+.5f),.02f,65.67f),R(171,189));
        foreach(int i in new[]{22,23,39})
            Place(bike,street,new(-101.75f+1.134f*(i+.5f),.02f,65.67f),R(174,186),1);
        foreach(float x in new[]{-70.9f,-71.95f,-73.12f})
            ParkScooter(new(x,Walk,56.99f),R(-12,12));
        foreach(float x in new[]{-39,-37.6f,-35.4f,-29.4f,-27.8f,-22.6f})
            ParkScooter(new(x,Walk,62.35f),R(140,161));

        // Keep the traffic controller, lights and physics body out of the parked car instances.
        void Car(string model, float x,float y,float z,float yaw,Material body)
        {
            var pf=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Traffic/Car_"+model+".prefab");
            var car=Group("停放汽車_"+model,street);
            car.localPosition=new(x,y,z);
            car.localRotation=Quaternion.Euler(0,yaw,0);
            var source=pf.GetComponent<BoxCollider>();
            var box=car.gameObject.AddComponent<BoxCollider>();
            box.center=source.center;box.size=source.size;
            foreach(var f in pf.GetComponentsInChildren<MeshFilter>())
            {
                if(f.name.EndsWith("_Far")||f.name.StartsWith("Blink")||f.name=="BrakeLights")continue;
                var part=Group(f.name,car);
                part.localPosition=f.transform.localPosition;
                part.localRotation=f.transform.localRotation;
                part.localScale=f.transform.localScale;
                part.gameObject.AddComponent<MeshFilter>().sharedMesh=f.sharedMesh;
                var mats=f.GetComponent<MeshRenderer>().sharedMaterials;
                if(f.name=="Body")mats[0]=body;
                part.gameObject.AddComponent<MeshRenderer>().sharedMaterials=mats;
            }
        }
        Car("Sedan",-99.9f,.02f,79,90,darkTile);
        Car("SUV",-99.9f,.02f,84,90,wallWhite);
        Car("Sedan",-87.25f,Walk,95.93f,0,wallWhite);
        Car("Sedan",-82.25f,Walk,95.93f,180,greyTile);
        Car("SUV",-87.25f,Walk,110.5f,180,wallWhite);
        Car("Sedan",-79.75f,Walk,110.5f,180,signRed);
    }
}
