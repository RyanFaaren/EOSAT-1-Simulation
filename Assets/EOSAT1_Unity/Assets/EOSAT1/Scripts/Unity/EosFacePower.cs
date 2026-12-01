// EOSAT-1 VR - power per face on the EOS SAT-1 model (Shift + P), like CubeSatModel's on the 6U.
//
// The power channel (smo-vr/1 channel 2) gives each body face's cells in body axes: px, mx, py,
// my, pz, mz. The EOS SAT-1 model's bus is a diamond prism (Data/eosat1_model.json "Bus":
// corners at +-565 mm on X and +-695 mm on Y, 821 mm tall along Z), so its four sides each face
// partly along X and partly along Y: a side glows with its two faces' power, mixed by how much it
// faces each way. The two ends (+Z camera face, -Z top) glow with their own. Each axis gets a
// label with its watts, out past the corner or end it belongs to. Blue = nothing, amber = the
// most a face has made this run, as on the CubeSat. Adds itself to the simulation at runtime.
using Eosat1.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class EosFacePower : MonoBehaviour
    {
        public EosatApp app;
        [Tooltip("The bus, body axes, metres: half the diagonal along X and along Y, half the height along Z.")]
        public Vector3 busHalf = new Vector3(0.56515f, 0.695f, 0.4105f);

        SatelliteView view;
        Transform root;
        Material material;
        readonly Mesh[] faceMesh = new Mesh[6];        // 4 sides, then +Z end, -Z end
        readonly Vector2[] sideMix = new Vector2[4];   // how much each side faces X and Y
        readonly int[] sideX = new int[4], sideY = new int[4];
        readonly GameObject[] label = new GameObject[6];
        readonly TextMesh[] labelText = new TextMesh[6];
        readonly float[] shown = new float[6];
        float peak = 1f;
        bool built, failed;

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
            if (a == null || a.GetComponent<EosFacePower>() != null) return;
            a.gameObject.AddComponent<EosFacePower>().app = a;
        }

        void OnDestroy()
        {
            if (root != null) Destroy(root.gameObject);
            if (material != null) Destroy(material);
            foreach (Mesh m in faceMesh) if (m != null) Destroy(m);
        }

        void Update()
        {
            if (app == null || failed) return;
            view = app.satelliteView;
            if (view == null) return;
            bool eosModel = view.CubeSat == null;   // the 6U draws its own (CubeSatModel)
            DisplayState s = app.State;
            PowerInfo p = s != null && s.Valid ? s.Power : null;
            bool want = eosModel && CubeSatModel.FacePowerView && p != null && !PhotoMode.Clean;
            if (want && !built)
            {
                try { Build(); }
                catch (System.Exception e)
                {
                    failed = true;
                    Debug.LogWarning("EOSAT-1: power per face on the EOS SAT-1 model not built: " + e.Message);
                    return;
                }
            }
            if (root == null) return;
            if (root.gameObject.activeSelf != want) root.gameObject.SetActive(want);
            if (!want) return;

            // the six faces' watts, in the order px mx py my pz mz
            double[] w = p.FaceW;
            for (int i = 0; i < 6; i++)
                if (!double.IsNaN(w[i])) peak = Mathf.Max(peak, (float)w[i]);

            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int f = 0; f < 6; f++)
            {
                double watts;
                if (f < 4)
                {
                    double wx = w[sideX[f]], wy = w[sideY[f]];
                    if (double.IsNaN(wx) && double.IsNaN(wy)) watts = double.NaN;
                    else watts = (sideMix[f].x * (double.IsNaN(wx) ? 0 : wx) + sideMix[f].y * (double.IsNaN(wy) ? 0 : wy)) / (sideMix[f].x + sideMix[f].y);
                }
                else watts = w[f == 4 ? 4 : 5];
                float t = double.IsNaN(watts) ? 0f : Mathf.Clamp01((float)watts / peak);
                shown[f] = Mathf.MoveTowards(shown[f], t, Time.deltaTime * 1.5f);
                Color c = Color.Lerp(new Color(0.15f, 0.3f, 0.75f, 0.2f), new Color(1f, 0.7f, 0.2f, 0.6f), shown[f]);
                Color[] cs = faceMesh[f].colors;
                if (cs.Length > 0 && cs[0] != c)
                {
                    for (int k = 0; k < cs.Length; k++) cs[k] = c;
                    faceMesh[f].colors = cs;
                }
            }
            for (int i = 0; i < 6; i++)
            {
                if (labelText[i] == null) continue;
                bool has = !double.IsNaN(w[i]);
                if (label[i].activeSelf != has) label[i].SetActive(has);
                if (!has) continue;
                string txt = PowerInfo.FaceNames[i] + " " + w[i].ToString("0.0", inv) + " W";
                if (labelText[i].text != txt) labelText[i].text = txt;
                labelText[i].color = w[i] > 0.05 ? new Color(1f, 0.85f, 0.5f) : new Color(0.6f, 0.68f, 0.8f);
            }
        }

        static Vector3 U(float x, float y, float z) { return new Vector3(x, z, y); }   // body axes -> Unity, as SimToUnity

        void Build()
        {
            built = true;
            Shader sh = Shader.Find("EOSAT1/Strip");
            if (sh == null) { failed = true; return; }
            material = new Material(sh) { name = "EOSAT1 Face Power (EOS SAT-1)" };
            material.SetFloat("_EdgeWidth", 0.06f);
            material.SetFloat("_EdgeBoost", 2.2f);
            root = new GameObject("Face Power (EOS SAT-1)").transform;
            root.SetParent(view.transform, false);

            float a = busHalf.x, b = busHalf.y, h = busHalf.z;
            const float lift = 0.008f, shrink = 0.96f;
            // the diamond's corners in body X, Y: +X, +Y, -X, -Y
            var corner = new[] { new Vector2(a, 0f), new Vector2(0f, b), new Vector2(-a, 0f), new Vector2(0f, -b) };
            for (int s = 0; s < 4; s++)
            {
                Vector2 p0 = corner[s], p1 = corner[(s + 1) % 4];
                Vector2 mid = (p0 + p1) * 0.5f;
                Vector2 n = new Vector2(p1.y - p0.y, -(p1.x - p0.x)).normalized;
                if (Vector2.Dot(n, mid) < 0f) n = -n;   // outwards
                sideMix[s] = new Vector2(Mathf.Abs(n.x), Mathf.Abs(n.y));
                sideX[s] = n.x >= 0f ? 0 : 1;   // px or mx
                sideY[s] = n.y >= 0f ? 2 : 3;   // py or my
                Vector2 q0 = mid + (p0 - mid) * shrink + n * lift, q1 = mid + (p1 - mid) * shrink + n * lift;
                float hz = h * shrink;
                var m = new Mesh { name = "EOSAT1 EOS Face Power side " + s };
                m.vertices = new[] { U(q0.x, q0.y, -hz), U(q1.x, q1.y, -hz), U(q1.x, q1.y, hz), U(q0.x, q0.y, hz) };
                m.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
                m.colors = new[] { Color.clear, Color.clear, Color.clear, Color.clear };
                m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                m.RecalculateBounds();
                faceMesh[s] = m;
                Part("Side " + s, m);
            }
            for (int e = 0; e < 2; e++)
            {
                float z = (e == 0 ? 1f : -1f) * (h + lift);   // +Z (camera face), then -Z
                var m = new Mesh { name = "EOSAT1 EOS Face Power end " + (e == 0 ? "+Z" : "-Z") };
                var v = new Vector3[4];
                for (int k = 0; k < 4; k++) v[k] = U(corner[k].x * shrink, corner[k].y * shrink, z);
                m.vertices = v;
                m.uv = new[] { new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f) };
                m.colors = new[] { Color.clear, Color.clear, Color.clear, Color.clear };
                m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
                m.RecalculateBounds();
                faceMesh[4 + e] = m;
                Part("End " + (e == 0 ? "+Z" : "-Z"), m);
            }

            // a label per axis, out past its corner or end
            Vector3[] at =
            {
                U(a + 0.16f, 0f, 0f), U(-a - 0.16f, 0f, 0f), U(0f, b + 0.16f, 0f), U(0f, -b - 0.16f, 0f),
                U(0f, 0f, h + 0.18f), U(0f, 0f, -h - 0.18f),
            };
            for (int i = 0; i < 6; i++)
            {
                if (view.jamLabel == null) break;
                GameObject g = Instantiate(view.jamLabel, root);
                g.name = "Face Power Label " + PowerInfo.FaceNames[i];
                g.transform.localPosition = at[i];
                g.transform.localRotation = Quaternion.identity;
                g.SetActive(false);
                label[i] = g;
                labelText[i] = g.GetComponent<TextMesh>();
            }
        }

        void Part(string name, Mesh m)
        {
            var go = new GameObject(name);
            go.layer = ViewDirector.HiddenFromSatCameraLayer;
            go.transform.SetParent(root, false);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }
    }
}
