Shader "CarCrash/ElysianDaySky"
{
    Properties
    {
        [NoScaleOffset] _MainTex ("Coastal panorama", 2D) = "white" {}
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
            half4 _MainTex_HDR;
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
                // Only use sky from the top of the panorama. Its photographed
                // buildings otherwise tower over the actual city at street level.
                float u = .5 - atan2(ray.z,ray.x) * .15915494 + .31944;
                float v = .768 + .232 * asin(h) * .63661977;
                half3 upper = DecodeHDR(tex2D(_MainTex,float2(frac(u),v)),_MainTex_HDR);
                half3 sky = lerp(half3(.72,.818,.896),half3(.126,.351,.704),smoothstep(0,.40,h));
                sky = lerp(sky,half3(.034,.155,.424),smoothstep(.29,.98,h));
                half cover = smoothstep(.16h,.66h,dot(upper,half3(.28,.57,.15)));
                sky = lerp(sky,half3(.83,.881,.97),cover*.54h*smoothstep(.03,.18,h));
                float d = max(0,1 - dot(_SunDirection,ray));
                half glow = rcp(1 + 15*d);
                sky += half3(.48,.348,.193)*glow*glow;
                sky += half3(1,.912,.768) * (1-smoothstep(.000026,.000075,d))*2;
                return half4(sky,1);
            }
            ENDCG
        }
    }
}
