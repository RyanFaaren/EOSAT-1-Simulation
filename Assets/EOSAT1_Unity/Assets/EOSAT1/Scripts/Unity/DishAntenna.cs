// EOSAT-1 VR - the folding dish antenna, in place of the course's UHF tape springs.
//
// A solid parabolic reflector in three panels, after the client's reference picture: a centre
// strip and two side wings that fold up over it like a taco, on hinges along the strip's
// edges. Bronze ribs on the back (rows of rivets on the face show where they are), a
// telescoping feed boom with a splash-plate feed at the focus, and a small gimbal (foot,
// turntable, yoke) under it, like the picture's pedestal. The face is painted white, as real
// space reflectors are (a shiny dish would focus the Sun onto its own feed).
//
// Opening (fraction 0 -> 1): the wings swing down and out over the first 70 %, then the boom
// slides out to the focus. Folding runs it backwards, so the boom is in before the wings close
// over it. When the data jumps straight from stowed to deployed the dish still takes
// openSeconds, so you can watch it move. JAMMED: one wing and the boom open, the other wing
// (-X) sticks part-way and shakes, and the owner's red glow is moved onto it.
//
// Everything is built by code at run time (no scene rebuild), in the dish's own axes: +Y is
// the boresight (the dish opens towards +Y), the strip runs along Z, the wings are on +X and
// -X. This object's origin is where the gimbal's foot stands on the spacecraft. Each wing
// folds slice by slice, every slice turning about its own point on the curved seam, so the
// seam stays closed all the way and the panels keep their shape.
// Tools/dish_model.py builds the same shape for previews without Unity.
using System.Collections.Generic;
using UnityEngine;

namespace Eosat1
{
    public sealed class DishAntenna : MonoBehaviour
    {
        // the shape, as fractions of the diameter (same names and numbers as Tools/dish_model.py)
        const float Strip = 1f / 3f, Gap = 0.004f, Thick = 0.009f, RibDepth = 0.03f, RibWidth = 0.016f;
        const float StripRibX = Strip / 2f - 0.03f, WingRibX = 0.35f, CrossRibZ = 0.225f;
        static readonly float[] BoomR = { 0.02f, 0.016f, 0.012f };
        const float BoomOverlap = 0.02f, PlateR = 0.05f, PlateT = 0.012f, ConeH = 0.03f, ConeR = 0.035f;
        const float HubR = 0.08f, HubH = 0.05f, AxleR = 0.018f, ArmT = 0.022f, ArmD = 0.07f;
        const float WingOpenEnd = 0.7f, BoomStart = 0.55f;

        [Tooltip("Reflector diameter, metres (in the model's own scale).")]
        public float diameter = 0.5f;
        [Tooltip("Focal length divided by diameter.")]
        public float focalRatio = 0.38f;
        [Tooltip("From the surface the gimbal stands on to the middle of the reflector, metres.")]
        public float pedestalHeight = 0.11f;
        [Tooltip("Side of the gimbal's square foot, metres.")]
        public float baseSize = 0.14f;
        [Tooltip("How far the wings fold up when stowed, degrees.")]
        public float foldedAngle = 85f;
        [Tooltip("Seconds to unfold (or fold) all the way when the data jumps straight from one end to the other.")]
        public float openSeconds = 6f;

        /// <summary>The materials the dish is drawn with.</summary>
        public struct Looks
        {
            public Material reflector, back, rib, feed, plate, gimbal, dark;
        }

        public bool Built { get; private set; }

        /// <summary>How far open it is drawn right now, 0 (stowed) .. 1 (deployed); the jammed wing aside.</summary>
        public float Shown { get { return shownMain; } }

        sealed class Wing
        {
            public float side;
            public Mesh mesh;
            public Vector3[] openPos, openNrm, pos, nrm;
            public float[] slice;
        }

        Transform frame;                     // the reflector's centre, dish axes
        float R, F, c2, a, b, T;
        readonly Wing[] wings = new Wing[2]; // [0] = +X, [1] = -X (the one that sticks when jammed)
        readonly Transform[] boom = new Transform[3];
        Transform cone, plate;
        float boomLength, boomStep;
        Renderer glow;
        float shownMain, shownJam;
        float poseMainDeg = float.NaN, poseJamDeg = float.NaN, poseBoom = float.NaN;
        bool driven;

        // ------------------------------------------------------------------ making one

        /// <summary>
        /// Build a dish under parent. localPos: where the gimbal stands (parent's local space);
        /// boresight: the way the dish faces; stripAxis: the way its centre strip (and the hinges) run.
        /// </summary>
        public static DishAntenna Create(Transform parent, string name, Vector3 localPos, Vector3 boresight, Vector3 stripAxis,
                                         float diameter, float pedestalHeight, float baseSize, Looks looks)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.LookRotation(stripAxis, boresight);
            var d = go.AddComponent<DishAntenna>();
            d.diameter = diameter;
            d.pedestalHeight = pedestalHeight;
            d.baseSize = baseSize;
            d.Build(looks);
            return d;
        }

        /// <summary>The dish's materials, made from the EOS SAT-1 model's own (found by name under root).</summary>
        public static Looks FromModel(Transform root)
        {
            Material white = ModelMaterial(root, "white"), dark = ModelMaterial(root, "dark"),
                     bronze = ModelMaterial(root, "bronze"), back = ModelMaterial(root, "panel_back");
            var l = new Looks();
            l.reflector = Variant(white, "EOSAT1 Dish reflector (runtime)", Color.white, 0.05f, 0.45f,
                                  Resources.Load<Texture2D>("EosatDishReflector"));
            l.back = back != null ? back : Variant(null, "EOSAT1 Dish back (runtime)", new Color(0.16f, 0.16f, 0.17f), 0.1f, 0.35f, null);
            l.rib = bronze != null ? bronze : Variant(null, "EOSAT1 Dish ribs (runtime)", new Color(0.72f, 0.55f, 0.33f), 0.75f, 0.7f, null);
            l.feed = l.rib;
            l.plate = white != null ? white : Variant(null, "EOSAT1 Dish feed (runtime)", new Color(0.9f, 0.89f, 0.85f), 0f, 0.35f, null);
            l.gimbal = Variant(white, "EOSAT1 Dish gimbal (runtime)", new Color(0.55f, 0.57f, 0.6f), 0.6f, 0.5f, null);
            l.dark = dark != null ? dark : Variant(null, "EOSAT1 Dish dark (runtime)", new Color(0.07f, 0.07f, 0.08f), 0.3f, 0.45f, null);
            return l;
        }

        static Material ModelMaterial(Transform root, string key)
        {
            if (root == null) return null;
            string want = "EOSAT1 Sat " + key;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
                foreach (Material m in r.sharedMaterials)
                    if (m != null && (m.name == want || m.name.StartsWith(want + " ", System.StringComparison.Ordinal))) return m;
            return null;
        }

        /// <summary>A copy of src (or a new lit material) with its own colour, finish and picture.</summary>
        static Material Variant(Material src, string name, Color color, float metallic, float smoothness, Texture tex)
        {
            Material m;
            if (src != null) m = new Material(src);
            else
            {
                Shader sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) sh = Shader.Find("Standard");
                m = new Material(sh);
            }
            m.name = name;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", color);
            if (m.HasProperty("_Color")) m.SetColor("_Color", color);
            if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", metallic);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (tex != null)
            {
                if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tex);
                if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", tex);
            }
            return m;
        }

        // ------------------------------------------------------------------ building

        public void Build(Looks looks)
        {
            if (Built) return;
            float D = Mathf.Max(0.01f, diameter);
            R = D / 2f;
            F = focalRatio * D;
            c2 = Strip * D / 2f;
            a = c2 - Gap * D / 2f;
            b = c2 + Gap * D / 2f;
            T = Thick * D;

            frame = new GameObject("Reflector").transform;
            frame.SetParent(transform, false);
            frame.localPosition = new Vector3(0f, pedestalHeight, 0f);

            Material[] panelMats = { looks.reflector, looks.back, looks.rib };
            var strip = new MeshBuilder();
            Section(strip, false, 0f);
            Part("Centre strip", strip.ToMesh("EOSAT1 Dish strip"), panelMats);
            for (int w = 0; w < 2; w++)
            {
                float side = w == 0 ? 1f : -1f;
                var mb = new MeshBuilder();
                Section(mb, true, side);
                Mesh mesh = mb.ToMesh(w == 0 ? "EOSAT1 Dish wing +X" : "EOSAT1 Dish wing -X");
                mesh.MarkDynamic();
                var wing = new Wing
                {
                    side = side,
                    mesh = mesh,
                    openPos = mb.pos.ToArray(),
                    openNrm = mb.nrm.ToArray(),
                    slice = mb.slice.ToArray(),
                };
                wing.pos = (Vector3[])wing.openPos.Clone();
                wing.nrm = (Vector3[])wing.openNrm.Clone();
                wings[w] = wing;
                Part(w == 0 ? "Wing +X" : "Wing -X", mesh, panelMats);
            }

            // hinge knuckles behind each seam, on the strip
            float seam = Mathf.Sqrt(R * R - c2 * c2), kr = 0.012f * D, kl = 0.06f * D;
            for (int sx = -1; sx <= 1; sx += 2)
                for (int k = -1; k <= 1; k++)
                {
                    float z = 0.6f * k * seam, x = sx * c2;
                    Vector3 n = Normal(x, z);
                    Vector3 at = Surface(x, z) - (T + kr) * n;
                    Vector3 along = new Vector3(0f, z / (2f * F), 1f).normalized;
                    Cylinder("Hinge knuckle", at, along, kr, kl, looks.dark);
                }

            // feed: three tubes that slide out of each other, a white cone and the splash plate on top
            boomLength = (F - PlateT * D - ConeH * D + 2f * BoomOverlap * D) / 3f;
            boomStep = boomLength - BoomOverlap * D;
            for (int k = 0; k < 3; k++)
                boom[k] = Cylinder("Feed boom " + (k + 1), Vector3.zero, Vector3.up, BoomR[k] * D, boomLength, looks.feed);
            var cb = new MeshBuilder();
            cb.Frustum(Vector3.zero, Vector3.up * (ConeH * D), BoomR[2] * D, ConeR * D, 24, 0);
            cone = Part("Feed cone", cb.ToMesh("EOSAT1 Dish feed cone"), new[] { looks.plate });
            plate = Cylinder("Feed splash plate", Vector3.zero, Vector3.up, PlateR * D, PlateT * D, looks.plate);

            // gimbal: foot on the spacecraft, turntable, yoke arms, elevation axle, hub under the dish
            float avail = Mathf.Max(0.01f, pedestalHeight - T - HubH * D);
            float footH = 0.42f * avail, turnH = 0.15f * avail, face = -pedestalHeight;
            Box("Gimbal foot", new Vector3(0f, face + footH / 2f, 0f), new Vector3(baseSize, footH, baseSize), looks.gimbal);
            float turnR = Mathf.Min(0.13f * D, 0.45f * baseSize);
            Cylinder("Gimbal turntable", new Vector3(0f, face + footH + turnH / 2f, 0f), Vector3.up, turnR, turnH, looks.gimbal);
            float axleY = -T - HubH * D / 2f;
            float armX = HubR * D + 0.008f * D + ArmT * D / 2f;
            float arm0 = face + footH + turnH, arm1 = axleY + ArmD * D / 2f;
            for (int sx = -1; sx <= 1; sx += 2)
                Box("Gimbal yoke arm", new Vector3(sx * armX, (arm0 + arm1) / 2f, 0f), new Vector3(ArmT * D, arm1 - arm0, ArmD * D), looks.gimbal);
            Cylinder("Gimbal axle", new Vector3(0f, axleY, 0f), Vector3.right, AxleR * D, 2f * armX + ArmT * D, looks.dark);
            Cylinder("Dish hub", new Vector3(0f, -T - HubH * D / 2f, 0f), Vector3.up, HubR * D, HubH * D, looks.gimbal);

            Built = true;
            Pose(0f, 0f, 0f);
        }

        Vector3 Surface(float x, float z)
        {
            return new Vector3(x, (x * x + z * z) / (4f * F), z);
        }

        Vector3 Normal(float x, float z)
        {
            return new Vector3(-x / (2f * F), 1f, -z / (2f * F)).normalized;
        }

        float ZMax(float x)
        {
            return Mathf.Sqrt(Mathf.Max(0f, R * R - x * x));
        }

        /// <summary>The strip, or one wing (side +1 / -1): white face, dark back and edges, bronze ribs.</summary>
        void Section(MeshBuilder mb, bool wing, float side)
        {
            float D = 2f * R;
            int nx = wing ? 14 : 8, nz = 28;
            var xs = new float[nx + 1];
            if (wing)
            {
                // even steps round the rim, so the wing's tip stays round
                float phi0 = Mathf.Acos(Mathf.Clamp(b / R, -1f, 1f));
                for (int i = 0; i <= nx; i++) xs[i] = side * R * Mathf.Cos(phi0 * (1f - (float)i / nx));
            }
            else
            {
                for (int i = 0; i <= nx; i++) xs[i] = -a + 2f * a * i / nx;
            }

            var fp = new Vector3[nx + 1, nz + 1];
            var fn = new Vector3[nx + 1, nz + 1];
            var fz = new float[nx + 1, nz + 1];
            var front = new int[nx + 1, nz + 1];
            var back = new int[nx + 1, nz + 1];
            Vector3 centre = Vector3.zero;
            for (int i = 0; i <= nx; i++)
            {
                float x = xs[i], zm = ZMax(x);
                for (int j = 0; j <= nz; j++)
                {
                    float z = (-1f + 2f * j / nz) * zm;
                    Vector3 p = Surface(x, z), n = Normal(x, z);
                    var uv = new Vector2(0.5f + x / D, 0.5f + z / D);
                    fp[i, j] = p;
                    fn[i, j] = n;
                    fz[i, j] = z;
                    front[i, j] = mb.V(p, n, uv, z);
                    back[i, j] = mb.V(p - T * n, -n, uv, z);
                    centre += p;
                }
            }
            centre /= (nx + 1) * (nz + 1);

            for (int i = 0; i < nx; i++)
                for (int j = 0; j < nz; j++)
                {
                    Vector3 n = fn[i, j] + fn[i + 1, j] + fn[i + 1, j + 1] + fn[i, j + 1];
                    mb.Quad(front[i, j], front[i + 1, j], front[i + 1, j + 1], front[i, j + 1], 0, n);
                    mb.Quad(back[i, j], back[i + 1, j], back[i + 1, j + 1], back[i, j + 1], 1, -n);
                }

            // the edges: walk round the grid's boundary
            var loop = new List<Vector2Int>();
            for (int i = 0; i <= nx; i++) loop.Add(new Vector2Int(i, 0));
            for (int j = 1; j <= nz; j++) loop.Add(new Vector2Int(nx, j));
            for (int i = nx - 1; i >= 0; i--) loop.Add(new Vector2Int(i, nz));
            for (int j = nz - 1; j >= 0; j--) loop.Add(new Vector2Int(0, j));
            for (int k = 0; k + 1 < loop.Count; k++)
            {
                Vector2Int g0 = loop[k], g1 = loop[k + 1];
                Vector3 p0 = fp[g0.x, g0.y], p1 = fp[g1.x, g1.y];
                Vector3 e = p1 - p0;
                if (e.sqrMagnitude < 1e-12f) continue;
                Vector3 n0 = fn[g0.x, g0.y], n1 = fn[g1.x, g1.y];
                Vector3 outward = Vector3.Cross(e, n0 + n1).normalized;
                if (Vector3.Dot(outward, (p0 + p1) * 0.5f - centre) < 0f) outward = -outward;
                float z0 = fz[g0.x, g0.y], z1 = fz[g1.x, g1.y];
                var uv0 = new Vector2(0.5f + p0.x / D, 0.5f + p0.z / D);
                var uv1 = new Vector2(0.5f + p1.x / D, 0.5f + p1.z / D);
                int i0 = mb.V(p0, outward, uv0, z0), i1 = mb.V(p1, outward, uv1, z1);
                int i2 = mb.V(p1 - T * n1, outward, uv1, z1), i3 = mb.V(p0 - T * n0, outward, uv0, z0);
                mb.Quad(i0, i1, i2, i3, 1, outward);
            }

            // ribs behind the face
            float m = 0.02f * D;
            var pts = new List<Vector2>();
            if (!wing)
            {
                for (int sx = -1; sx <= 1; sx += 2)
                {
                    float x = sx * StripRibX * D, zr = ZMax(x) - m;
                    pts.Clear();
                    for (int k = 0; k <= 24; k++) pts.Add(new Vector2(x, -zr + 2f * zr * k / 24f));
                    Rib(mb, pts);
                }
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float z = sz * CrossRibZ * D;
                    pts.Clear();
                    for (int k = 0; k <= 8; k++) pts.Add(new Vector2(-a + m + (2f * a - 2f * m) * k / 8f, z));
                    Rib(mb, pts);
                }
            }
            else
            {
                float x = side * WingRibX * D, zr = ZMax(x) - m;
                pts.Clear();
                for (int k = 0; k <= 20; k++) pts.Add(new Vector2(x, -zr + 2f * zr * k / 20f));
                Rib(mb, pts);
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    float z = sz * CrossRibZ * D;
                    float x0 = b + m, x1 = Mathf.Sqrt(Mathf.Max(0f, R * R - z * z)) - m;
                    pts.Clear();
                    for (int k = 0; k <= 10; k++) pts.Add(new Vector2(side * (x0 + (x1 - x0) * k / 10f), z));
                    Rib(mb, pts);
                }
            }
        }

        /// <summary>A rectangular rib under the back of the panel, following the surface through pts (x, z); deepest in the middle.</summary>
        void Rib(MeshBuilder mb, List<Vector2> pts)
        {
            float D = 2f * R, hw = RibWidth * D / 2f;
            int n = pts.Count;
            if (n < 2) return;
            var q = new Vector3[n];
            var nn = new Vector3[n];
            var tt = new Vector3[n];
            var ss = new Vector3[n];
            var dep = new float[n];
            for (int k = 0; k < n; k++)
            {
                nn[k] = Normal(pts[k].x, pts[k].y);
                q[k] = Surface(pts[k].x, pts[k].y) - T * nn[k];
            }
            for (int k = 0; k < n; k++)
            {
                tt[k] = (q[Mathf.Min(k + 1, n - 1)] - q[Mathf.Max(k - 1, 0)]).normalized;
                ss[k] = Vector3.Cross(nn[k], tt[k]).normalized;
                dep[k] = RibDepth * D * (0.45f + 0.55f * Mathf.Sin(Mathf.PI * k / (n - 1)));
            }
            Vector2 uv = Vector2.zero;
            for (int k = 0; k + 1 < n; k++)
            {
                float z0 = pts[k].y, z1 = pts[k + 1].y;
                Vector3 c1a = q[k] + ss[k] * hw, c1b = q[k + 1] + ss[k + 1] * hw;
                Vector3 c2a = q[k] - ss[k] * hw, c2b = q[k + 1] - ss[k + 1] * hw;
                Vector3 c4a = c1a - nn[k] * dep[k], c4b = c1b - nn[k + 1] * dep[k + 1];
                Vector3 c3a = c2a - nn[k] * dep[k], c3b = c2b - nn[k + 1] * dep[k + 1];
                // the two sides and the bottom of the rib, each with its own normals
                mb.Quad(mb.V(c1a, ss[k], uv, z0), mb.V(c1b, ss[k + 1], uv, z1), mb.V(c4b, ss[k + 1], uv, z1), mb.V(c4a, ss[k], uv, z0), 2, ss[k]);
                mb.Quad(mb.V(c4a, -nn[k], uv, z0), mb.V(c4b, -nn[k + 1], uv, z1), mb.V(c3b, -nn[k + 1], uv, z1), mb.V(c3a, -nn[k], uv, z0), 2, -nn[k]);
                mb.Quad(mb.V(c3a, -ss[k], uv, z0), mb.V(c3b, -ss[k + 1], uv, z1), mb.V(c2b, -ss[k + 1], uv, z1), mb.V(c2a, -ss[k], uv, z0), 2, -ss[k]);
            }
            for (int e = 0; e < 2; e++)
            {
                int k = e == 0 ? 0 : n - 1;
                Vector3 o = e == 0 ? -tt[k] : tt[k];
                float z = pts[k].y;
                Vector3 c1 = q[k] + ss[k] * hw, c2 = q[k] - ss[k] * hw;
                mb.Quad(mb.V(c1, o, uv, z), mb.V(c2, o, uv, z), mb.V(c2 - nn[k] * dep[k], o, uv, z), mb.V(c1 - nn[k] * dep[k], o, uv, z), 2, o);
            }
        }

        Transform Part(string name, Mesh mesh, Material[] mats)
        {
            var go = new GameObject(name);
            go.transform.SetParent(frame, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = mats;
            return go.transform;
        }

        Transform Box(string name, Vector3 centre, Vector3 size, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = name;
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(frame, false);
            g.transform.localPosition = centre;
            g.transform.localScale = size;
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g.transform;
        }

        /// <summary>A cylinder of the given radius and length, centred on centre, along axis.</summary>
        Transform Cylinder(string name, Vector3 centre, Vector3 axis, float radius, float length, Material mat)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            g.name = name;
            Object.Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(frame, false);
            g.transform.localPosition = centre;
            g.transform.localRotation = Quaternion.FromToRotation(Vector3.up, axis);
            g.transform.localScale = new Vector3(2f * radius, length / 2f, 2f * radius);   // Unity's cylinder is 2 tall
            g.GetComponent<Renderer>().sharedMaterial = mat;
            return g.transform;
        }

        // ------------------------------------------------------------------ moving

        /// <summary>
        /// Show how far out the antenna is: main for the +X wing and the feed boom, jam for the -X wing
        /// (the same as main unless it is jammed; then it also shakes). Moves there at most one whole
        /// opening per openSeconds; snap jumps at once (the data jumped in time).
        /// </summary>
        public void Drive(float main, float jam, bool jammed, bool snap, float dt)
        {
            if (!Built) return;
            main = Mathf.Clamp01(main);
            jam = Mathf.Clamp01(jam);
            if (snap || !driven)
            {
                shownMain = main;
                shownJam = jam;
                driven = true;
            }
            else
            {
                float step = Mathf.Max(0f, dt) / Mathf.Max(0.1f, openSeconds);
                shownMain = Mathf.MoveTowards(shownMain, main, step);
                shownJam = Mathf.MoveTowards(shownJam, jam, step);
            }
            float shake = jammed ? Mathf.Sin(Time.time * 37f) * 2.5f + Mathf.Sin(Time.time * 11f) * 1.5f : 0f;
            Pose(shownMain, shownJam, shake);
        }

        /// <summary>Hang a glow (the jam warning) on the wing that sticks; it follows the wing from now on.</summary>
        public void SetJamGlow(Renderer r)
        {
            glow = r;
            if (r == null || frame == null) return;
            r.transform.SetParent(frame, false);
            r.transform.localRotation = Quaternion.identity;
            r.transform.localScale = Vector3.one * 0.45f * diameter;
            r.transform.localPosition = JamPoint(float.IsNaN(poseJamDeg) ? WingAngle(shownJam) : poseJamDeg);
        }

        static float Smooth01(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        float WingAngle(float fraction)
        {
            return foldedAngle * (1f - Smooth01(fraction / WingOpenEnd));
        }

        static float BoomExtension(float fraction)
        {
            return Smooth01((fraction - BoomStart) / (1f - BoomStart));
        }

        void Pose(float main, float jam, float shake)
        {
            float mainDeg = WingAngle(main), jamDeg = WingAngle(jam) + shake;
            if (mainDeg != poseMainDeg)
            {
                Fold(wings[0], mainDeg);
                poseMainDeg = mainDeg;
            }
            if (jamDeg != poseJamDeg)
            {
                Fold(wings[1], jamDeg);
                poseJamDeg = jamDeg;
                if (glow != null) glow.transform.localPosition = JamPoint(jamDeg);
            }
            float e = BoomExtension(main);
            if (e != poseBoom)
            {
                PlaceFeed(e);
                poseBoom = e;
            }
        }

        /// <summary>Turn every slice of a wing about its own point on the seam (the hinge line).</summary>
        void Fold(Wing w, float degrees)
        {
            if (w == null) return;
            float t = degrees * Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t), side = w.side;
            float px = side * c2, k = 1f / (4f * F);
            for (int i = 0; i < w.openPos.Length; i++)
            {
                float z = w.slice[i];
                var pivot = new Vector3(px, (px * px + z * z) * k, z);
                Vector3 d = w.openPos[i] - pivot;
                w.pos[i] = pivot + new Vector3(d.x * c - side * d.y * s, side * d.x * s + d.y * c, d.z);
                Vector3 n = w.openNrm[i];
                w.nrm[i] = new Vector3(n.x * c - side * n.y * s, side * n.x * s + n.y * c, n.z);
            }
            w.mesh.vertices = w.pos;
            w.mesh.normals = w.nrm;
            w.mesh.RecalculateBounds();
        }

        /// <summary>The middle of the -X wing, folded by degrees (where the jam glow sits).</summary>
        Vector3 JamPoint(float degrees)
        {
            float x = -(b + R) / 2f, px = -c2;
            Vector3 p = Surface(x, 0f), pivot = Surface(px, 0f), d = p - pivot;
            float t = degrees * Mathf.Deg2Rad, c = Mathf.Cos(t), s = Mathf.Sin(t);
            return pivot + new Vector3(d.x * c + d.y * s, -d.x * s + d.y * c, 0f);
        }

        void PlaceFeed(float e)
        {
            float D = 2f * R;
            for (int k = 0; k < 3; k++)
                if (boom[k] != null) boom[k].localPosition = new Vector3(0f, e * k * boomStep + boomLength / 2f, 0f);
            float top = e * 2f * boomStep + boomLength;
            if (cone != null) cone.localPosition = new Vector3(0f, top, 0f);
            if (plate != null) plate.localPosition = new Vector3(0f, top + ConeH * D + PlateT * D / 2f, 0f);
        }

        // ------------------------------------------------------------------ mesh helper

        sealed class MeshBuilder
        {
            public readonly List<Vector3> pos = new List<Vector3>();
            public readonly List<Vector3> nrm = new List<Vector3>();
            public readonly List<Vector2> uv = new List<Vector2>();
            public readonly List<float> slice = new List<float>();
            readonly List<int>[] subs = { new List<int>(), new List<int>(), new List<int>() };   // face, back, ribs

            public int V(Vector3 p, Vector3 n, Vector2 t, float sliceZ)
            {
                pos.Add(p);
                nrm.Add(n);
                uv.Add(t);
                slice.Add(sliceZ);
                return pos.Count - 1;
            }

            /// <summary>A triangle facing the way of refNormal (Unity draws the side where the corners run clockwise).</summary>
            public void Tri(int i0, int i1, int i2, int sub, Vector3 refNormal)
            {
                Vector3 cross = Vector3.Cross(pos[i1] - pos[i0], pos[i2] - pos[i0]);
                if (cross.sqrMagnitude < 1e-18f) return;
                List<int> l = subs[sub];
                l.Add(i0);
                if (Vector3.Dot(cross, refNormal) >= 0f)
                {
                    l.Add(i1);
                    l.Add(i2);
                }
                else
                {
                    l.Add(i2);
                    l.Add(i1);
                }
            }

            public void Quad(int i0, int i1, int i2, int i3, int sub, Vector3 refNormal)
            {
                Tri(i0, i1, i2, sub, refNormal);
                Tri(i0, i2, i3, sub, refNormal);
            }

            /// <summary>The side of a cone cut short: radius r0 at a, r1 at b.</summary>
            public void Frustum(Vector3 a, Vector3 b, float r0, float r1, int segments, int sub)
            {
                Vector3 axis = (b - a).normalized;
                Vector3 e1 = Vector3.Cross(axis, Mathf.Abs(axis.x) < 0.9f ? Vector3.right : Vector3.up).normalized;
                Vector3 e2 = Vector3.Cross(axis, e1);
                float slope = (r0 - r1) / Mathf.Max(1e-6f, (b - a).magnitude);
                for (int k = 0; k < segments; k++)
                {
                    float t0 = 2f * Mathf.PI * k / segments, t1 = 2f * Mathf.PI * (k + 1) / segments;
                    Vector3 d0 = e1 * Mathf.Cos(t0) + e2 * Mathf.Sin(t0), d1 = e1 * Mathf.Cos(t1) + e2 * Mathf.Sin(t1);
                    Vector3 n0 = (d0 + axis * slope).normalized, n1 = (d1 + axis * slope).normalized;
                    Quad(V(a + d0 * r0, n0, Vector2.zero, 0f), V(a + d1 * r0, n1, Vector2.zero, 0f),
                         V(b + d1 * r1, n1, Vector2.zero, 0f), V(b + d0 * r1, n0, Vector2.zero, 0f), sub, d0 + d1);
                }
            }

            public Mesh ToMesh(string name)
            {
                var m = new Mesh { name = name };
                if (pos.Count > 65000) m.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                m.SetVertices(pos);
                m.SetNormals(nrm);
                m.SetUVs(0, uv);
                int count = 0;
                for (int s = 0; s < subs.Length; s++) if (subs[s].Count > 0) count = s + 1;
                m.subMeshCount = Mathf.Max(1, count);
                for (int s = 0; s < m.subMeshCount; s++) m.SetTriangles(subs[s], s);
                m.RecalculateBounds();
                return m;
            }
        }
    }
}
