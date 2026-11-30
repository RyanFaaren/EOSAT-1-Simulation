// EOSAT-1 VR - a cloud layer over the whole Earth, like Google Earth's clouds: a see-through shell
// just above the globe, made from layered noise (no texture), drifting slowly, lit by the Sun
// (_EOSAT_SunDir, set by SpaceScene) with a warm edge at sunrise and sunset and dim on the night
// side so city lights still glow through. Finer detail is added only where it can be seen, so
// the satellite camera zoomed in gets small clouds without the far view paying for them.
// Lives in a Resources folder so builds include it. Single-pass stereo included.
Shader "EOSAT1/Clouds"
{
    Properties
    {
        _Coverage ("Coverage (0 none, 1 overcast)", Range(0, 1)) = 0.62
        _Softness ("Edge softness", Range(0.02, 0.5)) = 0.18
        _Opacity ("Opacity", Range(0, 1)) = 0.92
        _Scale ("Size of the weather systems (smaller = bigger)", Range(1, 16)) = 7
        _Detail ("Raggedness", Range(0.3, 0.8)) = 0.58
        _Swirl ("Swirl", Range(0, 2)) = 1.2
        _DriftAngle ("Drift so far (set from simulation time)", Float) = 0
        _Evolve ("Change so far (set from simulation time)", Float) = 0
        _MaxOctaves ("Most detail", Range(3, 10)) = 9
        _Exposure ("Brightness", Range(0.2, 2)) = 1.0
        _CloudMap ("Real cloud map (NASA Blue Marble, white on black, equirectangular)", 2D) = "black" {}
        _UseMap ("Use the real cloud map", Range(0, 1)) = 0
        _MapContrast ("Real map: contrast", Range(0.5, 3)) = 1.35
        _MapDetail ("Real map: extra fine detail close up", Range(0, 1)) = 0.45
        _CloudFrames ("Moving clouds (NASA SVS 30591 frames, cloud masks)", 2DArray) = "" {}
        _UseFrames ("Use the moving clouds", Range(0, 1)) = 0
        _FrameA ("Frame A", Float) = 0
        _FrameB ("Frame B", Float) = 1
        _FrameBlend ("A to B", Range(0, 1)) = 0
        _FrameSize ("Frame width in pixels", Float) = 2048
        _NightLevel ("How much city light shows through at night", Range(0, 1)) = 0.6
    }
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-60" "IgnoreProjector"="True" }
        Pass
        {
            Cull Back
            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #pragma require 2darray
            #include "UnityCG.cginc"

            sampler2D _CloudMap;
            float _UseMap, _MapContrast, _MapDetail;
            UNITY_DECLARE_TEX2DARRAY(_CloudFrames);
            float _UseFrames, _FrameA, _FrameB, _FrameBlend, _FrameSize;
            float _Coverage, _Softness, _Opacity, _Scale, _Detail, _Swirl, _DriftAngle, _Evolve, _MaxOctaves, _Exposure, _NightLevel;
            float4 _EOSAT_SunDir;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float3 dir : TEXCOORD0;   // Earth-fixed direction (unit sphere)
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
                o.dir = normalize(v.normal);
                o.nWS = UnityObjectToWorldNormal(v.normal);
                return o;
            }

            float hash(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float noise(float3 x)
            {
                float3 i = floor(x);
                float3 f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash(i + float3(0, 0, 0)), hash(i + float3(1, 0, 0)), f.x),
                                 lerp(hash(i + float3(0, 1, 0)), hash(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash(i + float3(0, 0, 1)), hash(i + float3(1, 0, 1)), f.x),
                                 lerp(hash(i + float3(0, 1, 1)), hash(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            static const float3x3 Turn = float3x3(0.00, 0.80, 0.60, -0.80, 0.36, -0.48, -0.60, -0.48, 0.64);

            // layered noise, with as many layers as the pixel can show
            float fbm(float3 p, float octaves, float gain)
            {
                float sum = 0.0, amp = 0.5, norm = 0.0;
                [loop] for (int i = 0; i < 10; i++)
                {
                    float w = saturate(octaves - i);   // the last layer fades in, no popping
                    if (w <= 0.0) break;
                    sum += noise(p) * amp * w;
                    norm += amp * w;
                    p = mul(Turn, p) * 2.03;
                    amp *= gain;
                }
                return sum / max(norm, 1e-4);
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 d = normalize(i.dir);

                // drift and change with SIMULATION time (EarthClouds sets these): paused = still
                float a = _DriftAngle;
                float ca = cos(a), sa = sin(a);
                float3 p = float3(ca * d.x - sa * d.z, d.y, sa * d.x + ca * d.z) * _Scale;
                p += float3(0.0, _Evolve, 0.0);

                // how much detail this pixel can show
                float foot = max(length(ddx(p)), length(ddy(p)));
                float octaves = clamp(-log2(max(foot, 1e-6)) - 0.5, 2.0, _MaxOctaves);   // each layer at least ~2 pixels: no shimmer

                // swirls: bend the pattern by a coarser one (weather systems)
                float3 q = float3(fbm(p + float3(1.7, 9.2, 3.1), 3.0, 0.5), fbm(p + float3(8.3, 2.8, 5.4), 3.0, 0.5), fbm(p + float3(4.1, 6.6, 0.7), 3.0, 0.5));
                float n = fbm(p + _Swirl * 2.0 * (q - 0.5), octaves, _Detail);

                // fewer clouds over the subtropical deserts, more at the equator and in the storm tracks
                float lat = abs(d.y);
                float bands = 0.06 * cos(lat * 9.0) - 0.04;
                float cover = smoothstep(1.0 - _Coverage - bands, 1.0 - _Coverage - bands + _Softness, n);

                // the real cloud map (EarthClouds downloads it): a day of real clouds seen by MODIS,
                // the swirls, fronts and cloud streets of the real atmosphere, drifting like the noise;
                // close up the noise adds the detail the map is too coarse for
                if (_UseMap > 0.5)
                {
                    float lon = atan2(d.z, d.x) - a;
                    float u = lon / 6.2831853 + 0.5;
                    float v = asin(clamp(d.y, -1.0, 1.0)) / 3.1415927 + 0.5;
                    float2 uv = float2(frac(u), v);
                    // no seam where u wraps: take the smaller of the two derivatives
                    float2 dx = float2(ddx(u), ddx(v)), dy = float2(ddy(u), ddy(v));
                    float2 dx2 = float2(ddx(frac(u + 0.5)), dx.y), dy2 = float2(ddy(frac(u + 0.5)), dy.y);
                    if (abs(dx2.x) < abs(dx.x)) dx.x = dx2.x;
                    if (abs(dy2.x) < abs(dy.x)) dy.x = dy2.x;
                    float m;
                    if (_UseFrames > 0.5)
                    {
                        // the GEOS-5 moving clouds: two neighbouring frames, blended as time goes on
                        float2 px = float2(_FrameSize, _FrameSize * 0.5);
                        float lod = 0.5 * log2(max(dot(dx * px, dx * px), dot(dy * px, dy * px)));
                        float ma = UNITY_SAMPLE_TEX2DARRAY_LOD(_CloudFrames, float3(uv, _FrameA), lod).r;
                        float mb = UNITY_SAMPLE_TEX2DARRAY_LOD(_CloudFrames, float3(uv, _FrameB), lod).r;
                        m = lerp(ma, mb, _FrameBlend);
                    }
                    else m = tex2Dgrad(_CloudMap, uv, dx, dy).r;
                    float shift = (_Coverage - 0.62) * 0.6;   // the coverage slider still works
                    float mapCover = saturate((m - 0.06 + shift) * _MapContrast);
                    float fine = lerp(1.0, saturate(0.55 + (n - 0.5) * 2.2), _MapDetail * saturate(octaves - 6.0));
                    cover = saturate(mapCover * fine);
                    n = lerp(n, 0.5 + 0.5 * m, 0.7);   // brighter tops where the map is thick
                }
                if (cover <= 0.002) discard;

                float3 N = normalize(i.nWS);
                float3 L = normalize(_EOSAT_SunDir.xyz + float3(0.0, 1e-6, 0.0));
                float ndl = dot(N, L);
                float lit = saturate(ndl);
                float twilight = smoothstep(-0.1, 0.08, ndl);
                float3 col = float3(1.0, 1.0, 1.0) * (0.12 + 0.88 * lit) * twilight * _Exposure;
                col *= lerp(float3(1.0, 0.62, 0.42), float3(1.0, 1.0, 1.0), saturate(ndl * 5.0 + 0.2));   // sunrise / sunset
                col *= 0.82 + 0.18 * saturate((n - 0.5) * 3.0);                                         // thicker = brighter tops
                float alpha = cover * _Opacity * lerp(1.0 - _NightLevel, 1.0, twilight);
                return fixed4(col, alpha);
            }
            ENDCG
        }
    }
    FallBack Off
}
