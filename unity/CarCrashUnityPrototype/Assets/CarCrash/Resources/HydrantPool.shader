Shader "CarCrash/HydrantPool"
{
    Properties { _Wetness ("Water", Range(0,1)) = 1 }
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

            struct Vertex { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; };
            float _Wetness;
            Vertex vert(appdata_base v)
            {
                Vertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy * 2 - 1;
                return o;
            }
            fixed4 frag(Vertex i) : SV_Target
            {
                float2 p = i.uv;
                float d = length(p) + .06 * sin(17*p.y + 3*p.x) + .035 * sin(19*p.x - 8*p.y);
                float fade = (1 - smoothstep(.82, .98, d)) * _Wetness;
                float r = length(p * float2(1, 2.7));
                float wave = sin(r * 21 - _Time.y * 9 + .7 * sin(p.x * 13));
                float glint = smoothstep(.6, 1, wave) * saturate(1 - .51 * r);
                glint *= .16 + .1 * sin(28 * p.y + 5 * p.x - _Time.y * 4);
                float3 water = lerp(float3(.038,.068,.086), float3(.76,.86,.89), glint);
                return fixed4(water, fade * .55);
            }
            ENDCG
        }
    }
}
