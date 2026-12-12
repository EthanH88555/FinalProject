using UnityEngine;
using UnityEngine.UI;

/// <summary>Small vector-style item illustrations, generated as UI meshes; no downloaded textures or emoji fonts.</summary>
[RequireComponent(typeof(CanvasRenderer))]
public class TreasureIcon : MaskableGraphic
{
    TreasureData item;
    public void SetItem(TreasureData value){item=value;SetVerticesDirty();}
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();if(!item)return;
        var r=rectTransform.rect;float scale=Mathf.Min(r.width,r.height)/100f;var origin=r.center;
        Color ink=new Color(.12f,.17f,.2f),white=new Color(.96f,.95f,.88f),gold=new Color(1,.72f,.22f),red=new Color(.88f,.27f,.2f),green=new Color(.24f,.69f,.53f);
        void Poly(Vector2[] p,Color c){int n=vh.currentVertCount;foreach(var x in p)vh.AddVert(origin+x*scale,c*color,Vector2.zero);for(int i=1;i<p.Length-1;i++)vh.AddTriangle(n,n+i,n+i+1);}
        void Box(float x,float y,float w,float h,Color c)=>Poly(new[]{new Vector2(x,y),new Vector2(x+w,y),new Vector2(x+w,y+h),new Vector2(x,y+h)},c);
        void Circle(float x,float y,float radius,Color c){var p=new Vector2[24];for(int i=0;i<p.Length;i++){float a=i*Mathf.PI*2/p.Length;p[i]=new Vector2(x+Mathf.Cos(a)*radius,y+Mathf.Sin(a)*radius);}Poly(p,c);}
        void Line(float x,float y,float xx,float yy,float width,Color c){var a=new Vector2(x,y);var b=new Vector2(xx,yy);var d=(b-a).normalized;var side=new Vector2(-d.y,d.x)*width/2;Poly(new[]{a-side,b-side,b+side,a+side},c);}
        string id=item.id;
        if(id.Contains("Phone")){Box(-25,-39,50,78,ink);Box(-20,-28,40,58,green);Circle(0,-33,3,white);Box(-9,33,18,2,white);}
        else if(id.Contains("ReportCard")){Box(-30,-39,60,78,white);Box(-22,22,44,5,red);for(int i=0;i<4;i++)Box(-20,9-i*10,40,3,ink);Circle(18,-23,9,red);}
        else if(id.Contains("PeaceCharm")){Poly(new[]{new Vector2(-24,-32),new Vector2(24,-32),new Vector2(24,24),new Vector2(0,39),new Vector2(-24,24)},red);Box(-16,-21,32,42,gold);Line(0,38,15,48,4,gold);Line(15,48,26,37,4,gold);Line(-9,0,9,0,5,red);Line(0,-12,0,13,5,red);}
        else if(id.Contains("Americano")||id.Contains("Milk")){Box(-23,-31,46,56,id.Contains("Milk")?new Color(1,.65f,.72f):new Color(.42f,.26f,.15f));Box(-28,24,56,8,white);Line(10,30,19,46,5,red);Box(-15,-18,30,16,white);}
        else if(id.Contains("SpeedCam")){Box(-34,-23,68,47,ink);Box(-23,24,23,10,red);Circle(6,0,19,white);Circle(6,0,12,green);Box(-28,9,11,7,gold);}
        else if(id.Contains("Mirror")){Line(-8,-38,11,7,7,ink);Box(-23,0,60,31,white);Box(-18,5,50,21,new Color(.46f,.72f,.79f));Line(-10,9,8,22,3,white);}
        else if(id.Contains("Microphone")){Line(-13,-34,7,10,13,ink);Circle(12,22,20,white);for(int i=-10;i<=10;i+=7)Line(-4,22+i,28,22+i,2,ink);}
        else if(id.Contains("CrossingGate")){Box(-35,-35,11,53,ink);Box(-41,14,80,13,white);for(int i=0;i<5;i++)Box(-39+i*17,14,8,13,red);}
        else if(id.Contains("Raincoat")){Poly(new[]{new Vector2(-20,25),new Vector2(-42,5),new Vector2(-29,-9),new Vector2(-22,-2),new Vector2(-26,-37),new Vector2(26,-37),new Vector2(22,-2),new Vector2(29,-9),new Vector2(42,5),new Vector2(20,25)},gold);Circle(0,24,17,gold);Circle(0,27,10,ink);Line(0,8,0,-32,3,white);}
        else if(id.Contains("FreeSeat")){Box(-28,4,56,32,green);Box(-34,-10,68,12,white);Box(-25,-36,8,27,ink);Box(17,-36,8,27,ink);}
        else if(id.Contains("Eggplant")){Line(-5,25,2,40,7,green);Circle(0,18,14,new Color(.52f,.3f,.66f));Circle(-6,-3,22,new Color(.52f,.3f,.66f));Circle(-15,-22,15,new Color(.52f,.3f,.66f));}
        else if(id.Contains("TeaEgg")){Poly(new[]{new Vector2(-21,-25),new Vector2(-27,0),new Vector2(-16,25),new Vector2(0,36),new Vector2(16,25),new Vector2(27,0),new Vector2(21,-25),new Vector2(0,-33)},new Color(.74f,.48f,.25f));Line(-15,15,5,-8,3,white);Line(5,-8,-4,-26,3,white);}
        else if(id.Contains("Goose")){Circle(2,-10,27,white);Line(12,3,23,28,16,white);Circle(23,30,13,white);Poly(new[]{new Vector2(33,33),new Vector2(46,28),new Vector2(33,24)},gold);Circle(25,33,2,ink);Box(-20,-40,7,12,gold);Box(7,-40,7,12,gold);}
        else if(id.Contains("PepTalk")){Poly(new[]{new Vector2(-30,-10),new Vector2(15,-26),new Vector2(15,34),new Vector2(-30,17)},red);Box(-37,-9,10,26,white);Line(-16,-10,-9,-36,10,ink);Line(25,5,44,5,5,gold);Line(25,22,38,35,5,gold);}
        else if(id.Contains("ChickenRice")){Box(-39,-29,78,54,white);Box(-32,-22,35,40,gold);Box(8,-22,24,40,green);Line(-28,4,-2,8,8,red);}
        else {
            Poly(new[]{new Vector2(-38,8),new Vector2(38,8),new Vector2(27,-30),new Vector2(-27,-30)},white);Box(-40,8,80,6,red);
            Color filling=id.Contains("Taro")?new Color(.66f,.48f,.77f):id.Contains("Chicken")?gold:id.Contains("Stew")?red:white;
            for(int i=0;i<3;i++)Circle(-21+i*21,18+(i%2)*6,12,filling);
            if(id.Contains("Bun")||id.Contains("Dumplings"))for(int i=0;i<3;i++)Line(-26+i*21,22,-20+i*21,29,2,ink);
            Line(15,32,36,45,3,gold);
        }
    }
}
