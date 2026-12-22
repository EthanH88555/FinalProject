// Editor only (never in a build): ray-marches fair-weather cumulus and thin cirrus once, for Assets/Editor/SkyBuilder.cs.
// Output, one texel per sky direction (stereographic dome, see Assets/Sky/Sky.shader):
//   R sunlight on the cumulus, G skylight on the cumulus, B cirrus opacity, A cumulus opacity
Shader "Hidden/FinalProject/SkyCloudBake"
{
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Tile;       // offset xy, size zw in dome uv
            float4 _SunDir;
            float _DomeScale, _Coverage, _Seed;

            static const float Base = 1.15, Top = 2.45;   // km

            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            v2f vert(appdata_img v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.uv = _Tile.xy + v.texcoord * _Tile.zw; return o; }

            float3 Hash(int3 c)
            {
                uint3 q = uint3(c + 32768) * uint3(1597334673u, 3812015801u, 2798796415u);
                uint n = q.x ^ q.y ^ q.z;
                return float3(n * uint3(1597334673u, 3812015801u, 2798796415u)) / 4294967295.0;
            }

            float Value(float3 p)
            {
                int3 i = int3(floor(p)); float3 f = frac(p); f = f * f * f * (f * (f * 6 - 15) + 10);
                #define H(a, b, c) Hash(i + int3(a, b, c)).x
                return lerp(lerp(lerp(H(0,0,0), H(1,0,0), f.x), lerp(H(0,1,0), H(1,1,0), f.x), f.y),
                            lerp(lerp(H(0,0,1), H(1,0,1), f.x), lerp(H(0,1,1), H(1,1,1), f.x), f.y), f.z);
            }

            // 1 at the cell centres, 0 between them: round billows
            float Billow(float3 p)
            {
                int3 i = int3(floor(p)); float3 f = frac(p); float d = 9;
                for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++) for (int z = -1; z <= 1; z++)
                {
                    float3 r = float3(x, y, z) + Hash(i + int3(x, y, z)) - f;
                    d = min(d, dot(r, r));
                }
                return 1 - saturate(sqrt(d));
            }

            float Fbm(float3 p, int octaves)
            {
                float s = 0, a = .5, n = 0;
                for (int k = 0; k < octaves; k++) { s += a * Value(p); n += a; p = p * 2.03 + 17.1; a *= .5; }
                return s / n;
            }

            float Density(float3 p, bool fine)
            {
                float t = (p.y - Base) / (Top - Base);
                if (t <= 0 || t >= 1) return 0;
                float3 q = p + _Seed;
                // where clouds are, and how tall each one grows
                float stand = Fbm(float3(q.x * .63, 3.7, q.z * .63), 3);
                float mass = smoothstep(1 - _Coverage, 1 - _Coverage + .26, stand);
                if (mass <= 0) return 0;
                float height = lerp(.22, 1, mass);
                float profile = smoothstep(0, .05, t) * (1 - smoothstep(height * .45, height, t));
                float shape = Billow(q * float3(1.25, 1.45, 1.25)) * .62 + Billow(q * 2.9 + 5) * .26 + Value(q * 1.7) * .22;
                float d = shape * profile * lerp(.62, 1.12, mass) - .30;
                if (d <= 0) return 0;
                if (fine)
                {
                    float wisps = Billow(q * 6.7 + 3) * .6 + Billow(q * 14.3 + 9) * .4;
                    d -= (1 - wisps) * .17 * (1 - saturate(d * 2.2));
                }
                return saturate(d * 3.2);
            }

            float ToSun(float3 p)
            {
                float sum = 0, s = .05;
                for (int k = 0; k < 7; k++) { p += _SunDir.xyz * s; sum += Density(p, k < 3) * s; s *= 1.45; }
                return sum;
            }

            float4 frag(v2f i) : SV_Target
            {
                float2 e = (i.uv * 2 - 1) / _DomeScale;
                float r2 = dot(e, e);
                float3 dir = float3(2 * e.x, 1 - r2, 2 * e.y) / (1 + r2);
                float up = max(dir.y, .012);

                // cirrus: high, thin, combed along the wind
                float2 c = dir.xz / (up + .16);
                float2 w = float2(c.x * .92 + c.y * .39, -c.x * .39 + c.y * .92);
                float2 bend = float2(Fbm(float3(w * .9, 1.3), 3), Fbm(float3(w * .9, 8.1), 3)) - .5;
                float streak = Fbm(float3(w.x * .75 + bend.x * 1.6, w.y * 4.2 + bend.y * 3.2, 2.2), 6);
                float area = smoothstep(.46, .74, Fbm(float3(w * .55 + 4, 5.5), 3));
                float cirrus = smoothstep(.40, .86, streak) * area;

                // cumulus. The layer curves down with the earth, so far clouds sit low instead of piling up at the horizon.
                float R = 900;
                float b = R * up;
                float t0 = -b + sqrt(b * b + 2 * R * Base + Base * Base), t1 = -b + sqrt(b * b + 2 * R * Top + Top * Top);
                t1 = min(t1, 34);
                float light = 0, sky = 0, through = 1;
                if (t0 < t1)
                {
                    const int Steps = 150;
                    float s = (t1 - t0) / Steps;
                    float t = t0 + s * Hash(int3(i.pos.xy, 7)).x;
                    for (int k = 0; k < Steps && through > .01; k++, t += s)
                    {
                        float3 p = dir * t;
                        p.y += dot(p.xz, p.xz) / (2 * R);
                        float d = Density(p, true);
                        if (d <= 0) continue;
                        float a = 1 - exp(-d * s * 15);
                        float depth = ToSun(p);
                        float toSun = dot(dir, _SunDir.xyz);
                        float edge = 1 - .55 * exp(-d * 7);                       // darker creases between billows
                        float sun = (exp(-depth * 7) * .75 + exp(-depth * 1.6) * .25) * edge * (1 + .25 * pow(saturate(toSun), 6));
                        float h = saturate((p.y - Base) / (Top - Base));
                        light += through * a * saturate(sun);
                        sky += through * a * saturate(.45 + h * .95);
                        through *= 1 - a;
                    }
                }
                float alpha = 1 - through;
                return float4(alpha > .003 ? light / alpha : .8, alpha > .003 ? sky / alpha : .8, cirrus, alpha);
            }
            ENDHLSL
        }
    }
}
