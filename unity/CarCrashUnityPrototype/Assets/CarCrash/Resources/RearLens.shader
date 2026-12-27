Shader "CarCrash/RearLens"
{
    Properties { _Signals ("Running, reverse and stop lamps", Vector) = (0,0,0,0) }
    SubShader
    {
        Tags { "Queue"="Transparent+1" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend One One
        ZWrite Off
        ColorMask RGB
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Signals;
            half _ElysianWindowLights;
            struct Varyings { float4 position : SV_POSITION; half2 uv : TEXCOORD0; half4 color : COLOR0; };
            Varyings vert(appdata_base v)
            {
                Varyings o;
                o.position = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                half stop = step(1.5h, v.texcoord.z);
                half reverse = step(.5h, v.texcoord.z) - stop;
                half strength = dot(half3(1.h-reverse-stop, reverse, stop), _Signals.xyz);
                strength = max(strength,(1.h-reverse-stop) * _ElysianWindowLights * .83h);
                half facing = -normalize(ObjSpaceViewDir(v.vertex)).z;
                strength *= smoothstep(.18h, .88h, facing);
                o.color = half4(lerp(half3(1,.043,.012),half3(.67,.87,1),reverse)*strength, stop*strength);
                return o;
            }
            half4 frag(Varyings i) : SV_Target
            {
                half2 p = abs(i.uv);
                half falloff = saturate(1.h - dot(p,p));
                half halo = falloff * falloff;
                half core = (1.h-smoothstep(.46h,.58h,p.x)) * (1.h-smoothstep(.068h,.16h,p.y));
                half3 rgb = i.color.rgb*(.5h*halo*halo + core*.7h);
                rgb += half3(.91h,.12h,.025h) * (core*i.color.a);
                return half4(rgb,0);
            }
            ENDCG
        }
    }
}
