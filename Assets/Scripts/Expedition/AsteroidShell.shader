Shader "Hexagonia/Asteroid Shell"
{
    Properties
    {
        _ShellTint ("Shell tint", Color) = (0.19, 0.225, 0.29, 1)
        _Excavation ("Excavation", 2D) = "black" {}
        [HideInInspector] _Scan ("Scan center, radius, fade", Vector) = (0, 0, 0, 0)
        [HideInInspector] _Tool ("Tool cell, progress, flash", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ToolBite ("Tool bite point, cell size, heat", Vector) = (0, 0, 1, 0)
        [HideInInspector] _ExcavationExtent ("Excavation extent", Float) = 1
        [HideInInspector] _HasExcavation ("Has excavation", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "RenderPipeline"="UniversalPipeline" "DisableBatching"="True" }
        Pass
        {
            Tags { "LightMode"="Universal2D" }
            Cull Off
            ZWrite Off
            Blend Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/2D/Include/Core2D.hlsl"

            struct Attributes { float3 position : POSITION; float4 uv : TEXCOORD0; float2 cell : TEXCOORD1; float2 face : TEXCOORD2; half4 color : COLOR; };
            struct Varyings
            {
                float4 position : SV_POSITION;
                float4 uv : TEXCOORD0;
                float2 cell : TEXCOORD2;
                float2 face : TEXCOORD3;
                float2 rockPosition : TEXCOORD1;
                half4 color : COLOR;
            };

            TEXTURE2D(_Excavation);
            SAMPLER(sampler_Excavation);
            // SRP Batcher работает, только пока все свойства материала, кроме текстур, лежат в этом блоке.
            CBUFFER_START(UnityPerMaterial)
                float4 _Scan;
                float4 _Tool;
                float4 _ToolBite;
                half4 _ShellTint;
                float _ExcavationExtent;
                float _HasExcavation;
            CBUFFER_END

            Varyings Vert(Attributes input)
            {
                Varyings output;
                float3 world = TransformObjectToWorld(input.position);
                output.position = TransformWorldToHClip(world);
                output.rockPosition = input.position.xy;
                output.uv = input.uv;
                output.cell = input.cell;
                output.face = input.face;
                output.color = input.color;
                return output;
            }

            // Трещины расходятся лучами от скола и удлиняются с каждым ударом. Расстояния в диаметрах блока.
            half Cracks(float2 offset, float radius, float progress, float hairline)
            {
                const float rays = 5;
                float seed = frac(dot(_Tool.xy, float2(12.99, 78.23)) * 7.13);
                float turn = atan2(offset.y, offset.x) / TWO_PI + 0.5;
                turn += 0.034 * sin(radius * 8 + seed * 40) + 0.010 * sin(radius * 24 + seed * 90);
                float position = turn * rays + seed;
                float index = floor(position + 0.5);
                float wrapped = index - rays * floor(index / rays);
                float ray = frac(sin(wrapped * 41.3 + seed * 91.7) * 4375.85);
                float reach = progress * (0.65 + 0.85 * ray);
                float gap = abs(position - index) / rays * TWO_PI * radius;
                half width = hairline * (1 + progress) * saturate(1.15 - radius / max(reach, 0.001));
                half crack = (1 - smoothstep(width, width + hairline, gap)) * step(radius, reach);
                // Короткие перемычки между лучами появляются ближе к концу.
                float sector = floor(position) - rays * floor(floor(position) / rays);
                float bridge = frac(sin(sector * 17.9 + seed * 53.1) * 2718.28);
                float ring = abs(radius - 0.20 - 0.30 * bridge - 0.05 * sin(turn * 60));
                half link = (1 - smoothstep(hairline * 0.6, hairline * 1.6, ring)) * step(0.25 + 0.55 * bridge, progress);
                return max(crack, link);
            }

            half4 Frag(Varyings input) : SV_Target
            {
                float2 p = input.rockPosition;
                half grain = sin(p.x * 17 + sin(p.y * 11)) * sin(p.y * 21 - p.x * 7);
                half strata = sin(p.y * 5.2 + sin(p.x * 2.8) * 1.7);
                half fractures = smoothstep(0.85, 0.98, sin(p.x * 6 + p.y * 3 + sin(p.y * 4)));
                half relief = strata * 0.035 + grain * 0.017 - fractures * 0.023;
                float2 local = input.face;
                float east = abs(local.x);
                float northEast = abs(dot(local, float2(0.5, 0.866)));
                float southEast = abs(dot(local, float2(0.5, -0.866)));
                float bevelDist = max(east, max(northEast, southEast)) / 0.433;
                half bevel = smoothstep(0.75, 0.98, bevelDist);
                half face = (input.uv.w - 0.5) * 0.105 + local.y * 0.065;
                half rim = bevel * (local.y >= 0 ? 0.085 : -0.095);
                half seam = smoothstep(0.97, 1.0, bevelDist) * 0.024;
                half3 crust = _ShellTint.rgb + relief + face + rim - seam + input.uv.y * 0.025;
                if (input.uv.z > 0.5)
                {
                    half3 backing = _ShellTint.rgb * (0.59 + 0.13 * strata + 0.12 * bevel + grain * 0.08);
                    return half4(backing, 1);
                }
                crust = lerp(crust, input.color.rgb, input.uv.x * (0.32 + fractures * 0.22));
                half exposed = 0;
                half ring = 0;
                if (_HasExcavation > 0) exposed = SAMPLE_TEXTURE2D(_Excavation, sampler_Excavation, p / _ExcavationExtent + 0.5).r;
                if (_Scan.w > 0)
                {
                    float2 offset = input.cell - _Scan.xy;
                    float squared = dot(offset, offset);
                    if (squared <= _Scan.z * _Scan.z)
                    {
                        exposed = max(exposed, _Scan.w);
                        ring = (1 - smoothstep(0.0, 0.13, _Scan.z - sqrt(squared))) * _Scan.w;
                    }
                }
                half3 rock = crust;
                if (exposed > 0)
                {
                    half3 mineral = input.color.rgb * (0.76 + relief * 2.6 + face * 1.5) + rim * 0.67 - seam;
                    if (input.color.a >= 0.2)
                    {
                        half glint = smoothstep(0.92, 0.995, sin(dot(input.cell, float2(65, 91)) + _Time.y * 2.2));
                        if (input.color.a < 0.8)
                        {
                            half polish = smoothstep(0.65, 0.98, sin(p.x * 17 - p.y * 12 + _Time.y * 1.6));
                            mineral += 0.09 * polish + 0.13 * glint * (1 - bevel);
                        }
                        else
                        {
                            half facet = sin(dot(local, float2(31, 44)) + strata * 1.45);
                            half3 sheen = lerp(half3(0.06, 0.24, 0.27), half3(0.35, 0.17, 0.38),
                                0.5 + 0.5 * sin(p.x * 9 + p.y * 7 + _Time.y * 1.2));
                            mineral += sheen * (0.17 + 0.28 * facet * facet) + glint * 0.39 * (1 - bevel);
                        }
                    }
                    rock = lerp(crust, mineral, exposed);
                }
                if (_Tool.z > 0 && distance(input.cell, _Tool.xy) < 0.0001)
                {
                    float progress = _Tool.z;
                    half flash = min(_Tool.w, 1);
                    half hot = _ToolBite.w;
                    float2 bite = (p - _ToolBite.xy) / _ToolBite.z;
                    float radius = length(bite);
                    half fill = 1 - smoothstep(progress * 0.88, progress * 0.88 + 0.035, bevelDist);
                    rock = lerp(rock, half3(1, 0.75, 0.33), fill * 0.12 * (1 - hot));
                    // Раскалённая порода светлеет от тёмно-красного к жёлтому, сильнее всего у луча.
                    half3 glow = lerp(half3(0.62, 0.09, 0.03), half3(1, 0.74, 0.32), progress * progress);
                    rock = lerp(rock, glow, hot * progress * (0.9 - 0.45 * saturate(radius)));
                    half chip = 1 - smoothstep(0.04 + 0.07 * progress, 0.09 + 0.09 * progress, radius);
                    half crack = max(Cracks(bite, radius, progress, 0.0065 / _ToolBite.z + 0.006), chip * 0.75);
                    rock = lerp(rock, lerp(rock * 0.16, half3(1, 0.93, 0.7), hot), crack);
                    rock += half3(1, 0.82, 0.52) * flash * (0.09 + 0.75 * (1 - smoothstep(0.0, 0.5, radius)));
                    rock = lerp(rock, half3(1, 0.98, 0.93), saturate(_Tool.w - 1) * 0.92);
                }
                return half4(rock + half3(0.04, 0.23, 0.25) * ring, 1);
            }
            ENDHLSL
        }
    }
}
