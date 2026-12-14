using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

public static partial class CampusAvenueBuilder
{
    // Measured in engBuilding coordinates. The existing Activity Center plaza faces NE;
    // its diagonal outer edge is x + z = -233.243. Keep its baked geometry and props.
    sealed class ActivityCourt
    {
        const int Plaza = 0, Brick = 1, Slab = 2, Trim = 3;
        const string Entry = "Assets/CCU_Gate_Additions/EntranceRefit/Materials/";
        readonly Transform eng;
        readonly Solid paving = new(4), detail = new(2), plants = new(4);
        readonly System.Random random = new(121420);
        readonly Transform group, trees;
        int treeCount;

        public ActivityCourt(Transform parent, Transform eng)
        {
            this.eng = eng;
            group = Child(parent, "活動中心廣場與步道");
            trees = Child(group, "活動中心植栽");
        }

        Vector3 W(Vector2 p, float y) => eng.TransformPoint(p.x,y,p.y);
        static Vector2 UV(Vector2 p) => new((p.y-p.x)*.70710678f-91.5481f, -(p.x+p.y)*.70710678f-208.9277f);

        // Convex panels share the stone texture coordinates of the original plaza.
        void Panel(int mat, params Vector2[] points)
        {
            int start = paving.v.Count;
            foreach (var p in points) paving.Add(W(p,WalkTop),Vector3.up,UV(p));
            for (int i=2; i<points.Length; i++)
                paving.Tri(mat,start,start+i-1,start+i,Vector3.up);
        }

        // Only along open lawn edges. Never put a vertical face across a walking line.
        void Edge(params Vector2[] points)
        {
            for (int i=1; i<points.Length; i++)
            {
                var a=points[i-1]; var b=points[i];
                var n=Vector3.Cross(W(b,0)-W(a,0),Vector3.up).normalized;
                int V(Vector2 p,float y) => paving.Add(W(p,y),n,new Vector2(Vector2.Distance(a,p),y));
                int u=V(a,-.04f), v=V(b,-.04f), w=V(b,WalkTop), x=V(a,WalkTop);
                paving.Tri(Trim,u,v,w,n);
                paving.Tri(Trim,u,w,x,n);
            }
        }

        void Inlay(int mat, Vector2 a, Vector2 b, Vector2 c, Vector2 d, float y)
        {
            int V(Vector2 p) => detail.Add(W(p,y),Vector3.up,UV(p));
            int i=V(a), j=V(b), k=V(c), l=V(d);
            detail.Tri(mat,i,j,k,Vector3.up);
            detail.Tri(mat,i,k,l,Vector3.up);
        }

        void Band(Vector2 a, Vector2 b, float width)
        {
            var unit=(b-a).normalized;
            var side=new Vector2(-unit.y,unit.x)*(width*.5f);
            Inlay(0,a-side,a+side,b+side,b-side,WalkTop+.009f);
        }

        void Forecourt()
        {
            Vector2 west = new(-206.812f,-26.431f), east = new(-171.243f,-62);
            Vector2 north = new(-183,-20), south = new(-162,-41);
            Panel(Plaza,west,east,new(-162,-52.757f),south,north,new(-206.812f,-20));
            // The old east link reaches x -171.29 at z -62. Close its small triangular seam.
            Panel(Slab,east,new(-162,-52.757f),new(-162,-62));
            Panel(Slab,new(-162,-62),new(-152.2f,-62),new(-152.2f,-50.7f),new(-162,-50.7f));
            Edge(new(-152.2f,-50.7f),new(-162,-50.7f),south);

            // A quarter-round brick apron and granite arc opening towards the two crosswalks.
            Vector2 Arc(float angle, float radius=21)
            {
                float r=angle*Mathf.Deg2Rad;
                return new Vector2(-183,-41)+new Vector2(Mathf.Cos(r),Mathf.Sin(r))*radius;
            }
            for (int a=0; a<90; a+=3)
            {
                var p=Arc(a); var q=Arc(a+3);
                if (a>0) Panel(Brick,south,p,q);
                Inlay(0,Arc(a,20.3f),Arc(a,20.56f),Arc(a+3,20.56f),Arc(a+3,20.3f),WalkTop+.009f);
                if (a<33 || a>=45) Edge(q,p);
            }
            // Thread the corner path between the notice board at (-163,-19)
            // and the retained tree at (-158.5,-22), keeping the crossing mouth clear.
            Vector2 right=new(-157.25f,-19), left=new(-161,-19);
            for (int a=33; a<45; a+=3) Panel(Brick,left,Arc(a),Arc(a+3));
            Panel(Brick,left,Arc(33),right);
            Panel(Brick,left,right,new(-154,-15.6f),new(-154,-12.5f),new(-158,-12.5f));
            Edge(new(-154,-15.6f),right,Arc(33));
            Edge(Arc(45),left,new(-158,-12.5f));
            Band(new(-158.15f,-13.35f),new(-160.75f,-19.15f),.16f);
            Band(new(-160.75f,-19.15f),Arc(44,21.1f),.16f);
            Band(new(-154.55f,-15.45f),new(-157.58f,-18.98f),.16f);
            Band(new(-157.58f,-18.98f),Arc(34,21.1f),.16f);
            Band(new(-182.98f,-20.25f),new(-162.25f,-40.98f),.34f);
            // Stone joints follow the same direction as the original canopy and entry strip.
            foreach (float along in new[]{-11f,-4f,3f,10f,17f,24f})
            {
                Vector2 p=new(-181.355f-along*.707107f,-51.888f+along*.707107f);
                float length=Mathf.Min(-20-p.y,-162-p.x,(-203-p.x-p.y)*.5f);
                Band(p,p+Vector2.one*(length-.26f),.16f);
            }
        }

        void WestEntrance()
        {
            // Widen the mid-block crossing around the retained street tree, then pass the
            // end of the scooter row. The existing side path and rear apron both ended in grass.
            Panel(Brick,new(-207,-12.5f),new(-196,-12.5f),new(-196,-20),new(-207,-20));
            Edge(new(-207,-12.5f),new(-207,-20));
            Edge(new(-196,-20),new(-196,-12.5f));
            var a=new Vector2(-206.812f,-26.431f);
            var b=new Vector2(-228.025f,-39.159f);
            var c=new Vector2(-223.782f,-43.402f);
            Panel(Slab,new(-206.812f,-20),a,c,b,new(-228.025f,-26),new(-222,-20));
            Edge(new(-222,-20),new(-207,-20));
            Edge(new(-228.025f,-39.159f),new(-228.025f,-28));
            Edge(new(-226.017f,-24),new(-222,-20));
            // A narrower red-brick walk along the tree belt links the annex to the plaza.
            Vector2 near=new(-276.815f,-35.624f), far=new(-274.694f,-33.502f);
            Panel(Brick,near,far,new(-276,-28),new(-279,-32));
            Panel(Brick,far,new(-267,-28),new(-276,-28));
            Panel(Brick,new(-276,-28),new(-267,-28),new(-270,-24));
            Panel(Brick,new(-270,-24),new(-267,-28),new(-228.025f,-28),new(-228.025f,-26),new(-228.025f,-24));
            Panel(Brick,new(-228.025f,-26),new(-228.025f,-24),new(-226.017f,-24));
            Edge(near,new(-279,-32),new(-276,-28),new(-270,-24),new(-245,-24));
            Edge(new(-241,-24),new(-226.017f,-24));
            Edge(new(-228.025f,-28),new(-257,-28));
            Edge(new(-261,-28),new(-267,-28),far);
            // Annex front and return to the old diagonal side path.
            Panel(Slab,new(-261,-28),new(-257,-28),new(-257,-37),new(-261,-37));
            Panel(Slab,new(-261,-37),new(-245.8f,-37),new(-249.317f,-39.73f),new(-261,-43.53f));
            Panel(Slab,new(-249.317f,-39.73f),new(-245.8f,-37),new(-236.5f,-47.6345f),new(-244.238f,-55.3725f));
            Edge(new(-261,-28),new(-261,-43.53f));
            Edge(new(-236.5f,-47.6345f),new(-245.8f,-37),new(-257,-37),new(-257,-28));
            Panel(Slab,new(-245,-24),new(-241,-24),new(-241,-12.5f),new(-245,-12.5f));
            Edge(new(-245,-24),new(-245,-12.5f));
            Edge(new(-241,-12.5f),new(-241,-24));
            Band(new(-206.55f,-19.68f),new(-196.2f,-19.68f),.22f);
            Band(new(-214,-20.2f),new(-214,-33.18f),.22f);
        }

        void LakeWalk()
        {
            // Follow the inside of the existing lake hedge. The far western end is
            // pinched between the building and the bank, so turn into the courtyard.
            Vector2[] inner = { new(-249,-117.45f),new(-240.7152f,-116),new(-228,-115),
                new(-220,-114),new(-208,-112.6f),new(-196,-111.65f),new(-187.0127f,-111.5f) };
            Vector2[] outer = { new(-249,-120.35f),new(-240.7152f,-119.6f),new(-228,-118.6f),
                new(-220,-117.6f),new(-208,-116.2f),new(-196,-115.25f),new(-187.0127f,-114.5f) };
            for (int i=1;i<inner.Length;i++)
            {
                Panel(Slab,inner[i-1],outer[i-1],outer[i],inner[i]);
                Edge(outer[i],outer[i-1]);
                if (i==2 || i==4 || i==5) Edge(inner[i-1],inner[i]);
            }
            Edge(outer[0],inner[0]);
            Panel(Slab,inner[0],inner[1],new(-240.7152f,-114.744f));
            Band(outer[0]+Vector2.up*.28f,outer[1]+Vector2.up*.28f,.16f);
            // The court is 7 cm higher. A short ramp meets it along the slant of its facade.
            Vector2 a=inner[2], b=inner[3];
            int RampVertex(Vector2 p,float y) => paving.Add(W(p,y),Vector3.up,UV(p));
            int CourtVertex(float x) => RampVertex(new(x,-114.744f+(x+240.7152f)*.32492f),.24f);
            int u=RampVertex(a,WalkTop), v=RampVertex(b,WalkTop), w=CourtVertex(b.x);
            paving.Tri(Slab,u,v,w,Vector3.up);
            paving.Tri(Slab,u,w,CourtVertex(a.x),Vector3.up);
            Edge(a,new(-228,-110.61f));
            Edge(new(-220,-108.01f),b);
            Panel(Plaza,inner[5],inner[6],new(-187.0127f,-108.4558f),new(-194.0838f,-107.0416f),new(-196,-107));
            Panel(Slab,new(-196,-107),new(-194.0838f,-107.0416f),new(-194.41f,-98.9f),new(-196,-100.1f));
            Edge(new(-196,-111.65f),new(-196,-100.1f));
        }

        void Bed(Vector2 a,Vector2 b,float width,float height,float ground)
        {
            var dir=(b-a).normalized;
            if (ground==WalkTop)
            {
                // Soil and a narrow stone edging sit below the individual tree wells.
                Vector2 side=new(-dir.y,dir.x);
                var h=side*(width*.5f);
                var rim=side*(width*.5f+.085f);
                Inlay(0,a-rim,a+rim,b+rim,b-rim,ground+.006f);
                Inlay(1,a-h,a+h,b+h,b-h,ground+.011f);
            }
            var style = new BedStyle { height=height, lumps=.52f, cardSize=.5f, cards=12f, flowers=0 };
            PlantBed(plants,(a+b)*.5f,dir,Vector2.Distance(a,b)*.5f,width*.5f,ground-.02f,style,random);
        }

        void Pit(Vector2 p, float radius)
        {
            void Square(int mat,float size,float y) => Inlay(mat,p+new Vector2(-size,-size),
                p+new Vector2(-size,size),p+new Vector2(size,size),p+new Vector2(size,-size),y);
            Square(0,radius+.095f,WalkTop+.014f);
            Square(1,radius,WalkTop+.023f);
        }

        void Garden()
        {
            var shade=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Tree_CampusShade.prefab");
            var street=AssetDatabase.LoadAssetAtPath<GameObject>(TreePrefabPath);
            void Tree(float x,float z,float size,bool paved=false)
            {
                var p=new Vector2(x,z);
                string name=$"Tree_活動中心_{++treeCount:D2}";
                var model=treeCount%3==0?street:shade;
                var existing=trees.Find(name);
                var tree=existing?existing.gameObject:(GameObject)PrefabUtility.InstantiatePrefab(model,trees);
                tree.name=name;
                tree.transform.SetPositionAndRotation(W(p,(paved?WalkTop:0)-.018f),Quaternion.Euler(0,R(random,0,360),0));
                tree.transform.localScale=Vector3.one*size;
                if (paved) Pit(p,.84f);
            }

            // Retained trees at the zebra and bus-side walkway.
            Pit(new(-201.5f,-17),1);
            Pit(new(-153.743f,-56.989f),.74f);
            // Tree canopy follows the sides of the plaza, leaving the entrance axis open.
            for (int i=0;i<5;i++) Tree(-206-i*4.5f,-23.3f-i*4.5f,1.12f,true);
            for (int i=0;i<4;i++) Tree(-164,-40-i*6.8f,1.14f,true);
            for (int i=0;i<4;i++) Tree(-183f-i*5.4f,-22.1f,1.06f,true);
            Bed(new(-165,-42),new(-165,-53),1.05f,.72f,WalkTop);
            Bed(new(-165.2f,-19.65f),new(-161.8f,-19.65f),1,.58f,0);
            Bed(new(-185,-22),new(-197,-22),1.25f,.69f,WalkTop);
            Bed(new(-214,-34),new(-222,-42),1.1f,.7f,WalkTop);

            // Second row of shade trees by the annex and wooded backdrop behind it.
            for (int i=0;i<7;i++) Tree(-231-i*6.2f,-31.1f-R(random,0,2),R(random,1.08f,1.32f));
            for (int i=0;i<6;i++) Tree(-247-i*6.5f,-20.3f+R(random,-1,1),1.18f);
            for (int i=0;i<6;i++) Tree(-290+i*2.5f,-49-i*7,1.17f);
            for (int i=0;i<6;i++) Tree(-291+i*6.3f,-92-R(random,0,1.8f),1.19f);
            Tree(-284,-38,1.32f);
            Tree(-287,-29,1.26f);
            Tree(-281,-19,1.24f);
            Tree(-292,-21,1.14f);
            Tree(-233,-20.7f,1.02f);
            Tree(-218,-17.9f,1.03f);
            Bed(new(-237,-22.2f),new(-227,-22.2f),1.45f,.92f,0);
            Bed(new(-250,-30),new(-233,-30),1.35f,.82f,0);
            Bed(new(-285,-76),new(-281,-91),2.8f,1.48f,0);
            Bed(new(-278,-90),new(-265,-92),2.4f,1.3f,0);

            Tree(-235,-114.3f,.89f);
            Tree(-202,-108,1.01f);
            Tree(-214,-110.5f,1.06f);
            Tree(-178,-110,1.09f,true);
            Tree(-168,-108,1.1f,true);
            Tree(-162.8f,-86,1.12f,true);
            Tree(-166,-96,1.02f,true);
            // Shade the outer rows of bicycle parking and soften the edge towards the bus stop.
            Tree(-176,-73,1.28f,true);
            Tree(-172,-80,1.34f,true);
            Tree(-170,-88,1.37f,true);
            Tree(-181,-99,1.22f,true);
            Tree(-172,-100,1.22f,true);
            Tree(-216,-51.5f,1.18f,true);
            Tree(-224,-53,1.07f,true);
            Tree(-232,-50,1.08f,true);
            Tree(-262,-109,1.13f);
            Tree(-263.5f,-115,1.06f);
            Tree(-264,-102,1.22f);
            Bed(new(-177,-73),new(-170,-90),1.05f,.76f,WalkTop);
            Bed(new(-233,-50.4f),new(-218,-52.2f),1.25f,.67f,WalkTop);
            Bed(new(-265,-114),new(-265,-102),1.6f,1.12f,0);
            Bed(new(-217,-112),new(-201,-109.8f),1.3f,.73f,0);
            Bed(new(-237,-114.7f),new(-231,-114),1,.65f,0);
            Bed(new(-177,-109),new(-166,-107),1.25f,.83f,WalkTop);
        }

        public void Build()
        {
            Forecourt();
            WestEntrance();
            LakeWalk();
            Garden();
            var trim=LoadMaterial(Entry+"Pale_Granite_Columns.mat");
            var brick=LoadMaterial(Entry+"Terracotta_Pedestrian_Brick.mat");
            void Save(string label,string key,Solid data,Material[] materials,bool collision)
            {
                var go=SetMesh(group,label,key,data.ToMesh(key),materials,collision);
                go.GetComponent<MeshRenderer>().shadowCastingMode=ShadowCastingMode.Off;
            }
            Save("銜接步道","ActivityWalk",paving,new[]{LoadMaterial("Assets/CCU_Gate_Additions/ActivityCenter/Materials/Activity_Plaza_Stone.mat"),
                brick,LoadMaterial(Entry+"Gray_Stone_Slabs.mat"),trim},true);
            Save("石材鑲邊與樹穴","ActivityWalkTrim",detail,new[]{trim,LoadMaterial("Assets/Materials/Campus/CampusTreePit_Soil.mat")},false);
            for (int i=0;i<plants.v.Count;i++)
            {
                plants.v[i]=eng.TransformPoint(plants.v[i]);
                plants.n[i]=eng.TransformDirection(plants.n[i]);
            }
            Save("綠籬","ActivityShrubs",plants,BedMaterials(),false);
        }
    }
}
