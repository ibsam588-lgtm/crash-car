Shader "CarCrash/HydrantJet"
{
    Properties { _MainTex ("Turbulence", 2D) = "gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-5" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _Flow; // scaled age, pressure, head height, rise time
            float3 _Lean;
            struct Vertex { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            Vertex vert(appdata_base input)
            {
                Vertex o;
                float t = input.texcoord.y;
                float3 origin = mul(unity_ObjectToWorld, float4(0,0,0,1)).xyz;
                float3 view = _WorldSpaceCameraPos - origin;
                float3 side = normalize(float3(view.z, 0, -view.x) + float3(.0001, 0, 0));
                // An initially narrow, aerating jet follows the same ballistic
                // path and side drift as the discrete droplets around it.
                float travel = t * _Flow.w;
                float rise = travel * 4.905 * (_Flow.w - travel);
                float3 world = origin + _Lean * (travel * _Flow.y);
                world.y += t * _Flow.z + rise;
                world.xz += travel * .04 * sin(float2(17,21) * (travel - _Flow.x));
                float width = (.19 + travel * (.44 + travel * .52)) * sqrt(_Flow.y);
                world += side * input.texcoord.x * width;
                o.pos = UnityWorldToClipPos(world);
                o.uv = input.texcoord.xy;
                return o;
            }

            fixed4 frag(Vertex i) : SV_Target
            {
                float t = i.uv.y;
                float travel = t * _Flow.w;
                float2 uv = float2(i.uv.x, travel - _Flow.x);
                // Different lateral and vertical frequencies produce filaments
                // low down, breaking into short eddies near the head.
                half3 swirl = tex2D(_MainTex, uv * float2(.10,.19)).rgb - .5h;
                uv.x += swirl.r * (.24 + .45 * travel);
                half3 streaks = tex2D(_MainTex, uv * float2(.42,.53) + swirl.gb * .035).rgb;
                half3 foam = tex2D(_MainTex, uv * float2(.93,1.85) + swirl.bg * .081).rgb;
                half mass = .40h * streaks.r + .35h * foam.g + .25h * (swirl.g + .5h);
                half radius = abs(uv.x);
                half coverage = smoothstep(.02h,.27h, .49h - radius + (mass - .5h) * 1.1h);
                half spray = (1 - smoothstep(.1h,.98h,radius)) * (.08h + .38h * travel);
                half cap = (1 - smoothstep(.58h,1.0h,t + .25h * (.5h - mass))) *
                           (1 - smoothstep(.94h,1.0h,t));
                half sparkle = smoothstep(.60h,.86h, .58h * streaks.g + .42h * foam.b);
                half bubbles = smoothstep(.25h,.83h,mass + travel * .16h);
                half3 water = lerp(half3(.105,.24,.31), half3(.75,.90,.97), bubbles);
                water += sparkle * .40h;
                half alpha = (.34h + .43h * mass + .17h * sparkle) * coverage + spray * .54h;
                return fixed4(water, alpha * cap * saturate(_Flow.y * 3));
            }
            ENDCG
        }
    }
}
