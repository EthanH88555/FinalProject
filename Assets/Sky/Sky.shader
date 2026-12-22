// The daytime sky: haze at the horizon (the scene's fog colour, so far buildings melt into it), deeper blue overhead,
// a sun with a soft glow, cumulus and cirrus. The clouds are baked by Assets/Editor/SkyBuilder.cs into one texture:
// a single sample per pixel, cheap enough for phones in WebGL.
Shader "FinalProject/Sky"
{
    Properties
    {
        [NoScaleOffset] _Clouds ("Clouds (R sun, G sky, B cirrus, A cumulus)", 2D) = "black" {}
        _Haze ("Horizon", Color) = (.74, .81, .87, 1)
        _Middle ("Middle", Color) = (.42, .63, .86, 1)
        _Zenith ("Zenith", Color) = (.17, .37, .68, 1)
        _CloudSun ("Cloud, sunlit", Color) = (1, .98, .94, 1)
        _CloudShade ("Cloud, shaded", Color) = (.56, .64, .75, 1)
        _CloudAmount ("Cumulus", Range(0, 1)) = 1
        _CirrusAmount ("Cirrus", Range(0, 1)) = .55
        _Drift ("Drift (degrees per minute)", Range(0, 20)) = 3
        [HideInInspector] _SunDir ("Direction to the sun (set by SkyBuilder)", Vector) = (0, 1, 0, 0)
        [HideInInspector] _DomeScale ("Dome scale (set by SkyBuilder)", Float) = .94
    }

    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_Clouds); SAMPLER(sampler_Clouds);
            CBUFFER_START(UnityPerMaterial)
                half4 _Haze, _Middle, _Zenith, _CloudSun, _CloudShade;
                half _CloudAmount, _CirrusAmount;
                float _Drift;
                float4 _SunDir;
                float _DomeScale;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; float2 turn : TEXCOORD1; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                float a = fmod(_Time.y * _Drift * (PI / 180 / 60), TWO_PI);
                o.turn = float2(cos(a), sin(a));
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 dir = normalize(i.dir);
                half up = saturate(dir.y);

                half3 colour = lerp(_Haze.rgb, _Middle.rgb, 1 - exp2(-up * 9));
                colour = lerp(colour, _Zenith.rgb, smoothstep(.12, .95, up));

                half sun = saturate(dot(dir, _SunDir.xyz));
                half glow = pow(sun, 12) * .10 + pow(sun, 180) * .35;
                colour += glow * half3(1, .93, .80);
                colour = lerp(colour, half3(1, .98, .92), smoothstep(.99955, .99975, dot(dir, _SunDir.xyz)));

                // stereographic dome: no seam and no pole, sharpest at the horizon
                float2 ground = float2(dir.x * i.turn.x - dir.z * i.turn.y, dir.x * i.turn.y + dir.z * i.turn.x);
                float2 uv = ground / (1 + max(dir.y, 0)) * _DomeScale * .5 + .5;
                half4 cloud = SAMPLE_TEXTURE2D_LOD(_Clouds, sampler_Clouds, uv, 0);

                half clear = smoothstep(.015, .16, dir.y);              // clouds sink into the haze
                colour = lerp(colour, half3(.93, .96, 1), cloud.b * _CirrusAmount * clear);
                half3 lit = _CloudShade.rgb * (.55 + .6 * cloud.g) + _CloudSun.rgb * cloud.r * .72;
                lit = lerp(_Haze.rgb, min(lit, 1), .35 + .65 * smoothstep(.02, .34, dir.y));
                colour = lerp(colour, lit, cloud.a * _CloudAmount * clear);
                return half4(colour, 1);
            }
            ENDHLSL
        }
    }
}
