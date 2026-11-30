// EOSAT-1 VR - the arithmetic of web map tiles (the "slippy map" / Web Mercator scheme used by
// Google Maps, Esri, OpenStreetMap...): at zoom z the world is 2^z x 2^z square tiles, x from
// longitude -180 going east, y from latitude +85.05 going south.
using System;

namespace Eosat1.Core
{
    public static class WebTiles
    {
        /// <summary>The Web Mercator limit: no tiles nearer the poles than this.</summary>
        public const double MaxLat = 85.05112878;
        const double EquatorKm = 40075.016686;

        /// <summary>Fractional tile coordinates of a point at zoom z.</summary>
        public static void FromLatLon(double latDeg, double lonDeg, int z, out double x, out double y)
        {
            double n = Math.Pow(2.0, z);
            double lat = MathUtil.Clamp(latDeg, -MaxLat, MaxLat) * MathUtil.Deg2Rad;
            x = (lonDeg + 180.0) / 360.0 * n;
            y = (1.0 - Math.Log(Math.Tan(lat) + 1.0 / Math.Cos(lat)) / Math.PI) / 2.0 * n;
        }

        /// <summary>Longitude (degrees) of the tile x edge at zoom z (x may be fractional or outside 0..2^z).</summary>
        public static double Lon(double x, int z)
        {
            return x / Math.Pow(2.0, z) * 360.0 - 180.0;
        }

        /// <summary>Latitude (degrees) of the tile y edge at zoom z (y may be fractional).</summary>
        public static double Lat(double y, int z)
        {
            double t = Math.PI * (1.0 - 2.0 * y / Math.Pow(2.0, z));
            return Math.Atan(Math.Sinh(t)) * MathUtil.Rad2Deg;
        }

        /// <summary>Width of one tile on the ground at this latitude, km.</summary>
        public static double TileKm(double latDeg, int z)
        {
            return EquatorKm * Math.Cos(MathUtil.Clamp(latDeg, -MaxLat, MaxLat) * MathUtil.Deg2Rad) / Math.Pow(2.0, z);
        }

        /// <summary>The zoom (fractional) at which a view widthKm across is tilesAcross tiles wide.</summary>
        public static double ZoomFor(double widthKm, double latDeg, double tilesAcross)
        {
            double cosLat = Math.Cos(MathUtil.Clamp(latDeg, -MaxLat, MaxLat) * MathUtil.Deg2Rad);
            return Math.Log(EquatorKm * cosLat * tilesAcross / Math.Max(0.01, widthKm), 2.0);
        }

        /// <summary>x wrapped into 0..2^z-1 (for the tile's address; the drawn position can stay unwrapped).</summary>
        public static int Wrap(int x, int z)
        {
            int n = 1 << z;
            int w = x % n;
            return w < 0 ? w + n : w;
        }
    }
}
