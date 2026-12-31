// Soft light for effects built in code (StolenLight): every quad is a round glow, or a glowing strip when its u stays at 0.5.
// The color comes from the vertices. It adds light and covers a part of what is behind (uv.z: 0 = none, 1 = all), so it can be
// seen on the bright sky too. No texture needed.
Shader "PhysicsThief/Glow"
{
    SubShader
    {
        Tags { "RenderType" = "Transparent" "Queue" = "Transparent+120" "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "Glow"
            Tags { "LightMode" = "SRPDefaultUnlit" }

            Blend One OneMinusSrcAlpha
            Cull Off
            ZWrite Off
            ZTest LEqual

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            struct Attributes
            {
                float4 positionOS : POSITION;
                float3 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 uv         : TEXCOORD0;
                float4 color      : COLOR;
            };

            Varyings vert(Attributes input)
            {
                Varyings output;
                output.positionCS = TransformObjectToHClip(input.positionOS.xyz);
                output.uv = float3(input.uv.xy * 2.0 - 1.0, input.uv.z);
                output.color = input.color;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                float falloff = saturate(1.0 - dot(input.uv.xy, input.uv.xy));
                float amount = falloff * falloff * input.color.a;
                return half4(input.color.rgb * amount, amount * input.uv.z);
            }
            ENDHLSL
        }
    }
}
