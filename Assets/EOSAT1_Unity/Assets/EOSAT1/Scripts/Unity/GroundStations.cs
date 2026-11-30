// EOSAT-1 VR - the five ground stations and where each can hear the satellite (U).
//
// Stations and their 5 deg elevation masks from C2O sim/configs/eosat1/orbit.yaml (Iqaluit,
// Troll, Svalbard, Inuvik, O'Higgins). Around each, a ring on the Earth: when the satellite's
// sub-point is inside it, the station sees the satellite at least 5 deg above its horizon. Its
// size follows the satellite's altitude (about 1 980 km across the radius at 513 km).
//   grey-blue  out of reach
//   amber      a pass is coming (the satellite is within a few hundred km of the ring)
//   green      in contact (the simulator's mission.in_contact and ground_station)
// With the name of each station floating above it, kept readable from orbit. Not drawn in the
// satellite camera's own picture. Adds itself to the simulation at runtime.
using System;
using System.Collections.Generic;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class GroundStations : MonoBehaviour
    {
        public EosatApp app;
        public bool stationsOn = true;
        public float minElevationDeg = 5f;
        [Tooltip("Height of the rings above the ground, km (over the clouds).")]
        public float heightKm = 16f;
        [Tooltip("Width of the ring's bright band, km.")]
        public float ringWidthKm = 70f;
        [Tooltip("A pass counts as coming when the satellite is this far outside a ring, km.")]
        public float comingKm = 700f;
        public Color idleColour = new Color(0.55f, 0.7f, 0.95f, 0.22f);
        public Color comingColour = new Color(1f, 0.78f, 0.3f, 0.4f);
        public Color contactColour = new Color(0.35f, 1f, 0.55f, 0.55f);
        [Tooltip("Text size, as a fraction of its distance from you.")]
        public float labelSize = 0.028f;

        const string PrefKey = "eosat1.view.groundStations";
        const int Segments = 128;

        sealed class Ring
        {
            public GroundLinkBeam.Station Station;
            public Vec3d Up;              // Earth-fixed unit vector
            public GameObject Go;
            public Mesh Mesh;
            public Transform Label;
            public TextMesh Text;
            public double LambdaDeg = -1;
            public Color Colour;
        }

        readonly List<Ring> rings = new List<Ring>();
        Transform root;
        Transform builtFor;
        Material material;
        TextMesh like;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Init()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded;
            SceneManager.sceneLoaded += OnSceneLoaded;
            Attach();
        }

        static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            Attach();
        }

        static void Attach()
        {
            EosatApp a = FindAnyObjectByType<EosatApp>();
            if (a == null || a.GetComponent<GroundStations>() != null) return;
            a.gameObject.AddComponent<GroundStations>().app = a;
        }

        void OnEnable()
        {
            stationsOn = PlayerPrefs.GetInt(PrefKey, stationsOn ? 1 : 0) != 0;
        }

        void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            foreach (Ring r in rings) if (r.Mesh != null) Destroy(r.Mesh);
            if (material != null) Destroy(material);
        }

        public void Toggle()
        {
            stationsOn = !stationsOn;
            PlayerPrefs.SetInt(PrefKey, stationsOn ? 1 : 0);
            PlayerPrefs.Save();
            app.Say(stationsOn ? "Ground stations shown: each ring is where that station can hear the satellite (green = in contact, amber = pass coming)"
                               : "Ground stations hidden (U)");
        }

        void Update()
        {
            if (app == null) return;
            if (!HudStyle.ModalActive && !InputShim.Ctrl && InputShim.Down(KeyCode.U)) Toggle();
            Transform earth = app.space != null ? app.space.earth : null;
            if (earth == null) return;
            if (root == null || builtFor != earth) Build(earth);
            if (root == null) return;
            if (root.gameObject.activeSelf != stationsOn) root.gameObject.SetActive(stationsOn);
            if (!stationsOn) return;

            DisplayState s = app.State;
            bool valid = s != null && s.Valid;
            double alt = valid ? s.PosEciKm.Length - Ephemeris.EarthRadiusKm : 513.0;
            Vec3d sub = Vec3d.Zero;
            if (valid)
            {
                QuatD toEcef = AstroTime.EcefToEci(s.SimTime, app.space.eciConvention).Conjugate;
                sub = toEcef.Rotate(s.PosEciKm).Normalized;
            }
            double lambda = CoverageDeg(alt, minElevationDeg);
            Camera cam = Camera.main;
            foreach (Ring r in rings)
            {
                if (Math.Abs(r.LambdaDeg - lambda) > 0.05) Shape(r, lambda);
                bool contact = valid && s.HasContact && s.InContact && string.Equals(s.GroundStation, r.Station.Name, StringComparison.OrdinalIgnoreCase);
                double apartDeg = valid ? Vec3d.Angle(sub, r.Up) * MathUtil.Rad2Deg : 999.0;
                bool coming = !contact && valid && apartDeg < lambda + comingKm / Ephemeris.EarthRadiusKm * MathUtil.Rad2Deg;
                // the simulator's contact flag can lag the geometry slightly: inside the ring without a flag reads "coming"
                Color c = contact ? contactColour : coming ? comingColour : idleColour;
                if (contact) c.a *= 0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 4f);
                if (c != r.Colour) Recolour(r, c);
                if (r.Text != null)
                {
                    string t = r.Station.Name + (contact ? "\nIN CONTACT" : coming ? "\npass coming" : "");
                    if (r.Text.text != t) r.Text.text = t;
                    r.Text.color = new Color(c.r, c.g, c.b, 1f);
                }
                // labels: the same size on screen however far away
                if (r.Label != null && cam != null)
                {
                    float d = Vector3.Distance(cam.transform.position, r.Label.position);
                    float want = Mathf.Max(1e-4f, d * labelSize) / Mathf.Max(1e-6f, r.Label.parent.lossyScale.x);
                    r.Label.localScale = Vector3.one * want;
                }
            }
        }

        /// <summary>
        /// Earth central angle (deg) from a station to the edge of where it sees a satellite at altKm
        /// above minElevDeg: acos(R cos e / (R + h)) - e.
        /// </summary>
        public static double CoverageDeg(double altKm, double minElevDeg)
        {
            double R = Ephemeris.EarthRadiusKm;
            double e = minElevDeg * MathUtil.Deg2Rad;
            double x = R * Math.Cos(e) / (R + Math.Max(1.0, altKm));
            return (Math.Acos(MathUtil.Clamp(x, -1.0, 1.0)) - e) * MathUtil.Rad2Deg;
        }

        void Build(Transform earth)
        {
            Shader sh = Shader.Find("EOSAT1/Strip");
            if (sh == null) return;
            if (root != null) Destroy(root.gameObject);
            foreach (Ring r in rings) if (r.Mesh != null) Destroy(r.Mesh);
            rings.Clear();
            builtFor = earth;
            if (material == null)
            {
                material = new Material(sh) { name = "EOSAT1 Ground Station Rings" };
                material.SetFloat("_EdgeWidth", 0.5f);   // the whole band is the bright edge
                material.SetFloat("_EdgeBoost", 1f);
            }
            if (like == null && app.satelliteView != null && app.satelliteView.jamLabel != null)
                like = app.satelliteView.jamLabel.GetComponent<TextMesh>();

            root = new GameObject("Ground Stations").transform;
            root.SetParent(earth, false);
            foreach (GroundLinkBeam.Station st in GroundLinkBeam.Stations)
            {
                double lat = st.LatDeg * MathUtil.Deg2Rad, lon = st.LonDeg * MathUtil.Deg2Rad;
                var r = new Ring
                {
                    Station = st,
                    Up = new Vec3d(Math.Cos(lat) * Math.Cos(lon), Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat)),
                };
                r.Go = new GameObject(st.Name);
                r.Go.layer = ViewDirector.HiddenFromSatCameraLayer;
                r.Go.transform.SetParent(root, false);
                r.Mesh = new Mesh { name = "EOSAT1 Station Ring " + st.Name };
                r.Go.AddComponent<MeshFilter>().sharedMesh = r.Mesh;
                var mr = r.Go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = material;
                mr.shadowCastingMode = ShadowCastingMode.Off;
                mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off;
                mr.reflectionProbeUsage = ReflectionProbeUsage.Off;

                // the name, floating above the station
                var lg = new GameObject("Label");
                lg.layer = ViewDirector.HiddenFromSatCameraLayer;
                lg.transform.SetParent(r.Go.transform, false);
                float lift = (float)(1.0 + 120.0 / Ephemeris.EarthRadiusKm);
                lg.transform.localPosition = SimToUnity.Vec(r.Up) * lift;
                var tm = lg.AddComponent<TextMesh>();
                if (like != null && like.font != null) tm.font = like.font;
                tm.fontSize = 48;
                tm.characterSize = 0.1f;
                tm.anchor = TextAnchor.LowerCenter;
                tm.alignment = TextAlignment.Center;
                tm.text = st.Name;
                var tr = lg.GetComponent<MeshRenderer>();
                MeshRenderer likeR = like != null ? like.GetComponent<MeshRenderer>() : null;
                if (likeR != null) tr.sharedMaterial = likeR.sharedMaterial;
                else if (tm.font != null) tr.sharedMaterial = tm.font.material;
                tr.shadowCastingMode = ShadowCastingMode.Off;
                lg.AddComponent<FaceCamera>();
                r.Label = lg.transform;
                r.Text = tm;
                r.Colour = new Color(0, 0, 0, -1);
                rings.Add(r);
            }
        }

        /// <summary>The ring: a band on the sphere at central angle lambda around the station, as uv.x 0 (inside) .. 1 (outside).</summary>
        void Shape(Ring r, double lambdaDeg)
        {
            r.LambdaDeg = lambdaDeg;
            double R = Ephemeris.EarthRadiusKm;
            double outer = lambdaDeg * MathUtil.Deg2Rad;
            double inner = Math.Max(0.0, outer - ringWidthKm / R);
            // two directions across the station's horizon
            Vec3d up = r.Up;
            Vec3d e1 = Vec3d.Cross(Math.Abs(up.z) > 0.9 ? Vec3d.UnitX : Vec3d.UnitZ, up).Normalized;
            Vec3d e2 = Vec3d.Cross(up, e1);
            float radius = (float)((1.0 + heightKm / R) * 1.002);
            var v = new Vector3[Segments * 2];
            var uv = new Vector2[Segments * 2];
            var col = new Color[Segments * 2];
            var tri = new int[Segments * 6];
            for (int i = 0; i < Segments; i++)
            {
                double a = 2.0 * Math.PI * i / Segments;
                Vec3d around = e1 * Math.Cos(a) + e2 * Math.Sin(a);
                Vec3d pIn = up * Math.Cos(inner) + around * Math.Sin(inner);
                Vec3d pOut = up * Math.Cos(outer) + around * Math.Sin(outer);
                v[i * 2] = SimToUnity.Vec(pIn) * radius;
                v[i * 2 + 1] = SimToUnity.Vec(pOut) * radius;
                uv[i * 2] = new Vector2(0f, 0f);
                uv[i * 2 + 1] = new Vector2(1f, 0f);
                int n = (i + 1) % Segments;
                int t = i * 6;
                tri[t] = i * 2; tri[t + 1] = n * 2; tri[t + 2] = i * 2 + 1;
                tri[t + 3] = i * 2 + 1; tri[t + 4] = n * 2; tri[t + 5] = n * 2 + 1;
            }
            r.Mesh.Clear();
            r.Mesh.vertices = v;
            r.Mesh.uv = uv;
            r.Mesh.colors = col;
            r.Mesh.triangles = tri;
            r.Mesh.RecalculateBounds();
            r.Colour = new Color(0, 0, 0, -1);   // recolour next
        }

        static void Recolour(Ring r, Color c)
        {
            r.Colour = c;
            var col = new Color[r.Mesh.vertexCount];
            for (int i = 0; i < col.Length; i++)
            {
                // inner edge fades into the inside, outer edge sharp
                col[i] = i % 2 == 0 ? new Color(c.r, c.g, c.b, c.a * 0.25f) : c;
            }
            r.Mesh.colors = col;
        }
    }
}
