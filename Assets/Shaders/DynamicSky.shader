// Небо, що змінюється з часом доби й погодою.
// Вдень — фото-панорама (HDRI) з хмарами, на світанку/заході/вночі — градієнт неба з сонцем, місяцем і зорями.
// Хмарність знебарвлює й затемнює панораму. Усі параметри задає DayNight.cs.
Shader "Stunt/DynamicSky"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Панорама (HDRI)", 2D) = "grey" {}
        _HdriWeight ("Вага панорами", Range(0, 1)) = 1
        _HdriTint ("Колір панорами", Color) = (1, 1, 1, 1)
        _HdriExposure ("Яскравість панорами", Float) = 1
        _Overcast ("Хмарність", Range(0, 1)) = 0
        _ZenithColor ("Зеніт", Color) = (0.2, 0.4, 0.8, 1)
        _HorizonColor ("Горизонт", Color) = (0.7, 0.8, 0.9, 1)
        _GroundColor ("Земля", Color) = (0.3, 0.3, 0.3, 1)
        _SunDir ("Напрямок на сонце", Vector) = (0, 1, 0, 0)
        _SunColor ("Колір сонця", Color) = (1, 0.9, 0.7, 1)
        _SunSize ("Розмір сонця", Float) = 0.9995
        _GlowColor ("Ореол сонця (захід)", Color) = (1, 0.5, 0.2, 1)
        _MoonColor ("Місяць", Color) = (0.8, 0.85, 1, 1)
        _Stars ("Зорі", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" }
        Cull Off ZWrite Off

        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _HdriWeight, _HdriExposure, _Overcast, _SunSize, _Stars;
            float4 _HdriTint, _ZenithColor, _HorizonColor, _GroundColor, _SunDir, _SunColor, _GlowColor, _MoonColor;

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float Hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);

                // Панорама: довгота-широта, як у Skybox/Panoramic.
                float lon = atan2(d.z, d.x);
                float lat = acos(clamp(d.y, -1.0, 1.0));
                float2 uv = float2(0.5 - lon / (2.0 * UNITY_PI), 1.0 - lat / UNITY_PI);
                float3 hdri = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
                float lum = dot(hdri, float3(0.2126, 0.7152, 0.0722));
                // Хмарно: сіро й темніше, сонце на фото гасне.
                float3 grey = min(lum, 1.2) * float3(0.82, 0.85, 0.9);
                hdri = lerp(hdri, grey * 0.75, _Overcast);
                hdri *= _HdriTint.rgb * _HdriExposure;

                // Градієнт неба.
                float up = d.y;
                float3 sky = up >= 0.0
                    ? lerp(_HorizonColor.rgb, _ZenithColor.rgb, pow(saturate(up), 0.45))
                    : lerp(_HorizonColor.rgb, _GroundColor.rgb, saturate(-up * 6.0));
                float3 sunDir = normalize(_SunDir.xyz);
                float cosSun = dot(d, sunDir);
                // Ореол біля сонця, коли воно низько (схід/захід).
                float low = saturate(1.0 - abs(sunDir.y) * 3.0);
                sky += _GlowColor.rgb * pow(saturate(cosSun * 0.5 + 0.5), 6.0) * low * saturate(1.0 - abs(up) * 2.5) * (1.0 - _Overcast * 0.7);
                // Хмарне небо — сіре.
                float skyLum = dot(sky, float3(0.3, 0.6, 0.1));
                sky = lerp(sky, skyLum * float3(0.9, 0.92, 0.95), _Overcast * 0.85);

                // Зорі (лише над горизонтом, без хмар).
                float3 sp = floor(d * 380.0);
                float star = step(0.9965, Hash(sp)) * Hash(sp + 7.1);
                sky += star * _Stars * saturate(up * 4.0) * (1.0 - _Overcast) * 1.6;

                float3 col = lerp(sky, hdri, _HdriWeight);

                // Диск сонця (у градієнтному небі; на фото — своє сонце).
                float disk = smoothstep(_SunSize, _SunSize + 0.0003, cosSun);
                col += _SunColor.rgb * disk * 12.0 * (1.0 - _HdriWeight) * (1.0 - _Overcast) * saturate(up * 20.0 + 0.5);
                // Місяць — навпроти сонця.
                float moon = smoothstep(0.99955, 0.9997, dot(d, -sunDir));
                col += _MoonColor.rgb * moon * 2.0 * _Stars * (1.0 - _Overcast * 0.8);

                return float4(col, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
