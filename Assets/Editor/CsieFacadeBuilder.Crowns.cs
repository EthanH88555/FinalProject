using TMPro;
using UnityEngine;

public static partial class CsieFacadeBuilder
{
    const string HallName = "電通館";
    static Material mEnamel, mCrownGlass;

    // A five-sided gable with a true opening. Both elevations use the same section,
    // oriented by the local horizontal and outward axes of each doorway.
    static void DiamondCrown(MeshBuilder mb, Vector3 centre, Vector3 right, Vector3 front, float half)
    {
        Vector3 P(float u, float y, float depth) => centre + right*u + Vector3.up*y - front*depth;
        const float middle = 20.21f, aperture = 2.03f, depth = 2.46f;
        void Panel(int mat, Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal)
            => mb.Quad(mat,a,b,c,d,normal.normalized);

        foreach (int sign in new[]{-1,1})
        {
            var outside = right * sign;
            var rear = -front * depth;
            var basePoint = P(0,17.64f,0);
            var foot = P(sign*half,17.64f,0);
            var shoulder = P(sign*half,19.55f,0);
            var ridge = P(0,22.98f,0);
            var bottom = P(0,middle-aperture,0);
            var side = P(sign*aperture,middle,0);
            var top = P(0,middle+aperture,0);
            void Skin(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
            {
                Panel(SubTrim,a,b,c,d,front);
                Panel(SubTrim,a+rear,b+rear,c+rear,d+rear,-front);
            }
            Skin(basePoint,foot,side,bottom);
            Skin(foot,shoulder,Vector3.Lerp(shoulder,side,.5f),side);
            Skin(shoulder,ridge,top,side);
            Panel(SubTrim,foot,shoulder,shoulder+rear,foot+rear,outside);
            Panel(SubTrim,ridge,shoulder,shoulder+rear,ridge+rear,Vector3.up*half+outside*3.43f);
            Panel(SubTrim,basePoint,basePoint+rear,foot+rear,foot,Vector3.down);
            Panel(SubTrim,bottom,side,side+rear,bottom+rear,Vector3.up-outside);
            Panel(SubTrim,top,side,side+rear,top+rear,-Vector3.up-outside);
            // Thin metal coping returning over the upper edge.
            var cap = Vector3.up*.11f;
            var lip = front*.055f;
            Panel(SubPipe,ridge+lip,shoulder+lip,shoulder+lip+cap,ridge+lip+cap,front);
            Panel(SubPipe,ridge+lip+cap,shoulder+lip+cap,shoulder+rear+cap,ridge+rear+cap,Vector3.up*half+outside*3.43f);
        }

        // Front and rear steel rings, with short returns around all four reveals.
        Vector3 Corner(int i, float r, float d)
        {
            float angle = i*Mathf.PI*.5f;
            return P(r*Mathf.Cos(angle),middle+r*Mathf.Sin(angle),d);
        }
        for (int i=0;i<4;i++)
        {
            Vector3 inward = (P(0,middle,0)-Corner(i,1,0)+P(0,middle,0)-Corner(i+1,1,0)).normalized;
            void Rail(float a,float b,float z0,float z1,float outer,float inner)
            {
                Vector3 V(float t,float r,float z) => Vector3.Lerp(Corner(i,r,z),Corner(i+1,r,z),t);
                var p = V(a,outer,z0); var q = V(b,outer,z0);
                var s = V(a,inner,z0); var t = V(b,inner,z0);
                var back = -front*(z1-z0);
                Panel(SubBoard,p,q,t,s,front);
                Panel(SubBoard,p+back,q+back,t+back,s+back,-front);
                Panel(SubBoard,s,t,t+back,s+back,inward);
                Panel(SubBoard,p,q,q+back,p+back,-inward);
                if (a>0) Panel(SubBoard,p,s,s+back,p+back,p-q);
                if (b<1) Panel(SubBoard,q,t,t+back,q+back,q-p);
            }
            Rail(0,1,-.045f,.14f,2.055f,1.85f);
            Rail(0,1,depth-.19f,depth,2.055f,1.85f);
            foreach (float t in new[]{0f,.33f,.67f,.96f})
                Rail(t,t+.04f,.14f,depth-.19f,2.04f,1.88f);
        }

        // 3×3 red steel lattice, outer diamond glazing, and protruding centre skylight box (2026/12/19 photo).
        const float InvSqrt2 = 0.70710678f;
        Vector3 eA = (right + Vector3.up) * InvSqrt2;
        Vector3 eB = (-right + Vector3.up) * InvSqrt2;
        Vector3 D(float a, float b, float d) => P(0, middle, d) + eA * a + eB * b;
        void DiamondBox(int mat, float a0, float a1, float b0, float b1, float d0, float d1)
        {
            var f00 = D(a0, b0, d0); var f10 = D(a1, b0, d0); var f11 = D(a1, b1, d0); var f01 = D(a0, b1, d0);
            var r00 = D(a0, b0, d1); var r10 = D(a1, b0, d1); var r11 = D(a1, b1, d1); var r01 = D(a0, b1, d1);
            Panel(mat, f00, f10, f11, f01, front);
            Panel(mat, r00, r10, r11, r01, -front);
            Panel(mat, f10, f11, r11, r10, eA);
            Panel(mat, f00, f01, r01, r00, -eA);
            Panel(mat, f01, f11, r11, r01, eB);
            Panel(mat, f00, f10, r10, r00, -eB);
        }

        float span = 1.86f * InvSqrt2;   // reaches into the outer red ring (r 1.85)
        float c = span * .44f;           // centre skylight half-size
        const float barHalf = .052f;
        // Full recessed glass behind the 3×3 red mullions.
        DiamondBox(SubCrownGlass, -span, span, -span, span, .095f, .125f);
        // Two bars along each diagonal axis forming the 3×3 lattice.
        foreach (float s in new[] { -c, c })
        {
            DiamondBox(SubBoard, -span, span, s - barHalf, s + barHalf, .01f, .16f);
            DiamondBox(SubBoard, s - barHalf, s + barHalf, -span, span, .01f, .16f);
        }
        // Protruding centre diamond skylight box: grey metal side casing, red front frame and sky-reflective glass.
        const float boxOut = -.40f, rimBack = -.27f, rimW = .075f;
        float glassC = c - rimW;
        // Side casing walls between the lattice plane and the red front rim.
        DiamondBox(SubTrim, -c, c, c - rimW, c, rimBack, .05f);
        DiamondBox(SubTrim, -c, c, -c, -c + rimW, rimBack, .05f);
        DiamondBox(SubTrim, c - rimW, c, -glassC, glassC, rimBack, .05f);
        DiamondBox(SubTrim, -c, -c + rimW, -glassC, glassC, rimBack, .05f);
        // Red steel front rim around the projecting glass pane.
        DiamondBox(SubBoard, -c - .015f, c + .015f, glassC, c + .015f, boxOut, rimBack);
        DiamondBox(SubBoard, -c - .015f, c + .015f, -c - .015f, -glassC, boxOut, rimBack);
        DiamondBox(SubBoard, glassC, c + .015f, -glassC, glassC, boxOut, rimBack);
        DiamondBox(SubBoard, -c - .015f, -glassC, -glassC, glassC, boxOut, rimBack);
        // Recessed sky-reflective glass pane inside the projecting centre frame.
        DiamondBox(SubCrownGlass, -glassC, glassC, -glassC, glassC, boxOut + .055f, boxOut + .095f);
    }

    static void ElectricalHall(MeshBuilder mb)
    {
        // Match the shaded window strips visible above and below the nameplate.
        void Box(int sub,float x0,float x1,float y0,float y1,float z0,float z1)
            => mb.Box(sub,new(x0,y0,z0),new(x1,y1,z1));
        foreach (var (low,high) in new[]{(7.85f,10.35f),(12.4f,15.4f),(15.9f,17.64f)})
        {
            Box(SubGlass,23.84f,30.16f,low,high,.32f,.405f);
            for (int i=0;i<=8;i++)
            {
                float x = 23.85f+i*.7875f;
                Box(SubFrame,x-.03f,x+.03f,low,high,.21f,.31f);
                if (i<8 && (i<3 || i==6)) Box(SubCurtain,x+.03f,x+.76f,low,high-.4f,.30f,.32f);
            }
            Box(SubFrame,23.85f,30.15f,high-.43f,high-.37f,.20f,.31f);
        }
        // Capsule-shaped enamel plaque with separate metal rim and end fasteners.
        void Plaque(int mat,float radius,float z,float back)
        {
            const float half = 2.02f;
            var c = new Vector3(27,11.49f,z);
            Vector3 At(float x,float y) => c+new Vector3(x,y,0);
            var rear = Vector3.forward*(back-z);
            void Edge(Vector3 a,Vector3 b,Vector3 n) => mb.Quad(mat,a,b,b+rear,a+rear,n);
            mb.Quad(mat,At(-half,-radius),At(half,-radius),At(half,radius),At(-half,radius),Vector3.back);
            foreach (int sign in new[]{-1,1})
            {
                Edge(At(-half,sign*radius),At(half,sign*radius),sign*Vector3.up);
                var middle=At(sign*half,0);
                Vector3 P(int i) => middle+radius*new Vector3(sign*Mathf.Cos(i*Mathf.PI/20),Mathf.Sin(i*Mathf.PI/20),0);
                for (int i=-10;i<10;i++)
                {
                    var a=P(i); var b=P(i+1);
                    if (i%2==0) mb.Quad(mat,middle,a,b,P(i+2),Vector3.back);
                    Edge(a,b,(a+b-2*middle).normalized);
                }
            }
        }
        Plaque(SubFrame,.83f,-.53f,-.36f);
        Plaque(SubPipe,.79f,-.56f,-.53f);
        Plaque(SubEnamel,.73f,-.59f,-.56f);
        foreach (float x in new[]{24.55f,29.45f})
            Box(SubBand,x-.045f,x+.045f,11.445f,11.535f,-.62f,-.59f);
    }

    static void HallLetters(Transform root)
    {
        var go = new GameObject(HallName,typeof(RectTransform));
        go.transform.SetParent(root,false);
        var text = go.AddComponent<TextMeshPro>();
        text.font = SignFont();
        text.text = HallName;
        text.characterSpacing = 43;
        text.fontSize = 11.4f;
        text.color = new Color(1,.88f,.51f);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.rectTransform.sizeDelta = new Vector2(5.3f,1.45f);
        text.rectTransform.localPosition = new Vector3(27,11.49f,-.63f);
        text.ForceMeshUpdate(true);
    }
}
