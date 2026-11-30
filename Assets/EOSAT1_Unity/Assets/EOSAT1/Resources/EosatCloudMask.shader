// EOSAT-1 VR - turns a frame of NASA SVS 30591 (GEOS-5 Nature Run, "visible": white clouds,
// brown dust, purple sulfates, green carbon over the Earth) into a cloud mask: white where the
// frame is bright and grey-white (clouds), black elsewhere (ocean, land, dust and smoke plumes).
// Used once per frame with Graphics.Blit by EarthClouds; lives in Resources so builds include it.
Shader "EOSAT1/CloudMask"
{
    Properties
    {
        _MainTex ("Frame", 2D) = "black" {}
    }
    SubShader
    {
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

            fixed4 frag (v2f_img i) : SV_Target
            {
                float3 c = tex2D(_MainTex, i.uv).rgb;
            #ifndef UNITY_COLORSPACE_GAMMA
                c = LinearToGammaSpace(max(c, 0.0));
            #endif
                float lum = dot(c, float3(0.299, 0.587, 0.114));
                float sat = max(c.r, max(c.g, c.b)) - min(c.r, min(c.g, c.b));
                float cloud = smoothstep(0.28, 0.78, lum) * (1.0 - smoothstep(0.10, 0.28, sat));
                return fixed4(cloud, cloud, cloud, 1.0);
            }
            ENDCG
        }
    }
    FallBack Off
}
