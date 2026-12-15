using System.Collections.Generic;
using UnityEngine;

public static partial class DistrictRoadsBuilder
{
    // Keep the gate junction and both car parks where they are. To the west
    // meet 文學路 on its existing axis. To the east join 186巷 before 富農路,
    // clear of the diagonal 大學路 crossing, then continue to the boundary.
    const float GateTaperX = -137f, GateMergeX = 149f;
    static float Taper(float x, bool east) => Mathf.SmoothStep(0, 1, east
        ? Mathf.InverseLerp(ParkEX, GateMergeX, x)
        : Mathf.InverseLerp(MidX, GateTaperX, x));

    internal static float GateWestLane(float x, int direction)
    {
        float t = Taper(x, false);
        return Mathf.Lerp(GateZ, WenxueZ, t) - direction * Mathf.Lerp(2.8f, 2f, t);
    }

    static float EastCentre(float t) => Mathf.Lerp(GateZ, Lane186Z, t);
    static float EastWidth(float t) => Mathf.Lerp(7.6f, 3.5f, t);
    static bool InGateLink(Vector2 p)
    {
        float t = Taper(p.x, true);
        return Mathf.Abs(p.y - EastCentre(t)) < EastWidth(t) + 5f;
    }

    static void GateLinks(Transform roads)
    {
        var deck = new MB();
        var paint = new MB();
        const float laneEdge = Lane186Z + 3.5f;
        void Link(bool east)
        {
            float start = east ? ParkEX : MidX, end = east ? GateMergeX : GateTaperX;
            float axis(float t) => east ? EastCentre(t) : Mathf.Lerp(GateZ, WenxueZ, t);
            float width(float t) => east ? EastWidth(t) : Mathf.Lerp(7.6f, 4f, t);
            int n = Mathf.CeilToInt(Mathf.Abs(end-start));
            float run = 0;
            for (int i = 0; i < n; i++)
            {
                float a = Mathf.Lerp(start,end,i/(float)n), b = Mathf.Lerp(start,end,(i+1)/(float)n);
                float ta = Taper(a,east), tb = Taper(b,east);
                float za = axis(ta), zb = axis(tb), wa = width(ta), wb = width(tb);
                void Strip(Material mat, float l, float r, float u, float v, float height)
                {
                    if (east)
                    {
                        l = Mathf.Max(l,laneEdge); r = Mathf.Max(r,laneEdge);
                        u = Mathf.Max(u,laneEdge); v = Mathf.Max(v,laneEdge);
                    }
                    if (Mathf.Abs(l-r)+Mathf.Abs(u-v)<.0001f) return;
                    deck.Prism(mat,new List<Vector2>{new(a,l),new(a,r),new(b,v),new(b,u)},0,height);
                }
                Strip(asphalt,za-wa,za+wa,zb-wb,zb+wb,RoadY);
                foreach (int side in new[]{-1,1})
                {
                    if (!east && side < 0 && a > MidX - 3f) continue; // keep the lane to 公園路北 open
                    float ea=za+side*wa, eb=zb+side*wb;
                    float sa=ea+side*Mathf.Lerp(4.2f,3.25f,ta), sb=eb+side*Mathf.Lerp(4.2f,3.25f,tb);
                    Strip(curb,ea,ea+side*.2f,eb,eb+side*.2f,KerbH);
                    Strip(slabs,ea+side*.2f,sa,eb+side*.2f,sb,WalkH);
                }
                // Measure the paint along the bend so every dash is four metres long.
                float length = Vector2.Distance(new(a,za), new(b,zb));
                float phase = (run + (east ? ParkEX-68.5f : 0f)) % DashStep;
                float from = phase < DashLen ? 0f : DashStep-phase;
                float to = Mathf.Min(length, from + (phase < DashLen ? DashLen-phase : DashLen));
                if (to>from)
                {
                    Vector3 P(float d,float side) => new(Mathf.Lerp(a,b,d/length),PaintY1,Mathf.Lerp(za,zb,d/length)+side);
                    paint.Poly(yellow,new[]{P(from,-.06f),P(from,.06f),P(to,.06f),P(to,-.06f)},Vector3.up);
                }
                run+=length;
            }
        }
        Link(false);
        Link(true);
        // Close the old sidewalk notch on the north side of the west approach.
        Rect(deck,curb,MidX,MidX+3f,GateZ+7.6f,GateZ+7.8f,0,KerbH,null);
        Rect(deck,slabs,MidX,MidX+3f,GateZ+7.8f,GateZ+11.8f,0,WalkH,null);
        // Join the north walk to 富農路. Keep the south edge open where 186巷 merges.
        foreach (var (a,b) in new[] { (GateMergeX,FunongX-11.25f), (FunongX+11.25f,BoundE) })
        foreach (int side in new[] { -1, 1 })
        {
            float z = Lane186Z + side*3.5f;
            Rect(deck,curb,a,b,Mathf.Min(z,z+side*.2f),Mathf.Max(z,z+side*.2f),0,KerbH,null);
            Rect(deck,slabs,a,b,Mathf.Min(z+side*.2f,z+side*3.25f),Mathf.Max(z+side*.2f,z+side*3.25f),0,WalkH,null);
        }
        foreach (int side in new[]{-1,1})
        {
            float x = FunongX + side*11.75f;
            Rect(paint,white,x-.2f,x+.2f,Lane186Z+(side<0?-3.35f:.15f),Lane186Z+(side<0?-.15f:3.35f),PaintY0,PaintY1,null);
        }
        foreach (float x in new[] { 151f, 184f, 194f })
            Rect(paint, yellow, x, x+DashLen, Lane186Z-.06f, Lane186Z+.06f, PaintY0, PaintY1, null);
        Barricade(paint,new Vector3(BoundE-.6f,0,Lane186Z-3.5f),new Vector3(BoundE-.6f,0,laneEdge));
        Emit(roads,"校門道路銜接",deck,true);
        Emit(roads,"校門道路導引線與路障",paint,false,GateBarrier);
    }

    // The markings share this mesh, so box only the barrier at the map edge.
    static void GateBarrier(Transform group)
    {
        if (!group.TryGetComponent<BoxCollider>(out var box)) box = group.gameObject.AddComponent<BoxCollider>();
        box.center = new Vector3(BoundE-.6f,.575f,Lane186Z);
        box.size = new Vector3(.12f,1.15f,7f);
    }
}
