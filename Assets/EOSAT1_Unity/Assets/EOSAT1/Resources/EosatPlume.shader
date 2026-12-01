// EOSAT-1 VR - a rocket engine's exhaust plume for the F6 film: on a cone mesh (ProceduralMeshes.Cone,
// base at y = 0 = the nozzle, tip at y = 1), additive, brightest in the core at the nozzle, fading
// along its length and towards its edge, flickering. Above-1 values bloom.
Shader "EOSAT1/Plume"
{
    Properties
    {
        _Core ("Core colour", Color) = (1, 0.92, 0.75, 1)
        _Edge ("Outer colour", Color) = (1, 0.55, 0.2, 1)
        _Intensity ("Intensity", Range(0, 20)) = 6
        _Falloff ("Fade along the length", Range(0.5, 8)) = 3
        _Throttle ("Throttle (0 = off)", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Core, _Edge;
            float _Intensity, _Falloff, _Throttle;
            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 p : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };
            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.p = v.vertex.xyz;
                return o;
            }
            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float y = saturate(i.p.y);
                float radius = 0.5 * (1.0 - y) + 1e-3;
                float r = saturate(length(i.p.xz) / radius);
                float t = _Time.y;
                float flicker = 0.82 + 0.1 * sin(t * 61.0 + y * 23.0) + 0.08 * sin(t * 37.0 - y * 41.0);
                float core = exp(-y * _Falloff * 1.8) * (1.0 - r * r);
                float body = exp(-y * _Falloff) * (1.0 - r);
                float3 col = _Core.rgb * core * 2.0 + _Edge.rgb * body;
                return fixed4(col * _Intensity * flicker * _Throttle, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
