Shader "CarCrash/GullFlight"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            half _ElysianWindowLights;
            struct Varyings { float4 pos:SV_POSITION; half3 color:COLOR; UNITY_FOG_COORDS(0) };
            Varyings vert(appdata_full v)
            {
                Varyings o;
                float4 path = v.texcoord;
                float t = _Time.y;
                float theta = path.x + t * (9.6/path.y) + unity_ObjectToWorld._m23 * .011;
                float s,c;
                sincos(theta,s,c);
                float3 p = v.vertex.xyz;
                float span = max(0,abs(p.x)-.085);
                float beat = 14*t + path.w;
                float flap = smoothstep(.15,.7,sin(.87*t+path.w));
                p.y += flap*span*(.38*sin(beat)+.24*sin(beat-span*1.18)) + p.x*.21;
                p.x *= 1-.13*flap*abs(sin(beat));
                float2 tangent = normalize(float2(-s,.72*c));
                float2 pos = float2(c,s*.72)*path.y + p.z*tangent + p.x*float2(tangent.y,-tangent.x);
                float h = path.z + 2.45*sin(theta*2+path.w);
                o.pos=UnityObjectToClipPos(float4(pos.x,h+p.y,pos.y,1));
                o.color = v.color.rgb * (.4-.34*_ElysianWindowLights);
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Varyings i):SV_Target
            {
                half4 c = half4(i.color,1);
                UNITY_APPLY_FOG(i.fogCoord,c);
                return c;
            }
            ENDCG
        }
    }
}
