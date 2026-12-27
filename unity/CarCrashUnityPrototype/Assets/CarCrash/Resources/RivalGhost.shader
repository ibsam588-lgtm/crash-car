Shader "CarCrash/RivalGhost"
{
    Properties
    {
        _Livery ("Team colour", Color) = (0.1, 0.8, 0.8, 1)
        _Coverage ("Coverage", Range(0,1)) = 0.4
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        // Keep the nearest surface of each mesh, then blend its lit shell.
        // The shared stencil bit limits overlap to one layer across the car.
        Pass
        {
            ColorMask 0
            ZWrite On
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 vert(appdata_base v) : SV_POSITION { return UnityObjectToClipPos(v.vertex); }
            fixed4 frag() : SV_Target { return 0; }
            ENDCG
        }
        Pass
        {
            ZWrite Off
            ZTest Equal
            Blend SrcAlpha OneMinusSrcAlpha
            Stencil { Ref 32 ReadMask 32 WriteMask 32 Comp NotEqual Pass Replace }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            fixed4 _Livery;
            half _Coverage;
            struct Vertex
            {
                float4 pos : SV_POSITION;
                half rim : TEXCOORD0;
                half light : TEXCOORD1;
            };
            Vertex vert(appdata_base v)
            {
                Vertex o;
                o.pos = UnityObjectToClipPos(v.vertex);
                half3 n = UnityObjectToWorldNormal(v.normal);
                half3 view = normalize(UnityWorldSpaceViewDir(mul(unity_ObjectToWorld,v.vertex).xyz));
                o.rim = 1 - saturate(abs(dot(n,view)));
                o.light = saturate(.58h + n.y * .3h + n.x * .12h);
                return o;
            }
            fixed4 frag(Vertex i) : SV_Target
            {
                half edge = i.rim * i.rim;
                half3 body = lerp(_Livery.rgb, half3(.18h,.8h,.92h), .52h) * i.light;
                half alpha = saturate(_Coverage + .26h * edge);
                return fixed4(lerp(body,half3(.65h,1,.97h),edge),alpha);
            }
            ENDCG
        }
    }
}
