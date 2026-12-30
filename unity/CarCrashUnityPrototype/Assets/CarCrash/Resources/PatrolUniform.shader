Shader "CarCrash/PatrolUniform"
{
    Properties
    {
        _MainTex ("Fabric or skin", 2D) = "white" {}
        _Color ("Tint", Color) = (1,1,1,1)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" "DisableBatching"="True" }
        CGPROGRAM
        #pragma surface surf Lambert vertex:pose noforwardadd
        #pragma target 3.0
        sampler2D _MainTex;
        half4 _Color;
        float4x4 _ToSeat, _FromSeat;
        float3 _Inward;
        struct Input { float2 uv_MainTex; };

        void pose(inout appdata_full v)
        {
            // The seated model has baked hands at the rim of the steering wheel.
            // Extend the elbows and close both hands around a single grip.
            float3 p = mul(_ToSeat, v.vertex).xyz;
            float arm = smoothstep(.095,.32,p.z) * smoothstep(.11,.24,-p.y) * (1-smoothstep(.42,.6,-p.y));
            p.z *= 1-.8*smoothstep(.48,.65,-p.y);
            p.x *= 1-.76*arm;
            p.y += .177*arm;
            p.z += .13*arm;
            // Anchor the hips inside the door, independently of the aiming yaw.
            p += _Inward * (smoothstep(.15,.67,-p.y) * (1-arm));
            v.vertex = mul(_FromSeat, float4(p,1));
        }
        void surf(Input i, inout SurfaceOutput o)
        {
            o.Albedo = tex2D(_MainTex,i.uv_MainTex).rgb * _Color.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
