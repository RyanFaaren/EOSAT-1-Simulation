// EOSAT-1 VR - a rocket engine's exhaust plume for the F6 film, drawn as a glowing volume: the shader
// marches the view ray through a box (y = 0 at the nozzle, y = 1 at the far end, x and z -0.5..0.5)
// and adds up the light of a plume inside it:
//   - a white-hot core at the nozzle, an orange (or pale blue) body fading along its length
//   - low down, a tight column with bright shock diamonds (Mach diamonds) along it, as a real
//     engine shows in thick air; higher up the plume balloons out wide and faint (_Expand 0 -> 1),
//     as the air thins and the exhaust spreads
//   - turbulence streaming downstream, and a flicker
//   - a dim lit exhaust trail behind (_Smoke), which also thins with height
// Additive, so it glows; values above 1 bloom.
Shader "EOSAT1/Plume"
{
    Properties
    {
        _Core ("Core colour", Color) = (1, 0.92, 0.75, 1)
        _Edge ("Outer colour", Color) = (1, 0.55, 0.2, 1)
        _Intensity ("Intensity", Range(0, 20)) = 6
        _Falloff ("Fade along the length", Range(0.5, 8)) = 3
        _Throttle ("Throttle (0 = off)", Range(0, 1)) = 1
        _Expand ("Expansion (0 sea level, 1 vacuum)", Range(0, 1)) = 0
        _Diamonds ("Shock diamonds", Range(0, 1)) = 0
        _Smoke ("Exhaust trail", Range(0, 1)) = 0
        _Nozzle ("Nozzle radius (part of the width)", Range(0.02, 0.5)) = 0.1
    }
    SubShader
    {
        Tags { "Queue"="Transparent+10" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Front
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            float4 _Core, _Edge;
            float _Intensity, _Falloff, _Throttle, _Expand, _Diamonds, _Smoke, _Nozzle;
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

            float hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }
            float vnoise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x),
                                 lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x),
                                 lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            // the light given off at a point of the box (s = 0 at the nozzle .. 1)
            float3 emit(float3 q, float time)
            {
                float s = saturate(q.y);
                float rad = length(q.xz);
                float rSea = _Nozzle * (1.0 + 0.7 * s);
                float rVac = _Nozzle + (0.48 - _Nozzle) * pow(s, 0.45);
                float R = max(lerp(rSea, rVac, _Expand), 1e-3);
                float u = rad / R;
                float n = vnoise(float3(q.x * 9.0, s * 14.0 - time * 11.0, q.z * 9.0)) * 0.65
                        + vnoise(float3(q.x * 23.0, s * 37.0 - time * 23.0, q.z * 23.0)) * 0.35;
                float core = exp(-s * _Falloff * 2.4) * exp(-u * u * 7.0);
                float body = exp(-s * _Falloff) * saturate(1.0 - u) * (0.45 + 0.9 * n) * lerp(1.0, 0.4, _Expand);
                float wave = 0.5 + 0.5 * cos(s * 6.2831853 * 7.0);
                float diamonds = _Diamonds * (1.0 - _Expand) * pow(wave, 12.0) * exp(-s * 3.5) * exp(-u * u * 14.0);
                float trail = _Smoke * saturate(1.3 - u * 0.8) * smoothstep(0.05, 0.35, s) * exp(-s * 1.2) * (0.3 + n) * 0.16;
                float3 smokeCol = lerp(_Edge.rgb, float3(0.55, 0.5, 0.45), 0.6);
                return _Core.rgb * (core * 2.2 + diamonds * 3.5) + _Edge.rgb * body + smokeCol * trail;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 ro = mul(unity_WorldToObject, float4(_WorldSpaceCameraPos, 1.0)).xyz;
                float3 rd = i.p - ro;
                float tFar = length(rd);
                rd /= max(tFar, 1e-5);
                // where the ray enters the box [-0.5, 0.5] x [0, 1] x [-0.5, 0.5]
                float3 inv = 1.0 / (abs(rd) > 1e-5 ? rd : 1e-5);
                float3 t0 = (float3(-0.5, 0.0, -0.5) - ro) * inv;
                float3 t1 = (float3(0.5, 1.0, 0.5) - ro) * inv;
                float3 tmin = min(t0, t1), tmax = max(t0, t1);
                float tNear = max(max(max(tmin.x, tmin.y), tmin.z), 0.0);
                tFar = min(min(tmax.x, tmax.y), tmax.z);   // the far side, whichever face this is
                float len = max(tFar - tNear, 0.0);
                const int STEPS = 28;
                float dt = len / STEPS;
                float time = _Time.y;
                float3 sum = 0;
                float jitter = hash3(float3(i.pos.xy, frac(time) * 7.0));
                [loop]
                for (int k = 0; k < STEPS; k++)
                {
                    float3 q = ro + rd * (tNear + (k + jitter) * dt);
                    sum += emit(q, time);
                }
                sum *= dt * 2.2;
                float flicker = 0.86 + 0.08 * sin(time * 61.0) + 0.06 * sin(time * 37.0 + 1.3);
                return fixed4(sum * _Intensity * flicker * _Throttle, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
