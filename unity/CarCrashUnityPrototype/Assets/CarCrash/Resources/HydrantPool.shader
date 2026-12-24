Shader "CarCrash/HydrantPool"
{
    Properties { _MainTex ("Turbulence", 2D) = "gray" {} }
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct Vertex { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half grazing : TEXCOORD1; };
            sampler2D _MainTex;
            float4 _Flow;
            Vertex vert(appdata_base v)
            {
                Vertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                o.grazing = 1 - saturate(normalize(WorldSpaceViewDir(v.vertex)).y);
                return o;
            }
            fixed4 frag(Vertex i) : SV_Target
            {
                float2 p = i.uv;
                float age = _Flow.x;
                float spread = sqrt(saturate(age / 3.8));
                float channel = sqrt(saturate((age - .65) / 3.4));
                float wet = 1 - smoothstep(8, 13, age);
                half3 irregular = tex2D(_MainTex,p * .088).rgb - .5h;
                float2 shelf = (p - float2(.34 * spread,0)) / (.13 + spread * float2(1.21,1.72));
                float2 gutter = (p - float2(1.29,.18 * channel)) / (.04 + channel * float2(.77,2.03));
                float edge = min(length(shelf), length(gutter) + 1 - saturate(channel*3));
                edge += .30 * irregular.x + .18 * irregular.y;
                half fade = (1 - smoothstep(.82,1.,edge)) * wet;
                float r = length(p);
                float phase = r * 23 - age * 12 + irregular.x * 2.;
                half3 ripple = tex2D(_MainTex, p * float2(.31,.18) - float2(age*.082,0)).rgb;
                half waves = sin(phase + ripple.g * 2.8h) * (1 - smoothstep(.3, 1.9, r));
                half glint = smoothstep(.63h,1.h, .53h * ripple.r + .25h * waves + .33h * ripple.b);
                half sky = i.grazing * i.grazing * (.22h + .06h * waves + .11h * irregular.y);
                half3 water = lerp(half3(.018,.037,.046), half3(.44,.66,.82), sky);
                water += glint * (.055h + .23h * _Flow.y) + .014h * smoothstep(.72h,.9h,edge);
                return fixed4(water, fade * (.56h + glint * .16h));
            }
            ENDCG
        }
    }
}
