Shader "CarCrash/CityTurf"
{
    Properties
    {
        _Color ("Tint", Color) = (0.76,0.82,0.67,1)
        _MainTex ("Ground cover", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 0.8
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = 0.55
        _GlossMapScale ("Smoothness", Range(0,1)) = 0.18
        _WorldScale ("Tiles per metre", Float) = 0.5
        _Weathering ("Dryness", Range(0,1)) = 0.5
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 220
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _OcclusionMap;
        half4 _Color;
        half _WorldScale, _Weathering, _BumpScale, _GlossMapScale, _OcclusionStrength;
        float4 _ElysianRain;
        struct Input { float3 worldPos; };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz;
            float2 uv = p * _WorldScale;
            // Two oblique wavelengths of the existing turf scan break up the
            // square repeat at road speed. Keep the fine fibres in the foreground.
            float2 rotated = float2(dot(p,float2(.8,-.6)), dot(p,float2(.6,.8)));
            half3 cover = tex2D(_MainTex,uv).rgb;
            half3 broad = tex2D(_MainTex,rotated * .063).rgb;
            // Continue the broad dry patches beyond the instanced blade range.
            // The low-frequency scan and oblique vein break up their edges.
            half dry = .5 + .5 * sin(dot(p,float2(.23,.16))
                + 1.7 * sin(dot(p,float2(-.29,.39))));
            half green = saturate(.80 - .56 * dry + .16 * sin(rotated.y*.91 + .6*sin(p.x*1.8))
                                + 1.05 * (broad.g - broad.r) - (_Weathering-.5)*.73);
            half3 moss = lerp(half3(.62,.58,.44),half3(.27,.80,.72),green);
            half3 ground = lerp(cover,broad,.16 + .15 * dry) * _Color.rgb;
            half rain = _ElysianRain.x;
            o.Albedo = ground * moss * (1 - rain*.21);
            o.Normal = UnpackScaleNormal(tex2D(_BumpMap,uv), _BumpScale*.82);
            o.Occlusion = lerp(1,tex2D(_OcclusionMap,uv).g,_OcclusionStrength);
            o.Smoothness = _GlossMapScale*.58 + rain*.15;
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
