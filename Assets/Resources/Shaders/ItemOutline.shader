// 조준한 아이템 테두리 빛나기 (직접 만든 URP 셰이더)
// 메시를 법선 방향으로 화면 기준 몇 픽셀 부풀리고 뒷면만 그려서 테두리를 만듦 (inverted hull).
// 색 밝기는 셰이더 안에서 _Time 으로 숨 쉬듯 깜빡임.
Shader "AnGrandma/ItemOutline"
{
    Properties
    {
        _Color ("Outline Color", Color) = (1, 0.8, 0.4, 1)
        _Width ("Width (pixels)", Float) = 3.5
        _Pulse ("Pulse Speed", Float) = 4
    }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "RenderType" = "Transparent" "Queue" = "Transparent+10" }
        Pass
        {
            Name "Outline"
            Tags { "LightMode" = "SRPDefaultUnlit" }
            Cull Front
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Color;
                float _Width;
                float _Pulse;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; };
            struct Varyings { float4 positionCS : SV_POSITION; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                float4 cs = TransformObjectToHClip(v.positionOS.xyz);
                float3 nWS = TransformObjectToWorldNormal(v.normalOS);
                float2 nCS = mul((float3x3)GetWorldToHClipMatrix(), nWS).xy;
                nCS /= max(length(nCS), 1e-5);
                // 화면 픽셀 단위로 밀어냄 (멀리 있어도 테두리 두께가 같음)
                cs.xy += nCS * (2.0 / _ScreenParams.xy) * _Width * cs.w;
                o.positionCS = cs;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float k = 0.65 + 0.35 * sin(_Time.y * _Pulse);   // 숨 쉬듯 밝아졌다 어두워짐
                return half4(_Color.rgb * (1.1 + 0.6 * k), _Color.a * k);
            }
            ENDHLSL
        }
    }
}
