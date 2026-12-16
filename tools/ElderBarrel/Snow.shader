Shader "FeedLikeGrandma/TroughSnow"
{
    Properties
    {
        _SnowLevel ("Snow level", Range(0,1)) = 0
        _Color ("Placement", Color) = (1,1,1,1)
        _EmissionColor ("Highlight", Color) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        CGPROGRAM
        #pragma surface surf Standard vertex:vert addshadow
        #pragma target 3.0
        half _SnowLevel;
        half4 _Color, _EmissionColor;
        struct Input { float3 worldPos; };
        void vert(inout appdata_full v)
        {
            v.vertex.y *= saturate(_SnowLevel);
        }
        void surf(Input i, inout SurfaceOutputStandard o)
        {
            o.Albedo = half3(.57,.67,.78) * _Color.rgb;
            o.Smoothness = .18;
            o.Emission = _EmissionColor.rgb;
            o.Alpha = 1;
        }
        ENDCG
    }
    Fallback "Diffuse"
}
