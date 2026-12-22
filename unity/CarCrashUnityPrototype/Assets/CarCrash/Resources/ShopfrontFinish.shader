Shader "CarCrash/ShopfrontFinish"
{
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Lambert addshadow noforwardadd
        #pragma target 3.0

        // The alpha channel is lamp intensity. Fabric, enamel and the light strips
        // share a single opaque pass, including the instanced breakaway parasols.
        struct Input { fixed4 tint : COLOR; };

        void surf(Input IN, inout SurfaceOutput o)
        {
            o.Albedo = IN.tint.rgb;
            o.Emission = IN.tint.rgb * (IN.tint.a * 1.5h);
            o.Alpha = 1;
        }
        ENDCG
    }
    FallBack "Diffuse"
}
