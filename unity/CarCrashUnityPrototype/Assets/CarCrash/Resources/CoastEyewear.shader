Shader "CarCrash/CoastEyewear"
{
    Properties { _Glass ("Lens",Color) = (.06,.15,.18,1) }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            half4 _Glass;
            struct Vertex { float4 pos:SV_POSITION; half2 uv:TEXCOORD0; };
            Vertex vert(appdata_base v)
            {
                Vertex o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                o.uv.y+=normalize(WorldSpaceViewDir(v.vertex)).y*.45;
                return o;
            }
            half4 frag(Vertex i):SV_Target
            {
                half sky=smoothstep(-.2,.75,i.uv.y);
                half3 frame=half3(.012,.013,.017)+.027*sky;
                half3 lens=_Glass.rgb*(.25+sky)+.012;
                if(i.uv.x>1.5) return half4(.45,.29,.16,1);
                return half4(i.uv.x>.5?lens:frame,1);
            }
            ENDCG
        }
    }
}
