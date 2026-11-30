// EOSAT-1 VR - the satellite camera's band views (I key), applied to its picture.
//
// EOSAT-1's imager has four bands (C2O sim/configs/eosat1: blue 443, green 560, red 665 and
// near-infrared 865 nm). The picture the VR draws only has red, green and blue, so the NIR band
// is ESTIMATED from the colours (plants reflect NIR strongly, water absorbs it, bare ground and
// clouds reflect about as much as red) and every view that uses it is labelled "simulated".
//   _Mode 1  false-colour infrared: NIR, red, green shown as red, green, blue (plants turn red)
//   _Mode 2  NDVI = (NIR - red) / (NIR + red): plant health, water blue, clouds grey
// Used with Graphics.Blit. Lives in a Resources folder so builds include it.
Shader "EOSAT1/Bands"
{
    Properties
    {
        _MainTex ("Camera picture", 2D) = "black" {}
        _Mode ("Mode (1 infrared, 2 NDVI)", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType"="Opaque" }
        Pass
        {
            ZTest Always
            ZWrite Off
            Cull Off
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float _Mode;

            float3 ToGamma(float3 c)
            {
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return LinearToGammaSpace(max(c, 0.0));
            #endif
            }

            float3 ToOutput(float3 c)
            {
            #ifdef UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return GammaToLinearSpace(saturate(c));
            #endif
            }

            fixed4 frag (v2f_img i) : SV_Target
            {
                float3 c = saturate(ToGamma(tex2D(_MainTex, i.uv).rgb));
                float r = c.r, g = c.g, b = c.b;
                float lum = dot(c, float3(0.299, 0.587, 0.114));
                float hi = max(r, max(g, b)), lo = min(r, min(g, b));
                float sat = hi - lo;

                // what kind of surface this pixel looks like
                float veg = saturate((g - r) / (g + r + 0.03) * 8.0) * saturate((g - b + 0.03) * 6.0);
                float water = saturate((b - r) / (b + r + 0.03) * 2.5) * (1.0 - veg);
                float cloud = saturate((lum - 0.5) * 4.0) * saturate(1.0 - sat * 5.0);

                // the near-infrared band, estimated: plants bright, water dark, the rest about like red
                float nir = lerp(r * 1.12, min(1.0, lum * 3.0 + 0.08), veg);
                nir *= 1.0 - 0.85 * water;
                nir = lerp(nir, lum, cloud);

                float3 o;
                if (_Mode < 1.5)
                {
                    o = float3(nir, r, g);   // false-colour infrared
                }
                else
                {
                    float ndvi = (nir - r) / (nir + r + 1e-3);
                    float3 col = float3(0.06, 0.12, 0.38);                                        // water (below 0)
                    col = lerp(col, float3(0.62, 0.52, 0.38), smoothstep(-0.05, 0.05, ndvi));      // bare ground
                    col = lerp(col, float3(0.80, 0.78, 0.30), smoothstep(0.12, 0.25, ndvi));      // sparse plants
                    col = lerp(col, float3(0.32, 0.66, 0.20), smoothstep(0.30, 0.45, ndvi));      // plants
                    col = lerp(col, float3(0.04, 0.38, 0.10), smoothstep(0.55, 0.75, ndvi));      // dense plants
                    col = lerp(col, float3(0.78, 0.78, 0.80), cloud);                              // clouds: no reading
                    o = col * saturate((nir + r) * 6.0);                                           // dark (night, space): black
                }
                return fixed4(ToOutput(o), 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
