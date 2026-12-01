// EOSAT-1 VR - the Sun: a 0.53 deg disc plus a soft glow, on a camera-facing quad.
// As photographed from orbit: a white-hot disc (no atmosphere to redden it) a little darker at its
// edge (limb darkening), a tight bright halo, a wide faint glare, and thin diffraction spikes like a
// camera's. Values above 1 are HDR, so SunBloom's bloom makes it blaze.
// _DiscRadius = disc radius as a fraction of the quad's half-width (SpaceScene sizes the quad).
// Fades with _EOSAT_SunVisibility, and the Earth hides it by depth during an eclipse.
Shader "EOSAT1/SunGlow"
{
    Properties
    {
        _CoreColor ("Disc colour", Color) = (1, 0.98, 0.94, 1)
        _GlowColor ("Glow colour", Color) = (1, 0.86, 0.62, 1)
        _DiscRadius ("Disc radius (fraction of quad)", Range(0.001, 0.5)) = 0.0417
        _Intensity ("Disc intensity", Range(0, 20)) = 6
        _GlowStrength ("Glow strength", Range(0, 2)) = 0.55
        _HaloStrength ("Tight halo", Range(0, 10)) = 3
        _Spikes ("Diffraction spikes (0 = none)", Range(0, 2)) = 0.7
        _SpikeCount ("Spike count", Float) = 6
        _SpikeAngle ("Spike angle (degrees)", Range(0, 180)) = 15
        _LimbDarkening ("Limb darkening", Range(0, 1)) = 0.55
        _Rays ("Fine rays around the disc", Range(0, 2)) = 0.6
        _GlareTint ("Outer glare tint (cameras in orbit see it pinkish)", Color) = (1, 0.72, 0.95, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _CoreColor;
            float4 _GlowColor;
            float _DiscRadius;
            float _Intensity;
            float _GlowStrength, _HaloStrength, _Spikes, _SpikeCount, _SpikeAngle, _LimbDarkening, _Rays;
            float4 _GlareTint;
            float _EOSAT_SunVisibility;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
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
                o.uv = v.uv;
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float2 p = i.uv * 2.0 - 1.0;
                float r = length(p);
                float R = _DiscRadius;
                float edgeFade = saturate(1.0 - r) * saturate(1.0 - r);   // nothing at the quad's border

                // the disc, a little darker towards its edge
                float x = saturate(r / R);
                float mu = sqrt(saturate(1.0 - x * x));
                float limb = 1.0 - _LimbDarkening * (1.0 - mu);
                float disc = (1.0 - smoothstep(R * 0.9, R, r)) * limb;

                // the glare: a tight halo hugging the disc and a wide faint glow
                float out1 = max(r - R, 0.0);
                float halo = exp(-out1 / (R * 0.55)) * (1.0 - disc);
                float wide = (R * R) / (r * r + R * R) * 0.6 + exp(-r * 6.0) * 0.4;

                // diffraction spikes, thin and fading outwards
                float ang = atan2(p.y, p.x) + radians(_SpikeAngle);
                float spoke = pow(abs(cos(ang * _SpikeCount * 0.5)), 900.0);
                float spikes = spoke * pow(R / max(r, R), 0.9) * _Spikes;
                // many fine rays of uneven length, as in photos taken from the station
                float fan = abs(sin(ang * 23.0)) * abs(sin(ang * 37.0 + 1.3)) * abs(sin(ang * 61.0 + 0.7));
                float rays = pow(fan, 6.0) * exp(-out1 / (R * (2.5 + 3.0 * abs(sin(ang * 7.0))))) * _Rays;

                float3 col = _CoreColor.rgb * disc * _Intensity
                           + _CoreColor.rgb * halo * _HaloStrength
                           + _GlowColor.rgb * _GlareTint.rgb * wide * _GlowStrength * edgeFade
                           + _CoreColor.rgb * rays * 3.0 * edgeFade
                           + _CoreColor.rgb * spikes * 2.0 * edgeFade;
                return fixed4(col * saturate(_EOSAT_SunVisibility), 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
