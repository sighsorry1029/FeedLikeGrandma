Shader "FeedLikeGrandma/OrbSpirit"
{
    Properties { _MainTex ("Creature", 2D) = "black" {} }
    SubShader
    {
        // Draw a thin veil over the moving gel. Both hoops and intervening
        // geometry still occlude the portrait normally.
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "DisableBatching"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MainTex_TexelSize;

            struct Output
            {
                float4 pos : SV_POSITION;
                float2 face : TEXCOORD0;
            };

            Output vert(float4 vertex : POSITION)
            {
                Output o;
                o.pos = UnityObjectToClipPos(vertex);
                // View-relative projection for each camera, including a camera
                // looking down at a tilted drop. No CPU billboarding required.
                float3 eye = normalize(-UnityObjectToViewPos(float3(0,0,0)));
                float3 right = normalize(cross(float3(0,1,0), eye));
                float3 up = cross(eye, right);
                float3 n = normalize(mul((float3x3)UNITY_MATRIX_MV, vertex.xyz));
                o.face = float2(dot(n, right), dot(n, up));
                return o;
            }

            half4 frag(Output i) : SV_Target
            {
                float r2 = dot(i.face, i.face);
                float2 uv = .5 + i.face * (.554 + .076 * r2);
                // Skip the render target border, just as the inventory icon does.
                clip(.478 - max(abs(uv.x - .5), abs(uv.y - .5)));
                // Keep the low-resolution markings crisp up close, with a narrow
                // transition at texel edges as the camera moves.
                float2 pixel = uv * _MainTex_TexelSize.zw;
                uv = (floor(pixel) + smoothstep(.25,.75,frac(pixel))) * _MainTex_TexelSize.xy;
                half4 p = tex2D(_MainTex, uv);
                float2 d = _MainTex_TexelSize.xy * 1.35;
                half edge = (tex2D(_MainTex, uv + d.xy).a + tex2D(_MainTex, uv - d.xy).a +
                             tex2D(_MainTex, uv + float2(d.x,-d.y)).a +
                             tex2D(_MainTex, uv + float2(-d.x,d.y)).a) * .25;
                half light = dot(p.rgb, half3(.299,.587,.114));
                half3 spirit = lerp(half3(.012,.075,.09), half3(.62,.97,.90), light*light);
                spirit = lerp(spirit, p.rgb, .29);
                half rim = saturate(edge - p.a);
                half opacity = (.86 * p.a + .95 * rim) * (1 - smoothstep(.51,.84,r2));
                return half4(lerp(spirit, half3(.6,1,.89), saturate(2.5 * rim)), opacity);
            }
            ENDCG
        }
    }
}
