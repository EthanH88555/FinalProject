using System.Collections.Generic;
using UnityEngine;

public static partial class DistrictRoadsBuilder
{
    const float LaneWalkStart = 149f;
    const float TurnRadius = 7.6f, TurnKerb = TurnRadius + .2f, TurnWalk = TurnKerb + 4f;
    // The east lot ends on its own axis. Leave a strip of woodland between
    // its walk and the separate 186巷 carriageway to the south.
    static bool InGateLink(Vector2 p) =>
        Vector2.Distance(p, new Vector2(ParkEX, GateZ)) < TurnWalk + .7f ||
        p.y < Lane186Z + (p.x >= LaneWalkStart - 1f ? 7.5f : 5.3f);

    static void EastTurnaround(MB deck, MB paint)
    {
        const int segments = 36;
        Vector2 Point(int i, float radius)
        {
            float angle = Mathf.PI * (i / (float)segments - .5f);
            return new(ParkEX + radius * Mathf.Cos(angle), GateZ + radius * Mathf.Sin(angle));
        }

        var apron = new List<Vector2>(segments + 1);
        for (int i = 0; i <= segments; i++) apron.Add(Point(i, TurnRadius));
        deck.Prism(asphalt, apron, 0, RoadY);
        for (int i = 0; i < segments; i++)
        {
            List<Vector2> Band(float inner, float outer) => new()
                { Point(i, inner), Point(i + 1, inner), Point(i + 1, outer), Point(i, outer) };
            deck.Prism(curb, Band(TurnRadius, TurnKerb), 0, KerbH);
            deck.Prism(slabs, Band(TurnKerb, TurnWalk), 0, WalkH);
            paint.Prism(yellow, Band(TurnRadius - .26f, TurnRadius - .14f), PaintY1, PaintY1);
        }
    }

    static void GateLinks(Transform roads)
    {
        var deck = new MB();
        var paint = new MB();
        const float laneEdge = Lane186Z + 3.5f;
        EastTurnaround(deck, paint);
        // Keep the 186巷 walks and stop lines on both approaches to 富農路.
        foreach (var (a,b) in new[] { (LaneWalkStart,FunongX-11.25f), (FunongX+11.25f,BoundE) })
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
