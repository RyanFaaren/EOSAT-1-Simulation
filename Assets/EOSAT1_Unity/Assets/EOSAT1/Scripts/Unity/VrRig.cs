// EOSAT-1 VR - a light headset rig that needs no extra packages beyond XR Plug-in
// Management + OpenXR: it reads the headset and controllers through UnityEngine.XR.
// Walk around the spacecraft for real (it is life size), or fly with the jetpack.
//
// Left stick   fly forwards / back / sideways   Right stick  left/right snap turn,
//                                                             up/down jetpack up / down
// A            next solar panel / free its jam  B            antenna / free its jam
// X            info pad on/off                  Y            next speed: the computer's steps,
//                                                            0.5x ... 300x, then round again
// Left grip    pause                            MENU (left)  the VR menu: every control
//                                                            explained, and a button for each
// Right trigger body axes                       Left trigger camera line
//   (while the VR menu is open, either trigger presses the button you point at)
// Right grip   whole Earth / back               Right stick click  satellite camera on / off
// Left stick click  orbit path on/off
// Left wrist  turn it towards you, like checking a watch: the info pad pops out of it
// Right wrist the same, while the satellite camera is on: its picture pops out
// The VR menu has a button for everything else the computer can do (every speed, the
// computer's viewpoints, view frame, data source, satellite camera zoom).
// With the controllers switched off (K), you fly with the laptop's keys instead (VrKeyFlight):
// W A S D, E / Q up and down, arrows turn and tilt, Shift + arrows roll, X levels out.
// Commands only act in Sandbox mode; with the simulator they come from mission control.
//
// In the simulation the rig also carries space gloves (VrHands), the VR menu and messages
// (VrMenu), the jetpack (VrJetpack), the info pad on the left wrist (VrWristPad) and the
// satellite camera on the right wrist (VrWristCamera). It adds them by itself at start, so an
// existing scene needs no rebuild. The main menu room uses the same rig with the gloves only.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace Eosat1
{
    public sealed class VrRig : MonoBehaviour
    {
        public EosatApp app;
        public InfoPanel infoPanel;
        [Tooltip("Extra views (whole Earth, satellite camera, orbit path). Found at start if left empty.")]
        public ViewDirector views;
        [Tooltip("Parent of the tracked head and hands; lifted to eye height if the runtime has no floor origin.")]
        public Transform cameraOffset;
        public Transform head;
        public Transform leftHand;
        public Transform rightHand;

        [Tooltip("Walking speed with the left stick where there is no jetpack (the main menu room). In the simulation the jetpack sets the speeds.")]
        public float moveSpeed = 0.7f;
        [Tooltip("Rise / sink speed with the right stick where there is no jetpack. 0 = stay on the floor.")]
        public float verticalSpeed = 0.5f;
        public float snapTurnDegrees = 30f;
        public float fallbackEyeHeight = 1.5f;
        public float deadZone = 0.25f;
        [Tooltip("Show space-suit gloves instead of the plain controller blocks.")]
        public bool spaceGloves = true;

        public VrMenu Menu { get { return menu; } }
        public VrJetpack Jetpack { get { return jetpack; } }
        public VrKeyFlight KeyFlight { get { return keyFlight; } }
        public VrWristPad WristPad { get { return wristPad; } }
        public VrWristCamera WristCamera { get { return wristCamera; } }

        /// <summary>
        /// Does the runtime report the controller's "grip" pose (OpenXR: the handle along Z) rather
        /// than a pose that points forwards? Worked out by comparing it with the aim pose once a
        /// controller is tracked; until then, guessed from the runtime's name.
        /// </summary>
        public bool DevicePoseIsGrip
        {
            get
            {
                if (poseKnown) return poseIsGrip;
                string device = XRSettings.loadedDeviceName;
                return string.IsNullOrEmpty(device) || device.ToLowerInvariant().Contains("openxr");
            }
        }

        sealed class Aim
        {
            public bool Found;
            public float NextLook;
            public InputFeatureUsage<Vector3> Position;
            public InputFeatureUsage<Quaternion> Rotation;
        }

        readonly List<XRInputSubsystem> subsystems = new List<XRInputSubsystem>();
        readonly List<InputFeatureUsage> usages = new List<InputFeatureUsage>();
        readonly Aim aimLeft = new Aim(), aimRight = new Aim();
        VrHands hands;
        VrMenu menu;
        VrJetpack jetpack;
        VrKeyFlight keyFlight;
        VrWristPad wristPad;
        VrWristCamera wristCamera;
        Vector3 homePosition;
        Quaternion homeRotation;
        float nextOriginCheck;
        bool floorConfirmed;
        bool turnLatched;
        bool poseKnown, poseIsGrip;
        bool prevA, prevB, prevX, prevY, prevTrigR, prevTrigL, prevMenu, prevGripL;
        bool prevGripR, prevStickR, prevStickL;
        int viewpoint = -1;

        void Start()
        {
            if (MenuSettings.LaunchedFromMenu) snapTurnDegrees = MenuSettings.SnapTurnDegrees;
            homePosition = transform.position;
            homeRotation = transform.rotation;

            if (spaceGloves && (leftHand != null || rightHand != null))
            {
                hands = GetComponent<VrHands>();
                if (hands == null) hands = gameObject.AddComponent<VrHands>();
                hands.rig = this;
                if (hands.leftHand == null) hands.leftHand = leftHand;
                if (hands.rightHand == null) hands.rightHand = rightHand;
            }
            // the simulation only: the jetpack, and the menu you pull up with the MENU button
            if (app != null)
            {
                jetpack = GetComponent<VrJetpack>();
                if (jetpack == null) jetpack = gameObject.AddComponent<VrJetpack>();
                jetpack.rig = this;
                keyFlight = GetComponent<VrKeyFlight>();
                if (keyFlight == null) keyFlight = gameObject.AddComponent<VrKeyFlight>();
                keyFlight.rig = this;
                menu = GetComponent<VrMenu>();
                if (menu == null) menu = gameObject.AddComponent<VrMenu>();
                menu.rig = this;
                wristPad = GetComponent<VrWristPad>();
                if (wristPad == null) wristPad = gameObject.AddComponent<VrWristPad>();
                wristPad.rig = this;
                wristCamera = GetComponent<VrWristCamera>();
                if (wristCamera == null) wristCamera = gameObject.AddComponent<VrWristCamera>();
                wristCamera.rig = this;
            }
        }

        void OnEnable()
        {
            Application.onBeforeRender += OnBeforeRender;
        }

        void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;
        }

        void Update()
        {
            bool active = VrPreview.Headset;   // a headset, or its view previewed on the laptop (VrPreview, F9)
            bool real = XRSettings.isDeviceActive;
            if (!active) LockMouseToHead(false);
            // Settings > Headset controllers off: the headset only looks around; no gloves, no buttons
            bool controllers = VrPreview.ControllersInUse;
            SetActive(leftHand, real && controllers);
            SetActive(rightHand, real && controllers);
            if (!active)
            {
                floorConfirmed = false;
                return;
            }
            if (real)
            {
                EnsureFloorOrigin();
                UpdatePoses();
            }
            if (!poseKnown)
            {
                // find out which kind of pose the controllers report (the gloves need to know)
                Ray probe;
                if (!TryGetPointerRay(true, out probe)) TryGetPointerRay(false, out probe);
            }
            LockMouseToHead(!controllers);
            if (!controllers)
            {
                // the mouse follows your head: right-click opens the VR menu in front of you,
                // look at a button and left-click to press it
                if (menu != null && !HudStyle.ModalActive)
                {
                    if (InputShim.MouseDown(1)) menu.Toggle();
                    else if (InputShim.MouseDown(0) && menu.IsOpen) menu.ClickWhereLooking();
                }
                // the laptop's keys fly you instead of the sticks (VrKeyFlight); the drawn laptop and
                // its screens hang on the tracking space, so they come along
                if (keyFlight != null) keyFlight.Fly(Time.unscaledDeltaTime);
                else if (jetpack != null && head != null) jetpack.Fly(Vector2.zero, 0f, Time.unscaledDeltaTime);   // coast to a stop
                Buttons(false);   // keeps track of held buttons so switching back on doesn't fire them
                return;
            }
            Locomotion();
            if (keyFlight != null) keyFlight.Settle(Time.unscaledDeltaTime);   // the sticks fly upright
            Buttons(true);
        }

        bool mouseLocked;

        /// <summary>
        /// Controllers off: the laptop's mouse pointer is locked (hidden, in the middle of the window) so
        /// a click can't land on a laptop button you can't see; clicks act where you look instead.
        /// </summary>
        void LockMouseToHead(bool on)
        {
            if (on == mouseLocked) return;
            mouseLocked = on;
            Cursor.lockState = on ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !on;
        }

        void OnDestroy()
        {
            LockMouseToHead(false);
        }

        [BeforeRenderOrder(100)]
        void OnBeforeRender()
        {
            if (XRSettings.isDeviceActive) UpdatePoses();
        }

        static void SetActive(Transform t, bool on)
        {
            if (t != null && t.gameObject.activeSelf != on) t.gameObject.SetActive(on);
        }

        void EnsureFloorOrigin()
        {
            if (floorConfirmed || Time.unscaledTime < nextOriginCheck) return;
            nextOriginCheck = Time.unscaledTime + 1f;
            SubsystemManager.GetSubsystems(subsystems);
            bool floor = false;
            for (int i = 0; i < subsystems.Count; i++)
            {
                XRInputSubsystem s = subsystems[i];
                if (s == null || !s.running) continue;
                if ((s.GetSupportedTrackingOriginModes() & TrackingOriginModeFlags.Floor) != 0)
                {
                    if (s.GetTrackingOriginMode() != TrackingOriginModeFlags.Floor)
                        s.TrySetTrackingOriginMode(TrackingOriginModeFlags.Floor);
                    if (s.GetTrackingOriginMode() == TrackingOriginModeFlags.Floor) floor = true;
                }
            }
            if (cameraOffset != null) cameraOffset.localPosition = new Vector3(0f, floor ? 0f : fallbackEyeHeight, 0f);
            floorConfirmed = floor;
        }

        void UpdatePoses()
        {
            InputDevice hmd = InputDevices.GetDeviceAtXRNode(XRNode.Head);
            if (hmd.isValid && head != null)
            {
                Vector3 p;
                Quaternion q;
                if (hmd.TryGetFeatureValue(CommonUsages.centerEyePosition, out p) ||
                    hmd.TryGetFeatureValue(CommonUsages.devicePosition, out p))
                    head.localPosition = p;
                if (hmd.TryGetFeatureValue(CommonUsages.centerEyeRotation, out q) ||
                    hmd.TryGetFeatureValue(CommonUsages.deviceRotation, out q))
                    head.localRotation = q;
            }
            TrackHand(XRNode.LeftHand, leftHand);
            TrackHand(XRNode.RightHand, rightHand);
        }

        static void TrackHand(XRNode node, Transform t)
        {
            if (t == null) return;
            InputDevice d = InputDevices.GetDeviceAtXRNode(node);
            if (!d.isValid) return;
            Vector3 p;
            Quaternion q;
            if (d.TryGetFeatureValue(CommonUsages.devicePosition, out p)) t.localPosition = p;
            if (d.TryGetFeatureValue(CommonUsages.deviceRotation, out q)) t.localRotation = q;
        }

        // ------------------------------------------------------------------ pointing
        /// <summary>
        /// The ray a controller points along, in world space, for pressing buttons on the VR
        /// menus. Uses the runtime's aim pose when it has one (the direction the controller is
        /// made to point); otherwise the tracked pose's forward direction.
        /// </summary>
        public bool TryGetPointerRay(bool rightSide, out Ray ray)
        {
            ray = new Ray(Vector3.zero, Vector3.forward);
            InputDevice d = InputDevices.GetDeviceAtXRNode(rightSide ? XRNode.RightHand : XRNode.LeftHand);
            if (!d.isValid) return false;
            Vector3 p;
            Quaternion q;
            if (TryAimPose(d, rightSide ? aimRight : aimLeft, out p, out q))
            {
                Transform space = cameraOffset != null ? cameraOffset : transform;
                ray = new Ray(space.TransformPoint(p), space.rotation * q * Vector3.forward);
                return true;
            }
            Transform hand = rightSide ? rightHand : leftHand;
            if (hand == null) return false;
            ray = new Ray(hand.position, hand.forward);
            return true;
        }

        bool TryAimPose(InputDevice d, Aim aim, out Vector3 p, out Quaternion q)
        {
            p = Vector3.zero;
            q = Quaternion.identity;
            if (!aim.Found && Time.unscaledTime >= aim.NextLook)
            {
                // the aim pose has no fixed name in UnityEngine.XR, so look for it among what the controller offers
                aim.NextLook = Time.unscaledTime + 2f;
                usages.Clear();
                if (d.TryGetFeatureUsages(usages))
                {
                    bool hasPosition = false, hasRotation = false;
                    for (int i = 0; i < usages.Count; i++)
                    {
                        string name = usages[i].name;
                        if (string.IsNullOrEmpty(name)) continue;
                        string low = name.ToLowerInvariant();
                        if (low == "pointerposition" && usages[i].type == typeof(Vector3))
                        {
                            aim.Position = new InputFeatureUsage<Vector3>(name);
                            hasPosition = true;
                        }
                        else if (low == "pointerrotation" && usages[i].type == typeof(Quaternion))
                        {
                            aim.Rotation = new InputFeatureUsage<Quaternion>(name);
                            hasRotation = true;
                        }
                    }
                    aim.Found = hasPosition && hasRotation;
                }
            }
            if (!aim.Found) return false;
            if (!d.TryGetFeatureValue(aim.Position, out p) || !d.TryGetFeatureValue(aim.Rotation, out q)) return false;
            // an all-zero rotation means the pose is not tracked yet
            if (q.x * q.x + q.y * q.y + q.z * q.z + q.w * q.w < 0.5f) return false;

            if (!poseKnown)
            {
                // the two poses nearly agree: the tracked pose already points forwards.
                // They differ by a good angle: it is the grip pose (the handle's own axes).
                Quaternion device;
                if (d.TryGetFeatureValue(CommonUsages.deviceRotation, out device) &&
                    device.x * device.x + device.y * device.y + device.z * device.z + device.w * device.w > 0.5f)
                {
                    poseIsGrip = Vector3.Angle(device * Vector3.forward, q * Vector3.forward) > 20f;
                    poseKnown = true;
                }
            }
            return true;
        }

        /// <summary>A short buzz on one controller.</summary>
        public static void Buzz(bool rightSide, float strength, float seconds)
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(rightSide ? XRNode.RightHand : XRNode.LeftHand);
            if (d.isValid) d.SendHapticImpulse(0u, Mathf.Clamp01(strength), seconds);
        }

        // ------------------------------------------------------------------ moving
        /// <summary>Back to where you started, facing the spacecraft.</summary>
        public void ReturnHome()
        {
            transform.SetPositionAndRotation(homePosition, homeRotation);
            if (jetpack != null) jetpack.Stop();
            if (keyFlight != null) keyFlight.Stop();
        }

        /// <summary>The computer's next preset view (its V key), as a place to stand.</summary>
        public void NextViewpoint()
        {
            GoToViewpoint(viewpoint + 1);
        }

        /// <summary>The computer's first preset view (its F key): the angle of the project's reference picture.</summary>
        public void FirstViewpoint()
        {
            GoToViewpoint(0);
        }

        /// <summary>
        /// Stand where the computer's camera would be for preset view 'index' (DesktopControls),
        /// turned to face the spacecraft; your own head still looks up and down. Kept inside the
        /// jetpack's flight zone, clear of its edge grid, so the far views come in a little closer.
        /// </summary>
        public void GoToViewpoint(int index)
        {
            if (head == null || app == null) return;
            int count = DesktopControls.ViewCount;
            if (count <= 0) return;
            viewpoint = ((index % count) + count) % count;
            Vector3 preset = DesktopControls.ViewPreset(viewpoint);
            Vector3 centre = app.space != null ? (app.space.satellite != null ? app.space.satellite.position : app.space.transform.position)
                                               : transform.position;
            Vector3 eye = centre - Quaternion.Euler(preset.y, preset.x, 0f) * Vector3.forward * preset.z;
            if (jetpack != null)
            {
                Vector3 flat = eye - centre;
                flat.y = 0f;
                float maxRadius = Mathf.Max(1f, jetpack.flightRadius - jetpack.edgeWarning - 0.2f);
                if (flat.magnitude > maxRadius) eye = new Vector3(centre.x, eye.y, centre.z) + flat.normalized * maxRadius;
            }

            // turn the rig so the head faces the spacecraft, then move it so the head lands on 'eye'
            Vector3 headLocal = transform.InverseTransformPoint(head.position);
            Vector3 headForward = transform.InverseTransformDirection(head.forward);
            float headYaw = Mathf.Atan2(headForward.x, headForward.z) * Mathf.Rad2Deg;
            Vector3 toCentre = centre - eye;
            toCentre.y = 0f;
            float wantYaw = toCentre.sqrMagnitude > 1e-6f ? Mathf.Atan2(toCentre.x, toCentre.z) * Mathf.Rad2Deg : preset.x;
            Quaternion turn = Quaternion.Euler(0f, wantYaw - headYaw, 0f);
            Vector3 position = eye - turn * headLocal;
            if (jetpack != null)
                position.y = Mathf.Clamp(position.y, jetpack.flightFloor + jetpack.edgeWarning, jetpack.flightCeiling - jetpack.edgeWarning);
            transform.SetPositionAndRotation(position, turn);
            if (jetpack != null) jetpack.Stop();
            if (keyFlight != null) keyFlight.Stop();
            app.Say("Viewpoint " + (viewpoint + 1) + " of " + count + ": " + DesktopControls.ViewName(viewpoint));
        }

        void Locomotion()
        {
            InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            float dt = Time.unscaledDeltaTime;
            Vector2 stick;
            Vector2 move = Vector2.zero;
            float climb = 0f;
            if (left.isValid && left.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick) && stick.magnitude > deadZone)
                move = stick;
            if (right.isValid && right.TryGetFeatureValue(CommonUsages.primary2DAxis, out stick))
            {
                if (Mathf.Abs(stick.x) > 0.7f)
                {
                    if (!turnLatched && head != null)
                    {
                        transform.RotateAround(head.position, Vector3.up, Mathf.Sign(stick.x) * snapTurnDegrees);
                        turnLatched = true;
                    }
                }
                else if (Mathf.Abs(stick.x) < 0.3f)
                {
                    turnLatched = false;
                }
                if (Mathf.Abs(stick.y) > deadZone && Mathf.Abs(stick.x) < 0.5f) climb = stick.y;
            }
            if (head == null) return;

            if (jetpack != null)
            {
                jetpack.Fly(move, climb, dt);
                return;
            }
            // no jetpack (the main menu room): plain walking
            Vector3 fwd = head.forward;
            fwd.y = 0f;
            if (fwd.sqrMagnitude < 1e-4f) fwd = transform.forward;
            fwd.Normalize();
            Vector3 side = Vector3.Cross(Vector3.up, fwd);
            Vector3 pos = transform.position + (fwd * move.y + side * move.x) * moveSpeed * dt;
            if (verticalSpeed > 0f) pos.y = Mathf.Clamp(pos.y + climb * verticalSpeed * dt, -3f, 3f);
            transform.position = pos;
        }

        // ------------------------------------------------------------------ buttons
        void Buttons(bool act)
        {
            InputDevice left = InputDevices.GetDeviceAtXRNode(XRNode.LeftHand);
            InputDevice right = InputDevices.GetDeviceAtXRNode(XRNode.RightHand);
            bool a = Pressed(right, CommonUsages.primaryButton, ref prevA);
            bool b = Pressed(right, CommonUsages.secondaryButton, ref prevB);
            bool x = Pressed(left, CommonUsages.primaryButton, ref prevX);
            bool y = Pressed(left, CommonUsages.secondaryButton, ref prevY);
            bool triggerR = Pressed(right, CommonUsages.triggerButton, ref prevTrigR);
            bool triggerL = Pressed(left, CommonUsages.triggerButton, ref prevTrigL);
            bool menuButton = Pressed(left, CommonUsages.menuButton, ref prevMenu);
            bool gripL = Pressed(left, CommonUsages.gripButton, ref prevGripL);
            bool gripR = Pressed(right, CommonUsages.gripButton, ref prevGripR);
            bool stickR = Pressed(right, CommonUsages.primary2DAxisClick, ref prevStickR);
            bool stickL = Pressed(left, CommonUsages.primary2DAxisClick, ref prevStickL);
            if (!act) return;

            if (menuButton && menu != null) menu.Toggle();
            if (menu != null && menu.IsOpen)
            {
                // the triggers press the button you point at
                if (triggerR) menu.Click(true);
                else if (triggerL) menu.Click(false);
            }
            else if (app != null)
            {
                if (triggerR)
                {
                    if (views != null) views.ToggleBodyAxes();
                    else app.ToggleAxes();
                }
                if (triggerL)
                {
                    if (views != null) views.ToggleCameraLine();
                    else app.ToggleBoresight();
                }
            }

            if (a && app != null) app.DeployNextWing();
            if (b && app != null) app.DeployAntennaOrClearJam();
            if (x && infoPanel != null)
            {
                infoPanel.ToggleHeadset();   // the laptop's status panel has its own switch (H)
                if (app != null)
                {
                    if (wristPad != null && wristPad.isActiveAndEnabled)
                        app.Say(infoPanel.showInHeadset ? "Info pad on: look at your left wrist, like checking a watch"
                                                        : "Info pad off (X turns it back on)");
                    else
                        app.Say(infoPanel.showInHeadset ? "Status panel: on your left controller" : "Status panel hidden");
                }
            }
            if (y && app != null) app.CycleSpeed();
            if (gripL && app != null) app.TogglePause();
            if (gripR && views != null && !SpeedSlider.HoldsRightGrip) views.ToggleOverview();   // not while sliding the speed bar
            if (stickR && views != null) views.CycleSatCamera();
            if (stickL && views != null) views.TogglePath();
        }

        static bool Pressed(InputDevice d, InputFeatureUsage<bool> usage, ref bool previous)
        {
            bool now = false;
            bool value;
            if (d.isValid && d.TryGetFeatureValue(usage, out value)) now = value;
            bool edge = now && !previous;
            previous = now;
            if (edge) d.SendHapticImpulse(0u, 0.35f, 0.05f);
            return edge;
        }
    }
}
