Shader "CarCrash/HelmetFinish"
{
    Properties
    {
        _Team("Team",Color) = (.03,.9,.7,1)
        _Design("Livery",Float) = 0
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            struct Varying
            {
                float4 pos:SV_POSITION;
                float2 uv:TEXCOORD0;
                float3 n:TEXCOORD1;
                float3 view:TEXCOORD2;
            };
            float4 _Team;
            float _Design;
            Varying vert(appdata_base v)
            {
                Varying o;
                o.pos=UnityObjectToClipPos(v.vertex);
                o.uv=v.texcoord.xy;
                o.n=UnityObjectToWorldNormal(v.normal);
                o.view=WorldSpaceViewDir(v.vertex);
                return o;
            }
            float band(float dist, float halfWidth)
            {
                float aa=max(.002,min(.08,fwidth(dist)));
                return 1-smoothstep(halfWidth-aa,halfWidth+aa,abs(dist));
            }
            half4 frag(Varying i):SV_Target
            {
                float x=abs(i.uv.x), y=i.uv.y;
                float3 n=normalize(i.n), v=normalize(i.view);
                float3 r=reflect(-v,n);
                float rim=pow(1-saturate(dot(v,n)),3);
                half3 pearl=half3(.92,.95,1), dark=half3(.028,.039,.067);
                half3 paint=_Design<.5 ? pearl : _Design<1.5 ? dark : _Team.rgb;
                half3 stripe=_Design<1.5 ? _Team.rgb : pearl;
                float slope=y+.66-.36*x;
                float crown=(x-.52)*(.99-y);
                if (_Design<.5)
                {
                    paint=lerp(paint,dark,band(crown,.105));
                    paint=lerp(paint,stripe,band(crown,.077));
                    paint=lerp(paint,stripe,band(slope,.08));
                }
                else if(_Design<1.5)
                {
                    paint=lerp(paint,stripe,band(crown,.18));
                    paint=lerp(paint,pearl,band(crown,.025));
                    paint=lerp(paint,stripe,band(slope+.13,.11));
                }
                else
                {
                    paint=lerp(paint,dark,band(y-.8+.25*x,.085));
                    paint=lerp(paint,stripe,band(y-.68+.25*x,.036));
                    paint=lerp(paint,dark,band(slope,.17));
                    paint=lerp(paint,pearl,band(slope,.036));
                }
                float hinge=length(float2((x-1.52)*.83,y+.015));
                float edge=max(abs(y+.035+.026*cos(x*3.6))-.312+.06*x*x,x-1.49);
                float vents=band(y+.69,.091)*band(x-.3,.18)*band(frac(x*14+y*.63)-.5,.34);
                paint=lerp(paint,dark,saturate(vents+band(y+.83,.033)+band(y-.408,.019)));
                paint=lerp(paint,dark,band(y-.54,.035)*band(x-.18,.118));
                if(edge<.053 || hinge<.131 || y<-.88)paint=dark*.68;
                // Reflected light strips across the clear coat and curved iridium visor.
                float light=.42+.48*saturate(dot(n,normalize(float3(.36,.78,.62))))+.20*max(0,n.y);
                float strip=band(r.y-.51+.23*r.x,.048)*smoothstep(-.6,.2,r.z);
                float spec=pow(saturate(dot(r,normalize(float3(-.5,.65,.55)))),34);
                half3 col=paint*light+strip*.32+spec*.46+rim*half3(.24,.34,.45);
                if(edge<0 && hinge>.125)
                {
                    float sky=smoothstep(-.33,.64,r.y);
                    float3 top=_Design<.5 ? float3(.13,.64,.81) : _Design<1.5 ?
                        float3(.97,.41,.065) : float3(.49,.28,.94);
                    col=lerp(dark*.38,top,sky*sky);
                    col+=top*band(r.y+.19-.04*sin(r.x*21),.018)*.26;
                    col+=strip*.72+spec*.46+rim*.24;
                    col*=.6+.4*smoothstep(0,.08,-edge);
                }
                if(hinge<.115)col=dark+pearl*(band(hinge-.081,.009)+band(hinge,.026))*.65;
                // The parcel shelf and headliner screen the rear of the helmet.
                // Keep the pearl visor bright in the driver portrait and showroom.
                float rear = smoothstep(.48,.89,-mul((float3x3)unity_WorldToObject, v).z);
                col *= lerp(1,.074,rear*smoothstep(2.5,5.5,length(i.view)));
                return half4(col,1);
            }
            ENDCG
        }
    }
}
