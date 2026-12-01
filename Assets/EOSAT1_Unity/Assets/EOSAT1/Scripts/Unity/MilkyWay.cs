// EOSAT-1 VR - the Milky Way and thousands of faint stars behind the catalogue's bright ones
// (EOSAT1/MilkyWay shader: the band in its real place on the sky, the bulge in Sagittarius, dust
// lanes, faint stars denser along the band). A sphere in the star field's J2000 axes, so it turns
// with the stars. Brightness and star density are on the "Milky Way" object's material while
// playing. Adds itself to the simulation at runtime.
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class MilkyWay : MonoBehaviour
    {
        public EosatApp app;
        public bool show = true;

        Transform sphere, builtFor;
        Material material;
        Mesh mesh;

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
            if (a == null || a.GetComponent<MilkyWay>() != null) return;
            a.gameObject.AddComponent<MilkyWay>().app = a;
        }

        void OnDestroy()
        {
            if (sphere != null) Destroy(sphere.gameObject);
            if (material != null) Destroy(material);
            if (mesh != null) Destroy(mesh);
        }

        void Update()
        {
            if (app == null || app.space == null || app.space.stars == null) return;
            Transform stars = app.space.stars;
            if (sphere == null || builtFor != stars)
            {
                Shader sh = Shader.Find("EOSAT1/MilkyWay");
                if (sh == null) { enabled = false; return; }
                if (sphere != null) Destroy(sphere.gameObject);
                builtFor = stars;
                if (material == null) material = new Material(sh) { name = "EOSAT1 Milky Way" };
                if (mesh == null)
                {
                    mesh = ProceduralMeshes.UvSphere(96, 48, "EOSAT1 Milky Way Sphere");
                    mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 2.2f);
                }
                var go = new GameObject("Milky Way");
                go.layer = stars.gameObject.layer;
                sphere = go.transform;
                sphere.SetParent(stars, false);
                sphere.localScale = Vector3.one * 0.999f;   // just inside the catalogue stars
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = material;
                r.shadowCastingMode = ShadowCastingMode.Off;
                r.receiveShadows = false;
                r.lightProbeUsage = LightProbeUsage.Off;
                r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
            if (sphere.gameObject.activeSelf != show) sphere.gameObject.SetActive(show);
        }
    }
}
