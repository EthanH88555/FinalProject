using TMPro;
using UnityEditor;
using UnityEngine;

public static partial class CsieFacadeBuilder
{
    const float LobbyDepth = 2.5f;
    static Material mRose;
    static readonly float[] PorticoPiers = { 19.55f, 24.46f, 32.54f, 37.45f };

    // Narrow vertical tiles in a straight bond on the east elevation.
    static Color DrawFrontTile(int x, int y, int size)
    {
        int col = x * 32 / size, row = y * 8 / size;
        float variation = .95f + .09f * Hash(col, row) + .025f * Hash(x, y);
        if (x % (size / 32) == 0 || y % (size / 8) < 2) variation *= .77f;
        return new Color(.69f, .55f, .49f) * variation;
    }

    static void FrontEntrance(MeshBuilder mb, Mesh mesh, Role[] roles, Matrix4x4 toRoot)
    {
        // Follow the model's actual openings so the side windows and AC units stay clear.
        var vertices = mesh.vertices;
        for (int sm = 0; sm < roles.Length; sm++)
        {
            if (roles[sm] != Role.Brick) continue;
            var indices = mesh.GetTriangles(sm);
            Vector3 V(int i) => toRoot.MultiplyPoint3x4(vertices[indices[i]]);
            for (int i = 0; i < indices.Length; i += 3)
            {
                var a = V(i); var b = V(i + 1); var c = V(i + 2);
                if (a.x > 89.95f && Mathf.Abs(b.x-a.x) < .001f && Mathf.Abs(c.x-a.x) < .001f
                    && Vector3.Cross(b-a,c-a).x > 0) mb.TileFace(a,b,c);
            }
        }

        // From the street, u runs left to right (model +z), depth towards the viewer (+x).
        void Box(int mat, float u0, float u1, float bottom, float top, float back, float front)
            => mb.Box(mat, new(back, bottom, u0), new(front, top, u1));

        // Two-storey arcade. The original pair of shafts already has mesh collision.
        foreach (float u in PorticoPiers)
        {
            void Shaft(float radius, float bottom, float top, int mat)
            {
                Vector3 P(float angle) => new(89.955f + radius * Mathf.Cos(angle), bottom, u + radius * Mathf.Sin(angle));
                Vector3 rise = Vector3.up * (top - bottom);
                for (int i = 0; i < 32; i++)
                {
                    var p = P(i * Mathf.PI / 16); var q = P((i+1) * Mathf.PI / 16);
                    mb.Quad(mat, p, p+rise, q+rise, q, Vector3.Cross(Vector3.up, q-p).normalized);
                }
            }
            Shaft(.47f, GroundFloor, 1.16f, SubTrim);
            Shaft(.47f, 1.16f, 6.34f, SubPaper);
            Shaft(.47f, 6.34f, 6.91f, SubTrim);
        }
        // Put end caps beyond the original wall planes at z 19 / 38 to prevent depth fighting.
        Box(SubTrim, 18.96f, 38.04f, 6.83f, 7.15f, 86.35f, 90.45f);
        Box(SubBand, 18.96f, 38.04f, 3.55f, 4.69f, 89.48f, 90.14f);
        // A separate projecting concrete lip meets the band at its underside, without intersecting it.
        Box(SubTrim, 18.96f, 38.04f, 3.30f, 3.55f, 86.35f, 90.24f);
        Box(SubFrame, 18.96f, 38.04f, 4.68f, 4.77f, 89.47f, 90.165f);
        Box(SubFrame, 18.96f, 38.04f, 5.03f, 5.09f, 90.08f, 90.15f);

        // The two small portico-side windows had glass coplanar with their wall openings.
        foreach (float face in new[] { 18.96f, 19.116f, 37.884f, 38.04f })
        {
            float outside = face == 18.96f || face == 37.884f ? -.02f : .02f;
            mb.Box(SubGlass,new Vector3(84.888f,1.85f,face-.009f),new Vector3(87.372f,2.65f,face+.009f));
            foreach (float x in new[] { 84.888f,87.372f })
                mb.Box(SubFrame,new Vector3(x-.025f,1.825f,face+outside-.008f),new Vector3(x+.025f,2.675f,face+outside+.008f));
            foreach (float y in new[] { 1.85f,2.65f })
                mb.Box(SubFrame,new Vector3(84.863f,y-.025f,face+outside-.008f),new Vector3(87.397f,y+.025f,face+outside+.008f));
        }
        for (int i = 0; i <= 16; i++)
        {
            float u = 19 + i * 19f / 16;
            Box(SubFrame, u-.022f, u+.022f, 4.51f, 5.04f, 90.09f, 90.18f);
        }

        foreach (float u in new[]{19f, 33.25f})
        {
            Box(SubGlass, u, u+4.75f, 4.76f, 6.83f, 90.02f, 90.04f);
            for (int i = 1; i < 6; i++)
                Box(SubFrame, u+i*.79f-.03f, u+i*.79f+.03f, 4.76f, 6.83f, 90.04f, 90.07f);
        }

        // Recessed glazing, central double doors and a wall-mounted notice case.
        const float lobby = 88.965f - LobbyDepth;
        Box(SubGlass, 23.8f, 33.2f, GroundFloor, 7.18f, lobby, lobby+.03f);
        for (int i = -5; i <= 5; i++)
        {
            float u = 28.5f + i * .93f;
            Box(SubFrame, u-.04f, u+.04f, GroundFloor, 7.18f, lobby+.03f, lobby+.12f);
        }
        foreach (float y in new[]{.73f, 3.04f, 5.95f})
            Box(SubFrame, 23.8f, 33.2f, y, y+.09f, lobby+.03f, lobby+.125f);
        foreach (float u in new[]{28.37f, 28.63f})
            Box(SubPipe, u-.02f, u+.02f, 1.49f, 2.13f, lobby+.04f, lobby+.21f);
        Box(SubBand, 24, 26.45f, GroundFloor, 3.54f, lobby+.12f, lobby+.16f);
        Box(SubFrame, 24.13f, 26.32f, 1.48f, 2.52f, lobby+.16f, lobby+.25f);
        for (int i = 0; i < 5; i++)
            Box(i == 3 ? SubPoster : SubPaper, 24.2f+i*.42f, 24.57f+i*.42f, 1.61f, 2.41f, lobby+.25f, lobby+.26f);

        // The sign occupies the spandrel between the two rows of shaded windows.
        foreach (var (bottom, top) in new[]{(7.85f,10.6f), (12.4f,14.05f), (15.55f,17.65f)})
        {
            Box(SubGlass, 25.15f, 31.85f, bottom, top, 89.61f, 89.65f);
            for (int i = 0; i <= 8; i++)
            {
                float u = 25.18f + i * .83f;
                Box(SubFrame, u-.031f, u+.031f, bottom, top, 89.65f, 89.76f);
                if (i >= 4 && i < 8)
                    Box(SubCurtain, u+.03f, u+.80f, bottom, top-.38f, 89.65f, 89.68f);
            }
            Box(SubFrame, 25.15f, 31.85f, top-.42f, top-.36f, 89.66f, 89.76f);
            Box(SubTrim, 25.14f, 31.86f, top-.27f, top+.025f, 89.7f, 90.48f);
        }
        // The original scene lettering remains behind this new sign face.
        Box(SubRose, 25.14f, 31.86f, 10.59f, 12.405f, 90.36f, 90.59f);
        Box(SubRose, 25.14f, 31.86f, 14.04f, 15.55f, 89.68f, 90.31f);
        foreach (float u in new[]{23.76f,31.83f})
            Box(SubRose, u, u+1.41f, 6.9f, 19.12f, 90.15f, 90.68f);

        DiamondCrown(mb, new Vector3(90.51f,0,28.5f), Vector3.forward, Vector3.right, 4.74f);
        DiamondCrown(mb, new Vector3(27,0,-.48f), Vector3.right, Vector3.back, 4.23f);
        ElectricalHall(mb);
    }

    static void FrontLetters(Transform root)
    {
        const string label = "資工館";
        var font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>("Assets/Fonts/kaiu SDF.asset");
        if (!font || !font.HasCharacters(label)) throw new System.Exception("資工館正門字型缺字");
        foreach (bool shadow in new[]{true, false})
        {
            var go = new GameObject(shadow ? "館名陰影" : label, typeof(RectTransform));
            go.transform.SetParent(root, false);
            var text = go.AddComponent<TextMeshPro>();
            text.font = font;
            text.fontSize = 11.5f;
            text.text = label;
            text.characterSpacing = 45;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = shadow ? new Color(.2f,.13f,.08f) : new Color(1f,.89f,.56f);
            text.rectTransform.sizeDelta = new Vector2(6.4f,1.6f);
            text.rectTransform.localRotation = Quaternion.Euler(0,-90,0);
            text.rectTransform.localPosition = shadow ? new Vector3(90.61f,11.43f,28.54f) : new Vector3(90.66f,11.49f,28.5f);
            text.ForceMeshUpdate(true);
        }
    }

    static void FrontColumns(Transform root)
    {
        foreach (float u in new[]{ PorticoPiers[0], PorticoPiers[3] })
        {
            var column = new GameObject("正門圓柱_" + u);
            column.transform.SetParent(root, false);
            column.transform.localPosition = new Vector3(89.955f, (GroundFloor+6.91f)/2, u);
            var collider = column.AddComponent<CapsuleCollider>();
            collider.radius = .47f;
            collider.height = 6.91f-GroundFloor+.94f;
        }
    }
}
