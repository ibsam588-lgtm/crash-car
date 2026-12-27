Shader "CarCrash/DistantSkyline"
{
    // Project window spacing in facade coordinates. A story can be a few
    // pixels high here, so filter the mullions before applying the city fog.
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"

            half _ElysianWindowLights;

            struct Varyings
            {
                float4 pos : SV_POSITION;
                float4 facade : TEXCOORD0;
                half3 light : TEXCOORD1;
                half3 glass : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };

            Varyings vert(appdata_full v)
            {
                Varyings o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.facade = v.texcoord;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                half3 n = UnityObjectToWorldNormal(v.normal);
                half3 direct = saturate(dot(n, _WorldSpaceLightPos0.xyz)) * _LightColor0.rgb;
                o.light = v.color.rgb * (max(ShadeSH9(half4(n,1)), .07h) + direct);
                half3 view = normalize(_WorldSpaceCameraPos.xyz - world);
                half horizon = saturate(.2h + world.y * .009h + .13h * n.x);
                half rim = 1 - saturate(dot(view,n));
                half3 tint = lerp(half3(.014,.054,.087),half3(.112,.25,.32),horizon + rim*.14h);
                half sunset = 4 * _ElysianWindowLights * (1 - _ElysianWindowLights);
                tint = lerp(tint,half3(.36,.158,.087),sunset * horizon*.62h);
                o.glass = (tint + .10h * o.light) * (1 - .92h * _ElysianWindowLights);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.facade.xy;
                half2 pixel = max(fwidth(uv), .001);
                half3 color = i.light;
                if (i.facade.z > .5)
                {
                    float2 cell = floor(uv);
                    float h = frac(dot(cell,float2(.1731,.3517)) + i.facade.w);
                    half random = frac(h*(h + 3.41)*14.78);
                    half2 inset = i.facade.z < 1.5 ? half2(.42,.305) : half2(.466,.43);
                    half2 aperture = saturate(.5 + (inset - abs(frac(uv)-.5)) / pixel);
                    half window = aperture.x * aperture.y;
                    half detail = 1 - smoothstep(.34h, .85h, max(pixel.x,pixel.y));
                    window = lerp(4 * inset.x * inset.y,window,detail);
                    half3 panes = i.glass * (.76h + .36h * random);
                    half3 lamp = lerp(half3(.54,.26,.105),half3(.7,.52,.29),random);
                    half lit = lerp(.18h,step(.81h, random),detail);
                    panes += lamp * (lit * _ElysianWindowLights);
                    color = lerp(color,panes,window);
                }
                half4 result = half4(color,1);
                UNITY_APPLY_FOG(i.fogCoord,result);
                return result;
            }
            ENDCG
        }
    }
}
