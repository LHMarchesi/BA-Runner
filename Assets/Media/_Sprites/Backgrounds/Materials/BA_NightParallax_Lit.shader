Shader "BA/BA_NightParallax_Lit"
{
    Properties
    {
        [MainTexture] _MainTex ("Background Texture", 2D) = "white" {}
        [MainColor] _Tint ("Tint", Color) = (1,1,1,1)
        [HideInInspector] _BaseColor ("Base Color Compatibility", Color) = (1,1,1,1)

        [Header(2D Lighting)]
        _MaskTex ("2D Light Mask", 2D) = "white" {}
        [Normal] _NormalMap ("Normal Map", 2D) = "bump" {}

        [Header(Atmosphere)]
        [HDR] _AmbientTint ("Ambient Tint", Color) = (0.65,0.72,0.88,1)
        _Brightness ("Brightness", Range(0,2)) = 1
        _Saturation ("Saturation", Range(0,2)) = 1
        _Contrast ("Contrast", Range(0,2)) = 1

        [Header(Emission)]
        [HDR] _EmissionColor ("Emission Color", Color) = (1,0.65,0.3,1)
        _EmissionStrength ("Emission Strength", Range(0,5)) = 0
        _EmissionThreshold ("Emission Threshold", Range(0,1)) = 0.75

        [Header(Animated Windows)]
        _WindowMask ("Window Emission Map", 2D) = "black" {}
        [HDR] _WindowColor ("Window Color", Color) = (1,0.72,0.38,1)
        _WindowEmission ("Window Emission", Range(0,8)) = 2
        _WindowDensity ("Window On Probability", Range(0,1)) = 0.55
        _WindowAnimationSpeed ("Window Change Speed", Range(0,1)) = 0.08
        _WindowTransition ("Window Transition", Range(0.01,0.5)) = 0.18
        _WindowFlicker ("Window Flicker", Range(0,1)) = 0.035
        _WindowGrid ("Window Grid (X,Y)", Vector) = (128,32,0,0)

        [Header(Transparency)]
        [Toggle] _AlphaClip ("Alpha Clipping", Float) = 0
        _Cutoff ("Alpha Cutoff", Range(0,1)) = 0.5
        _EntryFadeFraction ("Entry Fade Fraction", Range(0,0.5)) = 0.12
        [Toggle] _FadeFromRightEdge ("Fade From Right Edge", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
        }

        Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
        Cull Back
        ZWrite On

        Stencil
        {
            Ref 128
            Comp always
            Pass replace
        }

        // Main URP 2D lighting pass. This follows the same 2D-lighting path
        // used by Unity's Mesh2D-Lit-Default shader.
        Pass
        {
            Name "BA_NightParallax_2D_Lit"
            Tags { "LightMode" = "Universal2D" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex LitVertex
            #pragma fragment LitFragment
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/ShapeLightShared.hlsl"
            #pragma multi_compile_instancing
            #pragma multi_compile _ DEBUG_DISPLAY

            struct Attributes
            {
                COMMON_2D_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_LIT_OUTPUTS
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half4 _BaseColor;
                half4 _AmbientTint;
                half4 _EmissionColor;
                half4 _WindowColor;
                half4 _WindowGrid;
                float _Brightness;
                float _Saturation;
                float _Contrast;
                float _EmissionStrength;
                float _EmissionThreshold;
                float _WindowEmission;
                float _WindowDensity;
                float _WindowAnimationSpeed;
                float _WindowTransition;
                float _WindowFlicker;
                float _AlphaClip;
                float _Cutoff;
                float _EntryFadeFraction;
                float _FadeFromRightEdge;
            CBUFFER_END

            TEXTURE2D(_WindowMask);
            SAMPLER(sampler_WindowMask);

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Lit2DCommon.hlsl"

            float HashBA(float2 p)
            {
                p = frac(p * float2(123.34, 456.21));
                p += dot(p, p + 45.32);
                return frac(p.x * p.y);
            }

            float GetWindowAnimation(float2 uv)
            {
                float2 grid = max(_WindowGrid.xy, float2(1.0, 1.0));
                float2 cell = floor(uv * grid);
                float seed = HashBA(cell + float2(17.17, 41.73));

                // A speed of zero freezes the per-window random state.
                if (_WindowAnimationSpeed <= 0.0001)
                    return step(1.0 - saturate(_WindowDensity), seed);

                float animationTime = _Time.y * _WindowAnimationSpeed + seed * 19.0;
                float cycle = floor(animationTime);
                float cycleProgress = frac(animationTime);

                float currentRandom = HashBA(cell + float2(cycle, 73.19));
                float previousRandom = HashBA(cell + float2(cycle - 1.0, 73.19));

                float currentState = step(1.0 - saturate(_WindowDensity), currentRandom);
                float previousState = step(1.0 - saturate(_WindowDensity), previousRandom);

                float transition = smoothstep(
                    0.0,
                    max(0.001, _WindowTransition),
                    cycleProgress
                );

                float state = lerp(previousState, currentState, transition);

                // Very subtle high-frequency modulation. This is not a full
                // on/off cycle; it only adds a small electrical-light variation.
                float flickerSample = HashBA(cell + float2(floor(_Time.y * 11.0), 131.7));
                float flickerMultiplier = lerp(1.0, flickerSample, saturate(_WindowFlicker));

                return state * flickerMultiplier;
            }

            Varyings LitVertex(Attributes input)
            {
                Varyings output = CommonLitVertex(input);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 LitFragment(Varyings input) : SV_Target
            {
                half4 litColor = CommonLitFragment(input, _Tint * _BaseColor);
                half alpha = litColor.a;

                // Keep the original sequence's edge-entry fade control.
                float edgeCoordinate = (_FadeFromRightEdge > 0.5)
                    ? (1.0 - input.uv.x)
                    : input.uv.x;
                float edgeFade = (_EntryFadeFraction <= 0.0001)
                    ? 1.0
                    : smoothstep(0.0, max(0.0001, _EntryFadeFraction), edgeCoordinate);
                alpha *= edgeFade;

                if (_AlphaClip > 0.5)
                    clip(alpha - _Cutoff);

                half3 rgb = litColor.rgb;

                // Preserve BA_NightParallax's post-lighting color controls.
                half luminance = dot(rgb, half3(0.2126, 0.7152, 0.0722));
                rgb = lerp(luminance.xxx, rgb, _Saturation);
                rgb = (rgb - 0.5) * _Contrast + 0.5;
                rgb *= _AmbientTint.rgb;
                rgb *= _Brightness;

                // Original luminance-based emission, useful for signs and
                // already-bright pixels in the background artwork.
                half3 sourceColor = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, input.uv).rgb;
                sourceColor *= (_Tint.rgb * _BaseColor.rgb);
                half sourceLuminance = dot(sourceColor, half3(0.2126, 0.7152, 0.0722));
                half emissionMask = saturate(
                    (sourceLuminance - _EmissionThreshold) /
                    max(0.001, 1.0 - _EmissionThreshold)
                );
                emissionMask = smoothstep(0.0, 1.0, emissionMask);
                rgb += _EmissionColor.rgb * _EmissionStrength * emissionMask;

                // Animated window emission. The mask stays static; the shader
                // changes the state of each UV-grid cell over time.
                half windowMask = SAMPLE_TEXTURE2D(
                    _WindowMask,
                    sampler_WindowMask,
                    input.uv
                ).r;
                float windowAnimation = GetWindowAnimation(input.uv);
                rgb += _WindowColor.rgb * (_WindowEmission * windowMask * windowAnimation);

                return half4(rgb, alpha);
            }
            ENDHLSL
        }

        // Normal rendering pass used by URP 2D normal-map lighting.
        Pass
        {
            Name "NormalsRendering"
            Tags { "LightMode" = "NormalsRendering" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex NormalsVertex
            #pragma fragment NormalsFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                COMMON_2D_NORMALS_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_NORMALS_OUTPUTS
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half4 _BaseColor;
            CBUFFER_END

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Normals2DCommon.hlsl"

            Varyings NormalsVertex(Attributes input)
            {
                Varyings output = CommonNormalsVertex(input);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 NormalsFragment(Varyings input) : SV_Target
            {
                return CommonNormalsFragment(input, _Tint * _BaseColor);
            }
            ENDHLSL
        }

        // Fallback pass for renderers/cameras that use the Forward path instead
        // of the 2D Renderer. The intended BA Runner path is Universal2D above.
        Pass
        {
            Name "UniversalForward_Fallback"
            Tags { "LightMode" = "UniversalForward" }

            HLSLPROGRAM
            #pragma target 3.0
            #pragma vertex UnlitVertex
            #pragma fragment UnlitFragment
            #pragma multi_compile_instancing

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes
            {
                COMMON_2D_INPUTS
            };

            struct Varyings
            {
                COMMON_2D_OUTPUTS
            };

            CBUFFER_START(UnityPerMaterial)
                float4 _MainTex_ST;
                half4 _Tint;
                half4 _BaseColor;
            CBUFFER_END

            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/2DCommon.hlsl"

            Varyings UnlitVertex(Attributes input)
            {
                Varyings output = CommonUnlitVertex(input);
                output.uv = TRANSFORM_TEX(input.uv, _MainTex);
                return output;
            }

            half4 UnlitFragment(Varyings input) : SV_Target
            {
                return CommonUnlitFragment(input, _Tint * _BaseColor);
            }
            ENDHLSL
        }
    }

    FallBack Off
}
