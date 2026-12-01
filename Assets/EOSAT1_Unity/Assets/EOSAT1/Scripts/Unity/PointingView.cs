// EOSAT-1 VR - what the attitude control is aiming at, and the spacecraft's mode, at a glance.
//
// From the state stream (smo-vr/1): attitude.pointing (NADIR, SUN, TARGET_TRACK, INERTIAL),
// attitude.aocs_mode and mission.sc_mode.
//   * An arrow from the satellite towards what the AOCS steers to: the Earth's centre (NADIR), the
//     Sun (SUN), along the camera (TARGET_TRACK: the target itself isn't in the stream). Its label
//     says how far off the satellite still is: the camera from nadir, the open panels from the Sun.
//     INERTIAL holds a fixed direction in space: no arrow, just the label. Shift + G hides it.
//   * A badge above the satellite when the mode needs attention: SAFE MODE (amber), EMERGENCY
//     (red, pulsing), SCIENCE (green, imaging), and the AOCS mode while it isn't steering yet
//     (SAFE_BOOT, DETUMBLE, COARSE_SUN...). The badge always shows; an instructor's injected
//     failure that drops the satellite into SAFE is visible in the headset at once. Power faults
//     from channel 2 join it: a solar array string switched off, load shedding (stage of 3).
//   * The colour change: while in SAFE (amber), EMERGENCY (red, beating) or with a power fault
//     (orange), a glow surrounds the satellite and the pointing arrow takes the same colour.
// Adds itself to the simulation at runtime.
using System;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class PointingView : MonoBehaviour
    {
        public EosatApp app;
        public bool arrowOn = true;
        public Color arrowColour = new Color(0.72f, 0.5f, 1f, 1f);
        [Tooltip("Arrow length in metres (the satellite is drawn 2.5 times life size).")]
        public float arrowLength = 2.2f;
        public float arrowStart = 0.75f;

        const string PrefKey = "eosat1.view.pointingArrow";
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        Transform arrow, badge, halo;
        Material haloMaterial;
        Mesh haloMesh;
        Color arrowShown;
        TextMesh arrowText, badgeText;
        Material arrowMaterial;
        Mesh arrowMesh;
        Transform builtFor;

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
            if (a == null || a.GetComponent<PointingView>() != null) return;
            a.gameObject.AddComponent<PointingView>().app = a;
        }

        void OnEnable()
        {
            arrowOn = PlayerPrefs.GetInt(PrefKey, arrowOn ? 1 : 0) != 0;
        }

        void OnDestroy()
        {
            if (arrow != null) Destroy(arrow.gameObject);
            if (badge != null) Destroy(badge.gameObject);
            if (arrowMaterial != null) Destroy(arrowMaterial);
            if (arrowMesh != null) Destroy(arrowMesh);
            if (halo != null) Destroy(halo.gameObject);
            if (haloMaterial != null) Destroy(haloMaterial);
            if (haloMesh != null) Destroy(haloMesh);
        }

        public void Toggle()
        {
            arrowOn = !arrowOn;
            PlayerPrefs.SetInt(PrefKey, arrowOn ? 1 : 0);
            PlayerPrefs.Save();
            app.Say(arrowOn ? "Pointing arrow shown: what the attitude control is aiming at" : "Pointing arrow hidden (Shift + G)");
        }

        void Update()
        {
            if (app == null || app.space == null || app.satelliteView == null) return;
            bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
            if (!HudStyle.ModalActive && !InputShim.Ctrl && shift && InputShim.Down(KeyCode.G)) Toggle();

            Transform parent = app.space.transform;
            if (arrow == null || builtFor != parent) Build(parent);
            if (arrow == null) return;

            DisplayState s = app.State;
            bool valid = s != null && s.Valid && app.space.HasFrame && !app.space.overview;
            Vector3 sat = app.space.satellite != null ? app.space.satellite.localPosition : Vector3.zero;

            // ---- the arrow
            string pointing = valid ? (s.Pointing ?? "") : "";
            Vec3d aimEci = Vec3d.Zero;
            string what = "";
            double off = double.NaN;
            Vec3d bore = valid ? s.QBodyToEci.Rotate(Vec3d.UnitZ) : Vec3d.UnitZ;
            switch (pointing)
            {
                case "NADIR":
                    aimEci = (s.PosEciKm * -1.0).Normalized;
                    what = "NADIR";
                    off = Vec3d.Angle(bore, aimEci) * MathUtil.Rad2Deg;
                    break;
                case "SUN":
                {
                    aimEci = s.HasSun ? s.SunDirEci.Normalized
                                      : (Ephemeris.SunEci(s.SimTime, app.space.eciConvention) - s.PosEciKm).Normalized;
                    what = "THE SUN";
                    Vector3 nb = app.satelliteView.deployedCellNormalBody;
                    Vec3d cells = s.QBodyToEci.Rotate(new Vec3d(nb.x, nb.y, nb.z)).Normalized;
                    off = Vec3d.Angle(cells, aimEci) * MathUtil.Rad2Deg;
                    break;
                }
                case "TARGET_TRACK":
                    aimEci = bore.Normalized;
                    what = "A TARGET";
                    break;
                case "INERTIAL":
                    what = "A FIXED DIRECTION";
                    break;
            }
            bool showArrow = arrowOn && valid && what.Length > 0;
            if (arrow.gameObject.activeSelf != showArrow) arrow.gameObject.SetActive(showArrow);
            if (showArrow)
            {
                bool hasDir = aimEci.Length > 0.5;
                Vector3 dir = hasDir ? SimToUnity.Vec(app.space.SceneFromEci.Rotate(aimEci)).normalized : Vector3.zero;
                Transform shaft = arrow.GetChild(0);
                if (shaft.gameObject.activeSelf != hasDir) shaft.gameObject.SetActive(hasDir);
                if (hasDir)
                {
                    arrow.localPosition = sat + dir * arrowStart;
                    arrow.localRotation = Quaternion.LookRotation(dir, Mathf.Abs(dir.y) > 0.99f ? Vector3.forward : Vector3.up);
                    arrowText.transform.localPosition = new Vector3(0f, 0f, arrowLength + 0.18f);
                }
                else
                {
                    arrow.localPosition = sat + Vector3.up * 1.1f;
                    arrow.localRotation = Quaternion.identity;
                    arrowText.transform.localPosition = Vector3.zero;
                }
                string label = "AIMING AT " + what;
                if (!double.IsNaN(off)) label += "\n" + off.ToString(off < 10 ? "0.0" : "0", Inv) + "° off";
                if (!string.IsNullOrEmpty(s.AocsMode)) label += "   (" + s.AocsMode + ")";
                if (arrowText.text != label) arrowText.text = label;
            }

            // ---- the mode badge
            string badgeLine = "";
            Color badgeColour = Color.white;
            string mode = valid ? (s.ScMode ?? "") : "";
            string aocs = valid ? (s.AocsMode ?? "") : "";
            bool pulse = false;
            if (mode == "EMERGENCY") { badgeLine = "EMERGENCY MODE"; badgeColour = new Color(1f, 0.3f, 0.25f); pulse = true; }
            else if (mode == "SAFE") { badgeLine = "SAFE MODE"; badgeColour = new Color(1f, 0.78f, 0.3f); }
            else if (mode == "SCIENCE") { badgeLine = "SCIENCE: IMAGING"; badgeColour = new Color(0.5f, 1f, 0.6f); }
            if (aocs == "SAFE_BOOT" || aocs == "DETUMBLE" || aocs == "COARSE_SUN" || aocs == "OFF" || aocs == "DESAT")
                badgeLine += (badgeLine.Length > 0 ? "\n" : "") + "AOCS " + aocs.Replace('_', ' ');
            // power faults the instructor can inject (channel 2): a string switched off or failed, load shedding
            PowerInfo pw = valid ? s.Power : null;
            bool powerFault = false;
            if (pw != null && pw.HasStrings && (!pw.StringAEnabled || !pw.StringBEnabled))
            {
                string which = !pw.StringAEnabled && !pw.StringBEnabled ? "STRINGS A + B" : !pw.StringAEnabled ? "STRING A" : "STRING B";
                badgeLine += (badgeLine.Length > 0 ? "\n" : "") + "SOLAR " + which + " OFF";
                powerFault = true;
            }
            if (pw != null && pw.LoadShedStage > 0)
            {
                badgeLine += (badgeLine.Length > 0 ? "\n" : "") + "LOAD SHEDDING " + pw.LoadShedStage.ToString(Inv) + " / 3";
                powerFault = true;
            }
            if (powerFault && mode != "EMERGENCY") { badgeColour = new Color(1f, 0.5f, 0.25f); pulse = true; }
            if (badgeLine.Length > 0 && badgeColour == Color.white) badgeColour = new Color(1f, 0.78f, 0.3f);

            // the colour change: a glow around the satellite while something needs attention,
            // and the pointing arrow takes the same colour
            bool alarm = (mode == "SAFE" || mode == "EMERGENCY" || powerFault) && !PhotoMode.Clean;
            Color haloColour = mode == "EMERGENCY" ? new Color(1f, 0.15f, 0.1f) : powerFault ? new Color(1f, 0.45f, 0.15f) : new Color(1f, 0.7f, 0.2f);
            if (halo != null)
            {
                if (halo.gameObject.activeSelf != alarm) halo.gameObject.SetActive(alarm);
                if (alarm)
                {
                    halo.localPosition = sat;
                    float beat = mode == "EMERGENCY" ? 0.45f + 0.55f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3.2f))
                                                     : 0.55f + 0.25f * Mathf.Sin(Time.unscaledTime * 1.6f);
                    haloMaterial.SetColor("_Color", haloColour * (0.55f * beat));
                }
            }
            Color wantArrow = alarm ? haloColour : arrowColour;
            if (arrowMaterial != null && wantArrow != arrowShown)
            {
                arrowShown = wantArrow;
                if (arrowMaterial.HasProperty("_Color")) arrowMaterial.SetColor("_Color", wantArrow);
                if (arrowText != null) arrowText.color = Color.Lerp(wantArrow, Color.white, 0.35f);
            }
            bool showBadge = badgeLine.Length > 0 && !PhotoMode.Clean;   // F12: a clean picture
            if (badge.gameObject.activeSelf != showBadge) badge.gameObject.SetActive(showBadge);
            if (showBadge)
            {
                badge.localPosition = sat + Vector3.up * 1.45f;
                if (badgeText.text != badgeLine) badgeText.text = badgeLine;
                float k = pulse ? 0.55f + 0.45f * Mathf.Sin(Time.unscaledTime * 6f) : 1f;
                badgeText.color = new Color(badgeColour.r * k, badgeColour.g * k, badgeColour.b * k, 1f);
            }
        }

        void Build(Transform parent)
        {
            if (arrow != null) Destroy(arrow.gameObject);
            if (badge != null) Destroy(badge.gameObject);
            if (halo != null) Destroy(halo.gameObject);
            builtFor = parent;
            Shader sh = Shader.Find("EOSAT1/UnlitColor");
            if (sh == null) return;
            if (arrowMaterial == null)
            {
                arrowMaterial = new Material(sh) { name = "EOSAT1 Pointing Arrow" };
                if (arrowMaterial.HasProperty("_Color")) arrowMaterial.SetColor("_Color", arrowColour);
            }
            if (arrowMesh == null) arrowMesh = ViewDirector.ArrowMesh(arrowLength, 0.006f, 0.03f, 0.14f, 16);

            arrow = new GameObject("Pointing Arrow").transform;
            arrow.SetParent(parent, false);
            var shaft = new GameObject("Shaft");
            shaft.transform.SetParent(arrow, false);
            shaft.AddComponent<MeshFilter>().sharedMesh = arrowMesh;
            var mr = shaft.AddComponent<MeshRenderer>();
            mr.sharedMaterial = arrowMaterial;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            arrowText = Text("Label", arrow, Color.Lerp(arrowColour, Color.white, 0.35f), 0.011f);
            SetLayer(arrow.gameObject);

            // the attention glow: a soft shell around the satellite (2.5x life size: ~1 m across with panels in)
            Shader glow = Shader.Find("EOSAT1/GlowAdditive");
            if (glow != null)
            {
                if (haloMaterial == null)
                {
                    haloMaterial = new Material(glow) { name = "EOSAT1 Mode Glow" };
                    if (haloMaterial.HasProperty("_Power")) haloMaterial.SetFloat("_Power", 2.5f);
                }
                if (haloMesh == null) haloMesh = ProceduralMeshes.UvSphere(48, 24, "EOSAT1 Mode Glow");
                halo = new GameObject("Mode Glow").transform;
                halo.SetParent(parent, false);
                halo.localScale = Vector3.one * 1.25f;
                halo.gameObject.AddComponent<MeshFilter>().sharedMesh = haloMesh;
                var hr = halo.gameObject.AddComponent<MeshRenderer>();
                hr.sharedMaterial = haloMaterial;
                hr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                hr.receiveShadows = false;
                SetLayer(halo.gameObject);
                halo.gameObject.SetActive(false);
            }

            badge = new GameObject("Mode Badge").transform;
            badge.SetParent(parent, false);
            badgeText = Text("Text", badge, Color.white, 0.016f);
            SetLayer(badge.gameObject);
            arrow.gameObject.SetActive(false);
            badge.gameObject.SetActive(false);
        }

        TextMesh Text(string name, Transform parent, Color colour, float size)
        {
            GameObject like = app.satelliteView.jamLabel;
            TextMesh likeText = like != null ? like.GetComponent<TextMesh>() : null;
            MeshRenderer likeRenderer = like != null ? like.GetComponent<MeshRenderer>() : null;
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var tm = go.AddComponent<TextMesh>();
            if (likeText != null && likeText.font != null) tm.font = likeText.font;
            tm.fontSize = 48;
            tm.characterSize = size;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = colour;
            var r = go.GetComponent<MeshRenderer>();
            if (likeRenderer != null) r.sharedMaterial = likeRenderer.sharedMaterial;
            else if (tm.font != null) r.sharedMaterial = tm.font.material;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            go.AddComponent<FaceCamera>();
            return tm;
        }

        /// <summary>Overlays stay out of the satellite camera's own picture.</summary>
        static void SetLayer(GameObject go)
        {
            foreach (Transform t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;
        }
    }
}
