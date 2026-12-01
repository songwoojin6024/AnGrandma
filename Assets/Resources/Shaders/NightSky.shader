// 밤하늘 스카이박스 (직접 만든 URP 셰이더): 위아래 그라데이션 + 반짝이는 별 + 달 + 번개 번쩍임(_Flash)
Shader "AnGrandma/NightSky"
{
    Properties
    {
        _Top ("Zenith Color", Color) = (0.004, 0.006, 0.014, 1)
        _Horizon ("Horizon Color", Color) = (0.03, 0.036, 0.06, 1)
        _StarDensity ("Star Density", Range(0, 1)) = 0.4
        _StarBrightness ("Star Brightness", Float) = 1.3
        _MoonDir ("Moon Direction", Vector) = (0.45, 0.4, 0.6, 0)
        _MoonColor ("Moon Color", Color) = (0.75, 0.8, 0.95, 1)
        _MoonSize ("Moon Size", Range(0.001, 0.05)) = 0.012
        _Flash ("Lightning Flash", Range(0, 1)) = 0
        _FlashColor ("Flash Color", Color) = (0.55, 0.6, 0.8, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off
        ZWrite Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                float4 _Top, _Horizon, _MoonDir, _MoonColor, _FlashColor;
                float _StarDensity, _StarBrightness, _MoonSize, _Flash;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; };
            struct Varyings { float4 positionCS : SV_POSITION; float3 dir : TEXCOORD0; };

            Varyings vert(Attributes v)
            {
                Varyings o;
                o.positionCS = TransformObjectToHClip(v.positionOS.xyz);
                o.dir = v.positionOS.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            half4 frag(Varyings i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float3 col = lerp(_Horizon.rgb, _Top.rgb, sqrt(h));
                if (d.y < 0) col = _Horizon.rgb * 0.6;

                // 별: 하늘을 칸으로 나눠 아주 적은 칸에만 별을 두고, 별마다 밝기가 다르고 아주 천천히 은은하게 반짝임
                const float grid = 110.0;
                float3 cell = floor(d * grid);
                float r = Hash(cell);
                float isStar = step(1.0 - _StarDensity * 0.016, r);
                float3 center = normalize((cell + 0.5) / grid);
                float dist = length(d - center) * grid;
                float bright = lerp(0.2, 1.0, pow(frac(r * 137.0), 2.0));          // 대부분 흐릿, 가끔 밝은 별
                float twinkle = 0.55 + 0.45 * sin(_Time.y * (0.3 + frac(r * 53.0) * 0.9) + r * 300.0);   // 별마다 다른 속도로 천천히
                float3 tint = lerp(float3(0.7, 0.8, 1.0), float3(1.0, 0.88, 0.72), frac(r * 7.31));      // 푸르스름 ~ 노르스름
                float core = smoothstep(0.32, 0.0, dist);
                float halo = smoothstep(1.1, 0.0, dist) * 0.18;                    // 가장자리 부드러운 번짐
                col += isStar * tint * (core + halo) * bright * twinkle * _StarBrightness * 0.42 * saturate(d.y * 5.0);

                // 달 + 주변 은은한 빛 (화면 번짐이 크게 생기지 않게 밝기를 낮춤)
                float m = dot(d, normalize(_MoonDir.xyz));
                float moon = smoothstep(1.0 - _MoonSize, 1.0 - _MoonSize * 0.8, m);
                float glow = pow(saturate(m), 200.0) * 0.03;
                col += _MoonColor.rgb * (moon * 0.4 + glow);

                // 번개: 하늘 전체가 번쩍 (위쪽이 더 밝게)
                col += _FlashColor.rgb * _Flash * (0.35 + 0.65 * h);
                return half4(col, 1);
            }
            ENDHLSL
        }
    }
}
