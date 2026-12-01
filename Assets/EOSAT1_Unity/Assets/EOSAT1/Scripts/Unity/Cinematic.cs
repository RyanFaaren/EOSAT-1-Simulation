// EOSAT-1 VR - F6: a cinematic, in the spirit of the film Interstellar. About 35 seconds:
//
//   black, then widescreen bars slide in and an organ chord swells (made here, no sound file)
//   1  "Sunrise": low behind the satellite, looking along the Earth's edge as the Sun comes up over
//      the horizon (in Sandbox, time is moved to just before the end of an eclipse and sped up, so
//      the sunrise really happens). The satellite is tumbling fast, panels folded, as just after
//      leaving the rocket; as the Sun comes into sight it detumbles, steadies with its panel side
//      to the Sun, and the solar panels unfold. (The film turns and unfolds the satellite itself;
//      the simulation's own state is untouched.)
//   2  "Orbit": a slow arc round the satellite, close, the Sun rim-lighting it
//   3  "Pull back": out and away until the satellite is a speck over the curved Earth, and the
//      title comes up: EOSAT-1
//   then the bars slide away and everything is put back: the camera, time, speed, overlays.
//
// All panels, lines and rings are hidden while it plays (as F12's photo mode). Laptop screen only:
// with the headset on (or its F9 preview) it says so instead, since flying someone's view about
// would make them sick. F6 again or Esc stops it. Function keys on some laptops need Fn: the
// control bar's MORE section has a Cinematic button too.
// Adds itself to the simulation at runtime.
using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class Cinematic : MonoBehaviour
    {
        public EosatApp app;
        [Tooltip("Seconds for each of the three shots.")]
        public float shotSeconds = 11f;
        public bool music = true;
        [Tooltip("Your own music for the film (drag an audio file you have the rights to use here, e.g. a track you bought). Empty = the built-in organ swell.")]
        public AudioClip musicClip;
        [Tooltip("Where in your track to start, seconds (to begin at the part you like).")]
        public float musicStartSeconds = 0f;
        [Range(0f, 1f)] public float musicVolume = 0.35f;
        public string title = "EOSAT-1";
        public string subtitle = "EARTH OBSERVATION  ·  513 KM  ·  SUN-SYNCHRONOUS";

        /// <summary>True while the cinematic plays: the laptop camera is the cinematic's, the panels are hidden.</summary>
        public static bool Active { get; private set; }
        /// <summary>While the film plays: the satellite's turn in the scene (SpaceScene applies it).</summary>
        public static bool HasAttitude { get; private set; }
        public static Quaternion Attitude { get; private set; } = Quaternion.identity;
        /// <summary>While the film plays: how far out both solar panels are (0..1), or -1 for the simulation's own.</summary>
        public static float WingsOverride { get; private set; } = -1f;
        [Tooltip("Tumbling speed at the start, degrees per second.")]
        public float tumbleSpeed = 140f;

        bool stop;
        float bars, black, titleAlpha;
        AudioSource audioSource;
        AudioClip clip;
        GUIStyle titleStyle, subStyle;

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
            if (a == null || a.GetComponent<Cinematic>() != null) return;
            a.gameObject.AddComponent<Cinematic>().app = a;
        }

        void OnDisable()
        {
            Active = false;
            HasAttitude = false;
            WingsOverride = -1f;
        }

        void OnDestroy()
        {
            if (clip != null) Destroy(clip);
        }

        void Update()
        {
            if (app == null) return;
            if (Active)
            {
                if (InputShim.Down(KeyCode.Escape) || InputShim.Down(KeyCode.F6)) stop = true;
                return;
            }
            if (!HudStyle.ModalActive && InputShim.Down(KeyCode.F6)) Play();
        }

        /// <summary>F6 and the control bar's Cinematic button.</summary>
        public void Play()
        {
            if (Active) { stop = true; return; }
            if (VrPreview.Headset)
            {
                app.Say("The cinematic plays on the laptop screen: take the headset off (or F9 to leave the preview) and press F6");
                return;
            }
            StartCoroutine(Run());
        }

        // ------------------------------------------------------------------ the film
        IEnumerator Run()
        {
            DesktopControls desk = FindAnyObjectByType<DesktopControls>();
            ViewDirector views = FindAnyObjectByType<ViewDirector>();
            SpaceScene space = app.space;
            if (desk == null || desk.cameraTransform == null || desk.target == null || space == null || space.earth == null)
            {
                app.Say("The cinematic needs the satellite scene");
                yield break;
            }
            Transform cam = desk.cameraTransform;
            Camera camera = cam.GetComponent<Camera>();
            Active = true;
            stop = false;
            black = 1f;
            bars = 0f;
            titleAlpha = 0f;

            // remember what we change
            Vector3 camPosWas = cam.position;
            Quaternion camRotWas = cam.rotation;
            float fovWas = camera != null ? camera.fieldOfView : 60f;
            bool pausedWas = app.paused;
            int speedWas = app.speedIndex;
            bool overviewWas = views != null && views.Overview;
            SatCameraDisplay displayWas = views != null ? views.display : SatCameraDisplay.Off;
            double jumped = 0.0;
            var overlays = new OverlayState();
            overlays.Save(app, views);

            try
            {
                overlays.AllOff(app, views);   // just the satellite: no lines, rings or markers
                if (views != null)
                {
                    if (views.Overview) views.ToggleOverview();
                    views.display = SatCameraDisplay.Off;
                }
                if (app.paused && app.CanControlTime) app.TogglePause();

                // ---- the sunrise: in Sandbox, move time to just before the end of an eclipse
                if (app.ActiveFeed == FeedKind.Sandbox)
                {
                    int guard = 0;
                    while (space.Illumination > 0.05 && guard++ < 120 && !stop)   // into the shadow
                    {
                        app.JumpSeconds(60);
                        jumped += 60;
                        yield return null;
                        yield return null;
                    }
                    guard = 0;
                    while (space.Illumination <= 0.05 && guard++ < 120 && !stop)  // and to its end
                    {
                        app.JumpSeconds(30);
                        jumped += 30;
                        yield return null;
                        yield return null;
                    }
                    app.JumpSeconds(-85);   // back to before the Sun appears (at 10x: about 8 s into the film)
                    jumped -= 85;
                    yield return null;
                    yield return null;
                    SetSpeed(10f);
                }

                StartMusic();
                if (camera != null) camera.fieldOfView = 42f;
                Transform sat = desk.target;
                float s1 = shotSeconds * 1.6f, s2 = shotSeconds * 0.85f, s3 = shotSeconds * 0.9f;
                float total = s1 + s2 + s3;
                // the tumble: a fast spin about a tilted axis that slowly wobbles
                Quaternion tumble = space.satellite != null ? space.satellite.localRotation : Quaternion.identity;
                Vector3 spinAxis = new Vector3(0.45f, 1f, 0.3f).normalized;
                float lastT = 0f;
                float t0 = Time.unscaledTime;
                float rollStart = UnityEngine.Random.Range(-6f, 6f);
                while (!stop)
                {
                    float t = Time.unscaledTime - t0;
                    if (t > total + 2.5f) break;

                    // fades: from black, bars in, title near the end, bars out
                    black = 1f - Mathf.Clamp01(t / 2.5f);
                    bars = Mathf.Clamp01(t / 2f) * (1f - Mathf.Clamp01((t - total) / 2f));
                    titleAlpha = Mathf.Clamp01((t - (total - 6.5f)) / 2f) * (1f - Mathf.Clamp01((t - total) / 1.5f));
                    if (t > total) black = Mathf.Clamp01((t - total - 1f) / 1.5f);

                    // the scene's own directions this frame
                    Vector3 S = sat.position;
                    Vector3 up = (S - space.earth.position).normalized;
                    Vector3 toSun = space.sunDisc != null ? (space.sunDisc.position - S).normalized : sat.forward;
                    Vector3 h = Vector3.ProjectOnPlane(toSun, up);
                    if (h.sqrMagnitude < 1e-4f) h = Vector3.ProjectOnPlane(sat.forward, up);
                    h.Normalize();
                    Vector3 side = Vector3.Cross(up, h).normalized;

                    Vector3 pos;
                    Quaternion rot;
                    // ---- the satellite: tumbling, then steadying as the Sun appears, then the panels unfold
                    {
                        float dt = t - lastT;
                        lastT = t;
                        float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.48f, s1 * 0.7f, t));   // the spin dies away once the Sun is up
                        Vector3 wobble = Quaternion.AngleAxis(t * 23f, Vector3.up) * spinAxis;
                        tumble = Quaternion.AngleAxis(tumbleSpeed * (1f - calm) * dt, wobble) * tumble;
                        Quaternion steady = SteadyAttitude(space, toSun, up, h);
                        float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.5f, s1 * 0.8f, t));
                        Attitude = Quaternion.Slerp(tumble, steady, settle);
                        HasAttitude = true;
                        WingsOverride = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.78f, s1 * 1.0f, t));
                    }

                    if (t < s1)
                    {
                        // 1  sunrise: low behind the satellite, along the Earth's edge towards the Sun
                        float k = Ease(t / s1);
                        float d = Mathf.Lerp(30f, 13f, k);
                        pos = S - h * d - up * Mathf.Lerp(3f, 0.8f, k) + side * Mathf.Lerp(5f, 2f, k);
                        // the Earth's edge is 22 deg below level from 500 km: aim there, where the Sun comes up
                        Vector3 look = (S + h * 260f - up * 95f) - pos;
                        rot = Quaternion.LookRotation(look, up) * Quaternion.Euler(0f, 0f, Mathf.Lerp(rollStart, 0f, k));
                    }
                    else if (t < s1 + s2)
                    {
                        // 2  orbit: a slow arc round the satellite, the Sun rim-lighting it
                        float k = Ease((t - s1) / s2);
                        float ang = Mathf.Lerp(200f, 300f, k) * Mathf.Deg2Rad;
                        float r = Mathf.Lerp(8f, 4.2f, k);
                        Vector3 around = (h * Mathf.Cos(ang) + side * Mathf.Sin(ang)) * r;
                        pos = S + around + up * Mathf.Lerp(0.6f, 1.6f, k);
                        rot = Quaternion.LookRotation(S - pos, up);
                    }
                    else
                    {
                        // 3  pull back: out until the satellite is a speck over the curved Earth
                        float k = Mathf.Clamp01((t - s1 - s2) / s3);
                        float e = k * k * (3f - 2f * k);
                        float d = Mathf.Lerp(4.2f, 1400f, e * e);
                        Vector3 away = (-h * 0.8f + side * 0.35f + up * 0.32f).normalized;
                        pos = S + away * d;
                        // look at the satellite, then more and more along the horizon
                        Vector3 horizon = S + h * Mathf.Lerp(0f, 900f, e) - up * Mathf.Lerp(0f, 260f, e);
                        rot = Quaternion.LookRotation(horizon - pos, up);
                    }
                    cam.SetPositionAndRotation(pos, rot);
                    if (audioSource != null) audioSource.volume = musicVolume * (1f - black * 0.7f);
                    yield return null;
                }
            }
            finally
            {
                if (audioSource != null) audioSource.Stop();
                HasAttitude = false;
                WingsOverride = -1f;
                overlays.Restore(app, views);
                cam.SetPositionAndRotation(camPosWas, camRotWas);
                if (camera != null) camera.fieldOfView = fovWas;
                if (jumped != 0.0 && app.ActiveFeed == FeedKind.Sandbox) app.JumpSeconds(-jumped);
                app.SetSpeedIndex(speedWas);
                if (app.paused != pausedWas && app.CanControlTime) app.TogglePause();
                if (views != null)
                {
                    if (views.Overview != overviewWas) views.ToggleOverview();
                    views.display = displayWas;
                }
                Active = false;
                black = 0f;
                bars = 0f;
                titleAlpha = 0f;
            }
        }

        /// <summary>
        /// Where the satellite settles: its open solar panels' side square to the Sun, the camera face
        /// as near the Earth as that allows (or, when the two are the same axis, flying along the orbit).
        /// In the scene's own axes, as SpaceScene sets the satellite's local rotation.
        /// </summary>
        Quaternion SteadyAttitude(SpaceScene space, Vector3 toSunWorld, Vector3 upWorld, Vector3 alongWorld)
        {
            Transform scene = space.transform;
            Vector3 sun = scene.InverseTransformDirection(toSunWorld).normalized;
            Vector3 down = scene.InverseTransformDirection(-upWorld).normalized;
            Vector3 along = scene.InverseTransformDirection(alongWorld).normalized;
            Vector3 nb = app.satelliteView != null ? app.satelliteView.deployedCellNormalBody : new Vector3(-1f, 0f, 0f);
            Vector3 cells = new Vector3(nb.x, nb.z, nb.y).normalized;   // body -> Unity, as SimToUnity
            Vector3 camera = new Vector3(0f, 1f, 0f);                    // body +Z (the imager) -> Unity +Y
            Vector3 second = camera, secondWorld = down;
            if (Mathf.Abs(Vector3.Dot(cells, camera)) > 0.9f)
            {
                second = new Vector3(1f, 0f, 0f);   // body +X, the flight direction
                secondWorld = along;
            }
            Vector3 secondOrtho = Vector3.ProjectOnPlane(secondWorld, sun);
            if (secondOrtho.sqrMagnitude < 1e-4f) secondOrtho = Vector3.ProjectOnPlane(Vector3.up, sun);
            Quaternion body = Quaternion.LookRotation(cells, Vector3.ProjectOnPlane(second, cells).normalized);
            Quaternion world = Quaternion.LookRotation(sun, secondOrtho.normalized);
            return world * Quaternion.Inverse(body);
        }

        /// <summary>The lines, rings and markers, saved, switched off for the film, and put back.</summary>
        sealed class OverlayState
        {
            bool axes, boresight, panel, path, stations, strip, arrow, faces;

            public void Save(EosatApp app, ViewDirector v)
            {
                axes = app.satelliteView != null && app.satelliteView.AxesVisible;
                boresight = app.satelliteView != null && app.satelliteView.BoresightVisible;
                panel = v != null && v.PanelAxesVisible;
                path = v != null && v.PathVisible;
                GroundStations gs = app.GetComponent<GroundStations>();
                stations = gs != null && gs.stationsOn;
                ImagingStrip st = app.GetComponent<ImagingStrip>();
                strip = st != null && st.stripOn;
                PointingView pv = app.GetComponent<PointingView>();
                arrow = pv != null && pv.arrowOn;
                faces = CubeSatModel.FacePowerView;
            }

            public void AllOff(EosatApp app, ViewDirector v) { Set(app, v, false, false, false, false, false, false, false, false); }

            public void Restore(EosatApp app, ViewDirector v) { Set(app, v, axes, boresight, panel, path, stations, strip, arrow, faces); }

            static void Set(EosatApp app, ViewDirector v, bool axes, bool boresight, bool panel, bool path, bool stations, bool strip, bool arrow, bool faces)
            {
                if (app.satelliteView != null && app.satelliteView.AxesVisible != axes) app.ToggleAxes();
                if (app.satelliteView != null && app.satelliteView.BoresightVisible != boresight) app.ToggleBoresight();
                if (v != null && v.PanelAxesVisible != panel) v.TogglePanelAxes();
                if (v != null && v.PathVisible != path) v.TogglePath();
                GroundStations gs = app.GetComponent<GroundStations>();
                if (gs != null && gs.stationsOn != stations) gs.Toggle();
                ImagingStrip st = app.GetComponent<ImagingStrip>();
                if (st != null && st.stripOn != strip) st.Toggle();
                PointingView pv = app.GetComponent<PointingView>();
                if (pv != null && pv.arrowOn != arrow) pv.Toggle();
                CubeSatModel.FacePowerView = faces;
            }
        }

        static float Ease(float x)
        {
            x = Mathf.Clamp01(x);
            return x * x * (3f - 2f * x);
        }

        void SetSpeed(float want)
        {
            if (!app.CanControlTime) return;
            int best = app.speedIndex;
            for (int i = 0; i < app.speedSteps.Length; i++)
                if (Mathf.Abs(app.speedSteps[i] - want) < Mathf.Abs(app.speedSteps[best] - want)) best = i;
            app.SetSpeedIndex(best);
        }

        // ------------------------------------------------------------------ the score
        // An original piece, written for this film, for the mood of a tense launch-and-separation scene:
        //   the build (black to sunrise): a low drone, a clock ticking each second, a repeated pulsing
        //     note, and an organ cluster gathering note by note, louder and denser, more and more urgent
        //   the cut: everything stops dead as the Sun comes over the edge - the silence of space - with
        //     only a faint high shimmer
        //   the calm (the satellite steadies, the panels open, the orbit): a soft, warm organ chord
        //     swelling, moving to a brighter one, and a long open chord under the title, fading away
        // Sine-wave organ voices (fundamental, octave, twelfth, two octaves) with a slow tremulant and a
        // hall echo. Generated once per run.
        static AudioClip MakeScore(float seconds, float cut, float shot1End, float shot2End)
        {
            const int rate = 44100;
            int n = Mathf.Max(rate, (int)(seconds * rate));
            var data = new float[n];

            // ---- the build
            Tone(data, rate, 55.00f, 0f, cut, 0.10f, 0.30f, 2.5f, 0.03f, true);     // low A drone
            Tone(data, rate, 110.00f, cut * 0.2f, cut, 0.03f, 0.22f, 1.5f, 0.03f, true);
            for (float tk = 1f; tk < cut - 0.2f; tk += 1f)                        // the clock
                Click(data, rate, tk, 0.10f + 0.18f * tk / cut);
            float[] cluster = { 220.00f, 261.63f, 329.63f, 392.00f, 493.88f, 587.33f };   // A C E G B D, entering one by one
            for (int i = 0; i < cluster.Length; i++)
            {
                float start = cut * (0.12f + 0.13f * i);
                Tone(data, rate, cluster[i], start, cut, 0.02f, 0.16f, 1.2f, 0.03f, true);
            }
            for (float tp = cut * 0.3f; tp < cut - 0.05f; tp += 0.25f)          // a pulsing repeated note, building
            {
                float k = (tp - cut * 0.3f) / (cut * 0.7f);
                Tone(data, rate, 880f, tp, Mathf.Min(tp + 0.16f, cut), 0.03f + 0.12f * k, 0.03f + 0.12f * k, 0.01f, 0.06f, true);
                if (tp > cut * 0.6f) Tone(data, rate, 659.26f, tp + 0.125f, Mathf.Min(tp + 0.27f, cut), 0.05f * k, 0.05f * k, 0.01f, 0.06f, true);
            }

            // ---- the cut: the silence of space, and a faint high shimmer
            Tone(data, rate, 1318.5f, cut + 0.4f, cut + 5.5f, 0.0f, 0.025f, 1.5f, 2f, false);

            // ---- the calm
            float c1 = cut + 1.6f;
            foreach (float f in new[] { 87.31f, 130.81f, 220.00f, 261.63f, 392.00f })       // F, warm and open
                Tone(data, rate, f, c1, shot1End + 1.2f, 0.0f, 0.11f, 3f, 1.5f, true);
            foreach (float f in new[] { 65.41f, 196.00f, 329.63f, 392.00f, 587.33f })      // C, brighter
                Tone(data, rate, f, shot1End, shot2End + 1.2f, 0.0f, 0.12f, 2.5f, 1.5f, true);
            foreach (float f in new[] { 55.00f, 164.81f, 261.63f, 329.63f, 493.88f, 659.26f })   // A, long and open, under the title
                Tone(data, rate, f, shot2End, seconds, 0.0f, 0.13f, 3f, 3.5f, true);

            // a hall echo
            int delay = (int)(0.41f * rate);
            for (int i = delay; i < n; i++) data[i] += data[i - delay] * 0.3f;
            // normalise, and a short fade at the very end
            float peak = 0.001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            for (int i = 0; i < n; i++)
            {
                float x = (float)i / n;
                data[i] = data[i] / peak * 0.85f * Mathf.Clamp01((1f - x) / 0.04f);
            }
            AudioClip ac = AudioClip.Create("EOSAT1 Cinematic Score", n, 1, rate, false);
            ac.SetData(data, 0);
            return ac;
        }

        /// <summary>One held note from start to end (s): its loudness grows from amp0 to amp1 across it, with attack and release (s).</summary>
        static void Tone(float[] data, int rate, float f, float start, float end, float amp0, float amp1, float attack, float release, bool organ)
        {
            int a = Mathf.Clamp((int)(start * rate), 0, data.Length), b = Mathf.Clamp((int)(end * rate), 0, data.Length);
            int len = b - a;
            if (len <= 0) return;
            double w = 2.0 * Math.PI * f / rate;
            int att = Mathf.Max(1, (int)(attack * rate)), rel = Mathf.Max(1, (int)(release * rate));
            for (int i = 0; i < len; i++)
            {
                float x = (float)i / len;
                float amp = Mathf.Lerp(amp0, amp1, x * x);
                float env = Mathf.Clamp01((float)i / att) * Mathf.Clamp01((float)(len - i) / rel);
                double ph = w * i;
                float v = organ
                    ? (float)(Math.Sin(ph) * 0.62 + Math.Sin(ph * 2.0) * 0.24 + Math.Sin(ph * 3.0) * 0.1 + Math.Sin(ph * 4.0) * 0.05)
                    : (float)Math.Sin(ph);
                v *= 1f + 0.05f * Mathf.Sin((float)(i * 2.0 * Math.PI * 5.2 / rate));   // tremulant
                data[a + i] += v * amp * env;
            }
        }

        /// <summary>A short, dry clock tick at time t (s).</summary>
        static void Click(float[] data, int rate, float t, float amp)
        {
            int a = (int)(t * rate), len = (int)(0.03f * rate);
            var rnd = new System.Random(a);
            for (int i = 0; i < len && a + i < data.Length; i++)
            {
                float env = Mathf.Exp(-i / (0.004f * rate));
                float noise = (float)(rnd.NextDouble() * 2.0 - 1.0);
                data[a + i] += (noise * 0.6f + Mathf.Sin(i * 2f * Mathf.PI * 2200f / rate) * 0.4f) * env * amp;
            }
        }

        // ------------------------------------------------------------------ bars and title
        void OnGUI()
        {
            if (!Active) return;
            GUI.depth = -100;   // over everything
            if (Event.current.type != EventType.Repaint) return;
            float w = Screen.width, h = Screen.height;
            // 2.39 : 1 widescreen bars
            float barH = Mathf.Max(0f, (h - w / 2.39f) * 0.5f) * bars;
            Fill(new Rect(0f, 0f, w, barH), Color.black);
            Fill(new Rect(0f, h - barH, w, barH), Color.black);
            if (black > 0.001f) Fill(new Rect(0f, 0f, w, h), new Color(0f, 0f, 0f, black));

            if (titleAlpha > 0.001f)
            {
                if (titleStyle == null)
                {
                    titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                    subStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                }
                titleStyle.fontSize = Mathf.RoundToInt(h * 0.075f);
                subStyle.fontSize = Mathf.RoundToInt(h * 0.018f);
                string spaced = string.Join("  ", title.ToCharArray());
                Color old = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, titleAlpha);
                GUI.Label(new Rect(0f, h * 0.36f, w, h * 0.12f), spaced, titleStyle);
                GUI.color = new Color(0.8f, 0.88f, 1f, titleAlpha * 0.85f);
                GUI.Label(new Rect(0f, h * 0.48f, w, h * 0.05f), subtitle, subStyle);
                GUI.color = old;
            }
        }

        static void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = old;
        }
    }
}
