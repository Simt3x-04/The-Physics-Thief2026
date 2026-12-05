// Thin solid-color silhouette outline, used at runtime by CopyPasteOutline.
// Two materials use this shader:
// - a "mask" material draws the whole object (all its parts) invisibly into the stencil buffer;
// - the "outline" material draws the object pushed outwards by a few pixels, only where the mask is not set.
// The result is one ring around the outside of the object, with no lines inside it (eyes, separate parts...).
Shader "PhysicsThief/Outline"
{
    Properties
    {
        _OutlineColor ("Outline Color", Color) = (0.2, 1, 0.2, 1)
        _OutlineWidth ("Outline Width (pixels at 1080p)", Float) = 3
        [Enum(UnityEngine.Rendering.CompareFunction)] _StencilComp ("Stencil Comparison", Float) = 6
        [Enum(UnityEngine.Rendering.StencilOp)] _StencilPass ("Stencil Pass", Float) = 0
        [Enum(UnityEngine.Rendering.CompareFunction)] _ZTest ("Depth Test", Float) = 4
        _ColorMask ("Color Mask", Float) = 15
    }

    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+110" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Cull Off
            ZWrite Off
            ZTest [_ZTest]
            ColorMask [_ColorMask]

            Stencil
            {
                Ref 8
                ReadMask 8
                WriteMask 8
                Comp [_StencilComp]
                Pass [_StencilPass]
            }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _OutlineColor;
                float _OutlineWidth;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 normalOS   : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                UNITY_SETUP_INSTANCE_ID(input);

                float4 positionCS = TransformObjectToHClip(input.positionOS.xyz);
                float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
                float2 normalCS = mul((float3x3)GetWorldToHClipMatrix(), normalWS).xy;
                normalCS /= max(length(normalCS), 1e-5);

                // Same thickness on screen at any distance; scaled with the screen height (3 = 3 pixels at 1080p).
                float pixels = _OutlineWidth * (_ScreenParams.y / 1080.0);
                positionCS.xy += normalCS * pixels * 2.0 / _ScreenParams.xy * positionCS.w;

                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                return half4(_OutlineColor.rgb, 1);
            }
            ENDHLSL
        }
    }
}
