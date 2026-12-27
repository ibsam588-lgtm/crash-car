Shader "CarCrash/ElysianSunsetSky"
{
    Properties
    {
        _SunDirection ("Sun direction", Vector) = (0, .165, .986, 0)
        _CloudNoise ("Cloud layers", 2D) = "gray" {}
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _CloudNoise;
            half4 _ElysianRain;
            float3 _SunDirection;
            struct SkyVertex { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };

            SkyVertex vert(float4 vertexPosition : POSITION)
            {
                SkyVertex o;
                o.position = UnityObjectToClipPos(vertexPosition);
                o.direction = vertexPosition.xyz;
                return o;
            }

            half4 frag(SkyVertex input) : SV_Target
            {
                float3 ray = normalize(input.direction);
                float height = saturate(ray.y);
                float distanceToSun = max(0, 1 - dot(ray, _SunDirection));
                half glow = rcp(1 + 5 * distanceToSun);
                half rain = saturate(_ElysianRain.y);

                // Rose haze at the horizon gives way to cool violet above the rooftops.
                half3 horizon = lerp(half3(.55,.28,.235), half3(1.4,.43,.126), glow);
                half3 sky = lerp(horizon, half3(.235,.175,.315), smoothstep(.018,.38,height));
                sky = lerp(sky, half3(.036,.095,.22), smoothstep(.32,.88,height));
                sky += half3(.66,.18,.045) * glow * glow * (1 - smoothstep(.12,.58,height));
                sky = lerp(sky, half3(.254,.236,.334), rain*.32h);

                // Project onto a high, gently drifting cloud deck. Mips soften distant wisps.
                float2 uv = ray.xz * float2(.039,.082) / (height + .095);
                uv.x += _Time.y * .00082;
                half body = tex2D(_CloudNoise, uv).r;
                half cloud = body * .54h
                    + tex2D(_CloudNoise, uv * 2.53).g * .29h
                    + tex2D(_CloudNoise, uv * 6.4).b * .17h + rain*.066h;
                half coverage = smoothstep(.47,.70,cloud) * smoothstep(.03,.14,height);
                half3 edge = lerp(half3(.55,.285,.255),half3(1.62,.63,.21),glow);
                half3 shade = lerp(half3(.215,.145,.21),half3(.72,.21,.12),glow);
                half sunward = tex2D(_CloudNoise, uv + _SunDirection.xz*.006).r;
                half backlight = saturate((body - sunward)*2.75h);
                half3 clouds = lerp(edge,shade,smoothstep(.46,.68,cloud) * (1 - .68h*backlight));
                clouds = lerp(clouds,half3(.19,.185,.27),rain*.48h);
                sky = lerp(sky,clouds,coverage * (1 - .62 * height));

                // The solar disc matches the directional light casting shadows in the city.
                float disc = 1 - smoothstep(.00016,.00023,distanceToSun);
                float corona = rcp(1 + 640 * distanceToSun);
                sky += (half3(2.4,1.4,.52) * corona + half3(8,6,2.9) * disc)
                    * (1 - .76 * coverage) * (1 - .68h*rain);
                return half4(sky,1);
            }
            ENDCG
        }
    }
}
