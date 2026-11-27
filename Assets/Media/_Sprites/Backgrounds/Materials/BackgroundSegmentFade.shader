Shader "BA Runner/Background Segment Fade"
{
    Properties
    {
        _MainTex ("Background Texture", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
        _FadeFraction ("Entry Fade Fraction", Range(0,0.3)) = 0.12
        [Toggle] _FadeFromRight ("Fade From Right Edge", Float) = 0
    }

    SubShader
    {
        Tags
        {
            "Queue" = "Transparent"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        LOD 100
        Cull Off
        Lighting Off
        ZWrite Off
        Blend SrcAlpha OneMinusSrcAlpha

        Pass
        {
            CGPROGRAM
            #pragma target 2.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_ST;
            fixed4 _Color;
            float _FadeFraction;
            float _FadeFromRight;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                fixed4 color : COLOR;
            };

            struct v2f
            {
                float4 vertex : SV_POSITION;
                float2 uv : TEXCOORD0;
                float2 rawUV : TEXCOORD1;
                fixed4 color : COLOR;
            };

            v2f vert(appdata v)
            {
                v2f o;
                o.vertex = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.rawUV = v.uv;
                o.color = v.color;
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                fixed4 result = tex2D(_MainTex, i.uv) * _Color * i.color;

                float fadeFraction = saturate(_FadeFraction);
                float edgeFade = 1.0;

                if (fadeFraction > 0.0001)
                {
                    if (_FadeFromRight > 0.5)
                        edgeFade = smoothstep(0.0, fadeFraction, 1.0 - i.rawUV.x);
                    else
                        edgeFade = smoothstep(0.0, fadeFraction, i.rawUV.x);
                }

                result.a *= edgeFade;
                return result;
            }
            ENDCG
        }
    }

    Fallback Off
}
