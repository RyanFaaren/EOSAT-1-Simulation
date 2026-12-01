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
// All panels, lines and rings are hidden while it plays (as F12's photo mode). With the headset on
// it plays in the headset as a run of places to stand with fades between them (CinematicVr), since
// flying someone's view about would make them sick. F6 again or Esc stops it (in the headset:
// click either thumbstick in). Function keys on some laptops need Fn: the
// control bar's MORE section has a Cinematic button too.
//
// It is also the loading screen: each time the simulation scene opens (from the main menu's Start,
// or pressing Play on it in the editor) the film plays by itself on the laptop screen, "LOADING"
// showing while it gets ready. Space, Enter, Esc or a click skips it. Untick "Play As Intro" on
// this component (it's on the EosatApp object) to turn that off. Not with a headset on.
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
        public float tumbleSpeed = 260f;
        [Tooltip("How hard the camera shakes and swings while the satellite tumbles (0 = steady).")]
        [Range(0f, 2f)] public float rush = 1f;

        bool stop;
        CinematicLaunch launch;
        string hudCountdown, hudCaption, hudTelemetry;
        float hudCaptionAlpha, flash;
        GUIStyle hudBig, hudCap, hudTele;
        [Tooltip("Loudness of the rocket's roar during the launch.")]
        [Range(0f, 1f)] public float launchVolume = 0.6f;
        [Tooltip("A launch commentator's voice (Windows' built-in voice; beeps elsewhere).")]
        public bool voice = true;
        [Range(0f, 1f)] public float voiceVolume = 0.9f;
        [Tooltip("Below 1: a deeper, slower voice (0.85 is a low, unhurried drawl). Above 1: higher.")]
        [Range(0.6f, 1.3f)] public float voicePitch = 0.86f;
        [Tooltip("The heartbeat and drone while the satellite tumbles.")]
        [Range(0f, 1f)] public float tensionVolume = 0.7f;
        [Tooltip("How long the tumble lasts before the Sun comes up and it steadies (times the shot length).")]
        public float tumbleShots = 2.3f;
        [Tooltip("Play the film by itself when the simulation opens, as a loading screen (skip: Space, Enter, Esc or click).")]
        public bool playAsIntro = true;
        /// <summary>True while the film plays as the opening (loading) screen.</summary>
        public static bool Intro { get; private set; }
        bool preparing;
        GUIStyle loadStyle;
        CinematicVoice voiceMan;
        CinematicVr vrFilm;
        [Tooltip("Real launch footage to open the film (empty = Resources/EosatLaunchFootage, see CinematicFootage.cs).")]
        public UnityEngine.Video.VideoClip launchFootage;
        public bool useFootage = true;
        [Tooltip("How many seconds from the start of the footage to show.")]
        public float footageSeconds = 9f;
        [Range(0f, 1f)] public float footageVolume = 0.8f;
        CinematicFootage footage;
        float footageAlpha;   // the headset version (places to stand, fades between them)
        CinematicTension tension;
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

        IEnumerator Start()
        {
            if (!playAsIntro) yield break;
            // let the scene settle (the satellite, the Earth and the first data) before the film
            float until = Time.unscaledTime + 0.8f;
            while (Time.unscaledTime < until) yield return null;
            int guard = 0;
            while ((app == null || app.space == null || app.space.earth == null) && guard++ < 300) yield return null;
            if (app == null || Active || !playAsIntro) yield break;
            Intro = true;
            Play();
            if (!Active) Intro = false;
        }

        void Update()
        {
            if (app == null) return;
            if (Active)
            {
                if (InputShim.Down(KeyCode.Escape) || InputShim.Down(KeyCode.F6)) stop = true;
                if (vrFilm != null && CinematicVr.SkipPressed()) stop = true;
                if (Intro && (InputShim.Down(KeyCode.Space) || InputShim.Down(KeyCode.Return) || InputShim.MouseDown(0))) stop = true;
                return;
            }
            if (!HudStyle.ModalActive && InputShim.Down(KeyCode.F6)) Play();
        }

        /// <summary>F6 and the control bar's Cinematic button.</summary>
        public void Play()
        {
            if (Active) { stop = true; return; }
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
            vrFilm = null;
            if (VrPreview.Headset)
            {
                vrFilm = CinematicVr.Begin();
                if (vrFilm == null)
                {
                    app.Say("The cinematic needs the VR rig in the headset");
                    yield break;
                }
                camera = null;   // the laptop camera isn't the one you see through: leave it be
            }
            Active = true;
            preparing = true;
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

                // ---- the commentator: Windows records the lines the first time (a few seconds, black screen)
                voiceMan = new CinematicVoice { Pitch = voicePitch };
                tension = new CinematicTension();
                if (voice)
                {
                    voiceMan.Prepare();
                    float waitUntil = Time.unscaledTime + 12f;
                    while (voiceMan.Busy && Time.unscaledTime < waitUntil && !stop) { VrOverlay(); yield return null; }
                }
                // ---- real launch footage first (if the clip is there): its opening seconds, then the film
                UnityEngine.Video.VideoClip clipF = launchFootage != null ? launchFootage : CinematicFootage.FindClip();
                if (useFootage && clipF != null && !stop)
                {
                    footage = new CinematicFootage();
                    footage.Start(gameObject, clipF);
                    float readyBy = Time.unscaledTime + 8f;
                    while (!footage.Ready && !footage.Failed && Time.unscaledTime < readyBy && !stop) { VrOverlay(); yield return null; }
                    if (footage.Ready && !stop)
                    {
                        footage.Play();
                        preparing = false;
                        float len = Mathf.Min(footageSeconds, (float)clipF.length);
                        float f0 = Time.unscaledTime;
                        while (!stop && !footage.Failed && Time.unscaledTime - f0 < len)
                        {
                            float fk = Time.unscaledTime - f0;
                            footageAlpha = Mathf.Clamp01(fk / 0.6f) * Mathf.Clamp01((len - fk) / 1.2f);
                            footage.Volume(footageAlpha * footageVolume);
                            bars = Mathf.Clamp01(fk / 1.5f);
                            if (vrFilm != null) vrFilm.Screen(footage.Texture, footageAlpha);
                            VrOverlay();
                            yield return null;
                        }
                    }
                    footageAlpha = 0f;
                    if (vrFilm != null) vrFilm.Screen(null, 0f);
                    footage.Destroy();
                    footage = null;
                    preparing = true;
                }

                float s1 = shotSeconds * Mathf.Max(1f, tumbleShots), s2 = shotSeconds * 0.85f, s3 = shotSeconds * 0.9f;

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
                    // back far enough that the launch plays in the dark and the Sun comes up as the
                    // tumble starts to calm (at 10x: 10 sim seconds per film second)
                    float back = (CinematicLaunch.Seconds + s1 * 0.6f) * 10f;
                    app.JumpSeconds(-back);
                    jumped -= back;
                    yield return null;
                    yield return null;
                    SetSpeed(10f);
                }

                bool musicStarted = false;   // the music waits for the separation
                launch = new CinematicLaunch();
                launch.Build(null);
                Transform stage = launch.Root;
                Light fill = BuildFill(space);
                if (camera != null) camera.fieldOfView = 42f;
                Transform sat = desk.target;
                float total = s1 + s2 + s3;
                // the tumble: a fast spin about a tilted axis that slowly wobbles
                Quaternion tumble = space.satellite != null ? space.satellite.localRotation : Quaternion.identity;
                Vector3 spinAxis = new Vector3(0.45f, 1f, 0.3f).normalized;
                float lastT = 0f;
                float wild = 1f, swing = 0f;
                float t0 = Time.unscaledTime;
                preparing = false;
                float rollStart = UnityEngine.Random.Range(-6f, 6f);
                // the separation from the rocket's upper stage: the stack drifts, a pause, then it lets go
                float tSep = 0.05f;   // the launch (CinematicLaunch) ends with the release
                bool separated = false;
                Vector3 stageVel = Vector3.zero, stageSpinAxis = new Vector3(0.3f, 0.2f, 1f).normalized;
                // on the rocket the satellite rides nose-first: its +Z (Unity +Y) along the way to the sunrise
                Quaternion held = tumble;
                {
                    Vector3 S0 = sat.position, up0 = (S0 - space.earth.position).normalized;
                    Vector3 sun0 = space.sunDisc != null ? (space.sunDisc.position - S0).normalized : sat.forward;
                    Vector3 h0 = Vector3.ProjectOnPlane(sun0, up0);
                    if (h0.sqrMagnitude > 1e-4f)
                        held = Quaternion.FromToRotation(Vector3.up, space.transform.InverseTransformDirection(h0.normalized));
                    tumble = held;
                }
                float L = CinematicLaunch.Seconds;
                float kick = 0f;
                float P = CinematicLaunch.Pre;
                if (voice)
                {
                    for (int n = 10; n >= 1; n--) voiceMan.Cue(10f - n, "t" + n);
                    voiceMan.Cue(P + 5.15f, "liftoff");
                    voiceMan.Cue(P + 8.5f, "maxq");
                    voiceMan.Cue(P + 12.7f, "burnout");
                    voiceMan.Cue(P + 14.7f, "staging");
                    voiceMan.Cue(P + 16.3f, "ignition2");
                    voiceMan.Cue(P + 19.1f, "fairing");
                    voiceMan.Cue(P + 24.1f, "cutoff");
                    voiceMan.Cue(P + 25.6f, "rideshare");
                    voiceMan.Cue(L - 3f, "deploy3");
                    voiceMan.Cue(L - 2f, "deploy2");
                    voiceMan.Cue(L - 1f, "deploy1");
                    voiceMan.Cue(L + 0.4f, "sep");
                    voiceMan.Cue(L + 3.2f, "rates");
                    voiceMan.Cue(L + s1 * 0.6f, "detumble");
                    voiceMan.Cue(L + s1 * 0.86f, "arrays");
                }
                // the rocket rises straight away from the Earth, then pitches over towards the sunrise
                float swingSpeed = 0f;
                while (!stop)
                {
                    float tl = Time.unscaledTime - t0;
                    float t = tl - L;   // the film after the release
                    if (t > total + 2.5f) break;

                    // ---- the launch: countdown, liftoff, staging, fairing, deploy (CinematicLaunch)
                    if (tl < L)
                    {
                        float ldt = Time.unscaledDeltaTime;
                        bars = Mathf.Clamp01(tl / 2f);
                        black = 1f - Mathf.Clamp01((tl - 0.8f) / 2.2f);
                        float ignite = P + 4.9f;
                        flash = Mathf.Clamp01(1f - (tl - ignite) / 0.6f) * (tl >= ignite ? 1f : 0f);
                        Vector3 Sl = sat.position;
                        Vector3 upl = (Sl - space.earth.position).normalized;
                        Quaternion parentRot = space.satellite != null && space.satellite.parent != null ? space.satellite.parent.rotation : Quaternion.identity;
                        // the gravity turn: straight up at liftoff, over to "held" (along the way to the sunrise)
                        Vector3 upLocal = Quaternion.Inverse(parentRot) * upl;
                        Quaternion vertical = Quaternion.FromToRotation(held * Vector3.up, upLocal) * held;
                        float pitch = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(P + 6.5f, P + 17f, tl));
                        Quaternion att = Quaternion.Slerp(vertical, held, pitch);
                        Quaternion satWorldL = parentRot * att;
                        Vector3 nose = satWorldL * Vector3.up;
                        Vector3 hd = Vector3.ProjectOnPlane(parentRot * held * Vector3.up, upl);
                        if (hd.sqrMagnitude < 1e-4f) hd = Vector3.ProjectOnPlane(Vector3.forward, upl);
                        Vector3 sidel = Vector3.Cross(upl, hd.normalized).normalized;
                        Attitude = att;
                        HasAttitude = true;
                        WingsOverride = 0f;
                        if (stage != null && space.satellite != null)
                            stage.SetPositionAndRotation(space.satellite.position + satWorldL * new Vector3(0f, -StageOffset, 0f), satWorldL);
                        Vector3 lpos;
                        Quaternion lrot;
                        float shake;
                        launch.Frame(tl, ldt, Sl, nose, upl, sidel, out lpos, out lrot, out shake);
                        if (vrFilm != null) vrFilm.Shot(launch.Shot, launch.VrEye, launch.VrLook, launch.VrDrift, tl);
                        float a1 = Mathf.PerlinNoise(tl * 13f, 1.1f) - 0.5f, a2 = Mathf.PerlinNoise(4.2f, tl * 13f) - 0.5f, a3 = Mathf.PerlinNoise(tl * 11f, 8.3f) - 0.5f;
                        lpos += (upl * a1 + sidel * a2 + nose * a3) * (1.4f * shake);
                        lrot *= Quaternion.Euler(a1 * 3f * shake, a2 * 3f * shake, a3 * 4f * shake);
                        if (camera != null) camera.fieldOfView = launch.Fov;
                        if (vrFilm == null) cam.SetPositionAndRotation(lpos, lrot);
                        launch.Sound(gameObject, tl, launchVolume);
                        voiceMan.Tick(gameObject, tl, voiceVolume);
                        hudCountdown = launch.Countdown(tl);
                        hudCaption = launch.Caption(tl, out hudCaptionAlpha);
                        hudTelemetry = launch.Telemetry(tl);
                        lastT = 0f;
                        VrOverlay();
                        yield return null;
                        continue;
                    }
                    hudCountdown = null;
                    hudCaption = null;
                    hudTelemetry = null;
                    flash = 0f;
                    if (launch != null) launch.Sound(gameObject, tl, 0f);
                    voiceMan.Tick(gameObject, tl, voiceVolume);

                    // fades: bars stay, title near the end, bars out
                    black = 0f;
                    bars = 1f - Mathf.Clamp01((t - total) / 2f);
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
                        float calm = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.6f, s1 * 0.8f, t));   // the spin dies away once the Sun is up
                        float sep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(tSep, tSep + 0.5f, t));       // spin-up as it leaves the rocket
                        if (!separated)
                        {
                            // still on the rocket: the whole stack drifts round slowly
                            held = Quaternion.AngleAxis(4f * dt, new Vector3(0.2f, 1f, 0.1f).normalized) * held;
                            tumble = held;
                            if (t >= tSep)
                            {
                                separated = true;
                                kick = 1f;
                                if (stage != null && space.satellite != null)
                                    stageVel = -(space.satellite.rotation * Vector3.up) * 0.9f;   // the stage falls back
                                tension.Bang(gameObject, Mathf.Clamp01(launchVolume * 1.4f));
                            }
                        }
                        Vector3 wobble = Quaternion.AngleAxis(t * 23f, Vector3.up) * spinAxis;
                        tumble = Quaternion.AngleAxis(tumbleSpeed * sep * (1f - calm) * dt, wobble) * tumble;
                        // a second, slower spin about another axis: chaotic, not a neat rotation
                        tumble = Quaternion.AngleAxis(tumbleSpeed * 0.37f * sep * (1f - calm) * dt, new Vector3(1f, -0.2f, 0.6f).normalized) * tumble;
                        wild = sep * (1f - calm);
                        kick = Mathf.MoveTowards(kick, 0f, dt * 2.5f);
                        tension.Set(gameObject, wild, tensionVolume);
                        // the music waits for the sunrise: the tumble is just the heartbeat
                        if (!musicStarted && calm > 0.01f) { StartMusic(); musicStarted = true; }
                        if (launch != null) launch.AfterRelease(t, dt);
                        Quaternion steady = SteadyAttitude(space, toSun, up, h);
                        float settle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.64f, s1 * 0.86f, t));
                        Attitude = Quaternion.Slerp(tumble, steady, settle);
                        HasAttitude = true;
                        WingsOverride = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.84f, s1 * 1.0f, t));

                        // the rocket stage: on the satellite's back until the separation, then falling away, turning
                        if (stage != null && space.satellite != null)
                        {
                            if (!separated)
                            {
                                Transform satT = space.satellite;
                                Quaternion satWorld = (satT.parent != null ? satT.parent.rotation : Quaternion.identity) * tumble;
                                stage.SetPositionAndRotation(satT.position + satWorld * new Vector3(0f, -StageOffset, 0f), satWorld);
                            }
                            else
                            {
                                stage.position += stageVel * dt;
                                stage.rotation = Quaternion.AngleAxis(9f * dt, stageSpinAxis) * stage.rotation;
                            }
                        }
                    }

                    if (t < s1)
                    {
                        // 1  sunrise: low behind the satellite, along the Earth's edge towards the Sun
                        // while it tumbles: close in, wide lens, the camera swinging round it and shaking,
                        // so the Earth and the stars rush past; it all calms as the Sun comes up
                        float r = wild * rush + kick * 0.8f;
                        if (!separated)
                        {
                            // the stack on the rocket, a slow creeping push-in, a faint rumble
                            float pk = Ease(t / Mathf.Max(0.1f, tSep));
                            float n0 = Mathf.PerlinNoise(t * 9f, 2.2f) - 0.5f;
                            Vector3 mid = S - (space.satellite != null ? space.satellite.rotation * Vector3.up : up) * 1.8f;   // the middle of the stack: satellite on top, the stage below
                            pos = mid - h * Mathf.Lerp(16f, 11f, pk) + side * Mathf.Lerp(7f, 5f, pk) - up * 1.5f + up * (n0 * 0.06f);
                            rot = Quaternion.LookRotation(mid - pos, up) * Quaternion.Euler(0f, 0f, rollStart * 0.5f + n0 * 0.6f);
                            if (camera != null) camera.fieldOfView = 38f;
                            if (vrFilm == null) cam.SetPositionAndRotation(pos, rot);
                            if (audioSource != null) audioSource.volume = musicVolume * (1f - black * 0.7f);
                            VrOverlay();
                            yield return null;
                            continue;
                        }
                        // the tumble: the camera circles round and round the spinning satellite, close and
                        // shaking, the Earth and the stars wheeling past; as the Sun comes up the circling
                        // slows and the camera comes round behind it, looking along the Earth's edge into
                        // the sunrise
                        float udt = Time.unscaledDeltaTime;
                        float sunUp = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(s1 * 0.58f, s1 * 0.88f, t));
                        float gap = Mathf.Repeat(180f - swing, 360f);   // how far round to "behind it"
                        float circling = Mathf.Lerp(16f, 58f, Mathf.Clamp01(r));
                        swingSpeed = Mathf.Lerp(circling, Mathf.Min(gap * 0.8f, 70f), sunUp);
                        float step = swingSpeed * udt;
                        if (sunUp > 0.5f) step = Mathf.Min(step, gap);
                        swing = Mathf.Repeat(swing + step, 360f);
                        float ang = swing * Mathf.Deg2Rad;
                        float d = Mathf.Lerp(Mathf.Lerp(10f, 7.5f, Mathf.Clamp01(r)), 13f, sunUp);
                        float bob = Mathf.Sin(t * 0.8f) * 0.3f * d * (1f - sunUp);
                        pos = S + (h * Mathf.Cos(ang) + side * Mathf.Sin(ang)) * d + up * Mathf.Lerp(bob, -0.8f, sunUp) + side * (2f * sunUp);
                        float n1 = Mathf.PerlinNoise(t * 6f, 0.3f) - 0.5f, n2 = Mathf.PerlinNoise(0.7f, t * 6f) - 0.5f, n3 = Mathf.PerlinNoise(t * 6f, 5.1f) - 0.5f;
                        pos += (up * n1 + side * n2 + h * n3) * (1.5f * r);
                        // the Earth's edge is 22 deg below level from 500 km: aim there, where the Sun comes up
                        Vector3 aimAt = Vector3.Lerp(S, S + h * 260f - up * 95f, sunUp);
                        float dutch = Mathf.Sin(t * 0.7f) * 14f * r;
                        rot = Quaternion.LookRotation(aimAt - pos, up)
                              * Quaternion.Euler(n2 * 10f * r, n1 * 10f * r, Mathf.Lerp(rollStart, 0f, sunUp) + dutch + n3 * 16f * r);
                        if (camera != null) camera.fieldOfView = Mathf.Lerp(42f, 66f, Mathf.Clamp01(r));
                    }
                    else if (t < s1 + s2)
                    {
                        // 2  orbit: a slow arc round the satellite, the Sun rim-lighting it
                        if (camera != null) camera.fieldOfView = 42f;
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
                    if (vrFilm != null)
                    {
                        // the headset: three places to stand. Right in front of the tumbling satellite,
                        // the sunrise beyond it; then off to its side as it steadies; then drifting
                        // gently away from it.
                        Vector3 awayV = (-h * 0.8f + side * 0.35f + up * 0.32f).normalized;
                        if (t < s1) vrFilm.Shot(100, S - h * 4.5f + side * 1.2f - up * 0.3f, S, Vector3.zero, tl);
                        else if (t < s1 + s2)
                        {
                            float a = 250f * Mathf.Deg2Rad;
                            vrFilm.Shot(101, S + (h * Mathf.Cos(a) + side * Mathf.Sin(a)) * 4f + up * 1f, S, Vector3.zero, tl);
                        }
                        else vrFilm.Shot(102, S + awayV * 5f, S, awayV * 3f, tl);
                    }
                    else cam.SetPositionAndRotation(pos, rot);
                    if (audioSource != null) audioSource.volume = musicVolume * (1f - black * 0.7f);
                    VrOverlay();
                    yield return null;
                }
            }
            finally
            {
                if (audioSource != null) audioSource.Stop();
                if (voiceMan != null) { voiceMan.Destroy(); voiceMan = null; }
                if (vrFilm != null) { vrFilm.End(); vrFilm = null; }
                if (footage != null) { footage.Destroy(); footage = null; }
                footageAlpha = 0f;
                if (tension != null) { tension.Destroy(); tension = null; }
                HasAttitude = false;
                WingsOverride = -1f;
                overlays.Restore(app, views);
                foreach (GameObject g in temporary) if (g != null) Destroy(g);
                temporary.Clear();
                if (launch != null) { launch.Destroy(); launch = null; }
                hudCountdown = hudCaption = hudTelemetry = null;
                flash = 0f;
                if (camera != null || !VrPreview.Headset) cam.SetPositionAndRotation(camPosWas, camRotWas);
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
                Intro = false;
                preparing = false;
                black = 0f;
                bars = 0f;
                titleAlpha = 0f;
            }
        }

        /// <summary>The headset's fade, flash and floating words, from this frame's film state.</summary>
        void VrOverlay()
        {
            if (vrFilm != null)
                vrFilm.Overlay(black, flash, preparing, title, hudCountdown, hudCaption, hudCaptionAlpha, hudTelemetry, title, subtitle, titleAlpha);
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

        // ------------------------------------------------------------------ the rocket stage and a fill light
        const float StageOffset = 0.45f;   // from the satellite's centre to the stage's top origin (the ring touches its rear face), metres, along its -Z (Unity -Y)
        readonly System.Collections.Generic.List<GameObject> temporary = new System.Collections.Generic.List<GameObject>();

        /// <summary>The rocket's upper stage the satellite rides on: a dark cylinder with an adapter ring on top.</summary>
        Transform BuildStage(SpaceScene space)
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Lit");
            if (sh == null) sh = Shader.Find("EOSAT1/UnlitColor");
            if (sh == null) return null;
            var mat = new Material(sh) { name = "EOSAT1 Upper Stage (film)" };
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", new Color(0.22f, 0.22f, 0.24f));
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", new Color(0.22f, 0.22f, 0.24f));
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.55f);
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.45f);
            var root = new GameObject("Upper Stage (film)");
            root.layer = ViewDirector.HiddenFromSatCameraLayer;
            temporary.Add(root);
            Part(root.transform, mat, new Vector3(0f, -2.0f, 0f), new Vector3(2.3f, 2.0f, 2.3f));    // the stage (a cylinder 4 m long)
            Part(root.transform, mat, new Vector3(0f, 0.15f, 0f), new Vector3(1.4f, 0.15f, 1.4f));   // the conical adapter, roughly
            Part(root.transform, mat, new Vector3(0f, 0.38f, 0f), new Vector3(0.9f, 0.08f, 0.9f));   // the separation ring
            return root.transform;
        }

        static void Part(Transform parent, Material mat, Vector3 at, Vector3 scale)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Destroy(c);
            g.layer = parent.gameObject.layer;
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localScale = scale;
            g.GetComponent<MeshRenderer>().sharedMaterial = mat;
        }

        /// <summary>A soft blue fill light for the film, so the satellite can be seen before the Sun is up.</summary>
        Light BuildFill(SpaceScene space)
        {
            var go = new GameObject("Film Fill Light");
            temporary.Add(go);
            Light l = go.AddComponent<Light>();
            l.type = LightType.Directional;
            l.color = new Color(0.55f, 0.66f, 1f);
            l.intensity = 0.35f;
            l.shadows = LightShadows.None;
            go.transform.rotation = Quaternion.LookRotation(new Vector3(0.3f, -0.5f, 0.8f));
            return l;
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
            if (musicClip != null)
            {
                audioSource.clip = musicClip;
                audioSource.time = Mathf.Clamp(musicStartSeconds, 0f, Mathf.Max(0f, musicClip.length - 1f));
            }
            else
            {
                if (clip == null) clip = MakeOrgan(shotSeconds * 3.2f + 3f);
                audioSource.clip = clip;
            }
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
            if (flash > 0.001f) Fill(new Rect(0f, 0f, w, h), new Color(1f, 0.95f, 0.85f, flash * 0.85f));

            // the real launch footage at the start, between the bars
            if (footageAlpha > 0.001f && footage != null && footage.Texture != null)
            {
                Color was = GUI.color;
                GUI.color = new Color(1f, 1f, 1f, footageAlpha);
                GUI.DrawTexture(new Rect(0f, barH, w, h - 2f * barH), footage.Texture, ScaleMode.ScaleAndCrop);
                if (loadStyle == null) loadStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                loadStyle.fontSize = Mathf.RoundToInt(h * 0.014f);
                GUI.color = new Color(1f, 1f, 1f, 0.5f * footageAlpha);
                GUI.Label(new Rect(w * 0.02f, h - h * 0.045f, w * 0.25f, h * 0.035f), "Footage: NASA", loadStyle);
                GUI.color = was;
            }

            // the loading screen: "LOADING" while the film gets ready, and how to skip it
            if (Intro)
            {
                if (loadStyle == null) loadStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                Color was = GUI.color;
                if (preparing)
                {
                    loadStyle.fontSize = Mathf.RoundToInt(h * 0.022f);
                    float pulse = 0.45f + 0.35f * Mathf.Sin(Time.unscaledTime * 3f);
                    GUI.color = new Color(0.85f, 0.92f, 1f, pulse);
                    GUI.Label(new Rect(0f, h * 0.47f, w, h * 0.06f), string.Join("  ", (title + "   LOADING").ToCharArray()), loadStyle);
                }
                loadStyle.fontSize = Mathf.RoundToInt(h * 0.014f);
                GUI.color = new Color(1f, 1f, 1f, 0.35f);
                GUI.Label(new Rect(w * 0.7f, h - h * 0.045f, w * 0.28f, h * 0.035f), "Space / click to skip", loadStyle);
                GUI.color = was;
            }

            // the launch webcast: countdown, event captions, mission time / speed / altitude
            if (hudCountdown != null || hudCaption != null || hudTelemetry != null)
            {
                if (hudBig == null)
                {
                    hudBig = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                    hudCap = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
                    hudTele = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter };
                }
                hudBig.fontSize = Mathf.RoundToInt(h * 0.09f);
                hudCap.fontSize = Mathf.RoundToInt(h * 0.03f);
                hudTele.fontSize = Mathf.RoundToInt(h * 0.018f);
                Color old = GUI.color;
                if (hudCountdown != null)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.92f);
                    GUI.Label(new Rect(0f, h * 0.42f, w, h * 0.16f), hudCountdown, hudBig);
                }
                if (hudCaption != null && hudCaptionAlpha > 0.01f)
                {
                    GUI.color = new Color(1f, 1f, 1f, hudCaptionAlpha);
                    GUI.Label(new Rect(0f, h * 0.7f, w, h * 0.06f), hudCaption, hudCap);
                }
                if (hudTelemetry != null)
                {
                    GUI.color = new Color(0.85f, 0.92f, 1f, 0.9f);
                    GUI.Label(new Rect(0f, h - barH * 0.5f - h * 0.02f, w, h * 0.04f), hudTelemetry, hudTele);
                }
                GUI.color = old;
            }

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
