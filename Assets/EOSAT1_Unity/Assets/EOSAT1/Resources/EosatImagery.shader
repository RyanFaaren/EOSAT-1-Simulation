// EOSAT-1 VR - real satellite imagery tiles laid on the Earth where the satellite camera looks.
// Lit like EOSAT1/Planet by _EOSAT_SunDir (day side bright, warm at the terminator); on the night
// side the tiles fade out so the planet's own night lights show through. Lives in a Resources
// folder so builds include it. Single-pass stereo included.
Shader "EOSAT1/Imagery"
{
    Properties
    {
        _MainTex ("Imagery", 2D) = "black" {}
        _Exposure ("Exposure", Range(0.2, 4)) = 1.15
        _DarkSide ("Dark side ambient", Range(0, 0.2)) = 0.004
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-499" "IgnoreProjector"="True" }
        Pass
        {
            Cull Off
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Exposure;
            float _DarkSide;
            float4 _EOSAT_SunDir;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 nWS : TEXCOORD1;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.nWS = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 N = normalize(i.nWS);
                float3 L = normalize(_EOSAT_SunDir.xyz + float3(0.0, 1e-6, 0.0));
                float ndl = dot(N, L);
                float3 day = tex2D(_MainTex, i.uv).rgb;
                float lit = saturate(ndl);
                float twilight = smoothstep(-0.08, 0.06, ndl);
                float3 col = day * (lit * 0.92 + twilight * 0.08) * _Exposure;
                col *= lerp(float3(1.0, 0.72, 0.5), float3(1.0, 1.0, 1.0), saturate(ndl * 6.0 + 0.25));
                col += day * _DarkSide;
                float a = smoothstep(-0.12, 0.02, ndl);   // night: let the planet's city lights through
                return fixed4(col, a);
            }
            ENDCG
        }
    }
    FallBack Off
}
