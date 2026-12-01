// EOSAT-1 VR - the Sun as a camera in orbit sees it (like the station's photos of the Pacific):
//   * bloom: everything brighter than white (the Sun's disc and rays, glints) spills a soft glow;
//     URP post-processing, switched on for the scene's cameras with its own volume
//   * lens-flare ghosts: a few coloured discs and rings strung along the line from the Sun through
//     the middle of the picture (laptop screen only; in the headset your eyes don't make them)
//   * both fade in eclipse and when the Earth hides the Sun
// The Sun's own look (white disc, halo, rays, spikes, pinkish glare) is the EOSAT1/SunGlow shader.
// "Bloom" and "Lens Flare" can be switched off on this component. Adds itself at runtime.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class SunFlare : MonoBehaviour
    {
        public EosatApp app;
        public bool bloom = true;
        [Range(0f, 3f)] public float bloomIntensity = 0.9f;
        [Range(0.5f, 3f)] public float bloomThreshold = 1.05f;
        public bool lensFlare = true;
        [Range(0f, 2f)] public float flareStrength = 1f;

        Volume volume;
        VolumeProfile profile;
        Bloom bloomFx;
        Material[] ghostMats;
        Transform[] ghosts;
        Mesh quad;

        // where along the line Sun -> centre (1 = the Sun, 0 = the centre, negative = past it), size, colour, ring
        static readonly float[] GhostAt = { 0.45f, -0.25f, -0.6f, -1.05f, -1.5f };
        static readonly float[] GhostSize = { 0.035f, 0.09f, 0.05f, 0.2f, 0.07f };
        static readonly Color[] GhostColour =
        {
            new Color(0.35f, 0.55f, 1f), new Color(0.4f, 1f, 0.55f), new Color(1f, 0.6f, 0.9f),
            new Color(0.5f, 0.9f, 0.45f), new Color(0.35f, 0.8f, 1f),
        };
        static readonly bool[] GhostRing = { false, true, false, true, false };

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
            if (a == null || a.GetComponent<SunFlare>() != null) return;
            a.gameObject.AddComponent<SunFlare>().app = a;
        }

        void OnDestroy()
        {
            if (volume != null) Destroy(volume.gameObject);
            if (profile != null) Destroy(profile);
            if (ghosts != null) foreach (Transform t in ghosts) if (t != null) Destroy(t.gameObject);
            if (ghostMats != null) foreach (Material m in ghostMats) if (m != null) Destroy(m);
            if (quad != null) Destroy(quad);
        }

        void Start()
        {
            // the bloom: our own global volume, with the other effects held neutral
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            bloomFx = profile.Add<Bloom>(true);
            bloomFx.threshold.Override(bloomThreshold);
            bloomFx.intensity.Override(bloomIntensity);
            bloomFx.scatter.Override(0.72f);
            bloomFx.highQualityFiltering.Override(false);
            Tonemapping tm = profile.Add<Tonemapping>(true);
            tm.mode.Override(TonemappingMode.None);
            Vignette vg = profile.Add<Vignette>(true);
            vg.intensity.Override(0f);
            MotionBlur mb = profile.Add<MotionBlur>(true);
            mb.intensity.Override(0f);
            FilmGrain fg = profile.Add<FilmGrain>(true);
            fg.intensity.Override(0f);
            var go = new GameObject("Sun Bloom Volume");
            volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 50f;
            volume.sharedProfile = profile;
        }

        void LateUpdate()
        {
            if (app == null || app.space == null) return;
            SpaceScene space = app.space;

            // bloom on for the scene's cameras (the headset's too)
            if (bloomFx != null)
            {
                bloomFx.intensity.Override(bloom ? bloomIntensity : 0f);
                bloomFx.threshold.Override(bloomThreshold);
                foreach (Camera c in space.cameras) EnablePost(c);
                EnablePost(Camera.main);
            }

            UpdateGhosts(space);
        }

        static readonly HashSet<Camera> done = new HashSet<Camera>();

        static void EnablePost(Camera c)
        {
            if (c == null || done.Contains(c)) return;
            UniversalAdditionalCameraData d = c.GetUniversalAdditionalCameraData();
            if (d != null) d.renderPostProcessing = true;
            done.Add(c);
        }

        void UpdateGhosts(SpaceScene space)
        {
            Camera cam = Camera.main;
            bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
            float strength = 0f;
            Vector3 sunVp = Vector3.zero;
            if (lensFlare && cam != null && !headset && space.sunDisc != null && !space.overview)
            {
                sunVp = cam.WorldToViewportPoint(space.sunDisc.position);
                if (sunVp.z > 0f)
                {
                    // strongest with the Sun in the picture, gone well outside it
                    float outside = Mathf.Max(Mathf.Max(-sunVp.x, sunVp.x - 1f), Mathf.Max(-sunVp.y, sunVp.y - 1f));
                    strength = Mathf.Clamp01(1f - outside / 0.25f) * (float)space.Illumination * flareStrength;
                    if (strength > 0f && HiddenByEarth(cam.transform.position, space)) strength = 0f;
                }
            }
            if (strength <= 0.001f)
            {
                if (ghosts != null) foreach (Transform t in ghosts) if (t != null && t.gameObject.activeSelf) t.gameObject.SetActive(false);
                return;
            }
            if (ghosts == null && !BuildGhosts()) return;

            var centre = new Vector2(0.5f, 0.5f);
            var sun = new Vector2(sunVp.x, sunVp.y);
            const float depth = 2f;
            float viewH = 2f * depth * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            for (int i = 0; i < ghosts.Length; i++)
            {
                Vector2 vp = centre + (sun - centre) * GhostAt[i];
                Transform t = ghosts[i];
                if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
                t.position = cam.ViewportToWorldPoint(new Vector3(vp.x, vp.y, depth));
                t.rotation = cam.transform.rotation;
                t.localScale = Vector3.one * (GhostSize[i] * viewH);
                ghostMats[i].SetColor("_Color", GhostColour[i] * (0.22f * strength));
            }
        }

        static bool HiddenByEarth(Vector3 eye, SpaceScene space)
        {
            if (space.earth == null || space.sunDisc == null) return false;
            Vector3 dir = (space.sunDisc.position - eye).normalized;
            Vector3 oc = eye - space.earth.position;
            float R = space.earth.lossyScale.x;
            float b = Vector3.Dot(dir, oc), c = oc.sqrMagnitude - R * R;
            float disc = b * b - c;
            return disc > 0f && -b - Mathf.Sqrt(disc) > 0f;
        }

        bool BuildGhosts()
        {
            Shader sh = Shader.Find("EOSAT1/Flare");
            if (sh == null) { lensFlare = false; return false; }
            quad = new Mesh { name = "EOSAT1 Flare Quad" };
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(0.5f, 0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f) };
            quad.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f) };
            quad.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            quad.RecalculateBounds();
            ghosts = new Transform[GhostAt.Length];
            ghostMats = new Material[GhostAt.Length];
            for (int i = 0; i < ghosts.Length; i++)
            {
                ghostMats[i] = new Material(sh) { name = "EOSAT1 Flare Ghost " + i };
                ghostMats[i].SetFloat("_Ring", GhostRing[i] ? 1f : 0f);
                var go = new GameObject("Lens Flare Ghost " + i);
                go.layer = ViewDirector.HiddenFromSatCameraLayer;
                go.AddComponent<MeshFilter>().sharedMesh = quad;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = ghostMats[i];
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                go.SetActive(false);
                ghosts[i] = go.transform;
            }
            return true;
        }
    }
}
