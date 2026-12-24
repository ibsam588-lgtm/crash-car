Shader "CarCrash/ContactShade"
{
    SubShader
    {
        Tags { "Queue"="Transparent-15" "RenderType"="Transparent" }
        ZWrite Off
        Cull Off
        Blend Zero OneMinusSrcAlpha
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct Vertex { float4 pos : SV_POSITION; half3 projection : TEXCOORD0; };
            Vertex vert(appdata_base v)
            {
                Vertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.projection = v.texcoord.xyz;
                return o;
            }
            fixed4 frag(Vertex i) : SV_Target
            {
                half2 p = i.projection.xy;
                half radius = dot(p,p);
                half opacity = i.projection.z * (1 - smoothstep(.025h,1.h,radius));
                return fixed4(0,0,0,opacity);
            }
            ENDCG
        }
    }
}
