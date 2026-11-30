// EOSAT-1 VR - the sky the spacecraft's metal mirrors (SpaceReflections), like the soft studio
// light of the reference render: a broad warm key light round the Sun, a cooler fill from the
// other side, the Earth below as a soft cloudy glow lit by the Sun (with a blue limb), a small
// hot Sun, and dark space. It all fades with the Sun in an eclipse.
//
// Only the reflection probe ever draws it (as its skybox); every camera clears to black, so
// you never see it directly. It follows the Sun and the Earth through the scene's globals
// (_EOSAT_SunDir, _EOSAT_SunVisibility, _EOSAT_EarthCenter, _EOSAT_EarthRadius, set by
// SpaceScene). Tools/preview_foil.py has the same sums (reflection_sky) for previews.
// Colours are given in sRGB, as Unity expects; strengths are linear.
Shader "EOSAT1/ReflectionSky"
{
    Properties
    {
        _KeyColor ("Key light colour", Color) = (1, 0.977, 0.935, 1)
        _KeyStrength ("Key light strength", Range(0, 4)) = 0.9
        _KeyWidth ("Key light width (degrees)", Range(5, 120)) = 50
        _FillColor ("Fill colour", Color) = (0.954, 0.963, 1, 1)
        _FillStrength ("Fill strength", Range(0, 2)) = 0.18
        _FillWidth ("Fill width (degrees)", Range(5, 150)) = 70
        _SunStrength ("Sun strength", Range(0, 20)) = 8
        _SunSize ("Sun size (degrees)", Range(0.2, 10)) = 1.2
        _EarthColor ("Earth glow colour", Color) = (0.954, 0.977, 1, 1)
        _EarthStrength ("Earth glow strength", Range(0, 2)) = 0.45
        _LimbColor ("Limb colour", Color) = (0.627, 0.765, 1, 1)
        _LimbStrength ("Limb strength", Range(0, 2)) = 0.25
        _BaseColor ("Empty space", Color) = (0.11, 0.11, 0.126, 1)
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off
        ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _KeyColor;
            float _KeyStrength;
            float _KeyWidth;
            float4 _FillColor;
            float _FillStrength;
            float _FillWidth;
            float _SunStrength;
            float _SunSize;
            float4 _EarthColor;
            float _EarthStrength;
            float4 _LimbColor;
            float _LimbStrength;
            float4 _BaseColor;

            float4 _EOSAT_SunDir;
            float _EOSAT_SunVisibility;
            float4 _EOSAT_EarthCenter;
            float _EOSAT_EarthRadius;

            struct appdata
            {
                float4 vertex : POSITION;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;
                UNITY_VERTEX_OUTPUT_STEREO
            };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;          // a skybox vertex is its own direction
                return o;
            }

            float Lobe(float angle, float widthDeg)
            {
                float x = angle / radians(widthDeg);
                return exp(-x * x);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);
                float3 sun = normalize(_EOSAT_SunDir.xyz + float3(0.0, 1e-5, 0.0));
                float vis = saturate(_EOSAT_SunVisibility);

                // the studio lights: a key round the Sun, a fill opposite, the Sun itself
                float ang = acos(clamp(dot(d, sun), -1.0, 1.0));
                float key = Lobe(ang, _KeyWidth) * _KeyStrength + Lobe(ang, _SunSize) * _SunStrength;
                float fill = Lobe(UNITY_PI - ang, _FillWidth) * _FillStrength;
                float3 col = _KeyColor.rgb * key + _FillColor.rgb * fill;

                // the Earth: a soft glow over the disc it fills, brighter where the Sun is high
                float3 toEarth = _EOSAT_EarthCenter.xyz - _WorldSpaceCameraPos.xyz;
                float dist = length(toEarth);
                float limb = 0.0;
                if (dist > 1e-4 && _EOSAT_EarthRadius > 0.0)
                {
                    float3 ed = toEarth / dist;
                    float sinR = saturate(_EOSAT_EarthRadius / dist);
                    float cosR = sqrt(saturate(1.0 - sinR * sinR));
                    float ce = clamp(dot(d, ed), -1.0, 1.0);
                    // where the ray meets the ground (lengths in units of the distance to the centre)
                    float t = ce - sqrt(max(ce * ce - (1.0 - sinR * sinR), 0.0));
                    float3 ground = normalize(d * t - ed);
                    float lit = saturate(dot(ground, sun));
                    float3 earth = _EarthColor.rgb * (_EarthStrength * (0.15 + 0.85 * lit));
                    col = ce > cosR ? earth : col;
                    float dl = (acos(ce) - asin(sinR)) / radians(2.0);
                    limb = exp(-dl * dl) * _LimbStrength;
                }
                col += _LimbColor.rgb * limb;
                return fixed4(col * vis + _BaseColor.rgb, 1.0);
            }
            ENDCG
        }
    }
    Fallback Off
}
