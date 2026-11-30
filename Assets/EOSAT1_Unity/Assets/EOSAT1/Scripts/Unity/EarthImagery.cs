// EOSAT-1 VR - real satellite imagery in the satellite camera's view (C).
//
// While the camera view is on, the patch of Earth the camera looks at is covered with real
// satellite photos, downloaded as map tiles (Esri World Imagery: free, no account or key) and
// laid on the globe at their true place. The zoom follows the camera's: zoomed out ([) it shows
// a few hundred km of country, zoomed in to the real 5 deg field of view (]) it shows fields and
// towns. Lit by the Sun like the rest of the Earth; at night the planet's city lights show.
//
//   Shift + C   real imagery on / off (remembered)
//
// Only the satellite camera sees the tiles (the Earth around you stays the drawn globe, so the
// patch doesn't show as a square); tick "Also On The Big Earth" in the Inspector to see them
// there too. Needs an internet connection; without one the camera shows the drawn Earth as before.
// Adds itself to the simulation at runtime, like the Google Earth link.
using System;
using System.Collections.Generic;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class EarthImagery : MonoBehaviour
    {
        public EosatApp app;
        [Tooltip("Show real imagery in the satellite camera (Shift + C).")]
        public bool imageryOn = true;
        [Tooltip("Tile address: {z} zoom, {x} column, {y} row (Web Mercator / slippy-map tiles).")]
        public string tileUrl = "https://server.arcgisonline.com/ArcGIS/rest/services/World_Imagery/MapServer/tile/{z}/{y}/{x}";
        [Tooltip("Credit shown under the camera picture (required by the imagery's terms).")]
        public string credit = "Imagery: Esri, Maxar, Earthstar Geographics, and the GIS User Community";
        [Tooltip("Also lay the tiles on the Earth you see around you (not only in the camera).")]
        public bool alsoOnTheBigEarth;
        [Range(1, 19)] public int maxZoom = 15;
        [Range(0, 10)] public int minZoom = 2;
        [Tooltip("Tiles across the camera's view: more = sharper, more downloads.")]
        public float tilesAcross = 4f;
        [Tooltip("Tiles loaded on each side of the one in the middle of the view.")]
        [Range(1, 6)] public int ring = 3;
        public int maxDownloads = 8;
        [Tooltip("Tiles kept in memory (about 0.35 MB each).")]
        public int keepTiles = 220;
        [Tooltip("Height of the imagery above the drawn globe, km (keeps it in front of the globe's flat facets).")]
        public float heightKm = 0.3f;

        const string PrefKey = "eosat1.camera.realImagery";
        const double EarthR = 6371.0;
        static EarthImagery current;

        public static EarthImagery Instance { get { return current; } }

        /// <summary>The imagery credit while real imagery is in the camera picture, else "".</summary>
        public static string CreditShowing
        {
            get { return current != null && current.showing ? current.credit : ""; }
        }

        sealed class Tile
        {
            public int z, x, y;
            public long key;
            public UnityWebRequest req;
            public Texture2D tex;
            public GameObject go;
            public MeshRenderer renderer;
            public Material material;
            public Mesh mesh;
            public float lastWanted;
            public float retryAt;
            public bool failed;
            public bool visible;
        }

        readonly Dictionary<long, Tile> tiles = new Dictionary<long, Tile>();
        readonly List<Tile> wanted = new List<Tile>();
        readonly List<Tile> scratch = new List<Tile>();
        readonly List<MeshRenderer> shown = new List<MeshRenderer>();   // drawn this frame
        readonly HashSet<long> wantedKeys = new HashSet<long>();
        ViewDirector views;
        Transform root;
        Shader shader;
        int zoom = -1;
        int inFlight;
        bool showing;
        int loadedEver, failedInARow;
        bool toldOffline;
        float currentDoneAt;
        List<Vector2Int> offsets;

        // ------------------------------------------------------------------ adding itself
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
            if (a == null || a.GetComponent<EarthImagery>() != null) return;
            a.gameObject.AddComponent<EarthImagery>().app = a;
        }

        void OnEnable()
        {
            current = this;
            imageryOn = PlayerPrefs.GetInt(PrefKey, imageryOn ? 1 : 0) != 0;
        }

        void OnDisable()
        {
            if (current == this) current = null;
        }

        void OnDestroy()
        {
            foreach (Tile t in tiles.Values) Free(t);
            tiles.Clear();
            if (root != null) Destroy(root.gameObject);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (app == null) return;
            if (views == null) views = FindAnyObjectByType<ViewDirector>();

            if (!HudStyle.ModalActive && !InputShim.Ctrl && InputShim.Down(KeyCode.C) && Shift()) Toggle();

            PollDownloads();

            SpaceScene space = app.space;
            DisplayState s = app.State;
            bool want = imageryOn && views != null && views.CameraLive && space != null && !space.overview
                        && space.earth != null && s != null && s.Valid;
            MaskCameras();
            if (!want)
            {
                Hide();
                return;
            }
            if (shader == null) shader = Shader.Find("EOSAT1/Imagery");
            if (shader == null)
            {
                Hide();
                return;
            }
            if (root == null || root.parent != space.earth)
            {
                if (root != null) Destroy(root.gameObject);
                root = new GameObject("Real Imagery (satellite camera)").transform;
                root.SetParent(space.earth, false);
                root.gameObject.layer = ImageryLayer;
                foreach (Tile t in tiles.Values)
                {
                    if (t.go != null) t.go.transform.SetParent(root, false);
                }
            }
            if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);

            // what the camera looks at, and how wide that is on the ground
            double fov = Math.Max(0.1, views.fieldOfViewDeg);
            EarthViewResult v = GoogleEarthView.Compute(s.PosEciKm, s.QBodyToEci, s.SimTime, space.eciConvention, fov);
            if (!v.Valid)
            {
                Hide();
                return;
            }
            double lat = v.OnEarth ? v.GroundLat : v.SatLat;
            double lon = v.OnEarth ? v.GroundLon : v.SatLon;
            double width = 2.0 * v.SlantKm * Math.Tan(0.5 * fov * MathUtil.Deg2Rad);
            width /= Math.Max(0.35, Math.Cos(v.Tilt * MathUtil.Deg2Rad));   // looking off to the side: the ground is stretched
            double z = WebTiles.ZoomFor(width, lat, tilesAcross);
            int zWanted = (int)MathUtil.Clamp(Math.Round(z), minZoom, maxZoom);
            if (zoom < 0 || Math.Abs(z - zoom) > 0.75 && zWanted != zoom)
            {
                zoom = zWanted;
                currentDoneAt = -1f;
            }

            ChooseTiles(lat, lon);
            StartDownloads();
            ChooseVisible();
            Forget();
            showing = shown.Count > 0;
        }

        static bool Shift()
        {
            return InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
        }

        public void Toggle()
        {
            imageryOn = !imageryOn;
            PlayerPrefs.SetInt(PrefKey, imageryOn ? 1 : 0);
            PlayerPrefs.Save();
            toldOffline = false;
            failedInARow = 0;
            app.Say(imageryOn ? "Satellite camera: real imagery on (needs the internet; Shift + C to turn off)"
                              : "Satellite camera: real imagery off (the drawn Earth; Shift + C to turn back on)");
        }

        void Hide()
        {
            showing = false;
            shown.Clear();
            if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
        }

        // ------------------------------------------------------------------ which tiles
        void ChooseTiles(double lat, double lon)
        {
            if (offsets == null || offsets.Count != (2 * ring + 1) * (2 * ring + 1))
            {
                offsets = new List<Vector2Int>();
                for (int dy = -ring; dy <= ring; dy++)
                    for (int dx = -ring; dx <= ring; dx++) offsets.Add(new Vector2Int(dx, dy));
                offsets.Sort((a, b) => (a.x * a.x + a.y * a.y).CompareTo(b.x * b.x + b.y * b.y));   // middle first
            }
            double fx, fy;
            WebTiles.FromLatLon(lat, lon, zoom, out fx, out fy);
            int cx = (int)Math.Floor(fx), cy = (int)Math.Floor(fy);
            int n = 1 << zoom;
            wanted.Clear();
            wantedKeys.Clear();
            float now = Time.unscaledTime;
            for (int i = 0; i < offsets.Count; i++)
            {
                int y = cy + offsets[i].y;
                if (y < 0 || y >= n) continue;
                int x = WebTiles.Wrap(cx + offsets[i].x, zoom);
                long key = Key(zoom, x, y);
                if (!wantedKeys.Add(key)) continue;
                Tile t;
                if (!tiles.TryGetValue(key, out t))
                {
                    t = new Tile { z = zoom, x = x, y = y, key = key };
                    tiles.Add(key, t);
                }
                t.lastWanted = now;
                wanted.Add(t);
            }
        }

        static long Key(int z, int x, int y)
        {
            return ((long)z << 50) | ((long)x << 25) | (long)y;
        }

        void StartDownloads()
        {
            float now = Time.unscaledTime;
            for (int i = 0; i < wanted.Count && inFlight < maxDownloads; i++)
            {
                Tile t = wanted[i];
                if (t.tex != null || t.req != null || now < t.retryAt) continue;
                string url = tileUrl.Replace("{z}", t.z.ToString()).Replace("{x}", t.x.ToString()).Replace("{y}", t.y.ToString());
                t.req = UnityWebRequestTexture.GetTexture(url);
                t.req.timeout = 20;
                t.req.SendWebRequest();
                inFlight++;
            }
        }

        void PollDownloads()
        {
            float now = Time.unscaledTime;
            scratch.Clear();
            foreach (Tile t in tiles.Values)
                if (t.req != null) scratch.Add(t);
            for (int i = 0; i < scratch.Count; i++)
            {
                Tile t = scratch[i];
                if (!t.req.isDone)
                {
                    // no longer needed (the camera moved on): stop downloading it
                    if (now - t.lastWanted > 3f)
                    {
                        t.req.Abort();
                        t.req.Dispose();
                        t.req = null;
                        inFlight--;
                    }
                    continue;
                }
                bool ok = t.req.result == UnityWebRequest.Result.Success;
                if (!ok && failedInARow < 3)
                    Debug.LogWarning("EOSAT-1 real imagery: tile " + t.z + "/" + t.x + "/" + t.y + " failed: " + t.req.error);
                Texture2D tex = null;
                if (ok)
                {
                    try { tex = DownloadHandlerTexture.GetContent(t.req); }
                    catch (Exception) { tex = null; }
                }
                t.req.Dispose();
                t.req = null;
                inFlight--;
                if (tex != null && tex.width > 8)
                {
                    tex.name = "EOSAT1 Imagery " + t.z + "/" + t.x + "/" + t.y;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.filterMode = FilterMode.Trilinear;
                    tex.anisoLevel = 4;
                    t.tex = tex;
                    t.failed = false;
                    if (loadedEver == 0 && app != null)
                        app.Say("Satellite camera: real imagery loading (Shift + C to turn it off)");
                    loadedEver++;
                    failedInARow = 0;
                }
                else
                {
                    if (tex != null) Destroy(tex);
                    t.failed = true;
                    t.retryAt = now + 20f;
                    failedInARow++;
                    if (failedInARow >= 8 && loadedEver == 0 && !toldOffline && app != null)
                    {
                        toldOffline = true;
                        app.Say("Satellite camera: can't reach the imagery server (no internet?), showing the drawn Earth");
                    }
                }
            }
            if (inFlight < 0) inFlight = 0;
        }

        // ------------------------------------------------------------------ which tiles are drawn
        void ChooseVisible()
        {
            // the current zoom's tiles; while some are still loading, the previous zoom's stay up underneath
            bool currentDone = true;
            for (int i = 0; i < wanted.Count; i++)
                if (wanted[i].tex == null && !wanted[i].failed) { currentDone = false; break; }
            float now = Time.unscaledTime;
            if (currentDone && currentDoneAt < 0f) currentDoneAt = now;
            bool keepOld = !currentDone || now - currentDoneAt < 0.5f;

            shown.Clear();
            foreach (Tile t in tiles.Values)
            {
                bool vis;
                if (t.tex == null) vis = false;
                else if (t.z == zoom) vis = wantedKeys.Contains(t.key) || now - t.lastWanted < 1f;
                else vis = keepOld && now - t.lastWanted < 6f;
                if (vis && t.go == null) Build(t);
                if (t.go != null && t.go.activeSelf != vis) t.go.SetActive(vis);
                t.visible = vis;
                if (vis) shown.Add(t.renderer);
            }
        }

        void Build(Tile t)
        {
            t.mesh = TileMesh(t.z, t.x, t.y, heightKm);
            t.material = new Material(shader) { name = "EOSAT1 Imagery " + t.z };
            t.material.mainTexture = t.tex;
            t.material.renderQueue = 2501 + t.z;   // after the globe; finer tiles drawn over coarser ones
            t.go = new GameObject("Tile " + t.z + "/" + t.x + "/" + t.y);
            t.go.layer = ImageryLayer;
            t.go.transform.SetParent(root, false);
            t.go.AddComponent<MeshFilter>().sharedMesh = t.mesh;
            t.renderer = t.go.AddComponent<MeshRenderer>();
            t.renderer.sharedMaterial = t.material;
            t.renderer.shadowCastingMode = ShadowCastingMode.Off;
            t.renderer.receiveShadows = false;
            t.renderer.lightProbeUsage = LightProbeUsage.Off;
            t.renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }

        /// <summary>One tile as a curved patch of the unit sphere (Earth-fixed axes, like the globe's mesh).</summary>
        public static Mesh TileMesh(int z, int x, int y, float heightKm)
        {
            int n = z < 5 ? 24 : (z < 8 ? 12 : 8);
            double stepRad = 2.0 * Math.PI / Math.Pow(2.0, z) / n;
            // lift it so even the middle of each flat facet stays above the round globe
            double radius = (1.0 + heightKm / EarthR) / Math.Cos(0.5 * stepRad);
            int cols = n + 1;
            var verts = new Vector3[cols * cols];
            var normals = new Vector3[verts.Length];
            var uvs = new Vector2[verts.Length];
            for (int j = 0; j <= n; j++)
            {
                double lat = WebTiles.Lat(y + 1.0 - (double)j / n, z) * MathUtil.Deg2Rad;   // j = 0 is the tile's south edge
                for (int i = 0; i <= n; i++)
                {
                    double lon = WebTiles.Lon(x + (double)i / n, z) * MathUtil.Deg2Rad;
                    var dir = new Vec3d(Math.Cos(lat) * Math.Cos(lon), Math.Cos(lat) * Math.Sin(lon), Math.Sin(lat));
                    Vector3 u = SimToUnity.Vec(dir);
                    int k = j * cols + i;
                    verts[k] = u * (float)radius;
                    normals[k] = u;
                    uvs[k] = new Vector2((float)i / n, (float)j / n);
                }
            }
            var tris = new int[n * n * 6];
            int t = 0;
            for (int j = 0; j < n; j++)
            {
                for (int i = 0; i < n; i++)
                {
                    int a = j * cols + i, b = a + 1, c = a + cols, d = c + 1;
                    tris[t++] = a; tris[t++] = c; tris[t++] = d;
                    tris[t++] = a; tris[t++] = d; tris[t++] = b;
                }
            }
            var m = new Mesh { name = "EOSAT1 Imagery Tile " + z + "/" + x + "/" + y };
            m.vertices = verts;
            m.normals = normals;
            m.uv = uvs;
            m.triangles = tris;
            m.RecalculateBounds();
            return m;
        }

        // ------------------------------------------------------------------ memory
        void Forget()
        {
            if (tiles.Count <= keepTiles) return;
            scratch.Clear();
            foreach (Tile t in tiles.Values)
                if (!t.visible && t.req == null && !wantedKeys.Contains(t.key)) scratch.Add(t);
            scratch.Sort((a, b) => a.lastWanted.CompareTo(b.lastWanted));   // longest unused first
            int extra = tiles.Count - keepTiles;
            for (int i = 0; i < scratch.Count && i < extra; i++)
            {
                Free(scratch[i]);
                tiles.Remove(scratch[i].key);
            }
        }

        void Free(Tile t)
        {
            if (t.req != null)
            {
                t.req.Abort();
                t.req.Dispose();
                t.req = null;
                inFlight--;
            }
            if (t.go != null) Destroy(t.go);
            if (t.material != null) Destroy(t.material);
            if (t.mesh != null) Destroy(t.mesh);
            if (t.tex != null) Destroy(t.tex);
            t.go = null;
            t.material = null;
            t.mesh = null;
            t.tex = null;
            t.renderer = null;
        }

        // ------------------------------------------------------------------ only the satellite camera sees them
        // The tiles sit on their own layer: the satellite camera draws it, every other camera (the
        // laptop view, the headset, the preview) has it taken out of its culling mask.
        public const int ImageryLayer = 27;
        Camera[] cams = new Camera[16];

        void MaskCameras()
        {
            int n = Camera.allCamerasCount;
            if (cams.Length < n) cams = new Camera[n + 8];
            n = Camera.GetAllCameras(cams);
            Camera sat = views != null ? views.SatCamera : null;
            int bit = 1 << ImageryLayer;
            if (sat != null && (sat.cullingMask & bit) == 0) sat.cullingMask |= bit;
            for (int i = 0; i < n; i++)
            {
                Camera c = cams[i];
                if (c == null || c == sat) continue;
                int mask = alsoOnTheBigEarth ? (c.cullingMask | bit) : (c.cullingMask & ~bit);
                if (c.cullingMask != mask) c.cullingMask = mask;
            }
        }
    }
}
