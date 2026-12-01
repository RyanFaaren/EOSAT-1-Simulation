// EOSAT-1 VR - clouds over the whole Earth, like Google Earth's clouds.
//
// A see-through shell a little above the globe (EOSAT1/Clouds shader: made from noise, no
// download, works offline), turning with the Earth and drifting slowly. Seen everywhere: in the
// headset when you look down, on the laptop, in the whole-Earth view and in the satellite camera
// (over the real imagery too).
//
// Real clouds: by default the layer uses NASA's Blue Marble cloud map (a real day of clouds seen by
// the MODIS imager: storm swirls, fronts, the equator's thunderstorms, the clear deserts; public
// domain), downloaded once from NASA and kept on this computer, so it works offline afterwards.
// Close up, noise adds detail finer than the map. Without the map (no internet the first time, or
// "Use Real Cloud Map" off) the clouds are made entirely from noise, as before.
//
// Moving clouds: on top of that, the layer can play NASA's GEOS-5 "Nature Run" (Scientific
// Visualization Studio 30591, https://svs.gsfc.nasa.gov/30591/ - a 7 km global model of the
// atmosphere, Sept-Dec 2005, hourly; credit NASA's Scientific Visualization Studio). Its full-globe
// frames (5760 x 2881) are downloaded once - a run of consecutive hours - turned into cloud masks
// (white clouds only, not the dust and smoke) at 2048 x 1024, and kept on this computer. The clouds
// then really move, swirl and grow, blended frame to frame and driven by the simulation's clock
// (paused = still). The first download is big (a few hundred MB) and takes a while; the static map
// shows meanwhile. "Use Moving Clouds" off skips it.
//
//   X   clouds on / off (remembered)
//
// Coverage, size, drift and brightness can be tuned on the "Clouds" object's material while
// playing. Adds itself to the simulation at runtime, like the speed slider.
using System.Collections;
using System.IO;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class EarthClouds : MonoBehaviour
    {
        public EosatApp app;
        public bool cloudsOn = true;
        [Tooltip("Height of the cloud layer above the ground, km (real clouds: 1-12 km; a bit more keeps it clear of the globe's flat facets).")]
        public float heightKm = 12f;
        [Tooltip("0 = clear sky, 1 = overcast. The real Earth is about two-thirds cloudy.")]
        [Range(0f, 1f)] public float coverage = 0.62f;
        [Tooltip("How fast the clouds drift round the Earth per second of SIMULATION time. Real winds are about 15 m/s, " +
                 "which can't be seen from orbit, so this is sped up about 100 times to make the drift visible. Paused = still.")]
        public float windMetresPerSecond = 1500f;
        [Tooltip("Simulation minutes for the cloud shapes to change (sped up too: real weather takes hours).")]
        public float minutesToChange = 8f;

        [Tooltip("Use NASA's real cloud map (downloaded once, then kept); off = clouds made from noise.")]
        public bool useRealCloudMap = true;
        [Tooltip("NASA Blue Marble cloud map, white clouds on black, longitude -180..180 left to right.")]
        public string cloudMapUrl = "https://neo.gsfc.nasa.gov/archive/bluemarble/cloud_combined_8192_preview.png";

        [Header("Moving clouds (NASA SVS 30591)")]
        public bool useMovingClouds = true;
        public string framesUrl = "https://svs.gsfc.nasa.gov/vis/a030000/a030500/a030591/frames/5760x2881_2x1_30p/visible/";
        [Tooltip("How many frames to keep (each a step of Frame Step model hours).")]
        [Range(4, 64)] public int frameCount = 24;
        [Tooltip("Model frames between kept frames (the frames are hourly, so 2 = every 2 hours).")]
        [Range(1, 12)] public int frameStep = 2;
        [Tooltip("Which frame of the run to start from (later = later in autumn 2005).")]
        public int firstFrame = 600;
        [Tooltip("Model hours played per hour of simulation time. Real weather moves slowly; 60 makes it visible at 1x.")]
        public float playbackSpeed = 60f;

        Texture2DArray frames;
        int framesReady;
        bool framesTried;

        const string PrefKey = "eosat1.view.clouds";
        Texture2D cloudMap;
        bool mapTried;
        Transform shell;
        Material material;
        Mesh mesh;
        Transform earthBuiltFor;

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
            if (a == null || a.GetComponent<EarthClouds>() != null) return;
            a.gameObject.AddComponent<EarthClouds>().app = a;
        }

        void OnEnable()
        {
            cloudsOn = PlayerPrefs.GetInt(PrefKey, cloudsOn ? 1 : 0) != 0;
        }

        void OnDestroy()
        {
            if (shell != null) Destroy(shell.gameObject);
            if (material != null) Destroy(material);
            if (mesh != null) Destroy(mesh);
            if (cloudMap != null) Destroy(cloudMap);
            if (frames != null) Destroy(frames);
        }

        public void Toggle()
        {
            cloudsOn = !cloudsOn;
            PlayerPrefs.SetInt(PrefKey, cloudsOn ? 1 : 0);
            PlayerPrefs.Save();
            if (app != null) app.Say(cloudsOn ? "Clouds on (X to hide them)" : "Clouds hidden (X to show them)");
        }

        void Update()
        {
            if (app == null) return;
            if (!HudStyle.ModalActive && !InputShim.Ctrl && !VrKeyFlight.KeysTaken && InputShim.Down(KeyCode.X)) Toggle();   // flying with the keys: X levels out

            Transform earth = app.space != null ? app.space.earth : null;
            if (earth == null) return;
            if (shell == null || earthBuiltFor != earth) Build(earth);
            if (shell == null) return;
            if (shell.gameObject.activeSelf != cloudsOn) shell.gameObject.SetActive(cloudsOn);
            if (material != null)
            {
                if (useRealCloudMap && !mapTried)
                {
                    mapTried = true;
                    StartCoroutine(LoadCloudMap());
                }
                if (useRealCloudMap && useMovingClouds && !framesTried)
                {
                    framesTried = true;
                    StartCoroutine(LoadFrames());
                }
                bool moving = useRealCloudMap && useMovingClouds && frames != null && framesReady >= 2;
                if (moving)
                {
                    if (material.GetTexture("_CloudFrames") != frames) material.SetTexture("_CloudFrames", frames);
                    DisplayState st = app.State;
                    double hours = st != null && st.Valid ? st.SimTime / 3600.0 * playbackSpeed : 0.0;
                    double pos = hours / frameStep;
                    pos -= System.Math.Floor(pos / framesReady) * framesReady;
                    int a = (int)System.Math.Floor(pos);
                    material.SetFloat("_FrameA", a % framesReady);
                    material.SetFloat("_FrameB", (a + 1) % framesReady);
                    material.SetFloat("_FrameBlend", (float)(pos - a));
                    material.SetFloat("_FrameSize", frames.width);
                }
                material.SetFloat("_UseFrames", moving ? 1f : 0f);
                if (moving && cloudMap == null) material.SetFloat("_UseMap", 1f);
                if (cloudMap != null && material.GetTexture("_CloudMap") != cloudMap) material.SetTexture("_CloudMap", cloudMap);
                material.SetFloat("_UseMap", useRealCloudMap && (cloudMap != null || (frames != null && framesReady >= 2)) ? 1f : 0f);
                material.SetFloat("_Coverage", coverage);
                // moved by the simulation's clock, not the real one: paused = still, sped up = faster
                DisplayState s = app.State;
                if (s != null && s.Valid)
                {
                    double t = s.SimTime;
                    double angle = t * windMetresPerSecond / 6371000.0;
                    angle -= System.Math.Floor(angle / (2.0 * System.Math.PI)) * 2.0 * System.Math.PI;
                    double evolve = t / (System.Math.Max(0.1, minutesToChange) * 60.0);
                    evolve -= System.Math.Floor(evolve / 4096.0) * 4096.0;
                    material.SetFloat("_DriftAngle", useRealCloudMap && useMovingClouds && framesReady >= 2 ? 0f : (float)angle);   // the moving clouds move by themselves
                    material.SetFloat("_Evolve", (float)evolve);
                }
            }
        }

        /// <summary>
        /// The moving clouds: the frame list from NASA's folder, then each chosen frame from this
        /// computer's cache (a 2048 x 1024 cloud mask) or downloaded, masked on the GPU and kept.
        /// </summary>
        IEnumerator LoadFrames()
        {
            string dir = Path.Combine(Application.persistentDataPath, "eosat1_clouds_svs30591");
            Directory.CreateDirectory(dir);
            const int W = 2048, H = 1024;
            Shader maskShader = Shader.Find("EOSAT1/CloudMask");
            if (maskShader == null) yield break;

            // which frames: the cached list, else NASA's folder listing (any file names it uses)
            string listFile = Path.Combine(dir, "frames.txt");
            var names = new System.Collections.Generic.List<string>();
            if (File.Exists(listFile)) names.AddRange(File.ReadAllLines(listFile));
            if (names.Count == 0)
            {
                using (UnityWebRequest req = UnityWebRequest.Get(framesUrl))
                {
                    req.timeout = 60;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning("EOSAT-1 clouds: couldn't list NASA's moving-cloud frames (" + req.error + "), using the still map");
                        yield break;
                    }
                    var seen = new System.Collections.Generic.HashSet<string>();
                    foreach (System.Text.RegularExpressions.Match mt in System.Text.RegularExpressions.Regex.Matches(
                                 req.downloadHandler.text, "href=\"([^\"?/]+\\.(?:png|jpg|jpeg))\"", System.Text.RegularExpressions.RegexOptions.IgnoreCase))
                        if (seen.Add(mt.Groups[1].Value)) names.Add(mt.Groups[1].Value);
                }
                names.Sort(System.StringComparer.Ordinal);
                if (names.Count < 2)
                {
                    Debug.LogWarning("EOSAT-1 clouds: no frames found at " + framesUrl + ", using the still map");
                    yield break;
                }
                int start = Mathf.Clamp(firstFrame, 0, Mathf.Max(0, names.Count - frameCount * frameStep));
                var chosen = new System.Collections.Generic.List<string>();
                for (int k = 0; k < frameCount && start + k * frameStep < names.Count; k++) chosen.Add(names[start + k * frameStep]);
                names = chosen;
                try { File.WriteAllLines(listFile, names.ToArray()); } catch (System.Exception) { }
            }

            frames = new Texture2DArray(W, H, names.Count, TextureFormat.R8, true, true)
            {
                name = "EOSAT1 NASA SVS 30591 clouds",
                wrapModeU = TextureWrapMode.Repeat,
                wrapModeV = TextureWrapMode.Clamp,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 4,
            };
            var mask = new Material(maskShader);
            var rt = new RenderTexture(W, H, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var read = new Texture2D(W, H, TextureFormat.RGBA32, false, true);
            var r8 = new Texture2D(W, H, TextureFormat.R8, false, true);
            int downloaded = 0;
            for (int i = 0; i < names.Count; i++)
            {
                string cached = Path.Combine(dir, "mask_" + i.ToString("00") + ".png");
                byte[] maskBytes = null;
                if (File.Exists(cached))
                {
                    try { maskBytes = File.ReadAllBytes(cached); } catch (System.Exception) { maskBytes = null; }
                }
                if (maskBytes == null)
                {
                    // decoding a 5760 x 2881 frame stalls the game for a second or more: in the headset
                    // that freezes the picture (the headset shows its loading screen), so wait until
                    // nobody is wearing it; the still map shows meanwhile
                    bool told = false;
                    while (UnityEngine.XR.XRSettings.isDeviceActive)
                    {
                        if (!told) Debug.Log("EOSAT-1 clouds: headset in use, the moving-cloud download waits");
                        told = true;
                        yield return new WaitForSecondsRealtime(2f);
                    }
                    if (downloaded == 0 && app != null)
                        app.Say("Clouds: downloading NASA's moving clouds (" + names.Count + " frames, once; the still clouds show meanwhile)");
                    byte[] frameBytes;
                    using (UnityWebRequest req = UnityWebRequest.Get(framesUrl + names[i]))
                    {
                        req.timeout = 300;
                        yield return req.SendWebRequest();
                        if (req.result != UnityWebRequest.Result.Success)
                        {
                            Debug.LogWarning("EOSAT-1 clouds: frame " + names[i] + " failed (" + req.error + ")");
                            break;
                        }
                        frameBytes = req.downloadHandler.data;
                    }
                    var full = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                    bool ok = full.LoadImage(frameBytes);
                    frameBytes = null;
                    if (!ok)
                    {
                        Destroy(full);
                        Debug.LogWarning("EOSAT-1 clouds: frame " + names[i] + " isn't a picture");
                        break;
                    }
                    Graphics.Blit(full, rt, mask);
                    Destroy(full);
                    RenderTexture prev = RenderTexture.active;
                    RenderTexture.active = rt;
                    read.ReadPixels(new Rect(0, 0, W, H), 0, 0, false);
                    RenderTexture.active = prev;
                    Color32[] px = read.GetPixels32();
                    var one = new byte[W * H];
                    for (int k = 0; k < one.Length; k++) one[k] = px[k].r;
                    r8.SetPixelData(one, 0);
                    r8.Apply(false);
                    maskBytes = r8.EncodeToPNG();
                    try { File.WriteAllBytes(cached, maskBytes); } catch (System.Exception) { }
                    downloaded++;
                }
                // into the array
                var m = new Texture2D(2, 2, TextureFormat.R8, false, true);
                if (!m.LoadImage(maskBytes) || m.width != W || m.height != H)
                {
                    Destroy(m);
                    try { File.Delete(cached); } catch (System.Exception) { }
                    break;
                }
                byte[] data = m.GetPixelData<byte>(0).ToArray();
                Destroy(m);
                if (data.Length == W * H) frames.SetPixelData(data, 0, i);
                else
                {
                    // LoadImage may give RGB or RGBA: take the first channel of each pixel
                    int bpp = Mathf.Max(1, data.Length / (W * H));
                    var one = new byte[W * H];
                    for (int k = 0; k < one.Length && k * bpp < data.Length; k++) one[k] = data[k * bpp];
                    frames.SetPixelData(one, 0, i);
                }
                framesReady = i + 1;
                if (framesReady >= 2) frames.Apply(true, false);
                yield return null;
            }
            Destroy(mask);
            rt.Release();
            Destroy(rt);
            Destroy(read);
            Destroy(r8);
            if (framesReady >= 2)
            {
                frames.Apply(true, false);
                if (downloaded > 0 && app != null) app.Say("Clouds: NASA's moving clouds ready (" + framesReady + " frames)");
                Debug.Log("EOSAT-1 clouds: moving clouds, " + framesReady + " frames");
            }
        }

        /// <summary>The real cloud map: from this computer if it was downloaded before, else from NASA (then kept).</summary>
        IEnumerator LoadCloudMap()
        {
            string cache = Path.Combine(Application.persistentDataPath, "eosat1_cloud_map.png");
            byte[] bytes = null;
            if (File.Exists(cache))
            {
                try { bytes = File.ReadAllBytes(cache); }
                catch (System.Exception) { bytes = null; }
            }
            if (bytes == null)
            {
                using (UnityWebRequest req = UnityWebRequest.Get(cloudMapUrl))
                {
                    req.timeout = 60;
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Debug.LogWarning("EOSAT-1 clouds: couldn't download the real cloud map (" + req.error + "), using drawn clouds");
                        yield break;
                    }
                    bytes = req.downloadHandler.data;
                }
                try { File.WriteAllBytes(cache, bytes); }
                catch (System.Exception) { }
            }
            // linear: the map's grey levels are cloud amounts, not colours
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, true);
            if (bytes == null || !tex.LoadImage(bytes) || tex.width < 64)
            {
                Destroy(tex);
                try { if (File.Exists(cache)) File.Delete(cache); } catch (System.Exception) { }
                Debug.LogWarning("EOSAT-1 clouds: the cloud map file wasn't a picture, using drawn clouds");
                yield break;
            }
            tex.name = "EOSAT1 NASA Blue Marble clouds";
            tex.wrapModeU = TextureWrapMode.Repeat;
            tex.wrapModeV = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Trilinear;
            tex.anisoLevel = 8;
            cloudMap = tex;
            if (material != null) material.SetTexture("_CloudMap", cloudMap);
            Debug.Log("EOSAT-1 clouds: real cloud map " + tex.width + " x " + tex.height);
        }

        void Build(Transform earth)
        {
            Shader sh = Shader.Find("EOSAT1/Clouds");
            if (sh == null) return;
            if (shell != null) Destroy(shell.gameObject);
            earthBuiltFor = earth;

            const int lon = 160, lat = 80;
            if (mesh == null) mesh = ProceduralMeshes.UvSphere(lon, lat, "EOSAT1 Cloud Shell");
            // the shell's flat facets sag inside the round sphere: lift it so even their middles stay above the ground
            float sag = 1f / Mathf.Cos(Mathf.PI / lon);
            float radius = (1f + heightKm / 6371f) * sag;

            if (material == null) material = new Material(sh) { name = "EOSAT1 Clouds" };
            var go = new GameObject("Clouds");
            go.layer = earth.gameObject.layer;   // with the Earth: the reflections on the spacecraft see them too
            shell = go.transform;
            shell.SetParent(earth, false);
            shell.localPosition = Vector3.zero;
            shell.localRotation = Quaternion.identity;
            shell.localScale = Vector3.one * radius;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            go.SetActive(cloudsOn);
        }
    }
}
