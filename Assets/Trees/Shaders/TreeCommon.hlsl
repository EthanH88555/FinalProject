// Shared by Foliage.shader and Bark.shader (made by Assets/Editor/TreeBuilder.cs).
// Everything here works on WebGL 2: no compute, no texture arrays, only per-vertex maths.
//
// Vertex colours of the tree meshes:
//   r = ambient occlusion (0 = deep inside the crown / under a branch, 1 = open)
//   g = flexibility      (0 = trunk base … 1 = leaf tips): how much the leaves flutter
//   b = phase            (random per leaf card / branch): so the leaves don't all move together
//   a = card             (1 = leaf card: alpha from the texture, 0 = solid inner crown)
#ifndef FINALPROJECT_TREE_COMMON_INCLUDED
#define FINALPROJECT_TREE_COMMON_INCLUDED

// world position of the tree's pivot (its foot): every tree gets its own colour and wind phase from it
float3 TreePivotWS()
{
    return float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
}

float TreeHash(float2 p)
{
    p = frac(p * float2(0.1031, 0.1030));
    p += dot(p, p.yx + 33.33);
    return frac((p.x + p.y) * p.x);
}

// Every tree gets its own crown from its position: wider or narrower, taller or flatter, leaning a little, with its
// own bumps (leaves only: `lumps` = 0 for the bark). Object space, before the tree is placed; the trunk below the
// crown is left alone. crownCenter / crownRadius: the crown the mesh was built around (set by TreeBuilder).
float3 TreeShape(float3 positionOS, float3 normalOS, float3 pivotWS, float3 crownCenter, float3 crownRadius, float variation, float lumps)
{
    float h1 = TreeHash(pivotWS.xz + 5.3);
    float h2 = TreeHash(pivotWS.xz * 0.71 + 11.9);
    float h3 = TreeHash(pivotWS.zx + 23.1);
    float h4 = TreeHash(pivotWS.xz * 1.9 + 41.7);

    float w = smoothstep(crownCenter.y - crownRadius.y * 1.35, crownCenter.y - crownRadius.y * 0.3, positionOS.y);
    float3 stretch = 1.0 + (float3(h1, h2, h3) - 0.5) * float3(0.34, 0.26, 0.34) * variation;
    float3 rel = positionOS - crownCenter;
    float3 shaped = crownCenter + rel * stretch + float3(h4 - 0.5, 0.0, h2 - 0.5) * 0.6 * variation;
    float3 p = lerp(positionOS, shaped, w);

    float3 q = positionOS * 0.85 + float3(h1, h2, h3) * 23.0;
    float bump = sin(q.x * 1.15 + sin(q.z * 0.8)) * sin(q.y * 1.35 + q.x * 0.45) + 0.5 * sin(q.z * 1.7 + q.y * 0.9);
    return p + normalOS * bump * lumps * w;
}

// The whole tree bends with the wind (more the higher up, so the trunk foot stays put); the leaves also flutter.
// Bark and leaves use the same bend, so branches and leaves move together.
float3 TreeWind(float3 positionWS, float3 pivotWS, half4 vcolor, float strength, float speed, float2 direction, float flutter)
{
    float h = max(positionWS.y - pivotWS.y, 0.0);
    float t = _TimeParameters.x * speed;
    float treePhase = TreeHash(pivotWS.xz) * 6.2831;

    float gust = 0.55 + 0.45 * sin(t * 0.31 + pivotWS.x * 0.011 + pivotWS.z * 0.007);   // slow gusts sweeping the street
    float sway = 0.55 + 0.35 * sin(t * 1.05 + treePhase) + 0.15 * sin(t * 2.31 + treePhase * 1.7);
    float bend = sway * gust * strength * h * h * 0.0032;
    float2 dir = normalize(direction + 1e-4);
    positionWS.xz += dir * bend;
    positionWS.y -= bend * bend * 0.5 / max(h, 1.0);   // roughly keep the length

    // branch bob + leaf flutter: only where the tree is flexible
    float flex = vcolor.g;
    float phase = vcolor.b * 6.2831;
    float bob = sin(t * 1.9 + phase + treePhase) * 0.5;
    float flick = sin(t * 7.3 + phase * 3.0 + dot(positionWS, float3(1.7, 1.1, 1.3)));
    positionWS += float3(dir.x, 0.25, dir.y) * bob * flex * strength * 0.06 * gust;
    positionWS += float3(0.45, 1.0, 0.35) * flick * flex * flutter * (0.4 + 0.6 * gust);
    return positionWS;
}

// per tree: a little brighter/darker and warmer/cooler, so a row of the same tree doesn't look copied
half3 TreeTint(float3 pivotWS, half3 tintA, half3 tintB, half variation)
{
    float h1 = TreeHash(pivotWS.xz + 17.0);
    float h2 = TreeHash(pivotWS.zx * 1.37 + 3.1);
    half3 tint = lerp(tintA, tintB, h1);
    tint *= lerp(1.0, 0.82 + 0.36 * h2, variation);
    return lerp(half3(1, 1, 1), tint, variation);
}

#endif
