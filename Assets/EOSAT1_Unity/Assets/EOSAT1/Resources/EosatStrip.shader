// EOSAT-1 VR - lines and see-through bands drawn on the Earth (the imaging strip, the ground
// stations' coverage rings): vertex colour, unlit, a brighter edge where uv.x is 0 or 1.
// Lives in a Resources folder so builds include it. Single-pass stereo included.
Shader "EOSAT1/Strip"
{
    Properties
    {
        _EdgeWidth ("Edge width (0..0.5 of the band)", Range(0, 0.5)) = 0.05
        _EdgeBoost ("Edge brightness", Range(1, 6)) = 3.5
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-55" "IgnoreProjector"="True" }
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

            float _EdgeWidth, _EdgeBoost;

            struct appdata
            {
                float4 vertex : POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float4 color : COLOR;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.color = v.color;
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float d = min(i.uv.x, 1.0 - i.uv.x);
                float w = max(_EdgeWidth, 1e-4);
                float edge = 1.0 - smoothstep(w * 0.5, w, d);
                float a = i.color.a * lerp(1.0, _EdgeBoost, edge);
                return fixed4(i.color.rgb * lerp(1.0, 1.25, edge), saturate(a));
            }
            ENDCG
        }
    }
    FallBack Off
}
