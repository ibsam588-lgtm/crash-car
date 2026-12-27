Shader "CarCrash/CoastalWater"
{
    Properties { _Color ("Water color",Color)=(0.04,0.22,0.28,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        LOD 200
        CGPROGRAM
        #pragma surface surf Standard fullforwardshadows
        #pragma target 3.0
        struct Input { float3 worldPos; };
        fixed4 _Color;
        sampler2D _ElysianWaveNoise;
        half4 _ElysianRain;
        half _ElysianWindowLights;
        void surf(Input IN,inout SurfaceOutputStandard o)
        {
            float2 p = IN.worldPos.xz;
            float t = _Time.y;
            // Wind travels onshore. Sample the same tiny mip chain as the sky.
            half2 swell = tex2D(_ElysianWaveNoise,p*float2(.0039,.0015)+float2(t*.003,0)).rg;
            half2 ripple = tex2D(_ElysianWaveNoise,(p.xy+p.yx*float2(-.46,.46))*.014 + float2(0,t*.008)).gb;
            half breeze = saturate(_ElysianRain.y);
            half2 slope = ((swell-.5)*.35+(ripple-.5)*.24)*(1+breeze*.6);
            half shore = saturate((p.x-350)/23);
            half marina = smoothstep(490,495,p.y);
            half shoals = (1-shore)*(1-marina);
            half3 teal = lerp(_Color.rgb,half3(.012,.27,.245),shoals);
            half crest = sin(p.x*1.72 + t*2.15 + 1.65*swell.g + sin(p.y*.31)*.74);
            half foam = smoothstep(.73,1,crest) * shoals * smoothstep(.22,.73,ripple.x);
            o.Albedo = lerp(teal*(.82+.34*swell.x),half3(.68,.83,.83),foam);
            o.Normal=normalize(half3(slope,1));
            o.Emission = (half3(.014,.101,.14)+half3(.02,.076,.063)*shoals)
                       * (1-.77*_ElysianWindowLights)*(1-.48*breeze)*(.72+.54*swell.g);
            o.Metallic=.09;
            o.Smoothness=lerp(.72,.9,marina)-foam*.36;
            o.Alpha=1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
