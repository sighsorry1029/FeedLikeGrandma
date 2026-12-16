Shader "FeedLikeGrandma/OrbChitin"
{
    Properties { _MainTex ("Shell plates", 2D) = "white" {} }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            Tags { "LightMode"="ForwardBase" }
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "UnityCG.cginc"
            #include "Lighting.cginc"
            sampler2D _MainTex;
            struct Output
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                half3 lighting : TEXCOORD1;
                half glint : TEXCOORD2;
                UNITY_FOG_COORDS(3)
            };
            Output vert(appdata_base v)
            {
                Output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                half3 n = UnityObjectToWorldNormal(v.normal);
                float3 world = mul(unity_ObjectToWorld,v.vertex).xyz;
                half3 light = normalize(UnityWorldSpaceLightDir(world));
                half3 eye = normalize(UnityWorldSpaceViewDir(world));
                o.lighting = max(.23,ShadeSH9(half4(n,1)) * .67) + _LightColor0.rgb * (.66 * saturate(dot(n,light)));
                o.glint = pow(saturate(dot(n,normalize(light + eye))),14) * .125;
                UNITY_TRANSFER_FOG(o,o.pos);
                return o;
            }
            half4 frag(Output i) : SV_Target
            {
                half3 shell = tex2D(_MainTex,i.uv).rgb;
                half4 color = half4(shell*i.lighting + _LightColor0.rgb*i.glint,1);
                UNITY_APPLY_FOG(i.fogCoord,color);
                return color;
            }
            ENDCG
        }
    }
}
