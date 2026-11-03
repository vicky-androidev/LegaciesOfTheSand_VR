// Sprint 3 – fake volumetric sun shaft for VR (URP). Additive, unlit, no texture, no depth write.
// Brightest where the shaft is seen face-on, fading towards its silhouette (soft edges) and towards the floor.
// Used on a stretched Unity cylinder (object-space Y from -1 at the bottom to +1 at the ceiling).
// Single-pass-instanced stereo ready; SRP Batcher compatible.
Shader "Legacies/LightShaft"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.9, 0.92, 0.75, 1)
        _Intensity ("Intensity", Range(0, 1)) = 0.1
        _EdgePower ("Edge softness", Range(0.5, 8)) = 2.5
        _BottomFade ("Bottom fade (0-1 of height)", Range(0.01, 1)) = 0.45
        _TopFade ("Top fade start (0-1 of height)", Range(0, 0.99)) = 0.92
    }

    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }

        Pass
        {
            Name "LightShaft"
            Tags { "LightMode" = "UniversalForward" }

            Blend One One
            ZWrite Off
            Cull Back

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                half _Intensity;
                half _EdgePower;
                half _BottomFade;
                half _TopFade;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 normalWS : TEXCOORD0;
                float3 viewDirWS : TEXCOORD1;
                float2 shape : TEXCOORD2; // x: height 0 (floor) … 1 (ceiling), y: 1 on the side, 0 on the caps
                half fogFactor : TEXCOORD3;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            Varyings vert(Attributes v)
            {
                Varyings o = (Varyings)0;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);

                float3 positionWS = TransformObjectToWorld(v.positionOS.xyz);
                o.positionCS = TransformWorldToHClip(positionWS);
                o.normalWS = TransformObjectToWorldNormal(v.normalOS);
                o.viewDirWS = GetWorldSpaceViewDir(positionWS);
                o.shape = float2(v.positionOS.y * 0.5 + 0.5, abs(v.normalOS.y) < 0.5 ? 1.0 : 0.0);
                o.fogFactor = ComputeFogFactor(o.positionCS.z);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);

                half facing = saturate(abs(dot(normalize(i.normalWS), normalize(i.viewDirWS))));
                half edge = pow(facing, _EdgePower);
                half h = i.shape.x;
                half vertical = smoothstep(0.0, _BottomFade, h) * (1.0 - smoothstep(_TopFade, 1.0, h));

                half3 color = _Color.rgb * (_Intensity * edge * vertical * i.shape.y);
                color = MixFogColor(color, half3(0, 0, 0), i.fogFactor);
                return half4(color, 1.0);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
