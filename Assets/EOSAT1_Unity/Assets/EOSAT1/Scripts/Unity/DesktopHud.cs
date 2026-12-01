// EOSAT-1 VR - the computer screen's controls, made for someone using the simulation for
// the first time:
//
//   Control bar (bottom)  every action as a labelled button, on three pages (SATELLITE,
//                         CAMERA, VIEWS; TIME and MORE on all of them), with the key that does
//                         the same shown on the button. Buttons light up to show the current
//                         state. Tab: next page; Shift + Tab hides or shows the bar.
//   Tooltips              rest the mouse on any button (here or in the Views panel) and a
//                         sentence says what it does.
//   Help card (F1)        all the keys on one card. It opens by itself the first time the
//                         simulation is run on a computer.
//   Welcome line          for the first seconds: how to look around.
//
// EosatApp adds this component by itself at start, so an existing scene needs no rebuild.
// While someone wears the headset all of this stays on the laptop's screen, over the picture
// the headset sees, so a second person can run the simulation for them with the mouse and
// keys (the headset has its own menu, VrMenu). Only the camera is the headset's.
using System;
using System.Collections.Generic;
using Eosat1.Core;
using UnityEngine;

namespace Eosat1
{
    public sealed class DesktopHud : MonoBehaviour
    {
        public EosatApp app;
        public InfoPanel infoPanel;
        [Tooltip("Open the help card by itself the first time the simulation is run on this computer.")]
        public bool helpOnFirstRun = true;
        [Tooltip("Seconds the 'how to look around' line stays on screen after the start.")]
        public float welcomeSeconds = 25f;

        /// <summary>The frame in which Esc was used to close the help card (so it does not also leave to the menu).</summary>
        public static int EscapeFrame = -100;
        /// <summary>Screen y (from the top) just above the control bar, or above the "Tab" hint when the bar is hidden; -1 before the first draw. Other panels sit above it.</summary>
        public static float TopOfControls = -1f;

        public bool HelpOpen { get { return helpOpen; } }

        /// <summary>
        /// The help card ("How to use the simulation") is open. It then has the screen to itself:
        /// the other panels (Views, status, speed bar, messages) are not drawn and keys and clicks
        /// wait, so nothing covers it.
        /// </summary>
        public static bool ManualOpen { get; private set; }

        const string SeenKey = "eosat1.hud.helpSeen";
        const float Margin = 12f;

        sealed class Btn
        {
            public string Label = "", AltLabel, Key = "", Tip = "";
            public Action Click;
            public Func<bool> On;
            public Func<string> Text;
            public Rect R;
        }

        sealed class Section
        {
            public string Title = "";
            public string Note;
            /// <summary>Which page of the bar it is on; -1 = every page.</summary>
            public int Page = -1;
            public Func<bool> Visible;
            public Func<string> Extra;
            public readonly List<Btn> Buttons = new List<Btn>();
            public Rect R;
            public float ColW, W;
            public int Cols;
        }

        readonly List<Section> sections = new List<Section>();
        readonly List<Section> shown = new List<Section>();
        readonly List<int> lineStart = new List<int>();
        readonly List<float> lineWidth = new List<float>();
        bool helpOpen, usedBar, built, headsetShown;
        float startTime;
        // the bar is laid out at full size and then shrunk about its bottom centre to fit the window
        float scale = 1f, barTopOnScreen;
        Vector2 pivot;
        float pad, buttonH, gap, headH, sectionGap;
        int pointing;
        float nextState;

        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        // ------------------------------------------------------------------ setting up
        void Start()
        {
            if (app == null) app = GetComponent<EosatApp>();
            if (app == null) app = FindAnyObjectByType<EosatApp>();
            if (app == null)
            {
                enabled = false;
                return;
            }
            if (infoPanel == null) infoPanel = app.infoPanel;
            BuildSections();
            built = true;
            startTime = Time.unscaledTime;
            if (helpOnFirstRun && !UnityEngine.XR.XRSettings.isDeviceActive && PlayerPrefs.GetInt(SeenKey, 0) == 0)
            {
                helpOpen = true;
                PlayerPrefs.SetInt(SeenKey, 1);
                PlayerPrefs.Save();
            }
            ManualOpen = helpOpen;
        }

        void OnDisable()
        {
            ManualOpen = false;
        }

        bool BarVisible { get { return infoPanel == null || infoPanel.showHelp; } }

        Section AddSection(string title, Func<bool> visible, int onPage)
        {
            var s = new Section();
            s.Title = title;
            s.Visible = visible;
            s.Page = onPage;
            sections.Add(s);
            return s;
        }

        static Btn Add(Section s, string label, string key, string tip, Action click)
        {
            var b = new Btn();
            b.Label = label;
            b.Key = key;
            b.Tip = tip;
            b.Click = click;
            s.Buttons.Add(b);
            return b;
        }

        // ------------------------------------------------------------------ the pages of the bar
        // TIME and MORE are on every page; the rest is split in three (Tab goes to the next one):
        //   SATELLITE  deploy, point, faults (Sandbox) / ask mission control (Live link)
        //   CAMERA     the satellite camera: views, zoom, bands, real photos
        //   VIEWS      what is drawn on the Earth and on the satellite, and where you look from
        public static readonly string[] PageNames = { "SATELLITE", "CAMERA", "VIEWS" };
        static readonly string[] PageTips =
        {
            "Open the panels and antenna, point the satellite, test faults (Sandbox), or ask mission control (Live link).",
            "The satellite's own camera: corner or full screen, zoom, infrared and NDVI, real photos.",
            "What is drawn on the Earth and on the satellite, and where you look from.",
        };
        const string PageKey = "eosat1.hud.page";
        int page;

        T Find<T>() where T : Component
        {
            T c = app.GetComponent<T>();
            return c != null ? c : FindAnyObjectByType<T>();
        }

        ViewDirector Views { get { return cachedViews != null ? cachedViews : (cachedViews = FindAnyObjectByType<ViewDirector>()); } }
        ViewDirector cachedViews;

        public void SetPage(int p)
        {
            page = ((p % PageNames.Length) + PageNames.Length) % PageNames.Length;
            PlayerPrefs.SetInt(PageKey, page);
            if (infoPanel != null && !infoPanel.showHelp) infoPanel.showHelp = true;
        }

        void BuildSections()
        {
            page = Mathf.Clamp(PlayerPrefs.GetInt(PageKey, 0), 0, PageNames.Length - 1);
            Func<bool> canTime = delegate { return app.CanControlTime; };
            Func<bool> canCommand = delegate { return app.CanCommand; };
            Func<bool> live = delegate { return app.ActiveFeed == FeedKind.Tcp; };

            // ================================================================ every page: time
            Section time = AddSection("TIME", canTime, -1);
            time.Extra = delegate { return app.paused ? "PAUSED" : "x" + app.Speed.ToString("0.##", Inv); };
            Btn pause = Add(time, "Pause", "Space", "Stop the clock, or start it again. You can still look around while it is paused.",
                            delegate { app.TogglePause(); });
            pause.AltLabel = "Play";
            pause.Text = delegate { return app.paused ? "Play" : "Pause"; };
            pause.On = delegate { return app.paused; };
            Add(time, "Slower", "-", "Make time pass more slowly (down to half speed).", delegate { app.SlowDown(); });
            Add(time, "Faster", "=", "Make time pass faster (up to 300 times). One trip round the Earth takes about 95 minutes, so speed it up to see an eclipse.",
                delegate { app.SpeedUp(); });
            Add(time, "Start again", "Bksp", "Go back to the beginning: the moment the satellite leaves the rocket, tumbling.",
                delegate { app.Restart(); });
            Add(time, "Back 1 min", ",", "Jump one minute back in time.", delegate { app.JumpSeconds(-60); });
            Add(time, "Skip 1 min", ".", "Jump one minute forward in time.", delegate { app.JumpSeconds(60); });

            // ================================================================ page 1: SATELLITE
            Section deploy = AddSection("SOLAR PANELS & ANTENNA", canCommand, 0);
            Btn p1 = Add(deploy, "Open panel 1", "1", "Unfold solar panel 1 (the one on the -Y side). It takes about 30 seconds.",
                         delegate { app.Command(SandboxCommand.DeployWingMinusY); });
            p1.On = delegate { return IsOut(app.State.WingMinusY); };
            Btn p2 = Add(deploy, "Open panel 2", "2", "Unfold solar panel 2 (the one on the +Y side). It takes about 30 seconds.",
                         delegate { app.Command(SandboxCommand.DeployWingPlusY); });
            p2.On = delegate { return IsOut(app.State.WingPlusY); };
            Btn ant = Add(deploy, "Open antenna", "3", "Unfold the dish antenna on top of the satellite.",
                          delegate { app.Command(SandboxCommand.DeployAntenna); });
            ant.On = delegate { return IsOut(app.State.Antenna); };
            Add(deploy, "Fold panels", "6", "Fold both solar panels back against the body.", delegate { app.Command(SandboxCommand.StowWings); });
            Add(deploy, "Fold antenna", "7", "Fold the dish antenna back up.", delegate { app.Command(SandboxCommand.StowAntenna); });

            Section point = AddSection("POINT THE SATELLITE", canCommand, 0);
            Btn earth = Add(point, "Camera at Earth", "N", "Turn the satellite so its cameras look straight down at the Earth.",
                            delegate { app.Command(SandboxCommand.AttitudeNadir); });
            earth.On = delegate { return pointing == 1; };
            Btn sun = Add(point, "Panels at Sun", "Y", "Turn the satellite so the open solar panels face the Sun, for the most power.",
                          delegate { app.Command(SandboxCommand.AttitudeSun); });
            sun.On = delegate { return pointing == 2; };
            Btn roll = Add(point, "Roll to image", "R", "Lean the satellite 25 degrees to one side, as it does to photograph a place that is not right below it.",
                           delegate { app.Command(SandboxCommand.AttitudeRollImaging); });
            roll.On = delegate { return pointing == 3; };
            Btn tumble = Add(point, "Tumble", "T", "Let the satellite spin freely, as it does just after leaving the rocket.",
                             delegate { app.Command(SandboxCommand.AttitudeTumble); });
            tumble.On = delegate { return pointing == 4; };

            Section fault = AddSection("TEST A FAULT", canCommand, 0);
            Btn jamPanel = Add(fault, "Jam a panel", "5", "Pretend a solar panel gets stuck part-way the next time it unfolds. Click again to free it.",
                               delegate { app.Command(SandboxCommand.ToggleWingJam); });
            jamPanel.AltLabel = "Free the panel";
            jamPanel.Text = delegate { return app.WingJammed ? "Free the panel" : "Jam a panel"; };
            jamPanel.On = delegate { return app.WingJammed; };
            Btn jamAnt = Add(fault, "Jam the antenna", "4", "Pretend the antenna gets stuck. Click again to free it.",
                             delegate { app.Command(SandboxCommand.ToggleAntennaJam); });
            jamAnt.AltLabel = "Free the antenna";
            jamAnt.Text = delegate { return AntennaJammed ? "Free the antenna" : "Jam the antenna"; };
            jamAnt.On = delegate { return AntennaJammed; };

            // Live link: ask mission control for a deployment (smo-vr/1 channel 3)
            Section ask = AddSection("ASK MISSION CONTROL", live, 0);
            ask.Extra = delegate
            {
                HeadsetRequests h = HeadsetRequests.Current;
                return h == null ? "" : (h.Linked ? "LINKED" : "NO MCS");
            };
            AskButton(ask, "Panel 1", "1", "deploy_wing_my", "Ask the flight director to deploy solar panel 1 (-Y). It shows up on the mission control console; they send it or decline it.");
            AskButton(ask, "Panel 2", "2", "deploy_wing_py", "Ask the flight director to deploy solar panel 2 (+Y).");
            AskButton(ask, "Antenna", "3", "deploy_antenna", "Ask the flight director to deploy the antenna.");
            AskButton(ask, "Both panels", "", "deploy_both_wings", "Ask the flight director to deploy both solar panels at once.");

            Section note = AddSection("SATELLITE", delegate { return !app.CanCommand; }, 0);
            note.Note = "In this mode the satellite is commanded\nfrom mission control. Press M to switch\nto Sandbox and command it yourself.";

            // ================================================================ page 2: CAMERA
            Section cam = AddSection("SATELLITE CAMERA", null, 1);
            cam.Extra = delegate
            {
                ViewDirector v = Views;
                return v == null || !v.SatCameraOn ? "OFF" : v.fieldOfViewDeg.ToString("0.0", Inv) + "°";
            };
            Btn camBtn = Add(cam, "Camera", "C", "See what the satellite's camera sees. Press again for full screen, and once more to close.",
                             delegate { if (Views != null) Views.CycleSatCamera(); });
            camBtn.AltLabel = "Camera: full screen";
            camBtn.Text = delegate
            {
                ViewDirector v = Views;
                if (v == null || !v.SatCameraOn) return "Camera";
                return v.display == SatCameraDisplay.Full ? "Camera: full screen" : "Camera: corner";
            };
            camBtn.On = delegate { return Views != null && Views.SatCameraOn; };
            Add(cam, "Zoom in", "]", "Narrow the view. The real imager is 29.9 degrees wide (273 km); past that it is a digital zoom.",
                delegate { if (Views != null) Views.ZoomSatCamera(1f); });
            Add(cam, "Zoom out", "[", "Widen the view.", delegate { if (Views != null) Views.ZoomSatCamera(-1f); });
            Btn bands = Add(cam, "Bands: colour", "I", "Which of the imager's bands to show: true colour, false-colour infrared (plants turn red), or NDVI (plant health). The infrared is simulated from the colour picture.",
                            delegate { if (Views != null) Views.CycleBands(); });
            bands.AltLabel = "Bands: infrared";
            bands.Text = delegate
            {
                ViewDirector v = Views;
                CameraBands b = v != null ? v.bands : CameraBands.TrueColour;
                return b == CameraBands.Infrared ? "Bands: infrared" : b == CameraBands.Ndvi ? "Bands: NDVI" : "Bands: colour";
            };
            bands.On = delegate { return Views != null && Views.bands != CameraBands.TrueColour; };
            Btn real = Add(cam, "Real photos", "Shift C", "Real satellite photos of the ground in the camera view (needs the internet). Off: the drawn Earth.",
                           delegate { if (EarthImagery.Instance != null) EarthImagery.Instance.Toggle(); });
            real.On = delegate { return EarthImagery.Instance != null && EarthImagery.Instance.imageryOn; };
            Btn line = Add(cam, "Camera line", "B", "Show the line the camera looks along and the patch of Earth it sees.",
                           delegate { app.ToggleBoresight(); });
            line.On = delegate { return app.satelliteView != null && app.satelliteView.BoresightVisible; };

            // ================================================================ page 3: VIEWS
            Section onEarth = AddSection("ON THE EARTH", null, 2);
            Btn clouds = Add(onEarth, "Clouds", "9", "Clouds over the whole Earth. They drift while the simulation runs.",
                             delegate { EarthClouds c = Find<EarthClouds>(); if (c != null) c.Toggle(); });
            clouds.On = delegate { EarthClouds c = Find<EarthClouds>(); return c != null && c.cloudsOn; };
            Btn stations = Add(onEarth, "Ground stations", "U", "The five ground stations and the ring around each where it can hear the satellite. Green = in contact, amber = a pass is coming.",
                               delegate { GroundStations g = Find<GroundStations>(); if (g != null) g.Toggle(); });
            stations.On = delegate { GroundStations g = Find<GroundStations>(); return g != null && g.stationsOn; };
            Btn strip = Add(onEarth, "Imaging strip", "Shift O", "The 273 km strip the imager sweeps over the ground behind the satellite (amber while imaging).",
                            delegate { ImagingStrip st = Find<ImagingStrip>(); if (st != null) st.Toggle(); });
            strip.On = delegate { ImagingStrip st = Find<ImagingStrip>(); return st != null && st.stripOn; };
            Btn path = Add(onEarth, "Orbit path", "O", "The line the satellite follows around the Earth. Violet means it is in the Earth's shadow.",
                           delegate { if (Views != null) Views.TogglePath(); });
            path.On = delegate { return Views != null && Views.PathVisible; };

            Section onSat = AddSection("ON THE SATELLITE", null, 2);
            Btn arrow = Add(onSat, "Pointing arrow", "Shift G", "What the attitude control is aiming at (Earth, the Sun, a target) and how far off it still is.",
                            delegate { PointingView pv = Find<PointingView>(); if (pv != null) pv.Toggle(); });
            arrow.On = delegate { PointingView pv = Find<PointingView>(); return pv != null && pv.arrowOn; };
            Btn faces = Add(onSat, "Power per face", "Shift P", "Each face glows with the power its cells make; the strings and load shedding show under the battery (power channel).",
                            delegate { if (Views != null) Views.ToggleFacePower(); });
            faces.On = delegate { return CubeSatModel.FacePowerView; };
            Btn axes = Add(onSat, "Body axes", "G", "The three arrows fixed to the satellite: X = flight direction, Y = solar panel axis, Z = camera.",
                           delegate { app.ToggleAxes(); });
            axes.On = delegate { return app.satelliteView != null && app.satelliteView.AxesVisible; };
            Btn panelLine = Add(onSat, "Panel line", "P", "The orange line that points the way the open solar panels face. Aim it at the Sun for full power.",
                                delegate { if (Views != null) Views.TogglePanelAxes(); });
            panelLine.On = delegate { return Views != null && Views.PanelAxesVisible; };

            Section look = AddSection("LOOK FROM", null, 2);
            Btn whole = Add(look, "Whole Earth", "Z", "Zoom right out: the Earth as a globe with the satellite going round it and the Moon at its true distance.",
                            delegate { if (Views != null) Views.ToggleOverview(); });
            whole.AltLabel = "Back to the satellite";
            whole.Text = delegate { return Views != null && Views.Overview ? "Back to the satellite" : "Whole Earth"; };
            whole.On = delegate { return Views != null && Views.Overview; };
            Add(look, "Next angle", "V", "Move to the next viewpoint around the satellite.",
                delegate { DesktopControls d = Find<DesktopControls>(); if (d != null) d.NextView(); });
            Add(look, "First angle", "F", "Back to the first viewpoint.",
                delegate { DesktopControls d = Find<DesktopControls>(); if (d != null) d.FirstView(); });
            Btn frame = Add(look, "Earth below", "L", "Switch between the Earth always below you and the stars staying fixed (the Earth then turns past).",
                            delegate { app.ToggleViewFrame(); });
            frame.AltLabel = "Stars fixed";
            frame.Text = delegate { return app.space == null || app.space.viewFrame == SpaceScene.ViewFrame.EarthBelow ? "Earth below" : "Stars fixed"; };

            // ================================================================ every page: more
            Section more = AddSection("MORE", null, -1);
            Btn source = Add(more, "Source", "M", "Where the satellite's data comes from: Sandbox (this computer), Replay (a recording) or Live link (the course simulator).",
                             delegate { app.CycleFeed(); });
            source.AltLabel = "Live link";
            source.Text = delegate { return app.ActiveFeed == FeedKind.Tcp ? "Live link" : app.ActiveFeed == FeedKind.Replay ? "Replay" : "Sandbox"; };
            Add(more, "Hide panels", "F12", "Hide every panel and button for a clean picture (use the Snipping Tool, Win + Shift + S). F12 brings them back. Shift+F12 takes a whole showcase set of pictures by itself.",
                delegate { PhotoMode pm = Find<PhotoMode>(); if (pm != null) pm.ToggleClean(); });
            Add(more, "Cinematic", "F6", "A 35-second film: sunrise over the Earth's edge behind the satellite, an orbit round it, then a pull-back to the curved Earth, with music. F6 or Esc stops it.",
                delegate { Cinematic c = Find<Cinematic>(); if (c != null) c.Play(); });
            Add(more, "All controls", "F1", "Open the help card: every key and what it does, page by page.", delegate { ToggleHelp(); });
            Add(more, "Main menu", "Esc", "Leave the simulation and go back to the mission control room.", delegate { LeaveToMenu(); });
        }

        void AskButton(Section s, string label, string key, string request, string tip)
        {
            Btn b = Add(s, "Ask: " + label, key, tip, delegate
            {
                if (HeadsetRequests.Current != null) HeadsetRequests.Current.Ask(request);
            });
            b.AltLabel = label + ": withdrawn";   // room for the longest answer
            b.Text = delegate
            {
                HeadsetRequests h = HeadsetRequests.Current;
                string st = h != null ? h.StateOf(request) : "";
                return st.Length == 0 ? "Ask: " + label : label + ": " + st.ToLowerInvariant();
            };
            b.On = delegate { return HeadsetRequests.Current != null && HeadsetRequests.Current.Book.Open(request); };
        }

        static bool IsOut(DeployInfo d)
        {
            return d.Present && (d.State == DeployState.Deployed || d.State == DeployState.Deploying);
        }

        bool AntennaJammed
        {
            get { return app.State.Valid && app.State.Antenna.Present && app.State.Antenna.State == DeployState.Jammed; }
        }

        public void ToggleHelp()
        {
            helpOpen = !helpOpen;
            ManualOpen = helpOpen;
        }

        void LeaveToMenu()
        {
            if (Application.CanStreamedLevelBeLoaded(MenuSettings.MenuSceneName))
                UnityEngine.SceneManagement.SceneManager.LoadScene(MenuSettings.MenuSceneName);
            else
                app.Say("The main menu scene is not in the build list (EOSAT-1 > Rebuild Menu Scene adds it)");
        }

        /// <summary>Which pointing button to light: 0 none, 1 Earth, 2 Sun, 3 roll, 4 tumble.</summary>
        int ReadPointing()
        {
            if (app.ActiveFeed != FeedKind.Sandbox || app.Sandbox == null) return 0;
            string m = app.Sandbox.ModeName(app.SandboxTime);
            if (string.IsNullOrEmpty(m)) return 0;
            if (m.StartsWith("DETUMBLING", StringComparison.Ordinal)) return 0;
            if (m.StartsWith("TUMBLING", StringComparison.Ordinal)) return 4;
            if (m.StartsWith("SUN", StringComparison.Ordinal) || m.StartsWith("SLEWING", StringComparison.Ordinal)) return 2;
            if (m.StartsWith("ROLLING", StringComparison.Ordinal) || m.StartsWith("IMAGING", StringComparison.Ordinal)) return 3;
            return 1;
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            if (!built) return;
            // the welcome line starts over when the headset goes on or comes off: it says different things
            bool headset = UnityEngine.XR.XRSettings.isDeviceActive;
            if (headset != headsetShown)
            {
                headsetShown = headset;
                startTime = Time.unscaledTime;
            }

            if (InputShim.Down(KeyCode.F1)) ToggleHelp();
            if (helpOpen)
            {
                HudStyle.MarkModal();
                if (InputShim.Down(KeyCode.Escape))
                {
                    helpOpen = false;
                    EscapeFrame = Time.frameCount;
                }
                else if (InputShim.Down(KeyCode.RightArrow)) helpPage = (helpPage + 1) % HelpPageNames.Length;
                else if (InputShim.Down(KeyCode.LeftArrow)) helpPage = (helpPage + HelpPageNames.Length - 1) % HelpPageNames.Length;
                else if (InputShim.MouseDown(0))
                {
                    Vector2 m = HudStyle.Mouse();
                    int hit = -1;
                    for (int i = 0; i < helpTabs.Length; i++) if (helpTabs[i].Contains(m)) hit = i;
                    if (hit >= 0) helpPage = hit;
                    else helpOpen = false;
                }
                ManualOpen = helpOpen;
                return;
            }
            ManualOpen = false;
            if (HudStyle.ModalActive) return;   // the click that closed the card is not for a button

            if (InputShim.Down(KeyCode.Tab) && infoPanel != null)
            {
                bool shiftTab = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
                if (shiftTab)
                {
                    infoPanel.showHelp = !infoPanel.showHelp;
                    app.Say(infoPanel.showHelp ? "Control bar shown" : "Control bar hidden (Tab brings it back)");
                }
                else if (!infoPanel.showHelp) infoPanel.showHelp = true;
                else SetPage(page + 1);
            }

            if (Time.unscaledTime >= nextState)
            {
                nextState = Time.unscaledTime + 0.25f;
                pointing = ReadPointing();
            }

            // the rectangles are the ones the last drawn frame laid out
            if (BarVisible && !ViewDirector.CleanCameraScreen && !PhotoMode.HideUi && InputShim.MouseDown(0))
            {
                Vector2 m = ToBar(HudStyle.Mouse());
                for (int i = 0; i < PageNames.Length; i++)
                {
                    if (!tabRect[i].Contains(m)) continue;
                    usedBar = true;
                    SetPage(i);
                    return;
                }
                for (int i = 0; i < shown.Count; i++)
                {
                    List<Btn> list = shown[i].Buttons;
                    for (int k = 0; k < list.Count; k++)
                    {
                        if (!list[k].R.Contains(m)) continue;
                        usedBar = true;
                        if (list[k].Click != null) list[k].Click();
                        return;
                    }
                }
            }
        }

        // ------------------------------------------------------------------ layout
        Vector2 ToBar(Vector2 screen)
        {
            return pivot + (screen - pivot) / Mathf.Max(0.01f, scale);
        }

        Rect ToScreen(Rect r)
        {
            return new Rect(pivot.x + (r.x - pivot.x) * scale, pivot.y + (r.y - pivot.y) * scale, r.width * scale, r.height * scale);
        }

        void Measure(Section s)
        {
            float titleW = HudStyle.Header.CalcSize(new GUIContent(s.Title)).x;
            if (s.Extra != null) titleW += HudStyle.Unit * 5f;
            if (s.Buttons.Count == 0)
            {
                float noteW = string.IsNullOrEmpty(s.Note) ? 0f : HudStyle.SmallDim.CalcSize(new GUIContent(s.Note)).x;
                s.Cols = 0;
                s.ColW = 0f;
                s.W = Mathf.Ceil(Mathf.Max(noteW, titleW) + pad * 2f);
                return;
            }
            s.Cols = (s.Buttons.Count + 1) / 2;
            float w = 0f;
            for (int i = 0; i < s.Buttons.Count; i++)
            {
                Btn b = s.Buttons[i];
                w = Mathf.Max(w, HudStyle.ButtonWidth(b.Label, b.Key));
                if (b.AltLabel != null) w = Mathf.Max(w, HudStyle.ButtonWidth(b.AltLabel, b.Key));
            }
            float need = (titleW - (s.Cols - 1) * gap) / s.Cols;   // wide enough for the heading too
            s.ColW = Mathf.Ceil(Mathf.Max(w, need));
            s.W = s.Cols * s.ColW + (s.Cols - 1) * gap + pad * 2f;
        }

        readonly Rect[] tabRect = new Rect[3];
        readonly float[] tabW = new float[3];
        Rect tabHint;

        static string PageTitle(int i)
        {
            return (i + 1).ToString(Inv) + "   " + PageNames[i];
        }

        void Layout()
        {
            HudStyle.Ensure();
            float u = HudStyle.Unit;
            pad = Mathf.Round(u * 0.6f);
            buttonH = Mathf.Round(u * 2f);
            gap = Mathf.Round(u * 0.35f);
            headH = Mathf.Round(u * 1.55f);
            sectionGap = Mathf.Round(u * 0.5f);

            shown.Clear();
            float natural = 0f;
            for (int i = 0; i < sections.Count; i++)
            {
                Section s = sections[i];
                if (s.Visible != null && !s.Visible()) continue;
                if (s.Page >= 0 && s.Page != page) continue;
                Measure(s);
                natural += s.W + (shown.Count > 0 ? sectionGap : 0f);
                shown.Add(s);
            }

            // one row, shrunk a little if need be; a narrow window gets two rows instead
            float avail = Mathf.Max(100f, Screen.width - Margin * 2f);
            float limit = natural * 0.72f <= avail ? Mathf.Max(natural, avail) : avail / 0.85f;
            lineStart.Clear();
            lineWidth.Clear();
            float x = 0f;
            for (int i = 0; i < shown.Count; i++)
            {
                float w = shown[i].W;
                if (lineStart.Count == 0 || x + sectionGap + w > limit + 0.5f)
                {
                    lineStart.Add(i);
                    lineWidth.Add(w);
                    x = w;
                }
                else
                {
                    x += sectionGap + w;
                    lineWidth[lineWidth.Count - 1] = x;
                }
            }
            float widest = 1f;
            for (int i = 0; i < lineWidth.Count; i++) widest = Mathf.Max(widest, lineWidth[i]);
            scale = Mathf.Min(1f, avail / widest);

            float lineH = pad * 2f + headH + buttonH * 2f + gap;
            float tabH = Mathf.Round(buttonH * 0.95f);
            float totalH = lineStart.Count * lineH + Mathf.Max(0, lineStart.Count - 1) * sectionGap + tabH + sectionGap;
            pivot = new Vector2(Screen.width * 0.5f, Screen.height - Margin);
            barTopOnScreen = pivot.y - totalH * scale;

            // the page tabs, centred above the sections
            float tabsW = 0f;
            for (int i = 0; i < PageNames.Length; i++)
            {
                tabW[i] = Mathf.Ceil(HudStyle.ButtonWidth(PageTitle(i), "") + u * 0.6f);
                tabsW += tabW[i] + (i > 0 ? gap : 0f);
            }
            float tx = Mathf.Round(pivot.x - tabsW * 0.5f), ty = pivot.y - totalH;
            for (int i = 0; i < PageNames.Length; i++)
            {
                tabRect[i] = new Rect(tx, ty, tabW[i], tabH);
                tx += tabW[i] + gap;
            }
            tabHint = new Rect(tx + gap, ty, u * 18f, tabH);

            float y = pivot.y - totalH + tabH + sectionGap;
            for (int line = 0; line < lineStart.Count; line++)
            {
                int from = lineStart[line];
                int to = line + 1 < lineStart.Count ? lineStart[line + 1] : shown.Count;
                float sx = Mathf.Round(pivot.x - lineWidth[line] * 0.5f);
                for (int i = from; i < to; i++)
                {
                    Section s = shown[i];
                    s.R = new Rect(sx, y, s.W, lineH);
                    for (int k = 0; k < s.Buttons.Count; k++)
                    {
                        int row = k / s.Cols, col = k % s.Cols;
                        s.Buttons[k].R = new Rect(sx + pad + col * (s.ColW + gap), y + pad + headH + row * (buttonH + gap), s.ColW, buttonH);
                    }
                    sx += s.W + sectionGap;
                }
                y += lineH + sectionGap;
            }
        }

        // ------------------------------------------------------------------ drawing
        void OnGUI()
        {
            // in front of every other panel. Set on every pass, not only when painting: Unity sorts
            // the panels by the depth each one set last, and one left unset counts as 0
            GUI.depth = -20;
            if (!built) return;   // on the laptop's screen with or without a headset in use
            if (VrPreview.Active) return;   // headset preview (F9 / `): only what the headset shows, like in VR
            if (PhotoMode.HideUi) return;   // a screenshot without the panels
            if (Event.current.type != EventType.Repaint) return;
            HudStyle.Ensure();
            float u = HudStyle.Unit;

            if (helpOpen)
            {
                // the help card alone: the rest of the screen dimmed, every other panel put away
                DrawHelp(u);
                return;
            }

            Vector2 mouse = HudStyle.Mouse();
            float above = Screen.height - Margin;

            bool clean = ViewDirector.CleanCameraScreen && !helpOpen;   // full-screen camera: the picture alone
            if (clean)
            {
                TopOfControls = above;
                return;
            }
            if (BarVisible)
            {
                Layout();
                Matrix4x4 old = GUI.matrix;
                GUI.matrix = Matrix4x4.TRS(new Vector3(pivot.x * (1f - scale), pivot.y * (1f - scale), 0f), Quaternion.identity,
                                           new Vector3(scale, scale, 1f));
                Vector2 m = ToBar(mouse);
                for (int i = 0; i < PageNames.Length; i++)
                {
                    bool hover = tabRect[i].Contains(m);
                    HudStyle.DrawButton(tabRect[i], PageTitle(i), "", i == page, hover);
                    HudStyle.Block(ToScreen(tabRect[i]));
                    if (hover) HudStyle.SetTip(ToScreen(tabRect[i]), PageTips[i]);
                }
                var hint = new GUIContent("<b>Tab</b> next page     <b>Shift+Tab</b> hide");
                GUI.Label(new Rect(tabHint.x, tabHint.y + (tabHint.height - HudStyle.SmallDim.CalcSize(hint).y) * 0.5f, tabHint.width, tabHint.height),
                          hint, HudStyle.SmallDim);
                for (int i = 0; i < shown.Count; i++) DrawSection(shown[i], m, u);
                GUI.matrix = old;
                above = barTopOnScreen - Mathf.Round(u * 0.5f);
            }
            else
            {
                var c = new GUIContent("<b>Tab</b>  show the controls        <b>F1</b>  all the keys");
                Vector2 cs = HudStyle.Small.CalcSize(c);
                float cp = Mathf.Round(u * 0.6f);
                var r = new Rect(Margin, Screen.height - Margin - cs.y - cp, cs.x + cp * 2f, cs.y + cp);
                HudStyle.DrawPanel(r);
                GUI.Label(new Rect(r.x + cp, r.y + cp * 0.5f, cs.x, cs.y), c, HudStyle.Small);
                HudStyle.Block(r);
                above = r.y - Mathf.Round(u * 0.5f);
            }

            TopOfControls = above;

            Rect anchor;
            string tip;
            if (HudStyle.TryGetTip(out anchor, out tip)) DrawTip(u, anchor, tip);
            else DrawWelcome(u, above);
        }

        void DrawSection(Section s, Vector2 mouse, float u)
        {
            HudStyle.DrawPanel(s.R);
            HudStyle.Block(ToScreen(s.R));
            float x = s.R.x + pad, y = s.R.y + pad;
            GUI.Label(new Rect(x, y, s.R.width - pad * 2f, headH), s.Title, HudStyle.Header);
            if (s.Extra != null)
            {
                var ec = new GUIContent(s.Extra());
                Vector2 es = HudStyle.Chip.CalcSize(ec);
                GUI.Box(new Rect(s.R.xMax - pad - es.x, y - 2f, es.x, Mathf.Round(u * 1.3f)), ec, HudStyle.Chip);
            }
            if (!string.IsNullOrEmpty(s.Note))
                GUI.Label(new Rect(x, y + headH, s.R.width - pad * 2f, s.R.height - headH - pad * 2f), s.Note, HudStyle.SmallDim);
            for (int i = 0; i < s.Buttons.Count; i++)
            {
                Btn b = s.Buttons[i];
                bool hover = b.R.Contains(mouse);
                string label = b.Text != null ? b.Text() : b.Label;
                HudStyle.DrawButton(b.R, label, b.Key, b.On != null && b.On(), hover);
                if (hover) HudStyle.SetTip(ToScreen(b.R), b.Tip);
            }
        }

        /// <summary>The sentence for the button under the mouse, next to that button.</summary>
        static void DrawTip(float u, Rect anchor, string text)
        {
            var c = new GUIContent(text);
            float tp = Mathf.Round(u * 0.7f);
            float w = Mathf.Min(u * 24f, Screen.width - Margin * 2f);
            w = Mathf.Min(w, HudStyle.Wrap.CalcSize(c).x + tp * 2f + 2f);
            float h = HudStyle.Wrap.CalcHeight(c, w - tp * 2f) + tp * 2f;
            var r = new Rect(anchor.center.x - w * 0.5f, 0f, w, h);
            float space = Mathf.Round(u * 0.4f);
            if (anchor.y > Screen.height * 0.5f) r.y = anchor.y - h - space;            // bottom bar: above the button
            else if (anchor.x > Screen.width * 0.6f)                                    // Views panel: to its left
            {
                r.x = anchor.x - w - space * 2f;
                r.y = anchor.y;
            }
            else r.y = anchor.yMax + space;
            r.x = Mathf.Clamp(r.x, Margin, Mathf.Max(Margin, Screen.width - Margin - w));
            r.y = Mathf.Clamp(r.y, Margin, Mathf.Max(Margin, Screen.height - Margin - h));
            GUI.Box(r, GUIContent.none, HudStyle.Toast);
            GUI.Label(new Rect(r.x + tp, r.y + tp, w - tp * 2f, h - tp * 2f), c, HudStyle.Wrap);
        }

        /// <summary>For the first seconds: how to look around, just above the bar.</summary>
        void DrawWelcome(float u, float bottom)
        {
            float age = Time.unscaledTime - startTime;
            if (usedBar || age > welcomeSeconds) return;
            var c = new GUIContent(headsetShown
                ? "<b>Headset in use:</b> this screen shows what they see        <b>Click a button</b> to do it for them        <b>F1</b> shows every control"
                : "<b>Drag the mouse</b> to look around        <b>Scroll</b> to zoom        <b>Click a button</b> to try it        <b>F1</b> shows every control");
            Vector2 s = HudStyle.Toast.CalcSize(c);
            float w = Mathf.Min(s.x, Screen.width - Margin * 2f);
            Color old = GUI.color;
            GUI.color = new Color(1f, 1f, 1f, Mathf.Clamp01(welcomeSeconds - age));
            GUI.Box(new Rect((Screen.width - w) * 0.5f, bottom - s.y, w, s.y), c, HudStyle.Toast);
            GUI.color = old;
        }

        // ------------------------------------------------------------------ the help card
        // four pages (click a tab, or ← →); each: title, then groups of (heading, column 0/1, key, what...)
        static readonly string[] HelpPageNames = { "BASICS", "SATELLITE", "CAMERA & VIEWS", "HEADSET" };
        static readonly string[][][] HelpPages =
        {
            new[]
            {
                new[] { "LOOK AROUND", "0",
                        "Drag", "look around the satellite",
                        "Scroll", "zoom in and out",
                        "V", "next viewpoint",
                        "F", "back to the first viewpoint",
                        "Z", "the whole Earth (and back)",
                        "L", "Earth below / stars fixed" },
                new[] { "TIME", "0",
                        "Space", "pause / play",
                        "=    -", "faster / slower",
                        ".    ,", "skip / go back 1 minute",
                        "Backspace", "start again" },
                new[] { "THE SCREEN", "1",
                        "Tab", "next page of the control bar",
                        "Shift+Tab", "hide / show the control bar",
                        "H", "status panel (top left)",
                        "M", "data source: Sandbox / Replay / Live link",
                        "F1", "this help",
                        "Esc", "main menu" },
            },
            new[]
            {
                new[] { "SANDBOX: COMMAND IT YOURSELF", "0",
                        "1    2", "open solar panel 1 / 2",
                        "3", "open the antenna",
                        "6", "fold the solar panels",
                        "7", "fold the antenna",
                        "N", "point the camera at Earth",
                        "Y", "point the panels at the Sun",
                        "R", "roll 25 degrees to image",
                        "T", "tumble" },
                new[] { "TEST A FAULT (SANDBOX)", "1",
                        "5", "jam a panel / free it",
                        "4", "jam the antenna / free it" },
                new[] { "LIVE LINK: MISSION CONTROL DECIDES", "1",
                        "1    2", "ask to open solar panel 1 / 2",
                        "3", "ask to open the antenna",
                        "", "the flight director sends or declines it",
                        "", "on 9090: log drawer > VR requests" },
            },
            new[]
            {
                new[] { "SATELLITE CAMERA", "0",
                        "C", "corner picture / full screen / off",
                        "[    ]", "zoom out / in (real view: 29.9°)",
                        "I", "bands: colour / infrared / NDVI",
                        "Shift+C", "real satellite photos on / off",
                        "F12", "hide all panels (for a snip); again: back",
                        "F6", "cinematic: sunrise, orbit, pull-back (35 s)",
                        "B", "camera line and footprint" },
                new[] { "ON THE EARTH", "1",
                        "9", "clouds",
                        "U", "ground stations and coverage",
                        "Shift+O", "the imager's strip on the ground",
                        "O", "orbit path" },
                new[] { "ON THE SATELLITE", "1",
                        "Shift+G", "pointing arrow (what it aims at)",
                        "Shift+P", "power per face, strings",
                        "G", "body axes (X, Y, Z)",
                        "P", "solar panel line" },
            },
            new[]
            {
                new[] { "HEADSET ON, NO CONTROLLERS", "0",
                        "K", "controllers on / off",
                        "Mouse", "follows where you look",
                        "Left click", "press what you look at",
                        "Right click", "open / close the VR menu",
                        "C  (twice)", "the camera fills your view" },
                new[] { "FLY WITH THE KEYS (CONTROLLERS OFF)", "0",
                        "W A S D", "forward, back, sideways",
                        "E    Q", "up / down",
                        "← →  ↑ ↓", "turn / tilt",
                        "Shift ← →", "roll",
                        "X", "level out",
                        "Enter", "flight keys on / off",
                        "", "these keys only fly: everything else",
                        "", "has its own key (F1 shows them all)" },
                new[] { "THE DRAWN LAPTOP", "1",
                        "J", "place it (controllers on its sides)",
                        "Shift+J", "hide / show it",
                        "Ctrl+arrows", "nudge it into place",
                        "Ctrl+J", "typing test to check it lines up" },
                new[] { "WITHOUT A HEADSET", "1",
                        "F9  or  `", "preview what the headset sees (the keys fly there too)" },
            },
        };
        int helpPage;
        readonly Rect[] helpTabs = new Rect[4];   // on screen, for clicks

        void DrawHelp(float u)
        {
            HudStyle.Fill(new Rect(0f, 0f, Screen.width, Screen.height), new Color(0f, 0.01f, 0.03f, 0.8f));

            float cardPad = Mathf.Round(u * 1.6f);
            float keyW = Mathf.Round(u * 7.2f), textW = Mathf.Round(u * 17f), colGap = Mathf.Round(u * 2f);
            float rowH = Mathf.Round(u * 1.5f), groupHead = Mathf.Round(u * 2.1f), groupGap = Mathf.Round(u * 0.9f);
            float titleH = Mathf.Round(u * 2.4f), subH = Mathf.Round(u * 2.2f), tabsH = Mathf.Round(u * 2.6f), footH = Mathf.Round(u * 2.4f);

            // the card is as tall as the tallest page, so it doesn't jump when the page changes
            float bodyH = 0f;
            foreach (string[][] pg in HelpPages)
            {
                float[] ch = new float[2];
                foreach (string[] grp in pg)
                {
                    int col = grp[1][0] - '0';
                    if (ch[col] > 0f) ch[col] += groupGap;
                    ch[col] += groupHead + (grp.Length - 2) / 2 * rowH;
                }
                bodyH = Mathf.Max(bodyH, Mathf.Max(ch[0], ch[1]));
            }
            float w = cardPad * 2f + 2f * (keyW + textW) + colGap;
            float h = cardPad * 2f + titleH + subH + tabsH + bodyH + footH;

            // shrink the whole card if the window is small
            float s = Mathf.Min(1f, Mathf.Min((Screen.width - 24f) / w, (Screen.height - 24f) / h));
            Vector2 centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            Matrix4x4 old = GUI.matrix;
            GUI.matrix = Matrix4x4.TRS(new Vector3(centre.x * (1f - s), centre.y * (1f - s), 0f), Quaternion.identity, new Vector3(s, s, 1f));

            var card = new Rect(centre.x - w * 0.5f, centre.y - h * 0.5f, w, h);
            HudStyle.DrawPanel(card);
            float x0 = card.x + cardPad, y0 = card.y + cardPad;
            GUI.Label(new Rect(x0, y0, w - cardPad * 2f, titleH), HudStyle.Spaced("HOW TO USE THE SIMULATION"), HudStyle.Title);
            var sub = new GUIContent(headsetShown
                ? "Someone is in the headset: this screen shows what they see, and every button and key works for them too."
                : "You are next to the satellite, 500 km above the Earth. Every button on screen does the same as its key.");
            var subStyle = new GUIStyle(HudStyle.Dim);
            subStyle.alignment = TextAnchor.MiddleCenter;
            GUI.Label(new Rect(x0, y0 + titleH, w - cardPad * 2f, subH), sub, subStyle);

            // the page tabs
            Vector2 mouse = HudStyle.Mouse();
            float tabGap = Mathf.Round(u * 0.4f), tabH = Mathf.Round(u * 1.9f);
            float[] tw = new float[HelpPageNames.Length];
            float all = 0f;
            for (int i = 0; i < tw.Length; i++)
            {
                tw[i] = Mathf.Ceil(HudStyle.ButtonWidth(HelpPageNames[i], "") + u * 0.8f);
                all += tw[i] + (i > 0 ? tabGap : 0f);
            }
            float tx = Mathf.Round(centre.x - all * 0.5f), ty = y0 + titleH + subH;
            for (int i = 0; i < tw.Length; i++)
            {
                var r = new Rect(tx, ty, tw[i], tabH);
                // the same rectangle on screen (the card may be shrunk about the centre)
                helpTabs[i] = new Rect(centre.x + (r.x - centre.x) * s, centre.y + (r.y - centre.y) * s, r.width * s, r.height * s);
                HudStyle.DrawButton(r, HelpPageNames[i], "", i == helpPage, helpTabs[i].Contains(mouse));
                tx += tw[i] + tabGap;
            }
            HudStyle.Fill(new Rect(x0, ty + tabsH - Mathf.Round(u * 0.35f), w - cardPad * 2f, 1f), HudStyle.WithAlpha(HudStyle.Accent, 0.35f));

            float[] colY = new float[2];
            float top = ty + tabsH + Mathf.Round(u * 0.3f);
            foreach (string[] rows in HelpPages[helpPage])
            {
                int col = rows[1][0] - '0';
                float x = x0 + col * (keyW + textW + colGap);
                if (colY[col] > 0f) colY[col] += groupGap;
                float y = top + colY[col];
                GUI.Label(new Rect(x, y, keyW + textW, groupHead), rows[0], HudStyle.Header);
                y += groupHead;
                for (int i = 2; i + 1 < rows.Length; i += 2)
                {
                    if (rows[i].Length > 0)
                        GUI.Label(new Rect(x, y, keyW, rowH), "<b><color=" + HudStyle.AccentHex + ">" + rows[i] + "</color></b>", HudStyle.Text);
                    GUI.Label(new Rect(x + keyW, y, textW, rowH), rows[i].Length > 0 ? rows[i + 1] : "<color=" + HudStyle.DimHex + ">" + rows[i + 1] + "</color>", HudStyle.Text);
                    y += rowH;
                }
                colY[col] = y - top;
            }

            var foot = new GUIContent("<b>←  →</b> or click a tab for the other pages.   Click anywhere else, <b>F1</b> or <b>Esc</b> to close.");
            var footStyle = new GUIStyle(HudStyle.Dim);
            footStyle.alignment = TextAnchor.LowerCenter;
            GUI.Label(new Rect(x0, card.yMax - cardPad - footH, w - cardPad * 2f, footH), foot, footStyle);
            GUI.matrix = old;
        }
    }
}
