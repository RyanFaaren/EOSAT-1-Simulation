// EOSAT-1 VR - the imager's strip on the ground (Shift + O).
//
// EOSAT-1's imager is a pushbroom: one line of 8192 pixels across track, the satellite's motion
// sweeping it along, so what it can photograph is a strip 29.9 deg wide (273 km at 513 km, C2O
// payload.yaml). This paints that strip on the Earth behind the satellite, where the camera's
// field of view has swept over the last 20 minutes of simulation time, fading with age: blue
// normally, amber in SCIENCE mode (when the satellite is imaging). The strip follows the real
// pointing, so a roll to image off to one side moves it sideways.
//
// Drawn on the Earth for every view except the satellite camera's own picture. Adds itself to
// the simulation at runtime.
using System;
using System.Collections.Generic;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class ImagingStrip : MonoBehaviour
    {
        public EosatApp app;
        public bool stripOn = true;
        [Tooltip("Simulation minutes of strip kept behind the satellite.")]
        public float keepMinutes = 20f;
        [Tooltip("A new slice of the strip every this many km along the ground.")]
        public float stepKm = 25f;
        [Tooltip("Height above the ground, km (above the clouds, so they don't hide it).")]
        public float heightKm = 15f;
        public Color normalColour = new Color(0.35f, 0.85f, 1f, 0.16f);
        public Color imagingColour = new Color(1f, 0.72f, 0.25f, 0.34f);

        const string PrefKey = "eosat1.view.imagingStrip";
        const int MaxSamples = 1200;

        struct Sample
        {
            public Vec3d L, C, R;    // unit vectors, Earth-fixed (ECEF)
            public double T;
            public bool Imaging, Break;
        }

        readonly List<Sample> samples = new List<Sample>();
        Transform shell;
        Mesh mesh;
        Material material;
        Transform builtFor;
        int lastDiscontinuity = int.MinValue;
        double lastT = double.NaN;
        bool needBreak = true, dirty;
        float nextRebuild;
        readonly List<Vector3> verts = new List<Vector3>();
        readonly List<Color> cols = new List<Color>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<int> tris = new List<int>();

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
            if (a == null || a.GetComponent<ImagingStrip>() != null) return;
            a.gameObject.AddComponent<ImagingStrip>().app = a;
        }

        void OnEnable()
        {
            stripOn = PlayerPrefs.GetInt(PrefKey, stripOn ? 1 : 0) != 0;
        }

        void OnDestroy()
        {
            if (shell != null) Destroy(shell.gameObject);
            if (mesh != null) Destroy(mesh);
            if (material != null) Destroy(material);
        }

        public bool Visible { get { return stripOn; } }

        public void Toggle()
        {
            stripOn = !stripOn;
            PlayerPrefs.SetInt(PrefKey, stripOn ? 1 : 0);
            PlayerPrefs.Save();
            if (app != null)
                app.Say(stripOn ? "Imaging strip shown: the 273 km the imager sweeps (amber while imaging, SCIENCE mode)"
                                : "Imaging strip hidden (Shift + O)");
        }

        void Update()
        {
            if (app == null) return;
            bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
            if (!HudStyle.ModalActive && !InputShim.Ctrl && shift && InputShim.Down(KeyCode.O)) Toggle();

            Transform earth = app.space != null ? app.space.earth : null;
            if (earth == null) return;
            if (shell == null || builtFor != earth) Build(earth);
            if (shell == null) return;

            DisplayState s = app.State;
            if (s != null && s.Valid) AddSample(s);

            bool show = stripOn && samples.Count > 1;
            if (shell.gameObject.activeSelf != show) shell.gameObject.SetActive(show);
            if (show && (dirty || Time.unscaledTime >= nextRebuild))
            {
                Rebuild(s != null && s.Valid ? s.SimTime : lastT);
                dirty = false;
                nextRebuild = Time.unscaledTime + 0.25f;   // the fade moves on even without new slices
            }
        }

        void AddSample(DisplayState s)
        {
            double t = s.SimTime;
            if (s.Discontinuity != lastDiscontinuity || (!double.IsNaN(lastT) && t < lastT - 1.0))
            {
                samples.Clear();
                needBreak = true;
                dirty = true;
            }
            lastDiscontinuity = s.Discontinuity;
            lastT = t;

            // forget slices older than the window
            double keep = Math.Max(1.0, keepMinutes) * 60.0;
            int old = 0;
            while (old < samples.Count && t - samples[old].T > keep) old++;
            if (old > 0)
            {
                samples.RemoveRange(0, old);
                if (samples.Count > 0)
                {
                    Sample first = samples[0];
                    first.Break = true;
                    samples[0] = first;
                }
                dirty = true;
            }

            EciConvention conv = app.space != null ? app.space.eciConvention : EciConvention.J2000;
            QuatD toEcef = AstroTime.EcefToEci(t, conv).Conjugate;
            Vec3d r = toEcef.Rotate(s.PosEciKm);
            Vec3d b = toEcef.Rotate(s.QBodyToEci.Rotate(Vec3d.UnitZ)).Normalized;   // the camera's line of sight
            Vec3d x = toEcef.Rotate(s.QBodyToEci.Rotate(Vec3d.UnitX)).Normalized;   // along track: the scan line is across it
            double half = 0.5 * ViewDirector.InstrumentFovDeg * MathUtil.Deg2Rad;
            Vec3d side = Vec3d.Cross(x, b).Normalized;
            Vec3d bl = (b * Math.Cos(half) + side * Math.Sin(half)).Normalized;
            Vec3d br = (b * Math.Cos(half) - side * Math.Sin(half)).Normalized;
            Vec3d c, l, rr;
            if (!Hit(r, b, out c) || !Hit(r, bl, out l) || !Hit(r, br, out rr))
            {
                needBreak = true;   // looking past the Earth: the strip stops here
                return;
            }
            if (!needBreak && samples.Count > 0)
            {
                double moved = Vec3d.Angle(samples[samples.Count - 1].C, c) * Ephemeris.EarthRadiusKm;
                if (moved < Math.Max(1.0, stepKm)) return;
            }
            bool imaging = string.Equals(s.ScMode, "SCIENCE", StringComparison.OrdinalIgnoreCase);
            samples.Add(new Sample { L = l, C = c, R = rr, T = t, Imaging = imaging, Break = needBreak });
            needBreak = false;
            if (samples.Count > MaxSamples) samples.RemoveAt(0);
            dirty = true;
        }

        /// <summary>Where a line of sight from r meets the round Earth, as a unit vector.</summary>
        static bool Hit(Vec3d r, Vec3d dir, out Vec3d unit)
        {
            double R = Ephemeris.EarthRadiusKm;
            double rb = Vec3d.Dot(r, dir);
            double disc = rb * rb - (Vec3d.Dot(r, r) - R * R);
            unit = Vec3d.Zero;
            if (disc < 0.0) return false;
            double s = -rb - Math.Sqrt(disc);
            if (s <= 0.0) return false;
            unit = (r + dir * s).Normalized;
            return true;
        }

        void Build(Transform earth)
        {
            Shader sh = Shader.Find("EOSAT1/Strip");
            if (sh == null) return;
            if (shell != null) Destroy(shell.gameObject);
            builtFor = earth;
            if (material == null) material = new Material(sh) { name = "EOSAT1 Imaging Strip" };
            if (mesh == null)
            {
                mesh = new Mesh { name = "EOSAT1 Imaging Strip" };
                mesh.MarkDynamic();
            }
            var go = new GameObject("Imaging Strip");
            go.layer = ViewDirector.HiddenFromSatCameraLayer;   // not over the camera's own picture
            shell = go.transform;
            shell.SetParent(earth, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = material;
            mr.shadowCastingMode = ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off;
            mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            dirty = true;
        }

        void Rebuild(double now)
        {
            verts.Clear();
            cols.Clear();
            uvs.Clear();
            tris.Clear();
            // lifted so the flat pieces between slices stay above the round globe (and its flat facets)
            float radius = (float)((1.0 + heightKm / Ephemeris.EarthRadiusKm) * 1.0015);
            double keep = Math.Max(1.0, keepMinutes) * 60.0;
            for (int i = 0; i < samples.Count; i++)
            {
                Sample sm = samples[i];
                float fade = (float)MathUtil.Clamp01(1.0 - (now - sm.T) / keep);
                fade = Mathf.Sqrt(fade);
                Color c = sm.Imaging ? imagingColour : normalColour;
                c.a *= fade;
                int v = verts.Count;
                verts.Add(SimToUnity.Vec(sm.L) * radius);
                verts.Add(SimToUnity.Vec(sm.C) * radius);
                verts.Add(SimToUnity.Vec(sm.R) * radius);
                cols.Add(c); cols.Add(c); cols.Add(c);
                uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(0.5f, 0f)); uvs.Add(new Vector2(1f, 0f));
                if (i > 0 && !sm.Break)
                {
                    int p = v - 3;
                    tris.Add(p); tris.Add(v); tris.Add(p + 1);
                    tris.Add(p + 1); tris.Add(v); tris.Add(v + 1);
                    tris.Add(p + 1); tris.Add(v + 1); tris.Add(p + 2);
                    tris.Add(p + 2); tris.Add(v + 1); tris.Add(v + 2);
                }
            }
            mesh.Clear();
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
        }
    }
}
