// EOSAT-1 VR - F6: a cinematic, in the spirit of the film Interstellar. About 35 seconds:
//
//   black, then widescreen bars slide in and an organ chord swells (made here, no sound file)
//   1  "Sunrise": low behind the satellite, looking along the Earth's edge as the Sun comes up over
//      the horizon (in Sandbox, time is moved to just before the end of an eclipse and sped up, so
//      the sunrise really happens), the satellite a silhouette against it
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
        [Range(0f, 1f)] public float musicVolume = 0.35f;
        public string title = "EOSAT-1";
        public string subtitle = "EARTH OBSERVATION  ·  513 KM  ·  SUN-SYNCHRONOUS";

        /// <summary>True while the cinematic plays: the laptop camera is the cinematic's, the panels are hidden.</summary>
        public static bool Active { get; private set; }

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

            try
            {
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
                    app.JumpSeconds(-50);   // back to just before the Sun appears
                    jumped -= 50;
                    yield return null;
                    yield return null;
                    SetSpeed(10f);
                }

                StartMusic();
                if (camera != null) camera.fieldOfView = 42f;
                Transform sat = desk.target;
                float total = shotSeconds * 3f;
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
                    if (t < shotSeconds)
                    {
                        // 1  sunrise: low behind the satellite, along the Earth's edge towards the Sun
                        float k = Ease(t / shotSeconds);
                        float d = Mathf.Lerp(46f, 20f, k);
                        pos = S - h * d - up * Mathf.Lerp(3f, 0.8f, k) + side * Mathf.Lerp(5f, 2f, k);
                        // the Earth's edge is 22 deg below level from 500 km: aim there, where the Sun comes up
                        Vector3 look = (S + h * 260f - up * 95f) - pos;
                        rot = Quaternion.LookRotation(look, up) * Quaternion.Euler(0f, 0f, Mathf.Lerp(rollStart, 0f, k));
                    }
                    else if (t < shotSeconds * 2f)
                    {
                        // 2  orbit: a slow arc round the satellite, the Sun rim-lighting it
                        float k = Ease((t - shotSeconds) / shotSeconds);
                        float ang = Mathf.Lerp(200f, 300f, k) * Mathf.Deg2Rad;
                        float r = Mathf.Lerp(8f, 4.2f, k);
                        Vector3 around = (h * Mathf.Cos(ang) + side * Mathf.Sin(ang)) * r;
                        pos = S + around + up * Mathf.Lerp(0.6f, 1.6f, k);
                        rot = Quaternion.LookRotation(S - pos, up);
                    }
                    else
                    {
                        // 3  pull back: out until the satellite is a speck over the curved Earth
                        float k = Mathf.Clamp01((t - shotSeconds * 2f) / shotSeconds);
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

        // ------------------------------------------------------------------ the organ
        // A slow church-organ swell in A minor (A - F - C - G, then a held A), made from sine waves:
        // each note with its octave and fifth above (organ "stops"), a slow swell in and out, and a
        // soft echo. Generated once, the first time.
        void StartMusic()
        {
            if (!music) return;
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0f;
                audioSource.loop = false;
            }
            if (clip == null) clip = MakeOrgan(shotSeconds * 3f + 3f);
            audioSource.clip = clip;
            audioSource.volume = 0f;
            audioSource.Play();
        }

        static AudioClip MakeOrgan(float seconds)
        {
            const int rate = 44100;
            int n = Mathf.Max(rate, (int)(seconds * rate));
            var data = new float[n];
            // chords (roots and their notes, Hz), each held for a quarter of the length, the last longer
            float[][] chords =
            {
                new[] { 110.00f, 130.81f, 164.81f, 220.00f },   // A minor
                new[] { 87.31f, 110.00f, 130.81f, 174.61f },    // F major
                new[] { 65.41f, 130.81f, 164.81f, 196.00f },    // C major
                new[] { 98.00f, 123.47f, 146.83f, 196.00f },    // G major
                new[] { 55.00f, 110.00f, 164.81f, 220.00f },    // A, open and low
            };
            float[] starts = { 0f, 0.2f, 0.4f, 0.6f, 0.78f };
            for (int c = 0; c < chords.Length; c++)
            {
                int a = (int)(starts[c] * n);
                int b = c + 1 < starts.Length ? (int)(starts[c + 1] * n) + rate : n;   // a second of overlap
                b = Mathf.Min(b, n);
                int len = b - a;
                foreach (float f in chords[c])
                {
                    double w = 2.0 * Math.PI * f / rate;
                    for (int i = 0; i < len; i++)
                    {
                        float x = (float)i / len;
                        float env = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(x / 0.35f)) * Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - x) / 0.3f));
                        double ph = w * i;
                        float s = (float)(Math.Sin(ph) * 0.6 + Math.Sin(ph * 2.0) * 0.25 + Math.Sin(ph * 3.0) * 0.12 + Math.Sin(ph * 4.0) * 0.06);
                        s *= 1f + 0.04f * Mathf.Sin((float)(i * 2.0 * Math.PI * 5.5 / rate));   // a slight tremulant
                        data[a + i] += s * env * 0.11f;
                    }
                }
            }
            // a soft echo, as in a big hall
            int delay = (int)(0.37f * rate);
            for (int i = delay; i < n; i++) data[i] += data[i - delay] * 0.28f;
            // gentle overall fade in and out, and no clipping
            float peak = 0.001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            for (int i = 0; i < n; i++)
            {
                float x = (float)i / n;
                data[i] = data[i] / peak * 0.8f * Mathf.Clamp01(x / 0.08f) * Mathf.Clamp01((1f - x) / 0.06f);
            }
            AudioClip ac = AudioClip.Create("EOSAT1 Cinematic Organ", n, 1, rate, false);
            ac.SetData(data, 0);
            return ac;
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
