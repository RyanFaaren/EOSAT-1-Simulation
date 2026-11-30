// EOSAT-1 VR - what the satellite camera looks at, as a Google Earth view.
//
// From the spacecraft's position and attitude: the point on the ground the camera (body +Z) looks
// at, and a Google Earth camera looking at that point from the same direction, with the top of the
// picture where the satellite camera has it (the flight direction, body +X), placed so the view is
// about as wide as the satellite camera's. Written out as KML for Google Earth Pro (which can follow
// it live through a network link) and as a Google Earth web address (a one-off view).
// Spherical Earth (radius 6371 km): good to a few km, plenty for a view.
using System;
using System.Globalization;
using System.Text;

namespace Eosat1.Core
{
    public struct EarthViewResult
    {
        public bool Valid;
        /// <summary>False when the camera points past the Earth (the view then looks straight down from the satellite).</summary>
        public bool OnEarth;
        public double SatLat, SatLon, SatAltKm;
        public double GroundLat, GroundLon;
        /// <summary>Distance from the satellite to the ground point, km.</summary>
        public double SlantKm;
        /// <summary>The Google Earth camera: where it is, which way it looks (heading from north, tilt from straight down).</summary>
        public double CamLat, CamLon, CamAltKm, Heading, Tilt;
        /// <summary>Distance from the Google Earth camera to the ground point, km.</summary>
        public double ViewRangeKm;
    }

    public static class GoogleEarthView
    {
        const double R = 6371.0;
        /// <summary>Google Earth's own horizontal field of view, roughly (used to match the zoom).</summary>
        public const double EarthViewerFovDeg = 60.0;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>
        /// The view for a spacecraft at posEciKm with attitude qBodyToEci at simTime (s since J2000),
        /// whose camera is fovDeg wide.
        /// </summary>
        public static EarthViewResult Compute(Vec3d posEciKm, QuatD qBodyToEci, double simTime, EciConvention convention, double fovDeg)
        {
            var v = new EarthViewResult();
            if (posEciKm.Length < R + 1.0) return v;
            QuatD toEcef = AstroTime.EcefToEci(simTime, convention).Conjugate;
            Vec3d r = toEcef.Rotate(posEciKm);
            Vec3d b = toEcef.Rotate(qBodyToEci.Rotate(Vec3d.UnitZ)).Normalized;   // where the camera looks
            Vec3d top = toEcef.Rotate(qBodyToEci.Rotate(Vec3d.UnitX)).Normalized; // the top of its picture

            LatLon(r, out v.SatLat, out v.SatLon);
            v.SatAltKm = r.Length - R;

            // where the camera's line of sight meets the ground
            double rb = Vec3d.Dot(r, b);
            double disc = rb * rb - (Vec3d.Dot(r, r) - R * R);
            double s = disc >= 0.0 ? -rb - Math.Sqrt(disc) : -1.0;
            Vec3d ground;
            if (s > 0.0)
            {
                v.OnEarth = true;
                ground = r + b * s;
            }
            else
            {
                // looking past the Earth: show the ground straight below instead
                v.OnEarth = false;
                b = (r * -1.0).Normalized;
                s = r.Length - R;
                ground = r.Normalized * R;
            }
            v.SlantKm = s;
            LatLon(ground, out v.GroundLat, out v.GroundLon);

            // Google Earth shows about 60 degrees across: stand off far enough to see what the
            // satellite camera sees, along the same line of sight
            double halfSat = Math.Tan(0.5 * MathUtil.Clamp(fovDeg, 0.1, 170.0) * MathUtil.Deg2Rad);
            double halfGe = Math.Tan(0.5 * EarthViewerFovDeg * MathUtil.Deg2Rad);
            double range = Math.Max(0.2, s * halfSat / halfGe);
            v.ViewRangeKm = range;
            Vec3d cam = ground - b * range;
            LatLon(cam, out v.CamLat, out v.CamLon);
            v.CamAltKm = cam.Length - R;

            // heading and tilt in the camera's own local frame (east, north, up)
            Vec3d up = cam.Normalized;
            Vec3d east = Vec3d.Cross(Vec3d.UnitZ, up);
            if (east.Length < 1e-6) east = new Vec3d(0, 1, 0);   // over a pole
            east = east.Normalized;
            Vec3d north = Vec3d.Cross(up, east);
            double down = -Vec3d.Dot(b, up);
            v.Tilt = Math.Acos(MathUtil.Clamp(down, -1.0, 1.0)) * MathUtil.Rad2Deg;
            // looking well off straight down: face the way it looks; near straight down: the top of the
            // picture is the satellite camera's top (the flight direction)
            Vec3d face = v.Tilt > 2.0 ? b : top;
            v.Heading = Math.Atan2(Vec3d.Dot(face, east), Vec3d.Dot(face, north)) * MathUtil.Rad2Deg;
            if (v.Heading < 0) v.Heading += 360.0;
            v.Valid = true;
            return v;
        }

        static void LatLon(Vec3d p, out double lat, out double lon)
        {
            double len = Math.Max(1e-9, p.Length);
            lat = Math.Asin(MathUtil.Clamp(p.z / len, -1.0, 1.0)) * MathUtil.Rad2Deg;
            lon = Math.Atan2(p.y, p.x) * MathUtil.Rad2Deg;
        }

        static string F(double x, string fmt) { return x.ToString(fmt, Inv); }

        /// <summary>The live view for Google Earth Pro: its camera, the spacecraft and the camera's ground point.</summary>
        public static string ViewKml(EarthViewResult v, string utcIso)
        {
            var sb = new StringBuilder(1024);
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n");
            sb.Append("<kml xmlns=\"http://www.opengis.net/kml/2.2\"><Document><name>EOSAT-1 camera view</name>\n");
            if (!v.Valid)
            {
                sb.Append("<description>Waiting for data from the simulation</description></Document></kml>\n");
                return sb.ToString();
            }
            sb.Append("<Camera><longitude>").Append(F(v.CamLon, "0.######")).Append("</longitude><latitude>").Append(F(v.CamLat, "0.######"))
              .Append("</latitude><altitude>").Append(F(v.CamAltKm * 1000.0, "0")).Append("</altitude><heading>").Append(F(v.Heading, "0.##"))
              .Append("</heading><tilt>").Append(F(v.Tilt, "0.##")).Append("</tilt><roll>0</roll><altitudeMode>absolute</altitudeMode></Camera>\n");
            sb.Append("<Style id=\"sat\"><IconStyle><color>ff33ccff</color><scale>1.2</scale></IconStyle><LabelStyle><color>ff33ccff</color></LabelStyle></Style>\n");
            sb.Append("<Placemark><name>EOSAT-1").Append(utcIso != null ? "  " + utcIso : "").Append("</name><styleUrl>#sat</styleUrl><Point><altitudeMode>absolute</altitudeMode><coordinates>")
              .Append(F(v.SatLon, "0.######")).Append(',').Append(F(v.SatLat, "0.######")).Append(',').Append(F(v.SatAltKm * 1000.0, "0"))
              .Append("</coordinates></Point></Placemark>\n");
            sb.Append("<Placemark><name>").Append(v.OnEarth ? "Camera looks here" : "Below EOSAT-1 (camera points past the Earth)")
              .Append("</name><Point><coordinates>").Append(F(v.GroundLon, "0.######")).Append(',').Append(F(v.GroundLat, "0.######"))
              .Append(",0</coordinates></Point></Placemark>\n");
            sb.Append("</Document></kml>\n");
            return sb.ToString();
        }

        /// <summary>The file to open in Google Earth Pro: a network link that reloads the live view every second.</summary>
        public static string NetworkLinkKml(string viewUrl)
        {
            return "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n" +
                   "<kml xmlns=\"http://www.opengis.net/kml/2.2\"><NetworkLink><name>EOSAT-1 live camera view</name>\n" +
                   "<description>Follows the EOSAT-1 VR simulation's satellite camera. Keep the simulation running.</description>\n" +
                   "<flyToView>1</flyToView><Link><href>" + viewUrl + "</href><refreshMode>onInterval</refreshMode>" +
                   "<refreshInterval>1</refreshInterval></Link></NetworkLink></kml>\n";
        }

        /// <summary>A one-off view in Google Earth on the web (no live following there).</summary>
        public static string WebUrl(EarthViewResult v)
        {
            if (!v.Valid) return "https://earth.google.com/web/";
            return "https://earth.google.com/web/@" + F(v.GroundLat, "0.######") + "," + F(v.GroundLon, "0.######") + ",0a," +
                   F(v.ViewRangeKm * 1000.0, "0") + "d,35y," + F(v.Heading, "0.##") + "h," + F(v.Tilt, "0.##") + "t,0r";
        }
    }
}
