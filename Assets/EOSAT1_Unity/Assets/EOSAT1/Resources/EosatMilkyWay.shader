// EOSAT-1 VR - the Milky Way and the faint stars behind the catalogue stars, on a sphere in J2000
// axes (a child of the star field). The band sits where the real one is: each direction is turned
// into galactic coordinates (IAU J2000 -> galactic matrix), so the bright bulge is in Sagittarius
// and the band runs through Cygnus, Cassiopeia, Crux. Mottled clouds of stars, dark dust lanes
// down the middle (the Great Rift), warm in the centre and bluer outside, plus thousands of tiny
// faint stars, denser along the band. Dimmer while the Sun is in view, as a camera would see it.
// Additive, behind the catalogue stars. Lives in Resources so builds include it.
Shader "EOSAT1/MilkyWay"
{
    Properties
    {
        _Strength ("Milky Way brightness", Range(0, 2)) = 0.45
        _StarField ("Faint stars", Range(0, 2)) = 0.9
        _StarDensity ("Faint star density", Range(100, 1200)) = 520
        _DayDim ("How much the Sun washes it out", Range(0, 1)) = 0.45
        _CoreColour ("Centre colour", Color) = (1, 0.86, 0.68, 1)
        _OuterColour ("Outer colour", Color) = (0.62, 0.72, 1, 1)
    }
    SubShader
    {
        Tags { "Queue"="Transparent-60" "RenderType"="Transparent" "IgnoreProjector"="True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.5
            #include "UnityCG.cginc"

            float _Strength, _StarField, _StarDensity, _DayDim;
            float4 _CoreColour, _OuterColour;
            float _EOSAT_SunVisibility;

            struct appdata { float4 vertex : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; UNITY_VERTEX_OUTPUT_STEREO };

            v2f vert (appdata v)
            {
                v2f o;
                UNITY_SETUP_INSTANCE_ID(v);
                UNITY_INITIALIZE_OUTPUT(v2f, o);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.pos = UnityObjectToClipPos(v.vertex);
                o.dir = v.vertex.xyz;
                return o;
            }

            float hash3(float3 p)
            {
                p = frac(p * 0.3183099 + 0.1);
                p *= 17.0;
                return frac(p.x * p.y * p.z * (p.x + p.y + p.z));
            }

            float noise(float3 x)
            {
                float3 i = floor(x), f = frac(x);
                f = f * f * (3.0 - 2.0 * f);
                return lerp(lerp(lerp(hash3(i), hash3(i + float3(1, 0, 0)), f.x), lerp(hash3(i + float3(0, 1, 0)), hash3(i + float3(1, 1, 0)), f.x), f.y),
                            lerp(lerp(hash3(i + float3(0, 0, 1)), hash3(i + float3(1, 0, 1)), f.x), lerp(hash3(i + float3(0, 1, 1)), hash3(i + float3(1, 1, 1)), f.x), f.y), f.z);
            }

            float fbm(float3 p)
            {
                float s = 0.0, a = 0.5;
                for (int k = 0; k < 5; k++) { s += noise(p) * a; p = p * 2.07 + 11.3; a *= 0.5; }
                return s / 0.97;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                float3 u = normalize(i.dir);
                float3 e = float3(u.x, u.z, u.y);   // Unity -> J2000 (x, y, z), as SimToUnity
                // J2000 equatorial -> galactic
                float3 g = float3(dot(float3(-0.0548755604, -0.8734370902, -0.4838350155), e),
                                  dot(float3( 0.4941094279, -0.4448296300,  0.7469822445), e),
                                  dot(float3(-0.8676661490, -0.1980763734,  0.4559837762), e));
                float b = asin(clamp(g.z, -1.0, 1.0));      // galactic latitude
                float l = atan2(g.y, g.x);                   // galactic longitude, 0 = the centre

                // the band, wider and brighter towards the centre (the bulge)
                float towardCentre = exp(-l * l / 0.9);
                float width = 0.16 + 0.10 * towardCentre;
                float band = exp(-b * b / (width * width));
                float bulge = exp(-(l * l) / 0.18 - (b * b) / 0.06) * 1.6;
                float clouds = 0.55 + 0.9 * fbm(u * 7.0);
                float light = (band * (0.55 + 0.6 * towardCentre) + bulge) * clouds;

                // dark dust lanes along the middle (the Great Rift)
                float lane = exp(-pow((b - 0.02 * sin(l * 3.0)) / 0.045, 2.0));
                float dust = smoothstep(0.35, 0.75, fbm(u * 14.0 + 3.0)) * lane * (0.4 + 0.6 * towardCentre);
                light *= 1.0 - 0.8 * dust;

                float3 colour = lerp(_OuterColour.rgb, _CoreColour.rgb, saturate(towardCentre * 1.2 + bulge * 0.3));
                float3 col = colour * light * _Strength;

                // faint stars: one chance per little cell, more of them along the band
                float3 p = u * _StarDensity;
                float3 cell = floor(p);
                float h = hash3(cell);
                float chance = 0.035 + 0.12 * band + 0.1 * bulge;
                if (h < chance)
                {
                    float3 at = cell + float3(hash3(cell + 7.1), hash3(cell + 3.3), hash3(cell + 5.9));
                    float d = length(p - at);
                    float fw = max(fwidth(p.x) + fwidth(p.y) + fwidth(p.z), 1e-4);   // a pixel, in cell units
                    float star = saturate(1.0 - d / (0.6 * fw + 0.05));
                    float mag = pow(hash3(cell + 1.7), 3.0);
                    float3 tint = lerp(float3(0.75, 0.83, 1.0), float3(1.0, 0.85, 0.7), hash3(cell + 9.2));
                    col += tint * star * star * (0.25 + 1.2 * mag) * _StarField;
                }

                col *= lerp(1.0, 1.0 - _DayDim, saturate(_EOSAT_SunVisibility));
                return fixed4(col, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
