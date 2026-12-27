Shader "CarCrash/CityGrassBlades"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        CGPROGRAM
        #pragma target 3.5
        #pragma surface surf Lambert vertex:Sway noforwardadd nolightmap

        float4 _ElysianRain;
        struct Input { fixed4 blade : COLOR; };

        void Sway(inout appdata_full v)
        {
            float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
            float3 delta = world - _WorldSpaceCameraPos;
            // Shrink into the textured ground rather than dithering tiny triangles.
            float2 band = lerp(float2(20, 64), float2(57, 289), v.color.a);
            float fade = 1 - smoothstep(band.x, band.y, dot(delta, delta));
            float gust = sin(dot(world.xz, float2(.72, .51)) + _Time.y * 1.75)
                       + .42 * sin(dot(world.xz, float2(-1.1, 1.7)) + _Time.y * 3.1);
            // Broad dry areas match the ground colour beneath the instances.
            // Wind moves the tips independently of the growth pattern.
            float dry = .5 + .5 * sin(dot(world.xz, float2(.23,.16))
                + 1.7 * sin(dot(world.xz, float2(-.29,.39))));
            float tuft = sin(dot(world.xz,float2(3.12,-4.15)) + sin(world.x * 6.8));
            float growth = clamp(1.2 - .45 * dry + .29 * tuft, .45, 1.45);
            v.color.rgb *= lerp(float3(.79,1.05,.91), float3(1.16,.84,.68), dry)
                * (.97 + tuft * .13) * (1 - _ElysianRain.x * .21);
            float flex = max(0, v.vertex.y) * growth;
            v.vertex.y = lerp(-.003, min(0, v.vertex.y) + flex, fade);
            float3 breeze = mul((float3x3)unity_WorldToObject, float3(.105, 0, .039));
            v.vertex.xyz += breeze * (gust * flex * fade);
        }

        void surf(Input IN, inout SurfaceOutput o)
        {
            o.Albedo = IN.blade.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback Off
}
