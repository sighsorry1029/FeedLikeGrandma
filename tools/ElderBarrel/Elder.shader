Shader "FeedLikeGrandma/ElderBark"
{
    Properties
    {
        _MainTex ("Elder bark", 2D) = "white" {}
        _Spirit ("Ectoplasm", Float) = 1
        _Color ("Placement", Color) = (1,1,1,1)
        _EmissionColor ("Highlight", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard addshadow
        #pragma target 3.0
        sampler2D _MainTex;
        half4 _Color, _EmissionColor;
        half _Spirit;
        struct Input { float2 uv_MainTex; };

        void surf(Input i, inout SurfaceOutputStandard o)
        {
            float2 p = i.uv_MainTex * 256;
            half4 atlas = tex2D(_MainTex, i.uv_MainTex);
            half3 pigment = atlas.rgb;
            if (p.x > 188 && p.y > 188)
            {
                // Only the inset and its thin side veins use this atlas tile.
                float2 v = p - 222;
                float s, c;
                sincos(_Time.y * .46 + .18 * sin(.84 * _Time.y + length(v) * .19), s, c);
                float2 uv = (float2(v.x*c - v.y*s, v.x*s + v.y*c) + 222) / 256;
                half3 gel = tex2Dlod(_MainTex, float4(uv, 0, 0)).rgb;
                pigment = lerp(half3(.074,.028,.009), gel * .29, _Spirit);
                o.Emission = gel * _Spirit * half3(.90,1.36,1.12);
                o.Smoothness = .43 * _Spirit;
            }
            else if (p.x < 90 && p.y > 162)
            {
                // End grain is baked into the same atlas. Keep the plain wood intact.
                half sap = (1 - atlas.a) * _Spirit;
                half flow = .86 + .14 * sin(.94 * _Time.y + p.x * .16 + p.y * .09);
                pigment = lerp(pigment, half3(.024,.26,.15), sap);
                o.Emission = half3(.045,.69,.43) * (sap * flow);
            }
            else if (p.x > 90 && p.x < 135 && p.y > 162 && p.y < 215)
            {
                o.Metallic = .38;
                o.Smoothness = .43;
            }
            o.Albedo = pigment * _Color.rgb;
            o.Emission = o.Emission * _Color.rgb + _EmissionColor.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
