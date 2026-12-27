Shader "CarCrash/CitySurface"
{
    Properties
    {
        _Color ("Tint", Color) = (1,1,1,1)
        _MainTex ("Albedo", 2D) = "white" {}
        [Normal] _BumpMap ("Normal", 2D) = "bump" {}
        _BumpScale ("Normal strength", Range(0,2)) = 0.6
        _MetallicGlossMap ("Metal / smoothness", 2D) = "white" {}
        _OcclusionMap ("Occlusion", 2D) = "white" {}
        _OcclusionStrength ("Occlusion strength", Range(0,1)) = 0.55
        _GlossMapScale ("Smoothness", Range(0,1)) = 0.4
        _WorldScale ("Tiles per metre", Float) = 0.5
        _RoadFinish ("Road aggregate and wheel wear", Range(0,1)) = 0
        _Weathering ("Weathering", Range(0,1)) = 0.3
        _VertexTint ("Use baked facade colours", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 250
        CGPROGRAM
        #pragma target 3.0
        #pragma surface surf Standard fullforwardshadows addshadow
        #include "UnityStandardUtils.cginc"
        sampler2D _MainTex, _BumpMap, _MetallicGlossMap, _OcclusionMap;
        fixed4 _Color;
        float4 _ElysianRain; // wetness, shower strength, car forward XZ
        float4 _ElysianRearLights; // rear centre XZ, lamp offset, intensity
        half _RoadFinish;
        half _ElysianWindowLights;
        half3 _ElysianShopGlow;
        half _BumpScale, _GlossMapScale, _WorldScale, _Weathering, _OcclusionStrength, _VertexTint;
        struct Input { float3 worldPos; float3 worldNormal; fixed4 color : COLOR; INTERNAL_DATA };
        void surf(Input IN, inout SurfaceOutputStandard o)
        {
            float3 baseNormal=normalize(WorldNormalVector(IN,float3(0,0,1)));
            float3 axis=abs(baseNormal);
            float2 uv;
            if(axis.y>axis.x && axis.y>axis.z)uv=IN.worldPos.xz*_WorldScale;
            else if(axis.x>axis.z)uv=IN.worldPos.zy*_WorldScale;
            else uv=IN.worldPos.xy*_WorldScale;
            half3 detail=UnpackScaleNormal(tex2D(_BumpMap,uv),_BumpScale);
            float3 worldDetail;
            if(axis.y>axis.x && axis.y>axis.z)worldDetail=float3(detail.x,detail.z*sign(baseNormal.y),detail.y);
            else if(axis.x>axis.z)worldDetail=float3(detail.z*sign(baseNormal.x),detail.y,detail.x);
            else worldDetail=float3(detail.x,detail.y,detail.z*sign(baseNormal.z));
            float3 tangent=normalize(WorldNormalVector(IN,float3(1,0,0)));
            float3 bitangent=normalize(WorldNormalVector(IN,float3(0,1,0)));
            o.Normal=float3(dot(worldDetail,tangent),dot(worldDetail,bitangent),dot(worldDetail,baseNormal));
            float variation=sin(IN.worldPos.x*.17+sin(IN.worldPos.z*.093))*sin(IN.worldPos.z*.21+IN.worldPos.y*.13);
            float macro=1+variation*.12*_Weathering;
            float baseDirt=lerp(1,lerp(.69,1,smoothstep(.12,2.6,IN.worldPos.y)),_Weathering*(1-axis.y));
            o.Albedo=tex2D(_MainTex,uv).rgb*_Color.rgb*lerp(half3(1,1,1),IN.color.rgb,_VertexTint)*macro*baseDirt;
            half4 mask=tex2D(_MetallicGlossMap,uv);
            o.Metallic=mask.r;
            o.Smoothness=saturate(mask.a*_GlossMapScale*(1-variation*.18));
            if (_RoadFinish > .5h && baseNormal.y > .96)
            {
                // Pull non-repeating aggregate from the road scan at different scales.
                // Sampling across the grain softens the four-metre tile repeats.
                float2 road=IN.worldPos.xz;
                float2 rotated = float2(road.x*.8+road.y*.6,road.y*.8-road.x*.6);
                half3 dust = tex2D(_MainTex,rotated*.044h).rgb;
                half3 stones = tex2D(_MainTex,rotated*.87h).rgb;
                half grain = clamp(stones.g*4-.33,-.3,.29);
                half abrasion = clamp(dust.g*4-.36,-.33,.29);
                half mottling = saturate(.53+grain+abrasion);
                // Main avenues and the waterfront have through lanes in both directions.
                float avenue = 54*floor(road.x/54+.5);
                float axisX = road.x > 283 ? road.x - 294.67 : road.x - avenue;
                if (abs(avenue)==108 || abs(avenue)==216) axisX=26;
                float side=abs(axisX);
                half lane = abs(frac((side+.12)*.22222)-.5)*4.5;
                half track = 1-smoothstep(.09,.55,abs(lane-.81+abrasion*.24));
                half wear = track * (1-smoothstep(7.4,8.6,side))*(.47+.53*mottling);
                half edge = smoothstep(7.5,9,side)*(1-smoothstep(9,10.25,side));
                half speckle = 1-smoothstep(10.,37.,distance(IN.worldPos,_WorldSpaceCameraPos));
                half3 base = o.Albedo * half3(.68,.744,.82);
                o.Albedo=base*(.94 + .48*abrasion + grain*speckle*.57 - .145*wear - .15*edge);
                o.Smoothness=saturate(o.Smoothness + .086 + .072*wear + .07*abrasion);
                // Low warm spill at shop-lined curbs. The centre of each avenue
                // keeps its cooler reflected sky, even after a shower.
                half warm = smoothstep(4.4,9.,side)*(1-smoothstep(9.,11.,side));
                half pool = saturate(.55h + .59h*sin(road.y*.33 + sign(axisX)*1.9));
                o.Emission = _ElysianShopGlow * (pool*warm*.062h*_ElysianWindowLights);
            }
            // Only the upward road, patch and paving finishes take a water film.
            // The existing street cubemap provides the skyline in Standard's
            // specular pass, without a second full-scene render on the phone.
            if (_ElysianRain.x > .001 && _GlossMapScale >= .29 && baseNormal.y > .98 && IN.worldPos.y < .24)
            {
                half pool = smoothstep(-.35, .38, variation + (mask.a - .5) * .48 + detail.y * .25);
                half water = _ElysianRain.x * lerp(.32, .94, pool);
                o.Albedo *= lerp(1, .65, water);
                o.Smoothness = lerp(o.Smoothness, .84, water);
                o.Metallic = lerp(o.Metallic, .09, water);
                o.Normal = normalize(lerp(o.Normal, half3(0,0,1), water * .79));

                // Short, expanding rings break up the reflection near the viewer.
                float2 tile = IN.worldPos.xz * 1.45;
                float2 delta = frac(tile) - .5;
                float seed = frac(dot(floor(tile), float2(.7381, .3183)));
                delta += (frac(seed * float2(16.27, 47.43)) - .5) * .36;
                float age = frac(_Time.y * 2.4 + seed);
                half ring = saturate(1 - abs(length(delta) - age * .31) * 29);
                half strength = ring * (1 - age) * _ElysianRain.y * pool;
                o.Normal.xy += delta * strength * 1.4;

                // The baked street probe cannot contain the moving player's brake
                // lights. Stretch their twin highlights toward the viewer instead.
                float2 fromRear = IN.worldPos.xz - _ElysianRearLights.xy;
                float2 heading = _ElysianRain.zw;
                float trail = -dot(fromRear, heading);
                if (trail > 0 && trail < 5 && dot(_WorldSpaceCameraPos.xz - IN.worldPos.xz, heading) < 0)
                {
                    float side = dot(fromRear, float2(heading.y, -heading.x));
                    half beam = abs(abs(side + detail.x * .22) - _ElysianRearLights.z);
                    half smear = saturate(1 - beam / (.17 + trail * .135)) * (1 - trail * .2);
                    o.Emission += half3(.9,.048,.012) * (smear * smear * water * _ElysianRearLights.w);
                }
            }
            o.Occlusion=lerp(1,tex2D(_OcclusionMap,uv).g,_OcclusionStrength);
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Standard"
}
