Shader "CarCrash/ShowroomContact"
{
    SubShader
    {
        Tags { "Queue"="Transparent-10" "RenderType"="Transparent" "DisableBatching"="True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Footprint, _Hub0, _Hub1, _Hub2, _Hub3;
            struct output { float4 pos : SV_POSITION; half2 floor : TEXCOORD0; };
            output vert(appdata_base v)
            {
                output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.floor = v.vertex.xy * (_Footprint.xy * 2 + 1.6);
                return o;
            }
            half tire(half2 delta)
            {
                half2 d = delta / (_Footprint.z * half2(.95, 1.48));
                return 1 - smoothstep(.02, 1, dot(d,d));
            }
            half4 frag(output i) : SV_Target
            {
                half2 p = i.floor;
                half2 q = abs(p) - _Footprint.xy + .38;
                half dist = length(max(q,0)) + min(max(q.x,q.y),0) - .38;
                half chassis = (1 - smoothstep(-.55,.46,dist)) * _Footprint.w;
                half tires = max(max(tire(p-_Hub0.xy),tire(p-_Hub1.xy)),max(tire(p-_Hub2.xy),tire(p-_Hub3.xy)));
                return half4(.004,.008,.01,lerp(chassis,.94,tires));
            }
            ENDCG
        }
    }
}
