// EOSAT-1 VR - screenshots for showing the project off.
//
//   F12           hide every on-screen panel and button (the clean view, for the Snipping Tool,
//                 Win + Shift + S), and switch off every line and ring drawn in the scene (axes,
//                 panel line, camera line, pointing arrow, orbit path, ground stations, imaging
//                 strip, power per face); the link beam, mode badge and the grid floor under
//                 your feet hide while it lasts.
//                 F12 again brings the panels back; the lines stay off until you turn them on.
//   Alt + drag    (photo mode only) turn the satellite by hand for the picture: drag left/right
//                 and up/down as you see it, Alt + wheel rolls it, Alt + 0 puts it back. Leaving
//                 photo mode puts it back to its real attitude.
//   Shift + F12   the SHOWCASE SET: about 20 pictures taken one after another by themselves -
//                 the satellite from several angles, with its axes and lines, power per face,
//                 the whole Earth, the satellite in eclipse, the satellite camera in colour,
//                 infrared and NDVI, the imaging strip and ground stations, and the interface
//                 with each page of the control bar. Hands off the keys while it runs (about a
//                 minute); Esc stops it. Everything is put back the way it was afterwards.
//
// The showcase set's pictures are taken at twice the window's size (a 1080p window gives 4K pictures), as PNG, in
// a "Screenshots" folder next to the project's Assets folder (in a build: the app's data
// folder), one sub-folder per showcase run. The folder opens when a set is done.
// Best taken without the headset on (the laptop's own camera has the nicest angles), in
// Sandbox mode (the eclipse shot jumps time forward and back, which only Sandbox can do).
// Adds itself to the simulation at runtime.
using System;
using System.Collections;
using System.IO;
using Eosat1.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Eosat1
{
    public sealed class PhotoMode : MonoBehaviour
    {
        public EosatApp app;
        [Tooltip("Pictures are this many times the window's size (2: a 1080p window gives 3840 x 2160).")]
        [Range(1, 4)] public int superSize = 2;
        [Tooltip("Seconds to wait after setting up a shot before taking it (things settle, photos load).")]
        public float settleSeconds = 0.8f;
        [Tooltip("Seconds to wait for the satellite camera's real photos to load.")]
        public float photoLoadSeconds = 4f;

        /// <summary>True while the on-screen panels are hidden (F12, or a showcase picture): they draw nothing.</summary>
        public static bool HideUi { get { return clean || shooting || Cinematic.Active; } }
        /// <summary>The clean view (F12) is on.</summary>
        public static bool Clean { get { return clean || Cinematic.Active; } }   // the F6 cinematic is clean too
        static bool clean, shooting;

        /// <summary>Photo mode: Alt is held, so the mouse turns the satellite (not the view).</summary>
        public static bool Grabbing
        {
            get { return clean && (InputShim.Held(KeyCode.LeftAlt) || InputShim.Held(KeyCode.RightAlt)); }
        }
        /// <summary>Photo mode: the satellite's extra turn by hand (in the scene's axes), applied by SpaceScene.</summary>
        public static Quaternion Twist { get; private set; } = Quaternion.identity;
        [Tooltip("Photo mode: degrees the satellite turns per pixel of Alt + drag.")]
        public float turnPerPixel = 0.3f;
        /// <summary>True while the showcase set runs.</summary>
        public static bool Running { get; private set; }

        ViewDirector views;
        DesktopControls desk;
        DesktopHud hud;
        bool stop;
        string folder;
        int shotCount;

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
            if (a == null || a.GetComponent<PhotoMode>() != null) return;
            a.gameObject.AddComponent<PhotoMode>().app = a;
        }

        void OnDisable()
        {
            if (comfortFloor != null && floorHidden) comfortFloor.SetActive(true);
            floorHidden = false;
            clean = false;
            shooting = false;
            Running = false;
        }

        /// <summary>F12 and the control bar's button: hide or bring back every on-screen panel.</summary>
        public void ToggleClean()
        {
            clean = !clean;
            if (clean)
            {
                // the lines and rings in the scene go too, and stay off: turn back on the ones you want
                views = FindAnyObjectByType<ViewDirector>();
                if (views != null) SetAll(false, false, false, false, false, false, false);
                CubeSatModel.FacePowerView = false;
            }
            else
            {
                Twist = Quaternion.identity;   // the satellite goes back to its real attitude
                if (app != null) app.Say("Panels back. The lines and rings stay off: turn on the ones you want (VIEWS page, or G O P B U, Shift+G/O/P)");
            }
        }

        GameObject comfortFloor;
        bool floorLooked, floorHidden;

        /// <summary>Photo mode: the faint grid disc under the viewer's feet (the "Comfort Floor") goes too.</summary>
        void HideFloor(bool hide)
        {
            if (hide == floorHidden) return;
            if (!floorLooked || comfortFloor == null)
            {
                floorLooked = true;
                comfortFloor = GameObject.Find("Comfort Floor");
            }
            if (comfortFloor == null)
            {
                floorHidden = hide;
                return;
            }
            comfortFloor.SetActive(!hide);
            floorHidden = hide;
        }

        /// <summary>Photo mode: Alt + drag turns the satellite (left/right and up/down as seen), Alt + wheel rolls it, Alt + 0 puts it back.</summary>
        void TurnByHand()
        {
            if (!Grabbing || app.space == null) return;
            if (InputShim.Down(KeyCode.Alpha0))
            {
                Twist = Quaternion.identity;
                return;
            }
            Camera cam = Camera.main;
            if (cam == null) return;
            Transform scene = app.space.transform;
            // the camera's axes, in the scene's own axes (the satellite's parent)
            Vector3 up = scene.InverseTransformDirection(cam.transform.up);
            Vector3 right = scene.InverseTransformDirection(cam.transform.right);
            Vector3 fwd = scene.InverseTransformDirection(cam.transform.forward);
            Quaternion turn = Quaternion.identity;
            if (InputShim.MouseHeld(0) || InputShim.MouseHeld(1))
            {
                Vector2 d = InputShim.MouseDelta();
                turn = Quaternion.AngleAxis(-d.x * turnPerPixel, up) * Quaternion.AngleAxis(d.y * turnPerPixel, right);
            }
            float wheel = InputShim.Scroll();
            if (Mathf.Abs(wheel) > 0.001f) turn = Quaternion.AngleAxis(wheel * 8f, fwd) * turn;
            Twist = (turn * Twist).normalized;
        }

        static string RootFolder()
        {
            string root = Application.isEditor ? Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? ".", "Screenshots")
                                               : Path.Combine(Application.persistentDataPath, "Screenshots");
            Directory.CreateDirectory(root);
            return root;
        }

        void Update()
        {
            if (app == null) return;
            if (Running)
            {
                if (InputShim.Down(KeyCode.Escape)) stop = true;
                return;
            }
            if (clean) TurnByHand();
            HideFloor(clean || Cinematic.Active);
            if (!InputShim.Down(KeyCode.F12)) return;
            bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
            if (shift) StartCoroutine(Showcase());
            else ToggleClean();
        }

        IEnumerator Shot(string name, bool hidePanels)
        {
            if (stop) yield break;
            shotCount++;
            shooting = hidePanels;
            yield return null;
            yield return null;
            string file = Path.Combine(folder, shotCount.ToString("00") + " " + name + ".png");
            ScreenCapture.CaptureScreenshot(file, superSize);
            yield return null;
            yield return null;
            shooting = false;
        }

        IEnumerator Wait(float seconds)
        {
            float until = Time.unscaledTime + seconds;
            while (Time.unscaledTime < until && !stop) yield return null;
        }

        // ------------------------------------------------------------------ the showcase set
        IEnumerator Showcase()
        {
            views = FindAnyObjectByType<ViewDirector>();
            desk = FindAnyObjectByType<DesktopControls>();
            hud = FindAnyObjectByType<DesktopHud>();
            if (views == null || desk == null)
            {
                app.Say("Showcase: the views aren't ready yet, try again in a moment");
                yield break;
            }
            folder = Path.Combine(RootFolder(), "Showcase " + DateTime.Now.ToString("yyyy-MM-dd HH.mm"));
            Directory.CreateDirectory(folder);
            shotCount = 0;
            stop = false;
            Running = true;
            bool cleanWas = clean;
            clean = false;   // the interface shots need the panels
            app.Say("Showcase: taking about 20 pictures, hands off for a minute (Esc stops)");
            yield return Wait(1.5f);

            // remember everything we change
            bool wasPaused = app.paused;
            SatCameraDisplay camWas = views.display;
            CameraBands bandsWas = views.bands;
            float fovWas = views.fieldOfViewDeg;
            bool pathWas = views.PathVisible, panelWas = views.PanelAxesVisible, overviewWas = views.Overview;
            bool axesWas = app.satelliteView != null && app.satelliteView.AxesVisible;
            bool lineWas = app.satelliteView != null && app.satelliteView.BoresightVisible;
            bool facesWas = CubeSatModel.FacePowerView;
            EarthClouds clouds = app.GetComponent<EarthClouds>();
            GroundStations stations = app.GetComponent<GroundStations>();
            ImagingStrip strip = app.GetComponent<ImagingStrip>();
            PointingView pointing = app.GetComponent<PointingView>();
            bool cloudsWas = clouds != null && clouds.cloudsOn, stationsWas = stations != null && stations.stationsOn;
            bool stripWas = strip != null && strip.stripOn, arrowWas = pointing != null && pointing.arrowOn;
            bool barWas = app.infoPanel == null || app.infoPanel.showHelp;
            double jumped = 0.0;

            try
            {
                // a clean start: everything off, time stopped so every shot is the same moment
                if (!app.paused && app.CanControlTime) app.TogglePause();
                views.display = SatCameraDisplay.Off;
                if (views.Overview) views.ToggleOverview();
                SetAll(false, false, false, false, false, false, false);
                if (clouds != null && !clouds.cloudsOn) clouds.Toggle();

                // ---- the satellite from every preset angle
                for (int i = 0; i < DesktopControls.ViewCount && !stop; i++)
                {
                    desk.SetViewIndex(i);
                    yield return Wait(settleSeconds);
                    yield return Shot("Satellite - " + DesktopControls.ViewName(i), true);
                }

                // ---- with its axes and lines
                desk.SetViewIndex(0);
                SetAll(true, true, true, true, false, false, false);
                yield return Wait(settleSeconds);
                yield return Shot("Satellite - axes, panel line, camera line, pointing arrow", true);
                desk.SetViewIndex(2);
                yield return Wait(settleSeconds);
                yield return Shot("Satellite - axes from the side", true);
                SetAll(false, false, false, false, false, false, false);

                // ---- power per face
                desk.SetViewIndex(1);
                CubeSatModel.FacePowerView = true;
                yield return Wait(settleSeconds);
                yield return Shot("Satellite - power per face", true);
                CubeSatModel.FacePowerView = false;

                // ---- the Earth around: imaging strip and ground stations from the wide view
                desk.SetViewIndex(DesktopControls.ViewCount - 1);
                SetAll(false, false, false, false, true, true, true);
                yield return Wait(settleSeconds + 0.5f);
                yield return Shot("Earth below - imaging strip, ground stations, orbit path", true);

                // ---- the whole Earth
                views.ToggleOverview();
                yield return Wait(settleSeconds + 0.5f);
                yield return Shot("Whole Earth - orbit and ground stations", true);
                SetAll(false, false, false, false, false, false, false);
                yield return Wait(settleSeconds);
                yield return Shot("Whole Earth - clean", true);
                views.ToggleOverview();

                // ---- the satellite camera: colour, infrared, NDVI (only if it looks at the Earth)
                if (CameraSeesEarth())
                {
                    views.display = SatCameraDisplay.Full;
                    views.fieldOfViewDeg = ViewDirector.InstrumentFovDeg;
                    views.bands = CameraBands.TrueColour;
                    yield return Wait(photoLoadSeconds);
                    yield return Shot("Satellite camera - true colour (real field of view)", true);
                    views.bands = CameraBands.Infrared;
                    yield return Wait(settleSeconds);
                    yield return Shot("Satellite camera - false-colour infrared", true);
                    views.bands = CameraBands.Ndvi;
                    yield return Wait(settleSeconds);
                    yield return Shot("Satellite camera - NDVI plant health", true);
                    views.bands = CameraBands.TrueColour;
                    views.fieldOfViewDeg = 8f;
                    yield return Wait(photoLoadSeconds);
                    yield return Shot("Satellite camera - zoomed in", true);
                    views.fieldOfViewDeg = 45f;
                    views.display = SatCameraDisplay.Inset;
                    desk.SetViewIndex(0);
                    yield return Wait(photoLoadSeconds * 0.5f);
                    yield return Shot("Interface - satellite with the camera picture", false);
                    views.display = SatCameraDisplay.Off;
                }
                else app.Say("Showcase: the satellite camera isn't looking at the Earth right now, camera shots skipped");

                // ---- the interface: status panel, speed slider, each page of the control bar
                if (app.infoPanel != null) app.infoPanel.showHelp = true;
                desk.SetViewIndex(0);
                for (int p = 0; p < DesktopHud.PageNames.Length && hud != null && !stop; p++)
                {
                    hud.SetPage(p);
                    yield return Wait(settleSeconds);
                    yield return Shot("Interface - control bar page " + (p + 1) + " " + DesktopHud.PageNames[p], false);
                }

                // ---- eclipse: jump forward until the satellite is in the Earth's shadow (Sandbox)
                if (app.ActiveFeed == FeedKind.Sandbox && !stop)
                {
                    int guard = 0;
                    while (app.space != null && app.space.Illumination > 0.05 && guard++ < 60 && !stop)
                    {
                        app.JumpSeconds(120);
                        jumped += 120;
                        yield return null;
                        yield return null;
                    }
                    if (app.space != null && app.space.Illumination <= 0.05)
                    {
                        // a little further in, so the Sun is well behind the Earth
                        app.JumpSeconds(240);
                        jumped += 240;
                        desk.SetViewIndex(DesktopControls.ViewCount - 1);
                        yield return Wait(settleSeconds + 0.5f);
                        yield return Shot("Eclipse - the satellite in the Earth's shadow, city lights below", true);
                        views.ToggleOverview();
                        yield return Wait(settleSeconds + 0.5f);
                        yield return Shot("Eclipse - whole Earth, night side", true);
                        views.ToggleOverview();
                    }
                    else app.Say("Showcase: no eclipse found within two hours, eclipse shots skipped");
                }
                else if (app.ActiveFeed != FeedKind.Sandbox) app.Say("Showcase: eclipse shots need Sandbox mode (M), skipped");
            }
            finally
            {
                // put everything back
                shooting = false;
                if (jumped > 0 && app.ActiveFeed == FeedKind.Sandbox) app.JumpSeconds(-jumped);
                if (views.Overview != overviewWas) views.ToggleOverview();
                views.display = camWas;
                views.bands = bandsWas;
                views.fieldOfViewDeg = fovWas;
                SetAll(axesWas, panelWas, lineWas, arrowWas, pathWas, stationsWas, stripWas);
                CubeSatModel.FacePowerView = facesWas;
                if (clouds != null && clouds.cloudsOn != cloudsWas) clouds.Toggle();
                if (app.infoPanel != null) app.infoPanel.showHelp = barWas;
                if (app.paused != wasPaused && app.CanControlTime) app.TogglePause();
                desk.SetViewIndex(0);
                clean = cleanWas;
                Running = false;
            }

            yield return Wait(0.5f);
            app.Say((stop ? "Showcase stopped: " : "Showcase done: ") + shotCount + " pictures in " + folder);
            Debug.Log("EOSAT-1: showcase pictures in " + folder);
            if (!stop) Application.OpenURL("file:///" + folder.Replace('\\', '/'));
            stop = false;
        }

        bool CameraSeesEarth()
        {
            DisplayState s = app.State;
            if (s == null || !s.Valid) return false;
            Vec3d bore = s.QBodyToEci.Rotate(Vec3d.UnitZ);
            return Vec3d.Angle(bore, s.PosEciKm * -1.0) * MathUtil.Rad2Deg < 50.0;
        }

        /// <summary>Set the overlays to exactly these (each toggles only when it differs).</summary>
        void SetAll(bool axes, bool panelLine, bool cameraLine, bool arrow, bool path, bool stationsOn, bool stripOn)
        {
            if (app.satelliteView != null && app.satelliteView.AxesVisible != axes) app.ToggleAxes();
            if (app.satelliteView != null && app.satelliteView.BoresightVisible != cameraLine) app.ToggleBoresight();
            if (views.PanelAxesVisible != panelLine) views.TogglePanelAxes();
            if (views.PathVisible != path) views.TogglePath();
            PointingView pv = app.GetComponent<PointingView>();
            if (pv != null && pv.arrowOn != arrow) pv.Toggle();
            GroundStations gs = app.GetComponent<GroundStations>();
            if (gs != null && gs.stationsOn != stationsOn) gs.Toggle();
            ImagingStrip st = app.GetComponent<ImagingStrip>();
            if (st != null && st.stripOn != stripOn) st.Toggle();
        }
    }
}
