// Tree leaves (leaf-cluster cards with alpha cut-out + the solid inner crown). Made for Assets/Editor/TreeBuilder.cs.
// Lit by the sun with soft "wrapped" light, light shining through the leaves when you look towards the sun,
// sky light from the ambient probe, real-time shadows, fog and LOD cross-fade. Works on WebGL 2.
Shader "FinalProject/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap ("Leaf Atlas", 2D) = "white" {}
        [MainColor] _BaseColor ("Color", Color) = (1, 1, 1, 1)
        _Cutoff ("Alpha Cutoff", Range(0, 1)) = 0.45
        _TintA ("Tint A (per tree)", Color) = (1.05, 1.02, 0.85, 1)
        _TintB ("Tint B (per tree)", Color) = (0.85, 1.0, 0.95, 1)
        _ColorVariation ("Per-tree Variation", Range(0, 1)) = 0.6
        _AOStrength ("Inner Crown Darkening", Range(0, 1)) = 0.85
        _Wrap ("Soft Light Wrap", Range(0, 1)) = 0.45
        _Translucency ("Light Through Leaves", Range(0, 3)) = 1.1
        _TranslucencyColor ("Light Through Leaves Color", Color) = (0.75, 0.95, 0.35, 1)
        _Gloss ("Leaf Sheen", Range(0, 1)) = 0.25
        _WindStrength ("Wind Bend", Range(0, 3)) = 1
        _WindSpeed ("Wind Speed", Range(0, 3)) = 1
        _WindDirection ("Wind Direction (xz)", Vector) = (0.8, 0, 0.6, 0)
        _Flutter ("Leaf Flutter (m)", Range(0, 0.2)) = 0.035
        _CrownCenter ("Crown Center (object space, set by TreeBuilder)", Vector) = (0, 4.9, 0, 0)
        _CrownRadius ("Crown Radius (set by TreeBuilder)", Vector) = (2.5, 2, 2.5, 0)
        _ShapeVariation ("Per-tree Crown Shape", Range(0, 1)) = 1
        _Lumps ("Crown Bumps (m)", Range(0, 1)) = 0.35
    }

    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "Queue" = "AlphaTest" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        LOD 300

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);

        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff;
            half4 _TintA;
            half4 _TintB;
            half _ColorVariation;
            half _AOStrength;
            half _Wrap;
            half _Translucency;
            half4 _TranslucencyColor;
            half _Gloss;
            float _WindStrength;
            float _WindSpeed;
            float4 _WindDirection;
            float _Flutter;
            float4 _CrownCenter;
            float4 _CrownRadius;
            float _ShapeVariation;
            float _Lumps;
        CBUFFER_END

        #include "TreeCommon.hlsl"

        // inner crown (vertex alpha 0) is solid; cards (vertex alpha 1) cut out by the texture
        half LeafAlpha(float2 uv, half card)
        {
            half a = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, uv).a;
            return max(a, 1.0h - card);
        }

        float3 FoliageWorldPos(float3 positionOS, float3 normalOS, half4 color)
        {
            float3 pivotWS = TreePivotWS();
            positionOS = TreeShape(positionOS, normalOS, pivotWS, _CrownCenter.xyz, _CrownRadius.xyz, _ShapeVariation, _Lumps);
            float3 positionWS = TransformObjectToWorld(positionOS);
            return TreeWind(positionWS, pivotWS, color, _WindStrength, _WindSpeed, _WindDirection.xz, _Flutter);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag

            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 positionWS : TEXCOORD1;
                half3 normalWS : TEXCOORD2;
                half4 color : TEXCOORD3;
                half3 tint : TEXCOORD4;
                half fogFactor : TEXCOORD5;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 positionWS = FoliageWorldPos(input.positionOS.xyz, input.normalOS, input.color);
                o.positionWS = positionWS;
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.color = input.color;
                o.tint = TreeTint(TreePivotWS(), _TintA.rgb, _TintB.rgb, _ColorVariation);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                half4 tex = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv);
                clip(max(tex.a, 1.0h - input.color.a) - _Cutoff);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif

                half3 albedo = tex.rgb * _BaseColor.rgb * input.tint;
                half ao = lerp(1.0h, input.color.r, _AOStrength);

                // the normals are the crown's (a rounded shape around the whole tree), so both sides of a card light the same
                half3 n = normalize(input.normalWS);
                half3 v = GetWorldSpaceNormalizeViewDir(input.positionWS);

                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                half3 l = sun.direction;
                half shadow = sun.shadowAttenuation * sun.distanceAttenuation;
                half nl = dot(n, l);
                half diffuse = saturate((nl + _Wrap) / (1.0h + _Wrap));
                // leaves deep inside the crown get less sun than the outside ones
                half3 direct = albedo * diffuse * lerp(1.0h, ao, 0.65h);

                // looking towards the sun through the leaves: they glow yellow-green
                half through = pow(saturate(dot(-v, l)), 4.0h) * _Translucency;
                through *= saturate(0.35h + 0.65h * (1.0h - saturate(nl))) * (0.4h + 0.6h * ao);
                direct += albedo * _TranslucencyColor.rgb * through;

                // a little waxy sheen on the sunny side
                half3 h = normalize(l + v);
                direct += pow(saturate(dot(n, h)), 20.0h) * _Gloss * 0.12h * saturate(nl);

                half3 color = direct * sun.color * shadow;
                half3 ambient = SampleSH(n) * albedo * ao;

                #if defined(_SCREEN_SPACE_OCCLUSION)
                    AmbientOcclusionFactor ssao = GetScreenSpaceAmbientOcclusion(GetNormalizedScreenSpaceUV(input.positionCS));
                    ambient *= ssao.indirectAmbientOcclusion;
                    color *= ssao.directAmbientOcclusion;
                #endif

                color += ambient;
                color = MixFog(color, InitializeInputDataFog(float4(input.positionWS, 1.0), input.fogFactor));
                return half4(color, 1.0h);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            Cull Off
            ZWrite On
            ZTest LEqual
            ColorMask 0

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            float3 _LightDirection;
            float3 _LightPosition;

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half card : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                float3 positionWS = FoliageWorldPos(input.positionOS.xyz, input.normalOS, input.color);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                    float3 lightDirectionWS = normalize(_LightPosition - positionWS);
                #else
                    float3 lightDirectionWS = _LightDirection;
                #endif
                o.positionCS = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(positionWS, normalWS, lightDirectionWS)));
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.card = input.color.a;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                clip(LeafAlpha(input.uv, input.card) - _Cutoff);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            Cull Off
            ZWrite On
            ColorMask R

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_instancing
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half card : TEXCOORD1;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(FoliageWorldPos(input.positionOS.xyz, input.normalOS, input.color));
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.card = input.color.a;
                return o;
            }

            half Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(LeafAlpha(input.uv, input.card) - _Cutoff);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            Cull Off
            ZWrite On

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_instancing
            #if defined(LOD_FADE_CROSSFADE)
                #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
            #endif

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                float2 uv : TEXCOORD0;
                half4 color : COLOR;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 normalWS : TEXCOORD1;
                half card : TEXCOORD2;
                UNITY_VERTEX_INPUT_INSTANCE_ID
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings Vert(Attributes input)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_TRANSFER_INSTANCE_ID(input, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.positionCS = TransformWorldToHClip(FoliageWorldPos(input.positionOS.xyz, input.normalOS, input.color));
                o.normalWS = TransformObjectToWorldNormal(input.normalOS);
                o.uv = TRANSFORM_TEX(input.uv, _BaseMap);
                o.card = input.color.a;
                return o;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                clip(LeafAlpha(input.uv, input.card) - _Cutoff);
                #if defined(LOD_FADE_CROSSFADE)
                    LODFadeCrossFade(input.positionCS);
                #endif
                float3 normalWS = normalize(input.normalWS);
                #if defined(_GBUFFER_NORMALS_OCT)
                    float2 octNormalWS = PackNormalOctQuadEncode(normalWS);
                    float2 remapped = saturate(octNormalWS * 0.5 + 0.5);
                    return half4(PackFloat2To888(remapped), 0.0);
                #else
                    return half4(normalWS, 0.0);
                #endif
            }
            ENDHLSL
        }
    }

    FallBack Off
}
