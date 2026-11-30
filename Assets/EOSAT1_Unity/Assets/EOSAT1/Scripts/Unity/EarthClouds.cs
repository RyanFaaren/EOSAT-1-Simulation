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
                if (cloudMap != null && material.GetTexture("_CloudMap") != cloudMap) material.SetTexture("_CloudMap", cloudMap);
                material.SetFloat("_UseMap", useRealCloudMap && cloudMap != null ? 1f : 0f);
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
                    material.SetFloat("_DriftAngle", (float)angle);
                    material.SetFloat("_Evolve", (float)evolve);
                }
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
