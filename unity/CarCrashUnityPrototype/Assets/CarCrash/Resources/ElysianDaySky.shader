Shader "CarCrash/ElysianDaySky"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Coastal panorama", 2D) = "white" {}
        [NoScaleOffset] _CloudNoise ("Cloud layers", 2D) = "gray" {}
        _SunDirection ("Day sun", Vector) = (0,1,0,0)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            sampler2D _CloudNoise;
            half4 _MainTex_HDR;
            half4 _ElysianRain;
            float3 _SunDirection;
            struct Sky { float4 pos: SV_POSITION; float3 dir: TEXCOORD0; };
            Sky vert(float4 vertex : POSITION)
            {
                Sky o;
                o.pos = UnityObjectToClipPos(vertex);
                o.dir = vertex.xyz;
                return o;
            }
            half4 frag(Sky i) : SV_Target
            {
                float3 ray = normalize(i.dir);
                float h = saturate(ray.y);
                half rain = saturate(_ElysianRain.y);
                float d = max(0, 1 - dot(_SunDirection, ray));
                half halo = rcp(1 + 5 * d);

                // Keep the milky marine haze close to the waterline. Most of
                // the chase camera's sky fits in the first 16 degrees above it.
                half3 horizon = lerp(half3(.664,.796,.866),half3(1,.84,.65),halo);
                half3 sky = lerp(horizon,half3(.084,.325,.666),1 - rcp(1 + 11*h + 173*h*h));
                sky = lerp(sky,half3(.037,.186,.512),smoothstep(.09,.61,h));
                sky = lerp(sky,half3(.012,.082,.292),smoothstep(.5,1,h));

                // Keep just the broad color variation of the HDR sky above the
                // photographed roofline. Its bright northern patch faces the marina.
                float u = .5 - atan2(ray.z,ray.x) * .15915494 + .31944;
                float v = .768 + .232 * asin(h) * .63661977;
                half3 upper = DecodeHDR(tex2D(_MainTex,float2(frac(u),v)),_MainTex_HDR);
                sky += (saturate(upper) - .54h) * .056h + half3(.61,.41,.22)*halo*halo;
                sky = lerp(sky,half3(.29,.414,.554),rain*.6h);

                // Warp a drifting deck, rotating the smaller lobes to break up
                // the lattice. All five samples use one small mipmapped tile.
                float2 p = ray.xz * (.071 / (.145 + h)) + float2(.326 + _Time.y*.00037, .148);
                half3 wind = tex2D(_CloudNoise,p*1.83).rgb;
                float2 uv = p + (wind.gb - .5h)*.006;
                half body = tex2D(_CloudNoise,uv).r;
                half tufts = tex2D(_CloudNoise,float2(2.12*uv.x + 1.56*uv.y, 2.12*uv.y - 1.56*uv.x)).g;
                half wisp = tex2D(_CloudNoise,uv*7.31).b;
                half fibre = tex2D(_CloudNoise, uv*float2(14.3,23.15)).g;
                half density = body*.47h + tufts*.245h + wisp*.118h + wind.r*.11h + fibre*.057h + rain*.145h;
                half cover = smoothstep(.489h,.707h,density) * smoothstep(.012,.048,h);
                cover *= 1 - .63h*smoothstep(.124,.38,h);

                // A second density sample toward the sun separates luminous
                // crowns from cool undersides without marching a volume.
                float2 toLight = _SunDirection.xz*.37 - ray.xz*.78;
                half shade = tex2D(_CloudNoise,uv + toLight*.0056).r;
                half light = saturate(.48h + (body - shade)*1.98h + (tufts - .5h)*.39h
                    - smoothstep(.61h,.87h,density)*.43h + halo*.32h);
                half3 bank = lerp(half3(.265,.376,.535),half3(1.16,1.14,1.11),light);
                bank = lerp(bank,half3(.256,.349,.452),rain*.54h);
                sky = lerp(sky,bank,cover*.94h);

                float disc = 1 - smoothstep(.000026,.000075,d);
                sky += (half3(1,.912,.768)*disc*2 + half3(.78,.64,.44)*rcp(1 + 440*d))
                    * (1 - .8h*cover) * (1 - .75h*rain);
                return half4(sky,1);
            }
            ENDCG
        }
    }
}
