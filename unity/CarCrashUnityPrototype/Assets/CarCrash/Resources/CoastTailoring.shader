Shader "CarCrash/CoastTailoring"
{
    Properties
    {
        _MainTex ("Suit",2D) = "white" {}
        _Color ("Cloth",Color) = (.22,.26,.30,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert addshadow noforwardadd
        #pragma target 3.0
        sampler2D _MainTex;
        half4 _Color;
        struct Input { float2 uv_MainTex; };
        void surf(Input IN, inout SurfaceOutput o)
        {
            half3 source = tex2D(_MainTex,IN.uv_MainTex).rgb;
            // Keep the shirt, piping and tie in the source atlas. Tint just
            // the darker wool panels, retaining the folds stitched into them.
            #ifdef UNITY_COLORSPACE_GAMMA
                half grey = source.g;
                half neutral = .165;
            #else
                half grey = LinearToGammaSpace(source).g;
                half neutral = .023;
            #endif
            half wool = 1-smoothstep(.2,.29,grey);
            half3 cloth = _Color.rgb * (source.g/neutral);
            o.Albedo = lerp(source,cloth,wool);
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
