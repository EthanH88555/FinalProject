using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

// The NPC vehicles and people (Tools → 交通 → 建立車流與行人, or 只重做車輛與行人模型): smooth shapes made from rings of
// points and rounded boxes (ProcMesh) instead of plain boxes. Front = +z, right = +x, ground y = 0.
public static partial class TrafficBuilder
{
    // Glass, chrome, rubber, lamp lenses… are cells of the vehicle atlas: one material (Traffic_VehicleParts) whose
    // metallic / smoothness map has the same cells, so each part keeps its own shine without extra draw calls.
    const int Chrome = Rim, Lens = Headlight, TailLens = Taillight, Rubber = Tire, Dark = BlackPlastic, Leather = Seat,
        FrameDark = 11, Alloy = 14;

    static readonly int[] Sides = { -1, 1 };

    // ═════════════════════════ LOD ═════════════════════════
    // Each part is made twice: in full, and lighter (fewer segments, no tiny parts) as a child named "<part>_Far" that
    // a LODGroup on the root shows from about 18 m away; past about 220 m neither is drawn.
    const float LodDetail = .45f, LodNearDist = 18f, LodCullDist = 220f;
    static readonly List<Renderer> lodNear = new List<Renderer>(), lodFar = new List<Renderer>();
    static bool Fine => ProcMesh.Detail > .7f;   // small parts only seen close up

    static void StartLods() { lodNear.Clear(); lodFar.Clear(); }

    static GameObject LodObj(string name, Transform parent, Action<MK> build, Vector3 pos, bool shadows = true)
    {
        var near = new MK();
        build(near);
        var go = MeshObj(name, parent, near, pos, shadows);
        lodNear.Add(go.GetComponent<Renderer>());
        ProcMesh.Detail = LodDetail;
        try
        {
            var far = new MK();
            build(far);
            lodFar.Add(MeshObj(name + "_Far", go.transform, far, Vector3.zero, shadows).GetComponent<Renderer>());
        }
        finally { ProcMesh.Detail = 1f; }
        return go;
    }

    // another instance of a part made by LodObj (both of its meshes)
    static GameObject CopyLod(string name, Transform parent, GameObject src, Vector3 pos)
    {
        var go = CopyMeshObj(name, parent, src.GetComponent<MeshFilter>().sharedMesh, src.GetComponent<MeshRenderer>(), pos);
        lodNear.Add(go.GetComponent<Renderer>());
        var sf = src.transform.Find(src.name + "_Far");
        if (sf)
            lodFar.Add(CopyMeshObj(name + "_Far", go.transform, sf.GetComponent<MeshFilter>().sharedMesh, sf.GetComponent<MeshRenderer>(), Vector3.zero)
                .GetComponent<Renderer>());
        return go;
    }

    static void FinishLods(GameObject root)
    {
        var lg = root.AddComponent<LODGroup>();
        lg.SetLODs(new[] { new LOD(.5f, lodNear.ToArray()), new LOD(.01f, lodFar.ToArray()) });
        lg.RecalculateBounds();
        // screen heights for the distances (a 60° view): the group's size is its largest side
        float ScreenAt(float dist) => Mathf.Clamp01(lg.size / (dist * 1.1547f));
        lg.SetLODs(new[] { new LOD(ScreenAt(LodNearDist), lodNear.ToArray()), new LOD(ScreenAt(LodCullDist), lodFar.ToArray()) });
    }

    // the material slots that get a random paint / outfit each time (every renderer, near and far, one pick per kind)
    static List<TrafficColorSlot> Slots(GameObject root, Material paint, TrafficPalette paintPalette)
    {
        var list = new List<TrafficColorSlot>();
        foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mats = r.sharedMaterials;
            for (int i = 0; i < mats.Length; i++)
            {
                if (paint && mats[i] == paint) list.Add(new TrafficColorSlot { renderer = r, index = i, palette = paintPalette });
                else if (mats[i] == outfits[0]) list.Add(new TrafficColorSlot { renderer = r, index = i, palette = TrafficPalette.Outfit });
            }
        }
        return list;
    }

    // ═════════════════════════ cars ═════════════════════════

    // a car body: profiles along z (keys (z, value)), wheel arches cut out of the bottom
    sealed class Shape
    {
        public float L;
        public Vector2[] HalfW, Bottom, Top;
        public float[] ArchZ = new float[0];
        public float ArchR, AxleY;
        public float E = 5f, Tuck = .05f;
        public int Sections = 30, Ring = 18;
    }

    static void LowerBody(MK m, Material paint, Shape s)
    {
        var rings = new List<Vector3[]>();
        int secs = ProcMesh.D(s.Sections, 12), ring = ProcMesh.D(s.Ring, 10);
        for (int i = 0; i <= secs; i++)
        {
            float u = i / (float)secs;
            float dense = .5f - .5f * Mathf.Cos(u * Mathf.PI);   // a little denser at the ends
            float z = Mathf.Lerp(-s.L / 2f, s.L / 2f, Mathf.Lerp(u, dense, .35f));
            float hw = ProcMesh.Curve(z, s.HalfW), y0 = ProcMesh.Curve(z, s.Bottom), y1 = ProcMesh.Curve(z, s.Top);
            foreach (float az in s.ArchZ)
            {
                float dz = z - az;
                if (Mathf.Abs(dz) < s.ArchR) y0 = Mathf.Max(y0, s.AxleY + Mathf.Sqrt(s.ArchR * s.ArchR - dz * dz));
            }
            rings.Add(ProcMesh.BodyRing(z, hw, y0, y1, s.E, ring, s.Tuck));
        }
        m.Loft(paint, Vector2.zero, rings);
        // dark wheel wells, seen through the arches
        foreach (float az in s.ArchZ)
        {
            float hw = ProcMesh.Curve(az, s.HalfW);
            m.Box(atlasMat, Cell(Dark), new Vector3(0f, s.AxleY + s.ArchR * .55f, az), new Vector3(hw * 2f - .1f, s.ArchR * .95f, s.ArchR * 1.9f));
        }
    }

    // the glass house: from the belt line at zRearBase (rear window foot) up to the roof (zRear … zFront) and down the
    // windscreen to zFrontBase; a painted roof panel on top, pillars down its edges
    sealed class Cabin
    {
        public float Belt, ZRearBase, ZRear, ZFront, ZFrontBase, Roof, HwBase, HwRoof;
        public float BPillarZ = float.NaN;
        public bool DarkPillars;
    }

    static void GlassHouse(MK m, Material paint, Cabin c)
    {
        int sections = ProcMesh.D(22, 8), k = ProcMesh.D(16, 8);
        static float Ease(float t) => 1f - (1f - t) * (1f - t);   // steep at the belt, rounding into the roof
        float Top(float z)
        {
            if (z <= c.ZRear) return Mathf.Lerp(c.Belt, c.Roof, Ease(Mathf.InverseLerp(c.ZRearBase, c.ZRear, z)));
            if (z >= c.ZFront) return Mathf.Lerp(c.Belt, c.Roof, Ease(Mathf.InverseLerp(c.ZFrontBase, c.ZFront, z)));
            return c.Roof + .012f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(c.ZRear, c.ZFront, z));
        }
        float tuck = 1f - c.HwRoof / c.HwBase;
        Vector3 Edge(float z, int s, float inset)
        {
            float top = Top(z);
            return new Vector3(s * c.HwBase * (1f - tuck * Mathf.InverseLerp(c.Belt, c.Roof, top)) * .93f, top - inset, z);
        }
        var rings = new List<Vector3[]>();
        for (int i = 0; i <= sections; i++)
        {
            float z = Mathf.Lerp(c.ZRearBase, c.ZFrontBase, i / (float)sections);
            float top = Mathf.Max(Top(z), c.Belt + .005f);
            rings.Add(ProcMesh.BodyRing(z, c.HwBase, c.Belt - .14f, top, 4.5f, k, tuck * Mathf.InverseLerp(c.Belt, c.Roof, top)));
        }
        m.Loft(atlasMat, Cell(Glass), rings);

        // roof panel
        var roof = new List<Vector3[]>();
        float z0 = Mathf.Lerp(c.ZRear, c.ZRearBase, .12f), z1 = Mathf.Lerp(c.ZFront, c.ZFrontBase, .1f);
        int rs = ProcMesh.D(10, 4);
        for (int i = 0; i <= rs; i++)
        {
            float z = Mathf.Lerp(z0, z1, i / (float)rs);
            float top = Top(z);
            float hwTop = c.HwBase * (1f - tuck * Mathf.InverseLerp(c.Belt, c.Roof, top)) * .97f;
            roof.Add(ProcMesh.BodyRing(z, hwTop + .012f, top - .06f, top + .014f, 7f, ProcMesh.D(14, 8)));
        }
        m.Loft(paint, Vector2.zero, roof);

        // pillars
        var pm = c.DarkPillars ? atlasMat : paint;
        var pc = c.DarkPillars ? Cell(Dark) : Vector2.zero;
        foreach (int s in Sides)
        {
            var ap = new List<Vector3>(); var ar = new List<float>();
            var cp = new List<Vector3>(); var cr = new List<float>();
            for (int i = 0; i <= 4; i++)
            {
                float t = i / 4f;
                ap.Add(Edge(Mathf.Lerp(c.ZFrontBase - .04f, c.ZFront - .02f, t), s, .02f)); ar.Add(.028f);
                cp.Add(Edge(Mathf.Lerp(c.ZRearBase + .1f, c.ZRear + .02f, t), s, .03f)); cr.Add(Mathf.Lerp(.07f, .045f, t));
            }
            m.Path(pm, pc, ap, ar, 6);
            m.Path(pm, pc, cp, cr, 6);
            float roofHw = c.HwRoof * .97f;
            if (!float.IsNaN(c.BPillarZ))
                m.Tube(atlasMat, Cell(Dark), new Vector3(s * c.HwBase * .995f, c.Belt, c.BPillarZ), new Vector3(s * roofHw, c.Roof - .02f, c.BPillarZ - .06f), .035f, .03f, 6);
            // window seal along the belt
            if (Fine) m.Tube(atlasMat, Cell(Dark), new Vector3(s * c.HwBase * 1.002f, c.Belt + .005f, c.ZRearBase + .05f),
                new Vector3(s * c.HwBase * 1.002f, c.Belt + .005f, c.ZFrontBase - .05f), .012f, .012f, 6);
        }
    }

    // lamps, grille, bumpers, plates, mirrors, handles: the face and the tail of a car
    static void CarDetails(MK m, Material paint, float L, float hw, float headY, float tailY, float bumperY, float belt, float mirrorZ,
        float[] handleZ, bool chromeGrille)
    {
        float zf = L / 2f, zr = -L / 2f;
        foreach (int s in Sides)
        {
            // head lamps: a clear lens over a chrome reflector, set into the front corners
            m.SuperBall(atlasMat, Cell(Lens), new Vector3(s * (hw - .21f), headY, zf - .025f), new Vector3(.16f, .05f, .06f), .4f, .5f, Quaternion.Euler(0f, s * -14f, 0f));
            m.SuperBall(atlasMat, Cell(Chrome), new Vector3(s * (hw - .25f), headY, zf - .035f), new Vector3(.05f, .032f, .05f), .8f, .8f);
            // tail lamps wrapping round the rear corners
            m.SuperBall(atlasMat, Cell(TailLens), new Vector3(s * (hw - .19f), tailY, zr + .03f), new Vector3(.19f, .055f, .06f), .4f, .5f, Quaternion.Euler(0f, s * 12f, 0f));
            m.SuperBall(atlasMat, Cell(TailLens), new Vector3(s * (hw - .05f), tailY, zr + .22f), new Vector3(.03f, .05f, .13f), .4f, .5f);
            // door mirror on a short arm
            Vector3 mb = new Vector3(s * (hw - .03f), belt + .05f, mirrorZ);
            m.Tube(atlasMat, Cell(Dark), mb, mb + new Vector3(s * .1f, .04f, -.02f), .018f, .015f, 6);
            m.SuperBall(paint, Vector2.zero, mb + new Vector3(s * .15f, .07f, -.03f), new Vector3(.08f, .055f, .045f), .5f, .5f);
            m.SuperBall(atlasMat, Cell(Dark), mb + new Vector3(s * .15f, .07f, -.07f), new Vector3(.07f, .045f, .01f), .4f, .4f);
            if (Fine)
                foreach (float z in handleZ)
                    m.Box(atlasMat, Cell(Chrome), new Vector3(s * (hw - .005f), belt - .1f, z), new Vector3(.025f, .025f, .13f));
        }
        // grille and lower intake between the lamps
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, headY - .01f, zf - .015f), new Vector3(hw - .42f, .045f, .04f), .3f, .3f, null, 10, 5);
        if (chromeGrille) m.SuperBall(atlasMat, Cell(Chrome), new Vector3(0f, headY + .04f, zf - .01f), new Vector3(hw - .44f, .01f, .03f), .4f, .4f);
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, bumperY - .02f, zf - .015f), new Vector3(hw - .3f, .035f, .04f), .3f, .3f, null, 10, 5);
        // plates (white, with a dark frame)
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, bumperY + .07f, zf + .002f), new Vector3(.54f, .16f, .02f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, bumperY + .07f, zf + .012f), new Vector3(.5f, .13f, .01f));
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, tailY - .2f, zr - .002f), new Vector3(.54f, .16f, .02f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, tailY - .2f, zr - .012f), new Vector3(.5f, .13f, .01f));
        // rear bumper lip and the exhaust
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, bumperY - .02f, zr + .04f), new Vector3(hw - .2f, .05f, .05f), .3f, .3f, null, 10, 5);
        m.Tube(atlasMat, Cell(Chrome), new Vector3(-hw * .5f, .26f, zr + .25f), new Vector3(-hw * .5f, .25f, zr - .01f), .032f, .035f, 8);
    }

    static Shape SedanShape() => new Shape
    {
        L = 4.55f, AxleY = .31f, ArchR = .37f, ArchZ = new[] { 1.38f, -1.38f },
        HalfW = new[] { new Vector2(-2.275f, .8f), new Vector2(-2.12f, .87f), new Vector2(-1.6f, .895f), new Vector2(1.4f, .895f), new Vector2(2.0f, .87f), new Vector2(2.275f, .8f) },
        Bottom = new[] { new Vector2(-2.275f, .42f), new Vector2(-1.95f, .32f), new Vector2(1.9f, .3f), new Vector2(2.275f, .35f) },
        Top = new[] { new Vector2(-2.275f, .86f), new Vector2(-2.1f, .95f), new Vector2(-1.75f, .975f), new Vector2(-1.1f, .975f), new Vector2(.9f, .965f),
            new Vector2(1.6f, .9f), new Vector2(2.1f, .82f), new Vector2(2.275f, .74f) },
    };

    static void SedanBody(MK m, Material paint, bool taxi)
    {
        var s = SedanShape();
        LowerBody(m, paint, s);
        GlassHouse(m, paint, new Cabin { Belt = .95f, ZRearBase = -1.72f, ZRear = -1.0f, ZFront = .3f, ZFrontBase = .98f, Roof = 1.43f, HwBase = .81f, HwRoof = .66f, BPillarZ = -.32f });
        CarDetails(m, paint, s.L, .89f, .64f, .8f, .44f, .95f, .82f, new[] { .25f, -.68f }, true);
        if (taxi)
        {
            m.SuperBall(atlasMat, Cell(TaxiSign), new Vector3(0f, 1.53f, -.4f), new Vector3(.32f, .085f, .13f), .4f, .4f);
            m.Box(atlasMat, Cell(Dark), new Vector3(0f, 1.46f, -.4f), new Vector3(.5f, .03f, .2f));
        }
    }

    static void SuvBody(MK m, Material paint)
    {
        var s = new Shape
        {
            L = 4.65f, AxleY = .35f, ArchR = .42f, ArchZ = new[] { 1.45f, -1.45f },
            HalfW = new[] { new Vector2(-2.325f, .82f), new Vector2(-2.18f, .9f), new Vector2(-1.6f, .925f), new Vector2(1.45f, .925f), new Vector2(2.05f, .9f), new Vector2(2.325f, .8f) },
            Bottom = new[] { new Vector2(-2.325f, .5f), new Vector2(-2.0f, .42f), new Vector2(1.95f, .4f), new Vector2(2.325f, .47f) },
            Top = new[] { new Vector2(-2.325f, 1.04f), new Vector2(-2.22f, 1.09f), new Vector2(-1.5f, 1.1f), new Vector2(1.1f, 1.09f), new Vector2(1.75f, 1.04f),
                new Vector2(2.2f, .98f), new Vector2(2.325f, .92f) },
        };
        LowerBody(m, paint, s);
        GlassHouse(m, paint, new Cabin { Belt = 1.08f, ZRearBase = -2.22f, ZRear = -2.06f, ZFront = .45f, ZFrontBase = 1.25f, Roof = 1.69f, HwBase = .85f, HwRoof = .76f, BPillarZ = -.15f, DarkPillars = true });
        CarDetails(m, paint, s.L, .925f, .82f, .96f, .56f, 1.08f, 1.08f, new[] { .4f, -.65f }, false);
        foreach (int si in Sides)
        {
            // roof rails and dark wheel-arch trims
            m.Tube(atlasMat, Cell(Dark), new Vector3(si * .6f, 1.73f, -1.8f), new Vector3(si * .6f, 1.73f, .2f), .02f, .02f, 6);
            foreach (float az in s.ArchZ)
            {
                var arc = new List<Vector3>(); var rad = new List<float>();
                for (int i = 0; i <= 8; i++)
                {
                    float a = Mathf.Lerp(-80f, 80f, i / 8f) * Mathf.Deg2Rad;
                    arc.Add(new Vector3(si * .93f, s.AxleY + Mathf.Cos(a) * (s.ArchR + .02f), az + Mathf.Sin(a) * (s.ArchR + .02f)));
                    rad.Add(.035f);
                }
                m.Path(atlasMat, Cell(Dark), arc, rad, 6);
            }
        }
    }

    // 發財車: cab-over small truck, a flat bed with drop sides behind
    static void TruckBody(MK m, Material paint)
    {
        var cab = new Shape
        {
            L = 1.48f, AxleY = .3f, ArchR = .36f, ArchZ = new[] { 0f }, E = 6f, Tuck = .02f,
            HalfW = new[] { new Vector2(-.74f, .86f), new Vector2(.5f, .86f), new Vector2(.74f, .8f) },
            Bottom = new[] { new Vector2(-.74f, .48f), new Vector2(.74f, .44f) },
            Top = new[] { new Vector2(-.74f, 1.12f), new Vector2(.6f, 1.12f), new Vector2(.74f, 1.05f) },
            Sections = 22, Ring = 22,
        };
        // the cab sits forward: its own z frame is shifted by +1.66
        var savedPivot = m.Pivot;
        m.Pivot = savedPivot - new Vector3(0f, 0f, 1.66f);
        LowerBody(m, paint, cab);
        m.SuperBall(paint, Vector2.zero, new Vector3(0f, 1.54f, -.01f), new Vector3(.84f, .45f, .72f), .18f, .16f, null, 16, 10);
        m.SuperBall(atlasMat, Cell(Glass), new Vector3(0f, 1.6f, .69f), new Vector3(.74f, .28f, .05f), .12f, .12f, Quaternion.Euler(-6f, 0f, 0f), 10, 6);
        m.SuperBall(atlasMat, Cell(Glass), new Vector3(0f, 1.68f, -.7f), new Vector3(.5f, .16f, .04f), .15f, .15f, null, 8, 6);
        foreach (int s in Sides)
            m.SuperBall(atlasMat, Cell(Glass), new Vector3(s * .825f, 1.63f, .2f), new Vector3(.03f, .23f, .36f), .15f, .15f, null, 8, 6);
        // a white panel under the windscreen, the face, mirrors on long arms
        foreach (int s in Sides)
        {
            m.SuperBall(atlasMat, Cell(Lens), new Vector3(s * .6f, .86f, .72f), new Vector3(.14f, .06f, .03f), .35f, .4f);
            m.SuperBall(atlasMat, Cell(Amber), new Vector3(s * .78f, .86f, .68f), new Vector3(.05f, .05f, .05f), .4f, .4f);
            m.Path(atlasMat, Cell(Dark), new[] { new Vector3(s * .85f, 1.45f, .55f), new Vector3(s * 1.02f, 1.55f, .58f), new Vector3(s * 1.02f, 1.75f, .58f) }, new[] { .012f, .012f, .012f }, 5);
            m.SuperBall(atlasMat, Cell(Dark), new Vector3(s * 1.03f, 1.68f, .56f), new Vector3(.03f, .12f, .07f), .4f, .4f);
            m.SuperBall(atlasMat, Cell(Chrome), new Vector3(s * .87f, .85f, -.3f), new Vector3(.008f, .012f, .06f), .4f, .5f);
        }
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, .72f, .73f), new Vector3(.4f, .08f, .03f), .3f, .3f, null, 10, 5);
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, .48f, .72f), new Vector3(.86f, .07f, .06f), .3f, .3f, null, 10, 5);
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, .58f, .745f), new Vector3(.54f, .16f, .02f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, .58f, .755f), new Vector3(.5f, .13f, .01f));
        m.Pivot = savedPivot;

        // chassis rails, the bed and its drop sides, mudguards, tail lamps
        foreach (int s in Sides) m.Box(atlasMat, Cell(FrameDark), new Vector3(s * .38f, .55f, -.55f), new Vector3(.1f, .16f, 3.5f));
        m.Box(atlasMat, Cell(Bed), new Vector3(0f, .86f, -.72f), new Vector3(1.72f, .07f, 3.22f));
        foreach (int s in Sides)
        {
            m.Box(atlasMat, Cell(Bed), new Vector3(s * .845f, 1.08f, -.72f), new Vector3(.035f, .38f, 3.22f));
            for (int i = 0; i < 4; i++) m.Box(atlasMat, Cell(Trim), new Vector3(s * .865f, 1.08f, -2.2f + i * .98f), new Vector3(.02f, .4f, .04f));
            m.Box(atlasMat, Cell(Trim), new Vector3(s * .866f, 1.26f, -.72f), new Vector3(.02f, .03f, 3.22f));
            m.SuperBall(atlasMat, Cell(TailLens), new Vector3(s * .7f, .72f, -2.36f), new Vector3(.1f, .05f, .025f), .35f, .4f);
            m.Box(atlasMat, Cell(Dark), new Vector3(s * .72f, .66f, -1.5f), new Vector3(.24f, .03f, .7f));
        }
        m.Box(atlasMat, Cell(Bed), new Vector3(0f, 1.08f, -2.315f), new Vector3(1.72f, .38f, .035f));
        m.Box(atlasMat, Cell(Bed), new Vector3(0f, 1.35f, .88f), new Vector3(1.66f, .6f, .05f));
        for (int i = 0; i < 5; i++) m.Box(atlasMat, Cell(Trim), new Vector3(-.66f + i * .33f, 1.35f, .85f), new Vector3(.03f, .6f, .02f));
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, .58f, -2.33f), new Vector3(.54f, .16f, .02f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, .58f, -2.34f), new Vector3(.5f, .13f, .01f));
        m.Box(atlasMat, Cell(FrameDark), new Vector3(0f, .45f, -2.25f), new Vector3(1.6f, .08f, .08f));
    }

    // ═════════════════════════ wheels ═════════════════════════

    // a tyre round the x axis: a hollow rounded ring, its sidewalls bulging a little
    static void Tyre(MK m, float r, float w, float rimR, int k = 16)
    {
        float h = w / 2f;
        var prof = new[]
        {
            new Vector2(rimR, -h * .8f), new Vector2(Mathf.Lerp(rimR, r, .45f), -h * 1.02f), new Vector2(Mathf.Lerp(rimR, r, .85f), -h * .98f),
            new Vector2(r * .985f, -h * .8f), new Vector2(r, -h * .45f), new Vector2(r, h * .45f), new Vector2(r * .985f, h * .8f),
            new Vector2(Mathf.Lerp(rimR, r, .85f), h * .98f), new Vector2(Mathf.Lerp(rimR, r, .45f), h * 1.02f), new Vector2(rimR, h * .8f),
        };
        m.Revolve(atlasMat, Cell(Rubber), Vector3.zero, prof, true, k);
    }

    // an alloy wheel: a dished rim with n spokes to the hub on both faces (the same from either side of the car)
    static void AlloyRim(MK m, float rimR, float w, int spokes, int cell)
    {
        float h = w / 2f;
        var lip = new[] { new Vector2(rimR * .86f, -h * .78f), new Vector2(rimR, -h * .8f), new Vector2(rimR, h * .8f), new Vector2(rimR * .86f, h * .78f) };
        m.Revolve(atlasMat, Cell(cell), Vector3.zero, lip, true, 16);
        m.Revolve(atlasMat, Cell(Dark), Vector3.zero, new[] { new Vector2(rimR * .86f, -h * .6f), new Vector2(rimR * .86f, h * .6f) }, false, 16, 1f);
        foreach (int s in Sides)
        {
            float x = s * h * .55f;
            m.Revolve(atlasMat, Cell(cell), new Vector3(x, 0f, 0f), new[] { new Vector2(rimR * .22f, s * .012f), new Vector2(rimR * .3f, 0f) }, false, 12, s);
            if (!Fine)   // far away: a plain disc instead of spokes
            {
                m.Revolve(atlasMat, Cell(cell), Vector3.zero, new[] { new Vector2(0f, x), new Vector2(rimR * .87f, x) }, false, 12, s);
                continue;
            }
            for (int i = 0; i < spokes; i++)
            {
                float a = (i + (s > 0 ? 0f : .5f)) * Mathf.PI * 2f / spokes;
                Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
                m.Tube(atlasMat, Cell(cell), new Vector3(x, 0f, 0f) + d * rimR * .25f, new Vector3(x - s * .01f, 0f, 0f) + d * rimR * .88f, rimR * .085f, rimR * .06f, 4);
            }
            m.SuperBall(atlasMat, Cell(Chrome), new Vector3(x + s * .012f, 0f, 0f), new Vector3(.012f, rimR * .14f, rimR * .14f), .6f, 1f, null, 8, 4);
        }
    }

    // a bicycle wheel: thin tyre, rim, spokes, hub
    static void SpokedWheel(MK m, float r, float w)
    {
        Tyre(m, r, w, r - .035f, 18);
        m.Revolve(atlasMat, Cell(Alloy), Vector3.zero, new[] { new Vector2(r - .06f, -w * .3f), new Vector2(r - .034f, -w * .35f), new Vector2(r - .034f, w * .35f), new Vector2(r - .06f, w * .3f) }, true, 18);
        for (int i = 0; Fine && i < 16; i++)
        {
            float a = i * Mathf.PI * 2f / 16f;
            float side = i % 2 == 0 ? 1f : -1f;
            Vector3 d = new Vector3(0f, Mathf.Cos(a), Mathf.Sin(a));
            m.Beam(atlasMat, Cell(Alloy), new Vector3(side * .025f, 0f, 0f) + d * .02f, d * (r - .058f), .004f, .004f);
        }
        m.Tube(atlasMat, Cell(Alloy), new Vector3(-.035f, 0f, 0f), new Vector3(.035f, 0f, 0f), .018f, .018f, 8);
    }

    static void WheelMesh(MK m, Car car, float r, float w)
    {
        if (car.Bicycle && !car.Electric) { SpokedWheel(m, r, w); return; }
        float rimR = car.Scooter || car.Electric ? r * .6f : r * .66f;
        Tyre(m, r, w, rimR);
        AlloyRim(m, rimR, w * .9f, car.Scooter || car.Electric ? 6 : 5, car.Scooter || car.Electric ? FrameDark : Alloy);
    }

    // ═════════════════════════ people ═════════════════════════
    // One body plan for walkers and riders, about 1.68 m: the hip centre at .90 when standing. All the parts use the
    // outfit material (its colour cells: shirt, trousers, skin, hair, shoes, helmet, dark).

    const float HipJointX = .09f, ThighLen = .43f, ShinLen = .40f, UpperArmLen = .29f, ForearmLen = .24f;
    static readonly Vector3 ShoulderOff = new Vector3(.19f, .50f, 0f);   // from the hip centre, standing
    static readonly Vector3 NeckOff = new Vector3(0f, .555f, .005f);

    // trousers round the hips and a shirt up to the neck, leaning by rot about the hip centre
    static void Torso(MK m, Material o, Vector3 hip, Quaternion rot)
    {
        Vector3 P(Vector3 p) => hip + rot * p;
        Vector3[] Ring(float y, float hw, float hd, float zc, float e = 2.6f)
            => ProcMesh.WaistRing(y, hw, hd, e, ProcMesh.D(14, 8), zc).Select(P).ToArray();
        m.Loft(o, OCell(Pants), new[] { Ring(-.12f, .15f, .1f, 0f), Ring(-.07f, .168f, .11f, -.005f), Ring(0f, .17f, .11f, -.008f),
            Ring(.06f, .158f, .1f, 0f), Ring(.1f, .148f, .094f, .002f) }, true, false);
        m.Loft(o, OCell(Shirt), new[] { Ring(.035f, .178f, .118f, 0f), Ring(.045f, .176f, .116f, 0f), Ring(.15f, .155f, .102f, .006f), Ring(.27f, .162f, .104f, .014f),
            Ring(.38f, .177f, .11f, .018f), Ring(.46f, .186f, .104f, .01f), Ring(.515f, .175f, .088f, 0f, 3f), Ring(.548f, .13f, .068f, 0f, 2.4f),
            Ring(.565f, .062f, .05f, .002f, 2f) }, false, true);
        // sleeves' shoulder caps
        foreach (int s in Sides)
            m.SuperBall(o, OCell(Shirt), P(new Vector3(s * (ShoulderOff.x - .02f), ShoulderOff.y - .02f, 0f)), new Vector3(.055f, .05f, .056f), 1f, 1f, rot, 10, 7);
    }

    enum HeadTop { ShortHair, Helmet }

    // neck, head with a face (nose, ears, eyes, brows), hair or a helmet; neckBase is where the neck leaves the shirt
    static void Head(MK m, Material o, Vector3 neckBase, Quaternion rot, HeadTop top)
    {
        Vector3 hc = neckBase + rot * new Vector3(0f, .165f, .012f);
        Vector3 H(float x, float y, float z) => hc + rot * new Vector3(x, y, z);
        m.Tube(o, OCell(Skin), neckBase - rot * new Vector3(0f, .02f, 0f), H(0f, -.07f, -.01f), .047f, .043f, 10);
        m.SuperBall(o, OCell(Skin), hc, new Vector3(.081f, .104f, .095f), .95f, .95f, rot, 16, 11);
        m.SuperBall(o, OCell(Skin), H(0f, -.05f, .008f), new Vector3(.064f, .055f, .068f), .9f, 1f, rot, 12, 8);
        if (Fine) m.SuperBall(o, OCell(Skin), H(0f, -.014f, .091f), new Vector3(.013f, .022f, .019f), .9f, 1f, rot * Quaternion.Euler(-12f, 0f, 0f), 8, 6);
        if (Fine) foreach (int s in Sides)
        {
            m.SuperBall(o, OCell(Skin), H(s * .08f, -.006f, -.004f), new Vector3(.012f, .026f, .019f), 1f, 1f, rot, 8, 6);
            m.SuperBall(o, OCell(Visor), H(s * .03f, .013f, .085f), new Vector3(.012f, .0075f, .006f), 1f, 1f, rot, 8, 5);
            if (top == HeadTop.ShortHair)
                m.SuperBall(o, OCell(Hair), H(s * .031f, .032f, .088f), new Vector3(.019f, .005f, .006f), .8f, .8f, rot * Quaternion.Euler(0f, 0f, s * -6f), 8, 4);
        }
        if (top == HeadTop.ShortHair)
        {
            m.SuperBall(o, OCell(Hair), H(0f, .04f, -.018f), new Vector3(.088f, .082f, .1f), .85f, .9f, rot * Quaternion.Euler(-22f, 0f, 0f), 16, 10);
            m.SuperBall(o, OCell(Hair), H(0f, -.012f, -.04f), new Vector3(.083f, .075f, .07f), .9f, .9f, rot, 12, 8);
        }
        else
        {
            // a three-quarter helmet sitting back off the face, with a short peak / visor in front
            m.SuperBall(o, OCell(Helmet), H(0f, .036f, -.02f), new Vector3(.116f, .11f, .124f), .8f, .85f, rot * Quaternion.Euler(-16f, 0f, 0f), 18, 11);
            m.SuperBall(o, OCell(Visor), H(0f, .045f, .1f), new Vector3(.095f, .03f, .03f), .6f, .7f, rot * Quaternion.Euler(-28f, 0f, 0f), 12, 6);
            foreach (int s in Sides) m.Tube(o, OCell(Visor), H(s * .075f, -.01f, .0f), H(s * .045f, -.1f, .03f), .006f, .006f, 4);
        }
    }

    // where the elbow goes: the bones a and b long, from s to w, bending towards hint
    static Vector3 Elbow(Vector3 s, Vector3 w, float a, float b, Vector3 hint)
    {
        Vector3 d = w - s; float len = Mathf.Clamp(d.magnitude, Mathf.Abs(a - b) + 1e-3f, (a + b) * .999f);
        Vector3 dir = d.normalized;
        float cosA = Mathf.Clamp((a * a + len * len - b * b) / (2f * a * len), -1f, 1f);
        Vector3 bend = Vector3.ProjectOnPlane(hint, dir).normalized;
        return s + dir * (a * cosA) + bend * (a * Mathf.Sqrt(1f - cosA * cosA));
    }

    // an arm in place from the shoulder to the hand (riders): short sleeve, bare forearm, a closed hand
    static void ArmTo(MK m, Material o, Vector3 shoulder, Vector3 hand, Vector3 hint)
    {
        Vector3 wrist = hand + (shoulder - hand).normalized * .06f;
        Vector3 el = Elbow(shoulder, wrist, UpperArmLen, ForearmLen, hint);
        Vector3 sleeveEnd = Vector3.Lerp(shoulder, el, .5f);
        m.Tube(o, OCell(Shirt), shoulder, sleeveEnd, .052f, .048f, 10);
        m.Tube(o, OCell(Skin), sleeveEnd, el, .04f, .036f, 8, false, true);
        m.Tube(o, OCell(Skin), el, wrist, .036f, .027f, 8);
        Vector3 f = (hand - wrist).normalized;
        m.SuperBall(o, OCell(Skin), hand, new Vector3(.03f, .045f, .04f), .7f, .8f, Quaternion.FromToRotation(Vector3.up, f), 10, 7);
    }

    // a leg in place (a seated scooter rider): thigh, knee, shin, a shoe at the ankle pointing along fwd
    static void LegTo(MK m, Material o, Vector3 hipJoint, Vector3 knee, Vector3 ankle, Vector3 fwd)
    {
        m.Tube(o, OCell(Pants), hipJoint, knee, .078f, .058f, 10, true, true);
        m.Tube(o, OCell(Pants), knee, ankle + (knee - ankle).normalized * .02f, .057f, .045f, 10);
        Shoe(m, o, ankle, fwd);
    }

    static void Shoe(MK m, Material o, Vector3 ankle, Vector3 fwd)
    {
        var rot = Quaternion.LookRotation(fwd, Vector3.up);
        m.SuperBall(o, OCell(Shoes), ankle + rot * new Vector3(0f, -.03f, .045f), new Vector3(.047f, .042f, .125f), .55f, .65f, rot, 12, 8);
        m.SuperBall(o, OCell(Visor), ankle + rot * new Vector3(0f, -.066f, .045f), new Vector3(.05f, .009f, .127f), .3f, .6f, rot, 12, 5);
    }

    // a seated rider on a two-wheeler: the torso leans forward from the hips to hands on the bars
    static void SeatedRider(MK m, Material o, Vector3 hip, float lean, Vector3 handL, Vector3 handR, HeadTop top)
    {
        var rot = Quaternion.Euler(lean, 0f, 0f);
        Torso(m, o, hip, rot);
        Head(m, o, hip + rot * NeckOff, Quaternion.Euler(lean * .25f - 4f, 0f, 0f), top);
        foreach (int s in Sides)
        {
            Vector3 sh = hip + rot * new Vector3(s * ShoulderOff.x, ShoulderOff.y - .03f, 0f);
            ArmTo(m, o, sh, s < 0 ? handL : handR, new Vector3(s * .6f, -1f, -.3f));
        }
    }

    // ═════════════════════════ two-wheelers ═════════════════════════

    static void ScooterBody(MK m, Material p, Material o)
    {
        // front: fork, fender, the front body (leg shield and nose), handlebar cover with the head lamp
        foreach (int s in Sides) m.Tube(atlasMat, Cell(FrameDark), new Vector3(s * .065f, .21f, .62f), new Vector3(s * .055f, .74f, .5f), .022f, .022f, 8);
        var fender = new List<Vector3>(); var fr = new List<float>();
        for (int i = 0; i <= 8; i++)
        {
            float a = Mathf.Lerp(-35f, 75f, i / 8f) * Mathf.Deg2Rad;
            fender.Add(new Vector3(0f, .21f + Mathf.Cos(a) * .27f, .62f + Mathf.Sin(a) * .27f)); fr.Add(.055f);
        }
        m.Path(p, Vector2.zero, fender, fr, 10);
        m.SuperBall(p, Vector2.zero, new Vector3(0f, .66f, .52f), new Vector3(.2f, .33f, .1f), .45f, .55f, Quaternion.Euler(-16f, 0f, 0f));
        m.SuperBall(p, Vector2.zero, new Vector3(0f, .6f, .6f), new Vector3(.13f, .25f, .07f), .5f, .6f, Quaternion.Euler(-22f, 0f, 0f));
        m.SuperBall(atlasMat, Cell(Amber), new Vector3(0f, .78f, .66f), new Vector3(.06f, .025f, .02f), .4f, .4f, Quaternion.Euler(-22f, 0f, 0f));
        m.SuperBall(p, Vector2.zero, new Vector3(0f, 1.03f, .5f), new Vector3(.2f, .065f, .12f), .5f, .6f, Quaternion.Euler(-8f, 0f, 0f));
        m.SuperBall(atlasMat, Cell(Lens), new Vector3(0f, 1.02f, .615f), new Vector3(.1f, .035f, .025f), .4f, .5f, Quaternion.Euler(-8f, 0f, 0f));
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, 1.085f, .47f), new Vector3(.09f, .02f, .055f), .4f, .5f, Quaternion.Euler(-20f, 0f, 0f));
        foreach (int s in Sides)
        {
            m.Tube(atlasMat, Cell(FrameDark), new Vector3(s * .17f, 1.06f, .5f), new Vector3(s * .27f, 1.075f, .48f), .014f, .014f, 6);
            m.Tube(atlasMat, Cell(Rubber), new Vector3(s * .25f, 1.075f, .48f), new Vector3(s * .34f, 1.08f, .475f), .019f, .019f, 8, false, true);
            m.Tube(atlasMat, Cell(Chrome), new Vector3(s * .2f, 1.09f, .47f), new Vector3(s * .25f, 1.3f, .44f), .007f, .007f, 5);
            m.SuperBall(atlasMat, Cell(Dark), new Vector3(s * .26f, 1.32f, .44f), new Vector3(.055f, .038f, .014f), .5f, .5f);
            m.SuperBall(atlasMat, Cell(Amber), new Vector3(s * .17f, 1.03f, .6f), new Vector3(.035f, .02f, .02f), .5f, .5f);
        }
        // floor board, the body under the seat, the seat, tail lamp, plate
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, .31f, .16f), new Vector3(.17f, .035f, .27f), .3f, .35f);
        var rings = new List<Vector3[]>();
        int n = ProcMesh.D(16, 6);
        for (int i = 0; i <= n; i++)
        {
            float z = Mathf.Lerp(.08f, -.9f, i / (float)n);
            float hw = ProcMesh.Curve(z, new Vector2(-.9f, .09f), new Vector2(-.75f, .16f), new Vector2(-.45f, .205f), new Vector2(-.15f, .2f), new Vector2(.08f, .15f));
            float y0 = ProcMesh.Curve(z, new Vector2(-.9f, .6f), new Vector2(-.7f, .46f), new Vector2(-.45f, .34f), new Vector2(.08f, .3f));
            float y1 = ProcMesh.Curve(z, new Vector2(-.9f, .7f), new Vector2(-.72f, .77f), new Vector2(-.4f, .79f), new Vector2(-.1f, .75f), new Vector2(.08f, .62f));
            rings.Add(ProcMesh.BodyRing(z, hw, y0, y1, 3.2f, ProcMesh.D(20, 10), .08f));
        }
        m.Loft(p, Vector2.zero, rings);
        m.SuperBall(atlasMat, Cell(Leather), new Vector3(0f, .825f, -.36f), new Vector3(.165f, .055f, .41f), .45f, .6f, Quaternion.Euler(3f, 0f, 0f));
        m.SuperBall(atlasMat, Cell(TailLens), new Vector3(0f, .67f, -.88f), new Vector3(.085f, .035f, .03f), .4f, .5f, Quaternion.Euler(-25f, 0f, 0f));
        m.Path(atlasMat, Cell(Chrome), new[] { new Vector3(-.17f, .8f, -.52f), new Vector3(-.17f, .8f, -.78f), new Vector3(0f, .8f, -.86f), new Vector3(.17f, .8f, -.78f), new Vector3(.17f, .8f, -.52f) },
            new[] { .013f, .013f, .013f, .013f, .013f }, 6);
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, .5f, -.86f), new Vector3(.22f, .14f, .02f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, .5f, -.872f), new Vector3(.2f, .12f, .01f));
        // engine unit (left), muffler (right), rear mudguard
        m.SuperBall(atlasMat, Cell(Alloy), new Vector3(-.1f, .29f, -.42f), new Vector3(.07f, .1f, .28f), .5f, .6f);
        m.Path(atlasMat, Cell(FrameDark), new[] { new Vector3(.1f, .22f, -.2f), new Vector3(.16f, .3f, -.45f), new Vector3(.17f, .35f, -.78f) }, new[] { .035f, .055f, .055f }, 10);
        m.Tube(atlasMat, Cell(Chrome), new Vector3(.17f, .35f, -.78f), new Vector3(.17f, .36f, -.84f), .03f, .028f, 8);
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, .48f, -.7f), new Vector3(.12f, .03f, .3f), Quaternion.Euler(25f, 0f, 0f));

        // rider: helmeted, thighs on the seat, feet on the floor board
        Vector3 hip = new Vector3(0f, .95f, -.36f);
        SeatedRider(m, o, hip, 10f, new Vector3(-.3f, 1.08f, .47f), new Vector3(.3f, 1.08f, .47f), HeadTop.Helmet);
        foreach (int s in Sides)
            LegTo(m, o, hip + new Vector3(s * HipJointX, -.02f, .02f), new Vector3(s * .16f, .93f, .08f), new Vector3(s * .15f, .42f, .15f), Vector3.forward);
    }

    // round frame tubes for the bicycles
    static void Frame(MK m, Material p, Vector3 a, Vector3 b, float r) => m.Tube(p, Vector2.zero, a, b, r, r, 8);
    static void Frame(MK m, Material p, Vector2 uvc, Vector3 a, Vector3 b, float r) => m.Tube(p, uvc, a, b, r, r, 8);

    static void BicycleBody(MK m, Material p, Material o)
    {
        Vector3 bb = BikeCrank, seat = new Vector3(0f, .83f, -.2f), h0 = new Vector3(0f, .66f, .43f), h1 = new Vector3(0f, .9f, .37f);
        const float axleY = .33f, rearZ = -.52f, frontZ = .53f;
        // step-through frame: a curved down tube, the seat tube, head tube; stays and fork
        m.Path(p, Vector2.zero, new[] { bb, new Vector3(0f, .36f, .06f), new Vector3(0f, .48f, .22f), h0 }, new[] { .024f, .024f, .024f, .024f }, 8);
        Frame(m, p, bb, seat, .02f);
        Frame(m, p, h0, h1, .023f);
        foreach (int s in Sides)
        {
            Frame(m, p, new Vector3(s * .035f, bb.y, bb.z), new Vector3(s * .06f, axleY, rearZ), .011f);
            Frame(m, p, new Vector3(s * .03f, seat.y - .03f, seat.z), new Vector3(s * .06f, axleY, rearZ), .01f);
            m.Path(p, Vector2.zero, new[] { new Vector3(s * .03f, h0.y, h0.z), new Vector3(s * .05f, .45f, .5f), new Vector3(s * .055f, axleY, frontZ) }, new[] { .013f, .012f, .011f }, 6);
            Frame(m, atlasMat, Cell(Alloy), new Vector3(s * .065f, .73f, -.58f), new Vector3(s * .065f, axleY, rearZ), .007f);
        }
        // chain guard (right), chain ring, saddle, bars, basket, rack, lamp, reflector
        m.SuperBall(p, Vector2.zero, new Vector3(.085f, bb.y + .01f, -.25f), new Vector3(.012f, .07f, .3f), .5f, .5f);
        m.Revolve(atlasMat, Cell(Alloy), new Vector3(.07f, bb.y, bb.z), new[] { new Vector2(.08f, -.004f), new Vector2(.1f, 0f), new Vector2(.08f, .004f) }, true, 16);
        Frame(m, atlasMat, Cell(Alloy), seat, new Vector3(0f, .95f, -.24f), .013f);
        m.SuperBall(atlasMat, Cell(Leather), new Vector3(0f, .985f, -.25f), new Vector3(.095f, .035f, .14f), .5f, .7f);
        m.Path(atlasMat, Cell(Alloy), new[] { h1, new Vector3(0f, 1f, .32f) }, new[] { .014f, .014f }, 6);
        m.Path(atlasMat, Cell(Alloy), new[] { new Vector3(-.27f, 1.0f, .24f), new Vector3(-.15f, 1.01f, .31f), new Vector3(.15f, 1.01f, .31f), new Vector3(.27f, 1.0f, .24f) },
            new[] { .011f, .011f, .011f, .011f }, 6);
        foreach (int s in Sides) m.Tube(atlasMat, Cell(Rubber), new Vector3(s * .22f, 1.0f, .27f), new Vector3(s * .29f, .995f, .22f), .016f, .016f, 6, false, true);
        Basket(m, new Vector3(0f, .86f, .59f), new Vector3(.34f, .22f, .26f));
        m.SuperBall(atlasMat, Cell(Lens), new Vector3(0f, .9f, .45f), new Vector3(.035f, .03f, .03f), .6f, .7f);
        m.Box(atlasMat, Cell(Alloy), new Vector3(0f, .74f, -.44f), new Vector3(.15f, .015f, .3f));
        m.SuperBall(atlasMat, Cell(TailLens), new Vector3(0f, .72f, -.6f), new Vector3(.04f, .02f, .01f), .5f, .5f);

        // rider (no helmet, as most riders here): the legs are separate (BikeRig) so they can pedal
        SeatedRider(m, o, new Vector3(0f, 1.05f, -.25f), 16f, new Vector3(-.27f, 1.01f, .25f), new Vector3(.27f, 1.01f, .25f), HeadTop.ShortHair);
    }

    // a wire basket: a floor and four sides of thin bars
    static void Basket(MK m, Vector3 c, Vector3 size)
    {
        Vector3 h = size / 2f;
        m.Box(atlasMat, Cell(Alloy), c - new Vector3(0f, h.y, 0f), new Vector3(size.x, .008f, size.z));
        for (int i = 0; Fine && i <= 4; i++)
        {
            float x = Mathf.Lerp(-h.x, h.x, i / 4f), z = Mathf.Lerp(-h.z, h.z, i / 4f);
            foreach (int s in Sides)
            {
                m.Box(atlasMat, Cell(Alloy), c + new Vector3(x, 0f, s * h.z), new Vector3(.005f, size.y, .005f));
                m.Box(atlasMat, Cell(Alloy), c + new Vector3(s * h.x, 0f, z), new Vector3(.005f, size.y, .005f));
            }
        }
        foreach (float y in new[] { 0f, h.y })
            foreach (int s in Sides)
            {
                m.Box(atlasMat, Cell(Alloy), c + new Vector3(0f, y, s * h.z), new Vector3(size.x, .008f, .008f));
                m.Box(atlasMat, Cell(Alloy), c + new Vector3(s * h.x, y, 0f), new Vector3(.008f, .008f, size.z));
            }
    }

    static void EBikeBody(MK m, Material p, Material o)
    {
        Vector3 bb = BikeCrank, seat = new Vector3(0f, .83f, -.22f), head0 = new Vector3(0f, .6f, .41f), head1 = new Vector3(0f, .92f, .35f);
        const float axleY = .25f, rearZ = -.55f, frontZ = .55f, wheelR = .25f;
        // a thick low step-through frame (an oval tube), head tube, seat tube; battery under the saddle
        m.Path(p, Vector2.zero, new[] { head0, new Vector3(0f, .42f, .3f), new Vector3(0f, .31f, .12f), bb + new Vector3(0f, .03f, -.02f) }, new[] { .045f, .048f, .048f, .045f }, 10);
        Frame(m, p, head0, head1, .035f);
        Frame(m, p, bb, seat, .025f);
        m.SuperBall(p, Vector2.zero, new Vector3(0f, .55f, -.2f), new Vector3(.08f, .13f, .13f), .35f, .4f, Quaternion.Euler(-18f, 0f, 0f));
        m.SuperBall(atlasMat, Cell(Dark), new Vector3(0f, .55f, -.2f), new Vector3(.083f, .02f, .133f), .3f, .4f, Quaternion.Euler(-18f, 0f, 0f));
        foreach (int s in Sides)
        {
            Frame(m, p, new Vector3(s * .04f, bb.y, bb.z - .04f), new Vector3(s * .07f, axleY, rearZ), .014f);
            Frame(m, p, new Vector3(s * .035f, .7f, -.28f), new Vector3(s * .07f, axleY, rearZ), .013f);
            Frame(m, atlasMat, Cell(Alloy), new Vector3(s * .04f, head0.y, head0.z), new Vector3(s * .06f, axleY, frontZ), .016f);
            Frame(m, atlasMat, Cell(Alloy), new Vector3(s * .085f, .77f, -.66f), new Vector3(s * .075f, axleY + .02f, rearZ), .008f);
        }
        // mudguards over both wheels
        foreach (var (z, from, to) in new[] { (frontZ, -25f, 95f), (rearZ, 20f, -115f) })
        {
            var arc = new List<Vector3>(); var rad = new List<float>();
            for (int i = 0; i <= 9; i++)
            {
                float a = Mathf.Lerp(from, to, i / 9f) * Mathf.Deg2Rad;
                arc.Add(new Vector3(0f, axleY + Mathf.Cos(a) * (wheelR + .04f), z + Mathf.Sin(a) * (wheelR + .04f))); rad.Add(.04f);
            }
            m.Path(p, Vector2.zero, arc, rad, 8);
        }
        m.SuperBall(p, Vector2.zero, new Vector3(.085f, bb.y + .01f, -.28f), new Vector3(.012f, .065f, .26f), .5f, .5f);
        m.Revolve(atlasMat, Cell(Alloy), new Vector3(.07f, bb.y, bb.z), new[] { new Vector2(.07f, -.004f), new Vector2(.09f, 0f), new Vector2(.07f, .004f) }, true, 16);
        Frame(m, atlasMat, Cell(Alloy), seat, new Vector3(0f, .95f, -.24f), .015f);
        m.SuperBall(atlasMat, Cell(Leather), new Vector3(0f, .985f, -.25f), new Vector3(.11f, .042f, .16f), .45f, .6f);
        m.Path(atlasMat, Cell(Alloy), new[] { head1, new Vector3(0f, 1f, .32f) }, new[] { .016f, .016f }, 6);
        m.Tube(atlasMat, Cell(Alloy), new Vector3(-.26f, 1.01f, .31f), new Vector3(.26f, 1.01f, .31f), .012f, .012f, 6);
        foreach (int s in Sides)
        {
            m.Tube(atlasMat, Cell(Rubber), new Vector3(s * .2f, 1.01f, .31f), new Vector3(s * .29f, 1.01f, .3f), .018f, .018f, 6, false, true);
            m.Tube(atlasMat, Cell(Alloy), new Vector3(s * .2f, 1.02f, .31f), new Vector3(s * .27f, 1.22f, .3f), .006f, .006f, 4);
            m.SuperBall(atlasMat, Cell(Dark), new Vector3(s * .28f, 1.24f, .3f), new Vector3(.05f, .033f, .012f), .5f, .5f);
        }
        Basket(m, new Vector3(0f, .83f, .6f), new Vector3(.34f, .2f, .25f));
        m.SuperBall(atlasMat, Cell(Lens), new Vector3(0f, .9f, .45f), new Vector3(.06f, .04f, .03f), .5f, .6f);
        m.Box(atlasMat, Cell(Alloy), new Vector3(0f, .78f, -.62f), new Vector3(.2f, .018f, .34f));
        m.SuperBall(atlasMat, Cell(TailLens), new Vector3(0f, .74f, -.8f), new Vector3(.05f, .025f, .015f), .5f, .5f);
        m.Box(atlasMat, Cell(Dark), new Vector3(0f, .63f, -.78f), new Vector3(.17f, .11f, .015f));
        m.Box(atlasMat, Cell(Plate), new Vector3(0f, .63f, -.79f), new Vector3(.15f, .09f, .01f));

        SeatedRider(m, o, new Vector3(0f, 1.05f, -.25f), 12f, new Vector3(-.27f, 1.02f, .29f), new Vector3(.27f, 1.02f, .29f), HeadTop.Helmet);
    }

    // bicycle crank centre (bottom bracket) and the rider's hips: BikeRig and the frame share them
    static readonly Vector3 BikeCrank = new Vector3(0f, .29f, -.04f);
    const float BikeHipY = .99f, BikeHipZ = -.25f, BikeHipX = .1f;

    // crank with pedals, and the rider's legs (thigh at the hip, shin at the knee) that TrafficVehicle bends onto the pedals
    static void BikeRig(Transform root, TrafficVehicle tv, List<TrafficColorSlot> slots, bool electric)
    {
        var o = outfits[0];
        float cr = tv.crankRadius, tl = tv.thighLength, sl = tv.shinLength;
        tv.crank = LodObj("Crank", root, cm =>
        {
            cm.Tube(atlasMat, Cell(Alloy), new Vector3(-.09f, 0f, 0f), new Vector3(.09f, 0f, 0f), .014f, .014f, 8);
            foreach (int s in Sides)   // left arm points down at rest (leg 0), right arm up (leg 1)
            {
                float y = s < 0 ? -cr : cr;
                cm.Tube(atlasMat, Cell(Alloy), new Vector3(s * .09f, 0f, 0f), new Vector3(s * .09f, y, 0f), .012f, .01f, 6);
                cm.SuperBall(atlasMat, Cell(Dark), new Vector3(s * .14f, y, 0f), new Vector3(.045f, .012f, .035f), .3f, .4f, null, 8, 4);
            }
        }, BikeCrank).transform;

        Action<MK> thigh = m => m.Tube(o, OCell(Pants), Vector3.zero, new Vector3(0f, -tl, 0f), .078f, .058f, 10, true, true);
        Action<MK> shin = m =>
        {
            m.Tube(o, OCell(Pants), Vector3.zero, new Vector3(0f, -sl + .06f, 0f), .057f, .045f, 10);
            Shoe(m, o, new Vector3(0f, -sl + .06f, 0f), Vector3.forward);
        };
        var thL = LodObj("ThighL", root, thigh, new Vector3(-BikeHipX, BikeHipY, BikeHipZ));
        var shL = LodObj("ShinL", thL.transform, shin, new Vector3(0f, -tl, 0f));
        var thR = CopyLod("ThighR", root, thL, new Vector3(BikeHipX, BikeHipY, BikeHipZ));
        var shR = CopyLod("ShinR", thR.transform, shL, new Vector3(0f, -tl, 0f));
        tv.thighs = new[] { thL.transform, thR.transform };
        tv.shins = new[] { shL.transform, shR.transform };
        if (electric) tv.RestFeet();   // feet resting on level pedals
        else tv.SpinWheels(0f);        // legs onto the pedals in the saved prefab
    }

    static GameObject CopyMeshObj(string name, Transform parent, Mesh mesh, MeshRenderer like, Vector3 localPos)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterials = like.sharedMaterials;
        mr.shadowCastingMode = like.shadowCastingMode;
        return go;
    }

    // ═════════════════════════ the vehicle table ═════════════════════════

    // How often each kind appears (小組決定 2026/12/8): bicycles and e-bikes together most, then scooters, cars (all four
    // kinds together) least. TrafficSystem gives each kind its share of the vehicles exactly (not at random).
    //   bicycle .20 + e-bike .20 = .40 · scooter .35 · cars .25 (sedan .11, SUV .06, taxi .04, small truck .04)
    static IEnumerable<Car> Cars()
    {
        (Vector3, float, float)[] Four(float x, float y, float zf, float zr, float r, float w) =>
            new[] { (new Vector3(-x, y, zf), r, w), (new Vector3(x, y, zf), r, w), (new Vector3(-x, y, zr), r, w), (new Vector3(x, y, zr), r, w) };

        yield return new Car
        {
            Name = "Car_Sedan", L = 4.55f, W = 1.8f, H = 1.46f, Weight = .11f, Body = (m, p) => SedanBody(m, p, false),
            Wheels = Four(.775f, .31f, 1.38f, -1.38f, .31f, .21f),
            Brake = new[] { new Vector3(-.7f, .8f, -2.22f), new Vector3(.7f, .8f, -2.22f) },
            BrakeSize = new Vector3(.3f, .08f, .05f),
            BlinkL = new[] { new Vector3(-.8f, .64f, 2.17f), new Vector3(-.85f, .8f, -2.07f) },
        };
        yield return new Car
        {
            Name = "Car_Taxi", L = 4.55f, W = 1.8f, H = 1.63f, Weight = .04f, Paint = taxiYellow, Body = (m, p) => SedanBody(m, p, true),
            Wheels = Four(.775f, .31f, 1.38f, -1.38f, .31f, .21f),
            Brake = new[] { new Vector3(-.7f, .8f, -2.22f), new Vector3(.7f, .8f, -2.22f) },
            BrakeSize = new Vector3(.3f, .08f, .05f),
            BlinkL = new[] { new Vector3(-.8f, .64f, 2.17f), new Vector3(-.85f, .8f, -2.07f) },
        };
        yield return new Car
        {
            Name = "Car_SUV", L = 4.65f, W = 1.86f, H = 1.72f, Weight = .06f, Body = SuvBody,
            Wheels = Four(.795f, .35f, 1.45f, -1.45f, .35f, .24f),
            Brake = new[] { new Vector3(-.73f, .96f, -2.27f), new Vector3(.73f, .96f, -2.27f) },
            BrakeSize = new Vector3(.3f, .08f, .05f),
            BlinkL = new[] { new Vector3(-.83f, .82f, 2.22f), new Vector3(-.88f, .96f, -2.12f) },
        };
        yield return new Car
        {
            Name = "Truck_Light", L = 4.8f, W = 1.72f, H = 2f, Weight = .04f, Body = TruckBody,
            Wheels = Four(.72f, .3f, 1.66f, -1.5f, .3f, .2f),   // front axle under the cab seats
            Brake = new[] { new Vector3(-.7f, .72f, -2.39f), new Vector3(.7f, .72f, -2.39f) },
            BrakeSize = new Vector3(.2f, .1f, .03f),
            BlinkL = new[] { new Vector3(-.78f, .86f, 2.35f), new Vector3(-.82f, .72f, -2.38f) },
        };
        yield return new Car
        {
            Name = "Scooter_Rider", L = 1.85f, W = .72f, H = 1.75f, Weight = .35f, Scooter = true, Body = (m, p) => ScooterBody(m, p, outfits[0]),
            Wheels = new[] { (new Vector3(0f, .21f, .62f), .21f, .11f), (new Vector3(0f, .21f, -.62f), .21f, .11f) },
            Brake = new[] { new Vector3(0f, .67f, -.9f) },
            BrakeSize = new Vector3(.17f, .06f, .03f),
            BlinkL = new[] { new Vector3(-.17f, 1.03f, .61f), new Vector3(-.15f, .66f, -.86f) },
            BlinkSize = new Vector3(.05f, .04f, .04f),
        };
        yield return new Car
        {
            Name = "Bicycle_Rider", L = 1.75f, W = .6f, H = 1.8f, Weight = .20f, Bicycle = true, MaxSpeed = 4.5f,   // ≈ 16 km/h
            Body = (m, p) => BicycleBody(m, p, outfits[0]),
            Wheels = new[] { (new Vector3(0f, .33f, .53f), .33f, .035f), (new Vector3(0f, .33f, -.52f), .33f, .035f) },
            Brake = new Vector3[0],
            BlinkL = new Vector3[0],
        };
        yield return new Car
        {
            Name = "EBike_Rider", L = 1.65f, W = .64f, H = 1.8f, Weight = .20f, Bicycle = true, Electric = true, MaxSpeed = 6.5f,   // ≈ 23 km/h (limit 25)
            Body = (m, p) => EBikeBody(m, p, outfits[0]),
            Wheels = new[] { (new Vector3(0f, .25f, .55f), .25f, .065f), (new Vector3(0f, .25f, -.55f), .25f, .065f) },
            Brake = new[] { new Vector3(0f, .74f, -.82f) },
            BrakeSize = new Vector3(.1f, .05f, .02f),
            BlinkL = new Vector3[0],
        };
    }

    // ═════════════════════════ pedestrian ═════════════════════════

    // Parts that move are their own objects, each pivoting at its joint: Model (the whole body, bobs as they walk) →
    // Body (pelvis, torso, head), HairLong, LegL/R (hip) → ShinL/R (knee), ArmL/R (shoulder) → ForeL/R (elbow).
    static GameObject BuildPedestrian()
    {
        var o = outfits[0];
        var root = new GameObject("Pedestrian");
        try
        {
            var ped = root.AddComponent<Pedestrian>();
            var rb = root.AddComponent<Rigidbody>();
            rb.isKinematic = true; rb.useGravity = false;
            var col = root.AddComponent<CapsuleCollider>();
            col.radius = .25f; col.height = 1.7f; col.center = new Vector3(0f, .85f, 0f);

            var model = new GameObject("Model").transform;
            model.SetParent(root.transform, false);
            const float hipY = .90f;
            Vector3 hip = new Vector3(0f, hipY, 0f);

            StartLods();
            var bodyGo = LodObj("Body", model, m =>
            {
                Torso(m, o, hip, Quaternion.identity);
                Head(m, o, hip + NeckOff, Quaternion.Euler(-3f, 0f, 0f), HeadTop.ShortHair);
            }, Vector3.zero);

            // long hair over the back and the sides (shown on some people)
            Vector3 hc = hip + NeckOff + new Vector3(0f, .165f, .012f);
            ped.hairLong = LodObj("HairLong", model, m =>
            {
                m.SuperBall(o, OCell(Hair), hc + new Vector3(0f, -.085f, -.062f), new Vector3(.088f, .15f, .05f), .7f, .8f, Quaternion.Euler(8f, 0f, 0f), 12, 9);
                foreach (int s in Sides)
                    m.SuperBall(o, OCell(Hair), hc + new Vector3(s * .072f, -.05f, -.012f), new Vector3(.024f, .1f, .06f), .7f, .8f, Quaternion.Euler(4f, 0f, 0f), 8, 7);
            }, Vector3.zero);

            // legs: thigh at the hip joint, shin at the knee, the shoe flat on the ground standing
            float ankle = -(hipY - ThighLen) + .075f;   // from the knee down to the ankle, shoes on the ground
            var legL = LodObj("LegL", model, m => m.Tube(o, OCell(Pants), new Vector3(0f, .03f, 0f), new Vector3(0f, -ThighLen, 0f), .08f, .058f, 10, true, true),
                new Vector3(-HipJointX, hipY, 0f));
            var shinL = LodObj("ShinL", legL.transform, m =>
            {
                m.Tube(o, OCell(Pants), Vector3.zero, new Vector3(0f, -ShinLen + .02f, 0f), .057f, .046f, 10);
                Shoe(m, o, new Vector3(0f, ankle, 0f), Vector3.forward);
            }, new Vector3(0f, -ThighLen, 0f));
            var legR = CopyLod("LegR", model, legL, new Vector3(HipJointX, hipY, 0f));
            var shinR = CopyLod("ShinR", legR.transform, shinL, new Vector3(0f, -ThighLen, 0f));

            // arms: short sleeve and bare upper arm at the shoulder, forearm and hand at the elbow
            Vector3 shoulder = hip + ShoulderOff - new Vector3(0f, .015f, 0f);
            var armL = LodObj("ArmL", model, m =>
            {
                m.Tube(o, OCell(Shirt), Vector3.zero, new Vector3(0f, -.15f, 0f), .053f, .048f, 10);
                m.Tube(o, OCell(Skin), new Vector3(0f, -.15f, 0f), new Vector3(0f, -UpperArmLen, 0f), .04f, .035f, 8, false, true);
            }, new Vector3(-shoulder.x, shoulder.y, 0f));
            var foreL = LodObj("ForeL", armL.transform, m =>
            {
                m.Tube(o, OCell(Skin), Vector3.zero, new Vector3(0f, -ForearmLen, 0f), .035f, .027f, 8);
                m.SuperBall(o, OCell(Skin), new Vector3(0f, -ForearmLen - .055f, .005f), new Vector3(.024f, .058f, .04f), .7f, .8f, null, 10, 7);
                if (Fine) m.SuperBall(o, OCell(Skin), new Vector3(0f, -ForearmLen - .035f, .035f), new Vector3(.014f, .03f, .014f), .9f, .9f, Quaternion.Euler(20f, 0f, 0f), 6, 5);
            }, new Vector3(0f, -UpperArmLen, 0f));
            var armR = CopyLod("ArmR", model, armL, new Vector3(shoulder.x, shoulder.y, 0f));
            var foreR = CopyLod("ForeR", armR.transform, foreL, new Vector3(0f, -UpperArmLen, 0f));
            // arms hang a little out from the body
            armL.transform.localRotation = Quaternion.Euler(0f, 0f, -4f);
            armR.transform.localRotation = Quaternion.Euler(0f, 0f, 4f);
            FinishLods(root);

            ped.model = model;
            ped.legL = legL.transform; ped.legR = legR.transform; ped.shinL = shinL.transform; ped.shinR = shinR.transform;
            ped.armL = armL.transform; ped.armR = armR.transform; ped.foreL = foreL.transform; ped.foreR = foreR.transform;
            ped.colorSlots = Slots(root, null, TrafficPalette.Outfit).ToArray();
            return PrefabUtility.SaveAsPrefabAsset(root, $"{PrefabDir}/Pedestrian.prefab");
        }
        finally { Object.DestroyImmediate(root); }
    }
}
