Shader "CarCrash/AutomotivePaint"
{
    Properties
    {
        _Color ("Base coat", Color) = (.12,.2,.3,1)
        _MainTex ("Base texture", 2D) = "white" {}
        [Normal] _BumpMap ("Micro normal", 2D) = "bump" {}
        _BumpScale ("Micro normal strength", Range(0,1)) = .025
        _Glossiness ("Coat smoothness", Range(0,1)) = .76
        _Metallic ("Metal flake", Range(0,1)) = .38
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = .6
        [HideInInspector] _ImpactMark ("Scuff position and strength", Vector) = (0,0,0,0)
        [HideInInspector] _BodyWear ("Body wear", Range(0,1)) = 0
        [HideInInspector] _LiveryOrigin ("Livery origin and enable", Vector) = (0,0,0,0)
        [HideInInspector] _LiverySide ("Livery side axis", Vector) = (1,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 300
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf StandardSpecular fullforwardshadows addshadow
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex,_BumpMap,_OcclusionMap;
        fixed4 _Color;
        float4 _ImpactMark,_LiveryOrigin,_LiverySide;
        half _Glossiness,_Metallic,_BumpScale,_OcclusionStrength,_BodyWear;
        struct Input { float2 uv_MainTex; float2 uv_BumpMap; float3 worldPos; float3 viewDir; };
        void surf(Input IN,inout SurfaceOutputStandardSpecular o)
        {
            half3 normal=UnpackScaleNormal(tex2D(_BumpMap,IN.uv_BumpMap),_BumpScale);
            half3 pigment=tex2D(_MainTex,IN.uv_MainTex).rgb*_Color.rgb;
            if (_LiveryOrigin.w > .5)
            {
                float3 origin = mul(unity_ObjectToWorld, float4(_LiveryOrigin.xyz, 1)).xyz;
                float3 side = normalize(mul((float3x3)unity_ObjectToWorld, _LiverySide.xyz));
                float x = dot(IN.worldPos - origin, side);
                half edge = clamp(fwidth(x) * .55, .003, .036);
                half lane = abs(x);
                half style = _LiveryOrigin.w;
                half3 carbon = half3(.012,.021,.032);
                half3 cream = half3(.97,.91,.75);
                // Car-space distances keep designs continuous between body panels.
                if (style < 2.5)
                {
                    half stripe = 1 - smoothstep(-edge, edge, abs(lane - (style < 1.5 ? .098 : .116)) - (style < 1.5 ? .035 : .079));
                    pigment = lerp(pigment, style < 1.5 ? carbon : cream, stripe);
                }
                else
                {
                    half offset = style < 3.5 ? lane : abs(x - .33);
                    half band = 1 - smoothstep(-edge, edge, offset - .111);
                    half pin = 1 - smoothstep(-edge, edge, abs(offset - .151) - .012);
                    half3 accent = style < 4.5 ? half3(.99,.118,.046) : half3(.055,.78,.57);
                    pigment = lerp(pigment, style < 3.5 ? carbon : accent, band);
                    pigment = lerp(pigment, style < 3.5 ? accent : cream, pin);
                }
            }
            half abrasion = 0;
            if (_ImpactMark.w > .01)
            {
                float3 contact = mul(unity_ObjectToWorld, float4(_ImpactMark.xyz, 1)).xyz;
                float3 delta = IN.worldPos - contact;
                // Anchor abrasion to the panel. Fine scratches fade into a dull
                // patch over distance instead of aliasing into rows of white dots.
                float3 local = mul((float3x3)unity_WorldToObject, delta);
                local *= length(delta) * rsqrt(max(dot(local, local), 1e-12));
                float along = local.x + local.z * .79;
                float across = local.y + along * .13 + .011 * sin(13 * along);
                half edge = 1 - smoothstep(.06, lerp(.48, 1.06, _ImpactMark.w), length(delta) + abs(across) * .72);
                float aa = max(.004, fwidth(across));
                float gap = min(abs(across + .053), min(abs(across - .027), abs(across - .114 + along * .075)));
                half scrape = (1 - smoothstep(.003, .009 + aa, gap)) * saturate(.013 / aa);
                abrasion = edge * _ImpactMark.w * lerp(.36, .84, scrape);
                pigment = lerp(pigment, lerp(half3(.059,.056,.051), half3(.26,.25,.23), scrape), abrasion);
            }
            // Neutral dielectric highlights keep the pigment beneath the coat
            // distinct from bare coloured metal. StandardSpecular supplies the
            // per-pixel Fresnel and energy-conserving light response.
            // Layer the flake colour under a neutral, glossy clear coat. The
            // angle-dependent base keeps sculpted body edges legible in shadow.
            half facing = saturate(dot(normal,normalize(IN.viewDir)));
            half edgeCoat = (1-facing)*(1-facing);
            half gloss = (1-abrasion)*(1-_BodyWear*.65h);
            o.Albedo=pigment * lerp(.87h, .48h, edgeCoat*gloss);
            o.Specular=lerp(half3(.044,.044,.044),half3(.14,.14,.14),_Metallic)
                + pigment * (.036h * gloss);
            o.Smoothness=saturate(_Glossiness + .072h * gloss - _BodyWear * .19 - abrasion * .47);
            o.Normal=normal;
            o.Occlusion=lerp(1,tex2D(_OcclusionMap,IN.uv_MainTex).g,_OcclusionStrength);
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
