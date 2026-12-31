// How an object that has burnt disappears (BurnAway). It takes the place of the object's own materials.
// Metal gets red-hot, runs down into a puddle, cools into a dark crust and is gone. Wood and paper turn black, with embers in
// the cracks, and go to dust from the top. Everything is made with the position of the points, so any mesh will do.
Shader "PhysicsThief/Vanish"
{
    Properties
    {
        _VanishMap ("Texture", 2D) = "white" {}
        _VanishColor ("Color", Color) = (1, 1, 1, 1)
        _VanishCutoff ("Alpha cutoff (0 = opaque)", Float) = 0
        _VanishBase ("Middle of the base, height", Vector) = (0, 0, 0, 1)
        _VanishShape ("Radius, slope x, slope z, seed", Vector) = (1, 0, 0, 0)
        _VanishMetal ("Metal", Float) = 0
        _VanishGlow ("Glow", Float) = 0
        _VanishChar ("Char", Float) = 0
        _VanishMelt ("Melt", Float) = 0
        _VanishGone ("Gone", Float) = 0
        _VanishGrain ("Size of the grains", Float) = 0.2
    }

    SubShader
    {
        Tags { "RenderType" = "Opaque" "Queue" = "Geometry" "RenderPipeline" = "UniversalPipeline" }
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

        CBUFFER_START(UnityPerMaterial)
            float4 _VanishMap_ST;
            float4 _VanishColor;
            float4 _VanishBase;
            float4 _VanishShape;
            float _VanishCutoff;
            float _VanishMetal;
            float _VanishGlow;
            float _VanishChar;
            float _VanishMelt;
            float _VanishGone;
            float _VanishGrain;
        CBUFFER_END

        TEXTURE2D(_VanishMap);
        SAMPLER(sampler_VanishMap);

        struct Attributes
        {
            float4 positionOS : POSITION;
            float3 normalOS   : NORMAL;
            float2 uv         : TEXCOORD0;
        };

        struct Varyings
        {
            float4 positionCS : SV_POSITION;
            float2 uv         : TEXCOORD0;
            float3 positionWS : TEXCOORD1;
            float3 normalWS   : TEXCOORD2;
            float4 grain      : TEXCOORD3;      // where it was on the object, in meters; w = height, from 0 to 1
            float  fog        : TEXCOORD4;
        };

        float Hash(float3 p)
        {
            p = frac(p * 0.3183099 + 0.1);
            p *= 17.0;
            return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
        }

        // Smooth noise, from 0 to 1
        float Noise(float3 p)
        {
            float3 i = floor(p);
            float3 f = frac(p);
            f = f * f * (3.0 - 2.0 * f);
            float a = lerp(lerp(Hash(i), Hash(i + float3(1, 0, 0)), f.x), lerp(Hash(i + float3(0, 1, 0)), Hash(i + float3(1, 1, 0)), f.x), f.y);
            float b = lerp(lerp(Hash(i + float3(0, 0, 1)), Hash(i + float3(1, 0, 1)), f.x), lerp(Hash(i + float3(0, 1, 1)), Hash(i + float3(1, 1, 1)), f.x), f.y);
            return lerp(a, b, f.z);
        }

        // Moves a point of the object: 'soft' tells how much it has melted.
        float3 Bend(float3 p, out float height, out float soft)
        {
            float2 fromBase = p.xz - _VanishBase.xz;
            float ground = _VanishBase.y + dot(fromBase, _VanishShape.yz);
            height = saturate((p.y - ground) / _VanishBase.w);
            soft = 0.0;

            if (_VanishMetal < 0.5)
            {
                // Ash has no strength: it sinks a little while it goes
                p.y -= max(0.0, p.y - ground) * 0.3 * _VanishGone * _VanishGone;
                return p;
            }
            if (_VanishMelt <= 0.0) return p;

            float radius = max(0.1, _VanishShape.x);
            float3 seed = float3(fromBase / radius, _VanishShape.w);
            float slow = Noise(seed * float3(3.2, 3.2, 1.0));       // every column gives way at its own time
            float fine = Noise(seed * float3(8.0, 8.0, 1.0) + 7.0);
            soft = saturate(_VanishMelt * 1.75 - slow * 0.55 - fine * 0.2);
            soft = soft * soft * (3.0 - 2.0 * soft);

            float left = pow(height, 1.0 + 1.6 * soft) * (1.0 - soft);
            float thick = 0.02 * fine * soft;                         // in the end it lies under the puddle (BurnAwayVisual)
            float spread = soft * (0.02 + 0.22 * (1.0 - height)) * (0.55 + 0.9 * slow);
            float2 wide = fromBase * (1.0 + spread);
            ground = _VanishBase.y + dot(wide, _VanishShape.yz);
            p.xz = _VanishBase.xz + wide;
            p.y = lerp(p.y, ground + _VanishBase.w * left + thick + 0.01, saturate(soft * 6.0));
            return p;
        }

        Varyings Place(Attributes input)
        {
            Varyings output;
            float3 positionWS = TransformObjectToWorld(input.positionOS.xyz);
            float3 normalWS = TransformObjectToWorldNormal(input.normalOS);
            float4x4 m = GetObjectToWorldMatrix();
            float3 scale = float3(length(float3(m[0].x, m[1].x, m[2].x)), length(float3(m[0].y, m[1].y, m[2].y)), length(float3(m[0].z, m[1].z, m[2].z)));

            float height, soft;
            positionWS = Bend(positionWS, height, soft);
            output.positionWS = positionWS;
            output.normalWS = normalize(lerp(normalWS, float3(0, 1, 0), soft * 0.75));
            output.grain = float4(input.positionOS.xyz * scale, height);
            output.uv = input.uv * _VanishMap_ST.xy + _VanishMap_ST.zw;
            output.positionCS = TransformWorldToHClip(positionWS);
            output.fog = ComputeFogFactor(output.positionCS.z);
            return output;
        }

        // What is left of this point. Below 0 it is gone; just above it is the edge that burns.
        float Left(Varyings input)
        {
            float3 q = input.grain.xyz / _VanishGrain;
            float grains = 0.6 * Noise(q) + 0.4 * Noise(q * 2.7 + 3.0);
            float order = _VanishMetal > 0.5 ? grains : 0.45 * grains + 0.55 * (1.0 - input.grain.w);
            return order - (_VanishGone * 1.1 - 0.05);
        }

        float4 Skin(Varyings input)
        {
            float4 skin = SAMPLE_TEXTURE2D(_VanishMap, sampler_VanishMap, input.uv) * _VanishColor;
            if (_VanishCutoff > 0.0) clip(skin.a - _VanishCutoff);
            if (_VanishGone > 0.0) clip(Left(input));
            return skin;
        }
        ENDHLSL

        Pass
        {
            Name "Vanish"
            Tags { "LightMode" = "UniversalForwardOnly" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            Varyings vert(Attributes input) { return Place(input); }

            half4 frag(Varyings input) : SV_Target
            {
                float3 albedo = Skin(input).rgb;
                float3 q = input.grain.xyz / _VanishGrain;
                float large = Noise(q * 0.7 + 11.0);
                float fine = Noise(q * 2.3 + 5.0);
                float beat = 0.8 + 0.2 * sin(_Time.y * 5.0 + large * 12.0);

                // Black spots that grow until they cover it
                float black = smoothstep(0.0, 0.35, _VanishChar * 1.4 - (0.7 * large + 0.3 * fine));
                float3 burnt = _VanishMetal > 0.5 ? float3(0.045, 0.04, 0.04) : float3(0.014, 0.012, 0.011);
                albedo = lerp(albedo, burnt * (0.6 + 0.8 * fine), black);

                float3 normalWS = normalize(input.normalWS);
                if (dot(normalWS, _WorldSpaceCameraPos - input.positionWS) < 0.0) normalWS = -normalWS;     // the inside of the sheet
                Light sun = GetMainLight(TransformWorldToShadowCoord(input.positionWS));
                float3 light = sun.color * (saturate(dot(normalWS, sun.direction)) * sun.shadowAttenuation) + SampleSH(normalWS);
                float3 color = albedo * light;

                float crack = (1.0 - smoothstep(0.0, 0.05, abs(fine - 0.5))) * smoothstep(0.35, 0.65, large);
                if (_VanishMetal > 0.5)
                {
                    // Dark red, orange, almost white. Under the crust the heat stays in the cracks.
                    float heat = saturate(_VanishGlow * (0.75 + 0.35 * large)) * lerp(1.0, 0.25 + 0.75 * crack, black);
                    float3 hot = lerp(float3(0.75, 0.05, 0.01), float3(1.0, 0.36, 0.05), saturate(heat * 1.6));
                    hot = lerp(hot, float3(1.0, 0.62, 0.17), saturate(heat * 2.2 - 1.5));
                    color = lerp(color, hot * (0.5 + 0.2 * beat + 0.45 * saturate(dot(light, 0.4))), saturate(heat * 1.5));
                }
                else
                {
                    // Embers where it is turning black, and in the cracks
                    float rim = smoothstep(0.0, 0.25, black) * (1.0 - smoothstep(0.35, 0.95, black));
                    float ember = _VanishGlow * saturate(rim * 0.9 + crack * black * 0.75) * beat;
                    color += float3(1.0, 0.27, 0.04) * ember * 1.3;
                }

                if (_VanishGone > 0.0)
                {
                    float edge = 1.0 - smoothstep(0.0, 0.07, Left(input));
                    color += float3(1.0, 0.34, 0.06) * edge * (_VanishMetal > 0.5 ? 0.5 : 1.5);
                }
                color = MixFog(color, input.fog);
                return half4(color, 1.0);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ColorMask 0

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            float3 _LightDirection;

            Varyings vert(Attributes input)
            {
                Varyings output = Place(input);
                float4 positionCS = TransformWorldToHClip(ApplyShadowBias(output.positionWS, output.normalWS, _LightDirection));
                #if UNITY_REVERSED_Z
                    positionCS.z = min(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #else
                    positionCS.z = max(positionCS.z, UNITY_NEAR_CLIP_VALUE);
                #endif
                output.positionCS = positionCS;
                return output;
            }

            half4 frag(Varyings input) : SV_Target
            {
                Skin(input);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ColorMask R

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            Varyings vert(Attributes input) { return Place(input); }

            half4 frag(Varyings input) : SV_Target
            {
                Skin(input);
                return input.positionCS.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag

            Varyings vert(Attributes input) { return Place(input); }

            half4 frag(Varyings input) : SV_Target
            {
                Skin(input);
                return half4(normalize(input.normalWS), 0.0);
            }
            ENDHLSL
        }
    }
}
