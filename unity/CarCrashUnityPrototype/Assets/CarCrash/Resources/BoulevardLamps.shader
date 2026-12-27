Shader "CarCrash/BoulevardLamps"
{
    SubShader
    {
        Tags { "Queue"="Transparent-17" "RenderType"="Transparent" "IgnoreProjector"="True" }
        ZWrite Off
        Blend One One
        ColorMask RGB
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half _ElysianWindowLights;
            half4 _ElysianRain;
            struct Varying { float4 pos:SV_POSITION; half3 uv:TEXCOORD0; half fade:TEXCOORD1; };
            Varying vert(appdata_base v)
            {
                Varying o;
                float3 p = UnityObjectToViewPos(v.vertex);
                half bulb = v.texcoord.z;
                o.fade = (1-smoothstep(112,164,-p.z)) * _ElysianWindowLights;
                float size = 1.28 + min(max(-p.z,0)*.011,1);
                p.xy += v.texcoord.xy * bulb * size;
                p.z += bulb * .17;
                o.pos = mul(UNITY_MATRIX_P,float4(p,1));
                o.uv = v.texcoord.xyz;
                return o;
            }
            half4 frag(Varying i):SV_Target
            {
                half d = dot(i.uv.xy,i.uv.xy);
                half falloff = saturate(1-d);
                half haze = (.27h + .22h*_ElysianRain.y) / (1+24*d);
                half lamp = haze + 2.2h/(1+600*d);
                half pool = .034h * (1+.28h*_ElysianRain.x);
                half intensity = lerp(pool, lamp, i.uv.z) * falloff * falloff * i.fade;
                return half4(half3(1,.51,.195)*intensity,0);
            }
            ENDCG
        }
    }
}
