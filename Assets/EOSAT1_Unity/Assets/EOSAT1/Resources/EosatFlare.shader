// EOSAT-1 VR - one lens-flare ghost (SunFlare): a soft coloured disc, or a ring, additive.
// _Ring 0 = a filled soft disc, 1 = a thin ring. Lives in Resources so builds include it.
Shader "EOSAT1/Flare"
{
    Properties
    {
        _Color ("Colour", Color) = (0.4, 1, 0.6, 1)
        _Ring ("Ring (0 disc, 1 ring)", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Transparent+50" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            ZTest Always
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Color;
            float _Ring;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float r = length(i.uv * 2.0 - 1.0);
                float disc = smoothstep(1.0, 0.55, r);
                float ring = exp(-pow((r - 0.82) / 0.07, 2.0));
                float a = lerp(disc, ring, _Ring) * saturate(1.0 - r);
                return fixed4(_Color.rgb * a, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
