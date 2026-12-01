// EOSAT-1 VR - what the F6 film shows in the headset over everything else: the fade to black (or
// white flash) on a sphere round your head, and the floating countdown and captions. Always on top.
Shader "EOSAT1/VrOverlay"
{
    Properties
    {
        _MainTex ("Font texture (white = none)", 2D) = "white" {}
        _Color ("Tint", Color) = (1, 1, 1, 1)
        _UseVertexColor ("Use vertex colour (text)", Float) = 0
        _TexColor ("Use the texture's colour (a video screen)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue"="Overlay" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float4 _MainTex_ST;
            float4 _Color;
            float _UseVertexColor, _TexColor;
            struct appdata { float4 vertex : POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float4 color : COLOR; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = TRANSFORM_TEX(v.uv, _MainTex);
                o.color = v.color;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                fixed4 c = lerp(fixed4(1, 1, 1, 1), i.color, _UseVertexColor) * _Color;
                fixed4 t = tex2D(_MainTex, i.uv);
                c.rgb *= lerp(fixed3(1, 1, 1), t.rgb, _TexColor);
                c.a *= lerp(t.a, 1.0, _TexColor);
                return c;
            }
            ENDCG
        }
    }
    FallBack Off
}
