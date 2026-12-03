
Shader "BA/BA_NightParallax"
{
    Properties
    {
        [MainTexture] _MainTex ("Base Map", 2D) = "white" {}
        [MainColor] _BaseColor ("Base Color", Color) = (1,1,1,1)

        [Header(Atmosphere)]
        [HDR] _AmbientTint ("Ambient Tint", Color) = (0.65,0.72,0.88,1)
        _Brightness ("Brightness", Range(0,2)) = 1
        _Saturation ("Saturation", Range(0,2)) = 1
        _Contrast ("Contrast", Range(0,2)) = 1

        [Header(Emission)]
        [HDR] _EmissionColor ("Emission Color", Color) = (1,0.65,0.3,1)
        _EmissionStrength ("Emission Strength", Range(0,5)) = 0
        _EmissionThreshold ("Emission Threshold", Range(0,1)) = 0.75

        [Header(Transparency)]
        [Toggle] _AlphaClip ("Alpha Clipping", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "BA_NightParallax"
            Tags { "LightMode" = "UniversalForward" }

            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM

            #pragma target 2.0
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex);
            SAMPLER(sampler_MainTex);

            CBUFFER_START(UnityPerMaterial)

                float4 _MainTex_ST;
                half4 _BaseColor;
                half4 _AmbientTint;

                float _Brightness;
                float _Saturation;
                float _Contrast;

                half4 _EmissionColor;
                float _EmissionStrength;
                float _EmissionThreshold;

                float _AlphaClip;
                float _Cutoff;

            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct Varyings
            {
                float4 positionHCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;

                output.positionHCS =
                    TransformObjectToHClip(input.positionOS.xyz);

                output.uv = TRANSFORM_TEX(input.uv, _MainTex);

                return output;
            }

            half4 Frag(Varyings input) : SV_Target
            {
                half4 textureColor = SAMPLE_TEXTURE2D(
                    _MainTex,
                    sampler_MainTex,
                    input.uv
                );

                half4 color = textureColor * _BaseColor;

                half alpha = color.a;

                if (_AlphaClip > 0.5)
                {
                    clip(alpha - _Cutoff);
                }

                half3 rgb = color.rgb;

                // Saturation
                half luminance = dot(
                    rgb,
                    half3(0.2126, 0.7152, 0.0722)
                );

                rgb = lerp(
                    luminance.xxx,
                    rgb,
                    _Saturation
                );

                // Contrast
                rgb = (rgb - 0.5) * _Contrast + 0.5;

                // Ambient Tint
                rgb *= _AmbientTint.rgb;

                // Brightness
                rgb *= _Brightness;

                // Emission
                half sourceLuminance = dot(
                    color.rgb,
                    half3(0.2126, 0.7152, 0.0722)
                );

                half emissionMask = saturate(
                    (sourceLuminance - _EmissionThreshold) /
                    max(0.001, 1.0 - _EmissionThreshold)
                );

                emissionMask = smoothstep(
                    0.0,
                    1.0,
                    emissionMask
                );

                rgb += _EmissionColor.rgb *
                       _EmissionStrength *
                       emissionMask;

                return half4(rgb, alpha);
            }

            ENDHLSL
        }
    }

    FallBack Off
}
