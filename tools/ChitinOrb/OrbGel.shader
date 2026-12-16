Shader "FeedLikeGrandma/OrbGel"
{
    Properties
    {
        _MainTex ("Ectoplasm", 2D) = "white" {}
        _FlowMap ("Currents", 2D) = "gray" {}
        _Filled ("Clear center", Float) = 0
        _RippleDistance ("Ripple", Float) = .007
    }
    SubShader
    {
        Tags { "Queue"="Transparent-20" "RenderType"="Transparent" "DisableBatching"="True" }
        CGINCLUDE
        #include "UnityCG.cginc"
        sampler2D _MainTex, _FlowMap;
        half _Filled;
        float _RippleDistance;

        struct Output
        {
            float4 pos : SV_POSITION;
            float2 uv : TEXCOORD0;
            half3 normal : TEXCOORD1;
            float3 world : TEXCOORD2;
        };

        Output vert(appdata_base input)
        {
            Output o;
            float3 n = normalize(input.vertex.xyz);
            float t = _Time.y * 1.7;
            float wave = sin(dot(n,float3(4,7,-3)) + t) * cos(n.y*8 - t*.74);
            input.vertex.xyz += n * (wave * _RippleDistance);
            o.pos = UnityObjectToClipPos(input.vertex);
            o.world = mul(unity_ObjectToWorld,input.vertex).xyz;
            o.normal = UnityObjectToWorldNormal(input.normal);
            o.uv = input.texcoord.xy;
            return o;
        }

        // The far wall encloses the miniature (.84 radius) even at a wave trough.
        Output innerVert(appdata_base input)
        {
            input.vertex.xyz *= .96;
            return vert(input);
        }

        half4 back(Output i) : SV_Target
        {
            half3 n = normalize(i.normal);
            half face = saturate(dot(-n, normalize(UnityWorldSpaceViewDir(i.world))));
            half grain = tex2D(_MainTex, i.uv + float2(.01,-.034)*_Time.y).g;
            half light = saturate(.07 + .73*face + .30*n.y + (grain - .55)*.18);
            return half4(lerp(half3(.01,.17,.16), half3(.20,.80,.52), light),1);
        }

        half4 front(Output i) : SV_Target
        {
            half3 n = normalize(i.normal);
            half3 eye = normalize(UnityWorldSpaceViewDir(i.world));
            half edge = 1 - saturate(dot(n,eye));
            half2 flow = tex2D(_FlowMap,i.uv + float2(.025,-.056)*_Time.y).rg * 2 - 1;
            half3 tint = tex2D(_MainTex,i.uv + flow*.034).rgb;
            half3 viewN = mul((half3x3)UNITY_MATRIX_V,n);
            half2 glint = viewN.xy - half2(-.19,.73) + flow*.13;
            glint.y *= 1.7;
            half shine = saturate(1 - dot(glint,glint)*13);
            half rim = smoothstep(.31,.62,edge + .055*flow.x);
            half3 color = tint * (.80 + .22*n.y);
            color += half3(.21,.41,.33) * smoothstep(.44,.94,edge) * (1 + flow.x*.4);
            color = lerp(color,half3(.82,1,.94),shine*.74);
            half opacity = saturate(.09 + .90*rim + .57*shine*shine + .045*flow.y);
            return half4(color, lerp(1, opacity, _Filled));
        }
        ENDCG

        Pass
        {
            Cull Front ZWrite On
            CGPROGRAM
            #pragma vertex innerVert
            #pragma fragment back
            ENDCG
        }
        Pass
        {
            Cull Back ZWrite On
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment front
            ENDCG
        }
    }
}
