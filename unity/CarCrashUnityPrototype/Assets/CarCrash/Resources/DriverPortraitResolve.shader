Shader "Hidden/CarCrash/DriverPortraitResolve"
{
    Properties { _MainTex ("Portrait", 2D) = "white" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment resolve
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            half4 resolve(v2f_img i) : SV_Target
            {
                // Average the supersampled portrait. Transparent cracks between split
                // vertices can be filled where two opposite neighbors cover the gap.
                half4 c = tex2D(_MainTex, i.uv);
                if (c.a >= .999h) return c;
                float2 stepUV = abs(_MainTex_TexelSize.xy) * 3;
                half4 left = tex2D(_MainTex, i.uv - float2(stepUV.x, 0));
                half4 right = tex2D(_MainTex, i.uv + float2(stepUV.x, 0));
                half4 above = tex2D(_MainTex, i.uv + float2(0, stepUV.y));
                half4 below = tex2D(_MainTex, i.uv - float2(0, stepUV.y));
                half4 around = left + right + above + below;
                half covered = max(min(left.a, right.a), min(above.a, below.a));
                half fill = (1 - c.a) * smoothstep(.5h, .95h, covered);
                c.rgb += fill * around.rgb / max(.001h, around.a);
                c.a += fill;
                c.rgb /= max(.001h, c.a);
                return c;
            }
            ENDCG
        }
    }
}
