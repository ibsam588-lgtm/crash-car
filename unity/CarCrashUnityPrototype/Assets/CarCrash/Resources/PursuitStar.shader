Shader "CarCrash/PursuitStar"
{
    Properties { _State ("Time, age, burst, scale", Vector) = (0,0,0,1) }
    SubShader
    {
        Tags { "Queue"="Transparent+8" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            float4 _State;
            struct Input { float4 vertex: POSITION; float3 uv: TEXCOORD0; };
            struct Varying { float4 pos: SV_POSITION; float3 uv: TEXCOORD0; };
            Varying vert(Input v)
            {
                Varying o;
                float pop = smoothstep(0, .22, _State.x);
                if (v.uv.z > .5)
                {
                    v.vertex.y -= 1.7;
                    v.vertex.xy *= _State.w * (.35 + .65 * pop) * (1 + .64 * _State.z);
                    v.vertex.y += 1.85 * _State.w + .12 * sin(3.6 * _State.x) + _State.z;
                }
                else
                {
                    v.vertex.xz *= (.7 + .3 * pop) * (1 + _State.z);
                    v.vertex.y += .032;
                }
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }

            half4 frag(Varying i): SV_Target
            {
                float2 p = i.uv.xy;
                float r = length(p);
                float aa = max(.003, .72 * fwidth(r));
                float angle = atan2(p.x, p.y + .00001);
                half3 mint = half3(.08,1,.81);
                half3 ink = half3(.018,.09,.14);
                half3 gold = half3(1,.75,.17);
                float age = saturate(_State.y);
                float pulse = .5 + .5 * sin(_State.x * 4.1);
                float fade = smoothstep(0,.16,_State.x) * (1 - smoothstep(.92,1,age));
                float burst = _State.z;
                if (i.uv.z < .5)
                {
                    // A physical footprint with rotating white ticks at its edge.
                    float band = 1-smoothstep(.014,.035+aa,abs(r-.814));
                    float ticks = smoothstep(.35,.56,cos(8*angle-3*_State.x)) *
                                  (1-smoothstep(.011,.023+aa,abs(r-.721)));
                    float halo = saturate(1 - abs(r-.81)*5);
                    half3 tint = lerp(mint,half3(1,1,.86),ticks + band*.42);
                    return half4(tint, saturate(band + ticks + halo*halo*.42 + saturate(.8-r)*.31) * fade * (1-burst));
                }
                if (burst > 0)
                {
                    float band = 1-smoothstep(.02,.07+aa,abs(r-.62));
                    float rays = smoothstep(.82,.95,cos(angle*12)) * smoothstep(.3,.66,r) * (1-smoothstep(.72,.97,r));
                    return half4(lerp(mint,gold,rays), saturate(band+rays)*(1-burst));
                }

                float plate = 1-smoothstep(.72-aa,.72+aa,r);
                float rim = 1-smoothstep(.03,.046+aa,abs(r-.68));
                float halo = saturate(1-abs(r-.7)*3.55);
                half3 tint = ink + half3(.01,.13,.14) * saturate(.5+p.y);
                // The bright arc counts down the time left to collect the star.
                float arc = frac(angle / 6.2831853 + 1) >= age ? 1 : .24;
                tint = lerp(tint,lerp(mint,half3(1,.49,.14),smoothstep(.70,.82,age)),rim * arc);
                tint += .53 * (1-smoothstep(.004,.01+aa,abs(r-.585)));
                // Fold into five sectors and measure each straight star edge.
                float a = abs(frac(angle / 1.25663706 + .5) - .5) * 1.25663706;
                float d = r * dot(float2(sin(a),cos(a)),float2(.91,.415)) - .216;
                float star = 1-smoothstep(-aa,aa,d);
                tint = lerp(tint,lerp(gold,half3(1,.98,.71),saturate(.21+p.y*1.8)),star);
                float minus = max(abs(p.x)-.175,abs(p.y-.018)-.055);
                tint = lerp(tint,ink,1-smoothstep(-aa,aa,minus));
                float arrow = (1-smoothstep(.035,.05+aa,abs(p.y+.915-.53*abs(p.x)))) *
                              (1-smoothstep(.23,.26,abs(p.x)));
                tint = lerp(mint,tint,plate);
                return half4(tint,saturate(plate + arrow + halo*halo*(.37+.32*pulse)) * fade);
            }
            ENDCG
        }
    }
}
