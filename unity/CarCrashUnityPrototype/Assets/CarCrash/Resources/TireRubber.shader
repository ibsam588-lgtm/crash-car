Shader "CarCrash/TireRubber"
{
    Properties { _Lifetime ("Trail lifetime", Float) = 7 }
    SubShader
    {
        Tags { "Queue"="Transparent-8" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Blend Zero OneMinusSrcAlpha
        ColorMask RGB
        ZWrite Off
        Cull Off
        Pass
        {
            CGPROGRAM
            #pragma target 3.0
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float _Lifetime;
            struct appdata { float4 position : POSITION; float4 tread : TEXCOORD0; };
            struct v2f { float4 position : SV_POSITION; float3 rubber : TEXCOORD0; };
            v2f vert(appdata i)
            {
                v2f o;
                o.position = UnityObjectToClipPos(i.position);
                float age = (_Time.y - i.tread.z) / _Lifetime;
                o.rubber = float3(i.tread.xy, i.tread.w * (1 - smoothstep(.32, 1, age)));
                return o;
            }
            fixed4 frag(v2f i) : SV_Target
            {
                // Feather the contact patch and soften tread detail in the distance.
                float x = abs(i.rubber.x);
                float detail = saturate(1 - fwidth(i.rubber.x) * 3);
                float grooves = smoothstep(.018, .09, min(x, abs(x - .48)));
                float shoulder = smoothstep(.56, .84, x) * smoothstep(.31, .48, abs(frac(i.rubber.y * 5 + x * .64) - .5));
                float rubber = lerp(.88, .62 + .38 * grooves - .26 * shoulder, detail);
                return fixed4(0, 0, 0, i.rubber.z * rubber * (1 - smoothstep(.73, 1, x)));
            }
            ENDCG
        }
    }
}
