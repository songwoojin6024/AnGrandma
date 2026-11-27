// 진짜 거울: 반사 카메라가 찍은 화면(_ReflectionTex)을 화면 좌표로 보여주고, 위에 금 간 무늬(_CrackTex)를 겹침
Shader "Grandma/MirrorReflection"
{
    Properties
    {
        _ReflectionTex ("Reflection", 2D) = "black" {}
        _CrackTex ("Cracks / Dirt", 2D) = "black" {}
        _Tint ("Tint (오래된 거울 색)", Color) = (0.78, 0.76, 0.72, 1)
        _Brightness ("Brightness", Range(0, 2)) = 0.9
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "RenderPipeline"="UniversalPipeline" "Queue"="Geometry" }
        Pass
        {
            Name "Mirror"
            Tags { "LightMode"="UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_ReflectionTex); SAMPLER(sampler_ReflectionTex);
            TEXTURE2D(_CrackTex);      SAMPLER(sampler_CrackTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Tint;
                half _Brightness;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float2 uv : TEXCOORD0; };
            struct Varyings   { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float4 screenPos : TEXCOORD1; };

            Varyings vert (Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.uv = v.uv;
                o.screenPos = ComputeScreenPos(o.positionCS);
                return o;
            }

            half4 frag (Varyings i) : SV_Target
            {
                float2 s = i.screenPos.xy / i.screenPos.w;
                s.x = 1.0 - s.x;                      // 거울이라 좌우 반전
                half3 refl = SAMPLE_TEXTURE2D(_ReflectionTex, sampler_ReflectionTex, s).rgb * _Tint.rgb * _Brightness;
                half4 crack = SAMPLE_TEXTURE2D(_CrackTex, sampler_CrackTex, i.uv);
                half3 col = lerp(refl, crack.rgb, crack.a);   // 금 / 얼룩을 위에 덮음
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
