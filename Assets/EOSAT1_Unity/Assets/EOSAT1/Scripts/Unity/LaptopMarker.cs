// EOSAT-1 VR - shows where the real laptop (a Lenovo Legion 7, 16") and its keyboard are while
// you wear the headset, so you can find the keys without taking it off.
//
// Setting it (J), best first:
//   1. Lay one controller flat on the desk against each side of the laptop, level with the
//      keyboard's middle row (A S D F ...), and press J. The spot and the angle come from the two
//      controllers, so the drawn keyboard sits on the real one.
//   2. One controller: against the left side, J; then against the right side, J.
//   3. No controller on the desk: sit at the laptop, look at its screen, J. A guess from your head.
//   Shift + J hides / shows it.
//   Fine-tuning, if the drawn keys sit a little off the real ones:
//     Ctrl + arrows            move it left / right / away / towards you
//     Ctrl + Shift + up/down   raise / lower it
//     Ctrl + [ ]               turn it
//   Hold for longer moves; it is saved when you let go.
//   Ctrl + J   the keyboard test: a drawn key flashes, you press the real key under that spot,
//              five times (G, Q, P, Z, M). Keys you hit instead show which way the drawing is
//              off; at the end it says how many matched and moves the drawing to correct it.
//              Ctrl + J again stops it. While it runs, the keys do nothing else.
//
// With the headset controllers switched off (K), the headset's screens appear on this laptop
// instead of on your hands: the satellite camera on its screen, the VR menu (right-click) over
// it, and the status panel standing beside it on the left, like a second monitor. And you fly
// with its keys (VrKeyFlight): W A S D, E / Q up and down, arrows turn and tilt, Shift + arrows
// roll, X levels out, Enter switches the flight keys on and off.
//
// What you see: the laptop in the VR menu's style, a see-through navy deck and lid with glowing
// cyan rims, and its keyboard drawn on the deck as rounded keys, every one labelled, the keys
// the simulation uses lit up in cyan and the flight keys in amber while they fly you. Any key
// you press glows white on the drawing while you hold it, so you can tell where your fingers
// are. Its screen shows the flight keys on a card on the left, where you are on a card on the
// right (height and distance against the satellite, tilt and roll, and a horizon like an
// aircraft's), and the mission's name in the middle until the satellite camera's picture goes
// there. The status panel beside it gets a second screen's frame and foot. It all hangs on the
// headset's tracking space (the room), not on the virtual world, so it stays on the real laptop
// however you fly, turn or jump between viewpoints. Remembered between runs (menu room and
// simulation alike). If you recentre the headset (hold the Meta button), press J again.
//
// The layout is the Legion 7 16" family's: main keys, short right Shift with the up arrow beside
// it, the arrows under it, and a number pad. Generations differ in small details (the top row's
// right end, the arrows' exact place), so a key or two may be off by a little.
// Adds itself to the scene's VR rig at runtime, like the speed slider.
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.XR;

namespace Eosat1
{
    public sealed class LaptopMarker : MonoBehaviour
    {
        public VrRig rig;
        public Color color = new Color(0.3f, 0.95f, 1f, 1f);
        [Tooltip("Where the keyboard is from your eyes when you sit at the laptop looking at its screen, metres: ahead, then down (the guess used with no controller).")]
        public float keyboardAhead = 0.38f, keyboardBelow = 0.45f;
        [Tooltip("Legion 7 16\": width x depth of the base, height of the lid, metres.")]
        public Vector3 laptopSize = new Vector3(0.358f, 0.262f, 0.24f);
        [Tooltip("How far the keyboard's top is below a controller's tracked point when the controller lies flat on the desk beside the laptop, metres.")]
        public float besideDrop = 0.01f;

        const string KeyPose = "eosat1.vr.laptopPose";     // x y z yaw, in tracking space
        const string KeyHidden = "eosat1.vr.laptopHidden";

        Transform marker;
        Transform screenAnchor, sideAnchor;
        Material mat;

        /// <summary>The laptop marker of the scene (null until the VR rig has one).</summary>
        public static LaptopMarker Current { get; private set; }

        /// <summary>
        /// Where the headset's screens go when the controllers are off: 'screen' is the middle of the
        /// drawn laptop's screen, 'side' a spot beside it on the left. Both face you (their forward
        /// points away from you, into the screen). False while the laptop isn't set, is hidden
        /// (Shift + J), or no headset is in use.
        /// </summary>
        public bool TryGetAnchors(out Transform screen, out Transform side)
        {
            screen = screenAnchor;
            side = sideAnchor;
            return marker != null && marker.gameObject.activeInHierarchy && screen != null && side != null;
        }

        /// <summary>Usable size of the laptop's display, metres (a Legion 7 16": 16:10, about 34.5 x 21.5 cm).</summary>
        public static readonly Vector2 DisplaySize = new Vector2(0.345f, 0.215f);

        /// <summary>
        /// The way you face when you sit at the laptop, in the headset's tracking space (the room):
        /// straight ahead in the headset preview, the laptop's own heading once it is set (J).
        /// False while it isn't known. VrKeyFlight flies you along it.
        /// </summary>
        public bool TryGetFacing(out Quaternion facing)
        {
            if (VrPreview.Active)
            {
                facing = Quaternion.identity;
                return true;
            }
            facing = Quaternion.Euler(0f, poseYaw, 0f);
            return hasPose;
        }

        void OnEnable()
        {
            Current = this;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
        }
        Material[] keyMats;

        bool hasPose;
        Vector3 posePosition;   // the middle of the keyboard, on its middle row (A S D F ...)
        float poseYaw;

        // fine-tuning (Ctrl + arrows): unsaved changes, and whether the how-to has been shown
        bool nudged, nudgeHintShown;
        const float NudgeSpeed = 0.02f;      // metres per second while a key is held
        const float NudgeTurnSpeed = 4f;     // degrees per second
        const float NudgeStep = 0.002f;      // the first, single step of a press: 2 mm
        const float NudgeTurnStep = 0.25f;   // and a quarter of a degree

        // the keyboard test (Ctrl + J)
        static readonly string[] TestKeys = { "G", "Q", "P", "Z", "M" };   // the middle, then the four corners of the letters
        bool testing;
        int testIndex;
        readonly List<Vector2> testTargets = new List<Vector2>();   // where each target key is (x along the rows, z away)
        readonly List<Vector2> testErrors = new List<Vector2>();    // pressed key minus target key, metres
        readonly Dictionary<string, Renderer> keyQuads = new Dictionary<string, Renderer>();
        // pressed keys glow on the drawing: which drawn key each real key is, its own colour, and until when it glows
        readonly List<KeyValuePair<KeyCap, Renderer>> quadsInOrder = new List<KeyValuePair<KeyCap, Renderer>>();
        readonly List<KeyValuePair<KeyCode, Renderer>> pressTargets = new List<KeyValuePair<KeyCode, Renderer>>();
        readonly Dictionary<Renderer, Material> restMaterial = new Dictionary<Renderer, Material>();
        readonly Dictionary<Renderer, float> glowUntil = new Dictionary<Renderer, float>();
        readonly List<Renderer> glowDone = new List<Renderer>();
        Material pressMat;
        const float GlowAfterRelease = 0.12f;   // seconds a key keeps glowing after you let go
        Material flashMat;
        TextMesh testText;
        Renderer flashing;
        Material flashingWas;

        // the keys the test can recognise, with their labels on the drawn keyboard
        static readonly KeyValuePair<KeyCode, string>[] Recognised = BuildRecognised();

        static KeyValuePair<KeyCode, string>[] BuildRecognised()
        {
            var list = new List<KeyValuePair<KeyCode, string>>();
            for (KeyCode k = KeyCode.A; k <= KeyCode.Z; k++) list.Add(new KeyValuePair<KeyCode, string>(k, ((char)('A' + (k - KeyCode.A))).ToString()));
            for (int d = 0; d <= 9; d++) list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Alpha0 + d, d.ToString()));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Space, "Space"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Tab, "Tab"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Backspace, "Bksp"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Return, "Enter"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Minus, "-"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Equals, "="));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Comma, ","));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Period, "."));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.LeftBracket, "["));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.RightBracket, "]"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.Home, "Home"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.LeftArrow, "\u2190"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.RightArrow, "\u2192"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.UpArrow, "\u2191"));
            list.Add(new KeyValuePair<KeyCode, string>(KeyCode.DownArrow, "\u2193"));
            return list.ToArray();
        }

        /// <summary>The main-key cap with this label (not the number pad's), if the layout has one.</summary>
        static bool FindCap(string label, out KeyCap cap)
        {
            foreach (KeyCap k in Layout())
                if (k.Label == label && !k.Pad)
                {
                    cap = k;
                    return true;
                }
            cap = default(KeyCap);
            return false;
        }

        // one controller: the first press waits here for the second
        bool waitingForRight;
        Vector3 leftSide;
        float leftSideTime;

        // ------------------------------------------------------------------ adding itself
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
            VrRig r = FindAnyObjectByType<VrRig>();
            if (r == null || r.GetComponent<LaptopMarker>() != null) return;
            r.gameObject.AddComponent<LaptopMarker>().rig = r;
        }

        // ------------------------------------------------------------------ setting and remembering
        void Start()
        {
            string saved = PlayerPrefs.GetString(KeyPose, "");
            string[] p = saved.Split(' ');
            float x, y, z, yaw;
            if (p.Length == 4 && Parse(p[0], out x) && Parse(p[1], out y) && Parse(p[2], out z) && Parse(p[3], out yaw))
            {
                posePosition = new Vector3(x, y, z);
                poseYaw = yaw;
                hasPose = true;
            }
        }

        static bool Parse(string s, out float v)
        {
            return float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v);
        }

        Transform Room
        {
            get { return rig == null ? null : (rig.cameraOffset != null ? rig.cameraOffset : rig.transform); }
        }

        void SetHere()
        {
            Transform room = Room;
            if (room == null || rig.head == null) return;
            Vector3 eyes = room.InverseTransformPoint(rig.head.position);
            Vector3 fwd = Flat(room.InverseTransformDirection(rig.head.forward));
            if (fwd.sqrMagnitude < 1e-4f) fwd = Vector3.forward;
            fwd.Normalize();
            Vector3 guess = eyes + fwd * keyboardAhead + Vector3.down * keyboardBelow;

            // controllers lying on the desk around where the laptop should be
            var onDesk = new List<Vector3>();
            foreach (XRNode node in new[] { XRNode.LeftHand, XRNode.RightHand })
            {
                InputDevice dev = InputDevices.GetDeviceAtXRNode(node);
                Vector3 cp;
                bool tracked;
                if (!dev.isValid || !dev.TryGetFeatureValue(CommonUsages.devicePosition, out cp)) continue;
                if (dev.TryGetFeatureValue(CommonUsages.isTracked, out tracked) && !tracked) continue;
                if (cp.y > eyes.y - 0.2f) continue;                  // in a hand near the face, not on the desk
                if (Vector3.Distance(cp, guess) > 0.7f) continue;    // somewhere else in the room
                onDesk.Add(cp);
            }

            if (onDesk.Count == 2 && Flat(onDesk[1] - onDesk[0]).magnitude > 0.2f)
            {
                FitSides(onDesk[0], onDesk[1], fwd);
                waitingForRight = false;
                Save("Laptop set from the controllers on each side. If the keys sit a little off, fine-tune with Ctrl + arrows");
                return;
            }
            if (onDesk.Count >= 1)
            {
                Vector3 c = onDesk[0];
                if (onDesk.Count == 2 && Vector3.Distance(onDesk[1], guess) < Vector3.Distance(c, guess)) c = onDesk[1];
                if (waitingForRight && Time.unscaledTime - leftSideTime < 90f && Flat(c - leftSide).magnitude > 0.2f)
                {
                    waitingForRight = false;
                    FitSides(leftSide, c, fwd);
                    Save("Laptop set from both sides. If the keys sit a little off, fine-tune with Ctrl + arrows");
                    return;
                }
                waitingForRight = true;
                leftSide = c;
                leftSideTime = Time.unscaledTime;
                Say("One side noted. Now lay the controller against the OTHER side of the laptop, level with the A S D F row, and press J");
                return;
            }

            // no controller on the desk: a guess from the head
            waitingForRight = false;
            posePosition = guess;
            poseYaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg;
            Save("Laptop marked from where you sit (a guess). Lay a controller against each side and press J, or fine-tune with Ctrl + arrows");
        }

        /// <summary>
        /// Ctrl + arrows (and Ctrl + Shift + up/down, Ctrl + [ ]) move the drawn laptop a little at a
        /// time, along its own rows, so the drawn keys can be laid exactly on the real ones.
        /// A tap moves 2 mm (or a quarter degree); holding keeps going.
        /// </summary>
        void Nudge()
        {
            if (!InputShim.Ctrl)
            {
                if (nudged)
                {
                    nudged = false;
                    Save("Keyboard position saved");
                }
                return;
            }
            bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
            float dt = Time.unscaledDeltaTime;
            Quaternion yaw = Quaternion.Euler(0f, poseYaw, 0f);
            Vector3 across = yaw * Vector3.right, ahead = yaw * Vector3.forward;
            Vector3 move = Vector3.zero;
            float turn = 0f;

            move += across * Axis(KeyCode.RightArrow, KeyCode.LeftArrow, NudgeStep, NudgeSpeed * dt);
            float upDown = Axis(KeyCode.UpArrow, KeyCode.DownArrow, NudgeStep, NudgeSpeed * dt);
            if (shift) move += Vector3.up * upDown;
            else move += ahead * upDown;
            turn += Axis(KeyCode.RightBracket, KeyCode.LeftBracket, NudgeTurnStep, NudgeTurnSpeed * dt);

            if (move.sqrMagnitude < 1e-12f && Mathf.Abs(turn) < 1e-6f) return;
            if (Mathf.Abs(turn) > 0f)
            {
                // turn about the keyboard's middle, so it doesn't swing away
                poseYaw = Mathf.Repeat(poseYaw + turn + 180f, 360f) - 180f;
            }
            posePosition += move;
            hasPose = true;
            nudged = true;
            if (!nudgeHintShown)
            {
                nudgeHintShown = true;
                Say("Moving the keyboard: Ctrl + arrows, Ctrl + Shift + up/down for height, Ctrl + [ ] to turn. Let go of Ctrl to save");
            }
        }

        // ------------------------------------------------------------------ pressed keys glow
        /// <summary>Which drawn key each real key lights: the main keys by label, and the two-of-a-kind ones by side.</summary>
        void BuildPressTargets()
        {
            pressTargets.Clear();
            foreach (KeyValuePair<KeyCode, string> k in Recognised)
            {
                Renderer r;
                if (keyQuads.TryGetValue(k.Value, out r) && r != null) pressTargets.Add(new KeyValuePair<KeyCode, Renderer>(k.Key, r));
            }
            AddNth(KeyCode.LeftShift, "Shift", 0, false);
            AddNth(KeyCode.RightShift, "Shift", 1, false);
            AddNth(KeyCode.LeftControl, "Ctrl", 0, false);
            AddNth(KeyCode.RightControl, "Ctrl", 1, false);
            AddNth(KeyCode.KeypadPlus, "+", 0, true);
            AddNth(KeyCode.KeypadMinus, "\u2212", 0, true);
        }

        void AddNth(KeyCode code, string label, int nth, bool pad)
        {
            int seen = 0;
            foreach (KeyValuePair<KeyCap, Renderer> q in quadsInOrder)
            {
                if (q.Key.Label != label || q.Key.Pad != pad) continue;
                if (seen++ == nth)
                {
                    pressTargets.Add(new KeyValuePair<KeyCode, Renderer>(code, q.Value));
                    return;
                }
            }
        }

        /// <summary>Held keys glow white on the drawing (and a moment after you let go).</summary>
        void GlowPressedKeys()
        {
            if (pressMat == null) return;
            float now = Time.unscaledTime;
            foreach (KeyValuePair<KeyCode, Renderer> t in pressTargets)
            {
                if (!InputShim.Held(t.Key)) continue;
                glowUntil[t.Value] = now + GlowAfterRelease;
                if (t.Value.sharedMaterial != pressMat) t.Value.sharedMaterial = pressMat;
            }
            glowDone.Clear();
            foreach (KeyValuePair<Renderer, float> g in glowUntil)
                if (now >= g.Value) glowDone.Add(g.Key);
            foreach (Renderer r in glowDone)
            {
                glowUntil.Remove(r);
                Material rest;
                if (r != null && restMaterial.TryGetValue(r, out rest)) r.sharedMaterial = rest;
            }
        }

        void ClearGlow()
        {
            foreach (KeyValuePair<Renderer, float> g in glowUntil)
            {
                Material rest;
                if (g.Key != null && restMaterial.TryGetValue(g.Key, out rest)) g.Key.sharedMaterial = rest;
            }
            glowUntil.Clear();
        }

        // ------------------------------------------------------------------ the keyboard test
        void StartTest()
        {
            if (marker == null) Build();
            if (marker == null) return;
            ClearGlow();
            LightFlyKeys(false);   // the test's flashing key against the plain keys
            testing = true;
            testIndex = 0;
            testTargets.Clear();
            testErrors.Clear();
            HudStyle.MarkModal();   // from now on the keys only answer the test
            ShowTarget();
            Say("Keyboard test: press the real key under the flashing drawn key (Ctrl + J stops)");
        }

        void StopTest(string message)
        {
            testing = false;
            Unflash();
            if (testText != null) testText.gameObject.SetActive(false);
            if (message != null) Say(message);
        }

        void ShowTarget()
        {
            Unflash();
            string key = TestKeys[testIndex];
            Renderer r;
            if (keyQuads.TryGetValue(key, out r) && r != null)
            {
                flashing = r;
                flashingWas = r.sharedMaterial;
            }
            if (testText != null)
            {
                testText.text = "KEYBOARD TEST  " + (testIndex + 1) + " / " + TestKeys.Length +
                                "\nput a finger on the flashing key and press it     (Ctrl + J stops)";
                testText.gameObject.SetActive(true);
            }
        }

        void Unflash()
        {
            if (flashing != null && flashingWas != null) flashing.sharedMaterial = flashingWas;
            flashing = null;
            flashingWas = null;
        }

        void UpdateTest()
        {
            HudStyle.MarkModal();   // every frame: the simulation's own keys wait
            if (flashing != null && flashMat != null)
                flashing.sharedMaterial = (Mathf.Repeat(Time.unscaledTime, 0.5f) < 0.3f) ? flashMat : flashingWas;

            string pressed = null;
            foreach (KeyValuePair<KeyCode, string> k in Recognised)
                if (InputShim.Down(k.Key))
                {
                    pressed = k.Value;
                    break;
                }
            if (pressed == null) return;

            KeyCap target, hit;
            if (!FindCap(TestKeys[testIndex], out target)) return;
            if (!FindCap(pressed, out hit))
            {
                Say("That key isn't on the drawn keyboard: try the flashing key again");
                return;
            }
            var error = new Vector2(hit.X - target.X, hit.Z - target.Z);
            if (error.magnitude > 4.5f * Pitch)
            {
                Say("That was " + pressed + ", far from the flashing key. Try again: rest a finger on the flashing key first");
                return;
            }
            testTargets.Add(new Vector2(target.X, target.Z));
            testErrors.Add(error);
            testIndex++;
            if (testIndex < TestKeys.Length)
            {
                Say(pressed == TestKeys[testIndex - 1] ? "Right key" : "You pressed " + pressed + " (wanted " + TestKeys[testIndex - 1] + ")");
                ShowTarget();
                return;
            }
            FinishTest();
        }

        /// <summary>
        /// Every miss says where the real keyboard is under the drawn one: at the drawn target the
        /// real key was 'pressed', so the real keyboard sits at minus the error. Move the drawing by
        /// the average of that, and turn it by how the front/back errors change from left to right.
        /// </summary>
        void FinishTest()
        {
            testing = false;
            Unflash();
            if (testText != null) testText.gameObject.SetActive(false);
            int n = testErrors.Count, matched = 0;
            float ex = 0f, ez = 0f, mx = 0f;
            for (int i = 0; i < n; i++)
            {
                if (testErrors[i].magnitude < 0.5f * Pitch) matched++;
                ex += testErrors[i].x;
                ez += testErrors[i].y;
                mx += testTargets[i].x;
            }
            if (n == 0) return;
            ex /= n;
            ez /= n;
            mx /= n;
            if (matched == n)
            {
                Say("Keyboard test: " + matched + " of " + n + " keys matched. It's lined up");
                return;
            }
            // the turn: fit the front/back error against where the key is along the rows
            float sxx = 0f, sxz = 0f;
            for (int i = 0; i < n; i++)
            {
                float dx = testTargets[i].x - mx;
                sxx += dx * dx;
                sxz += dx * (testErrors[i].y - ez);
            }
            float turnDeg = 0f;
            if (sxx > 1e-4f)
            {
                float slope = -sxz / sxx;   // how the real keyboard's rows run, in the drawing's frame
                turnDeg = -Mathf.Atan(slope) * Mathf.Rad2Deg;
                if (Mathf.Abs(turnDeg) < 0.5f) turnDeg = 0f;
            }
            Quaternion yaw = Quaternion.Euler(0f, poseYaw, 0f);
            posePosition += yaw * new Vector3(-ex, 0f, -ez);
            poseYaw = Mathf.Repeat(poseYaw + turnDeg + 180f, 360f) - 180f;
            string move = "";
            if (Mathf.Abs(ex) > 0.001f) move += Mathf.Abs(ex * 1000f).ToString("0") + " mm " + (ex > 0f ? "left" : "right");
            if (Mathf.Abs(ez) > 0.001f) move += (move.Length > 0 ? ", " : "") + Mathf.Abs(ez * 1000f).ToString("0") + " mm " + (ez > 0f ? "towards you" : "away");
            if (turnDeg != 0f) move += (move.Length > 0 ? ", " : "") + "turned " + Mathf.Abs(turnDeg).ToString("0.0") + " degrees";
            Save("Keyboard test: " + matched + " of " + n + " keys matched. Moved the drawing " + move + ". Ctrl + J tests it again");
        }

        /// <summary>+1 / -1 keys: a single step on the press, then steady movement while held.</summary>
        static float Axis(KeyCode plus, KeyCode minus, float step, float held)
        {
            float v = 0f;
            if (InputShim.Down(plus)) v += step;
            else if (InputShim.Held(plus)) v += held;
            if (InputShim.Down(minus)) v -= step;
            else if (InputShim.Held(minus)) v -= held;
            return v;
        }

        static Vector3 Flat(Vector3 v)
        {
            v.y = 0f;
            return v;
        }

        /// <summary>
        /// The laptop between two controllers lying against its sides, level with the middle row:
        /// the middle of the keyboard is halfway between them, and the line between them runs along
        /// its rows. Which one is left doesn't matter; the keyboard faces the way you are facing.
        /// </summary>
        void FitSides(Vector3 a, Vector3 b, Vector3 facing)
        {
            Vector3 across = Flat(b - a).normalized;
            if (Vector3.Dot(across, Vector3.Cross(Vector3.up, facing)) < 0f) across = -across;   // left to right as you sit
            Vector3 ahead = Vector3.Cross(across, Vector3.up);   // away from you, along the desk
            posePosition = (a + b) * 0.5f + Vector3.down * besideDrop;
            poseYaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
        }

        void Save(string message)
        {
            hasPose = true;
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            PlayerPrefs.SetString(KeyPose, posePosition.x.ToString("0.####", inv) + " " + posePosition.y.ToString("0.####", inv) + " " +
                                           posePosition.z.ToString("0.####", inv) + " " + poseYaw.ToString("0.##", inv));
            PlayerPrefs.SetInt(KeyHidden, 0);
            PlayerPrefs.Save();
            Say(message);
        }

        void Say(string message)
        {
            EosatApp app = rig != null ? rig.app : null;
            if (app != null) app.Say(message);
            else Debug.Log("EOSAT-1: " + message);
        }

        // ------------------------------------------------------------------ every frame
        void Update()
        {
            bool headset = VrPreview.Headset;
            bool preview = VrPreview.Active;
            if (preview)
            {
                if (testing) StopTest(null);
            }
            else if (headset && InputShim.Ctrl && InputShim.Down(KeyCode.J))
            {
                if (testing) StopTest("Keyboard test stopped");
                else if (hasPose && PlayerPrefs.GetInt(KeyHidden, 0) == 0) StartTest();
                else Say("Set the laptop first (J), then Ctrl + J tests it");
            }
            else if (testing)
            {
                if (!headset) StopTest(null);
                else UpdateTest();
            }
            else if (headset && !HudStyle.ModalActive && InputShim.Down(KeyCode.J))
            {
                bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
                if (!shift) SetHere();
                else if (hasPose)
                {
                    bool hide = PlayerPrefs.GetInt(KeyHidden, 0) == 0;
                    PlayerPrefs.SetInt(KeyHidden, hide ? 1 : 0);
                    PlayerPrefs.Save();
                    Say(hide ? "Laptop keyboard hidden (Shift + J shows it)" : "Laptop keyboard shown");
                }
                else Say("No laptop set yet: lay a controller against each side of it and press J");
            }

            if (headset && hasPose && !testing && !preview && !HudStyle.ModalActive) Nudge();

            bool show = headset && (hasPose || preview) && PlayerPrefs.GetInt(KeyHidden, 0) == 0 && Room != null;
            if (show && marker == null) Build();
            if (marker == null) return;
            if (marker.gameObject.activeSelf != show) marker.gameObject.SetActive(show);
            if (!show) return;
            if (marker.parent != Room) marker.SetParent(Room, false);
            if (testing) ClearGlow();
            else GlowPressedKeys();
            if (preview && VrPreview.Current != null)
            {
                // previewing on the laptop: where a seated person's keyboard would be, straight ahead
                marker.localPosition = VrPreview.Current.EyeLocal + new Vector3(0f, -keyboardBelow, keyboardAhead);
                marker.localRotation = Quaternion.identity;
            }
            else
            {
                marker.localPosition = posePosition;
                marker.localRotation = Quaternion.Euler(0f, poseYaw, 0f);
            }
            UpdateLook();
        }

        // ------------------------------------------------------------------ the Legion 7 keyboard
        // Key pitch (a key and its gap) on the Legion's TrueStrike keyboard, and its number pad's narrower keys.
        const float Pitch = 0.0185f;
        const float PadKey = 0.85f;    // number pad key width, in keys
        const float PadGap = 0.3f;     // gap between the main keys and the number pad, in keys
        const float TotalKeys = 15f + PadGap + 4f * PadKey;   // 18.7 keys wide

        // back row first: label, width in keys. "" draws nothing (the space under a tall key). "|" = the gap.
        static readonly string[][] Rows =
        {
            new[] { "Esc", "1", "F1", "1", "F2", "1", "F3", "1", "F4", "1", "F5", "1", "F6", "1", "F7", "1", "F8", "1", "F9", "1", "F10", "1", "F11", "1", "F12", "1",
                    "PrtSc", "1", "Ins", "1", "Del", "1", "Home", "0.9", "End", "0.9", "PgUp", "0.9" },
            new[] { "`", "1", "1", "1", "2", "1", "3", "1", "4", "1", "5", "1", "6", "1", "7", "1", "8", "1", "9", "1", "0", "1", "-", "1", "=", "1", "Bksp", "2",
                    "|", "0.3", "Num", "0.85", "/", "0.85", "*", "0.85", "−", "0.85" },
            new[] { "Tab", "1.5", "Q", "1", "W", "1", "E", "1", "R", "1", "T", "1", "Y", "1", "U", "1", "I", "1", "O", "1", "P", "1", "[", "1", "]", "1", "\\", "1.5",
                    "|", "0.3", "7", "0.85", "8", "0.85", "9", "0.85", "+", "0.85" },
            new[] { "Caps", "1.75", "A", "1", "S", "1", "D", "1", "F", "1", "G", "1", "H", "1", "J", "1", "K", "1", "L", "1", ";", "1", "'", "1", "Enter", "2.25",
                    "|", "0.3", "4", "0.85", "5", "0.85", "6", "0.85", "", "0.85" },
            new[] { "Shift", "2.25", "Z", "1", "X", "1", "C", "1", "V", "1", "B", "1", "N", "1", "M", "1", ",", "1", ".", "1", "/", "1", "Shift", "0.75", "↑", "1", "", "1",
                    "|", "0.3", "1", "0.85", "2", "0.85", "3", "0.85", "Ent", "0.85" },
            new[] { "Ctrl", "1.25", "Fn", "1", "Win", "1", "Alt", "1", "Space", "5.25", "Alt", "1", "Ctrl", "1.5", "←", "1", "↓", "1", "→", "1",
                    "|", "0.3", "0", "1.7", ".", "0.85", "", "0.85" },
        };

        // the keys that do something in the simulation (the number pad's + and - change the speed too)
        // (Enter switches the headset's flight keys; they light up in amber while they fly, see FlyLabels)
        const string Used = " Esc F1 ` Home E 1 2 3 4 5 6 7 - = Bksp Tab R T U I O P [ ] S F G H J K L Z X C V B N M , . Shift Ctrl Space Enter ← → ↑ ↓ + − ";

        struct KeyCap
        {
            public string Label;
            public float X, Z, Width, Depth;   // metres, from the middle of the keyboard's middle row
            public bool Used;
            public bool Pad;
        }

        static List<KeyCap> layout;

        static List<KeyCap> Layout()
        {
            if (layout != null) return layout;
            layout = new List<KeyCap>();
            for (int r = 0; r < Rows.Length; r++)
            {
                // the middle row (r = 3, A S D F ...) sits on the origin; the short top row hugs the number row
                float z = (3 - r) * Pitch;
                float depth = Pitch;
                if (r == 0)
                {
                    z -= 0.2f * Pitch;
                    depth = 0.6f * Pitch;
                }
                string[] row = Rows[r];
                float x = -TotalKeys * 0.5f;
                bool pad = false;
                for (int i = 0; i + 1 < row.Length; i += 2)
                {
                    float width;
                    if (!float.TryParse(row[i + 1], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out width) || width <= 0f)
                        width = 1f;
                    string label = row[i];
                    float cx = x + width * 0.5f;
                    x += width;
                    if (label == "|")
                    {
                        pad = true;
                        continue;
                    }
                    if (label.Length == 0) continue;
                    // the minus is "−" on the number pad and "-" on the main keys; both change the speed
                    bool used = Used.Contains(" " + label + " ") && !(pad && label == "/") && !(pad && label == ".");
                    if (pad && (label == "1" || label == "2" || label == "3" || label == "4" || label == "5" || label == "6" || label == "7")) used = false;
                    layout.Add(new KeyCap
                    {
                        Label = label,
                        X = cx * Pitch,
                        Z = z,
                        Width = width * Pitch - 0.003f,
                        Depth = depth - 0.003f,
                        Used = used,
                        Pad = pad,
                    });
                }
            }
            return layout;
        }

        // ------------------------------------------------------------------ building it
        // The look is the VR menu's: see-through navy panels with glowing cyan rims (EOSAT1/UiPanel)
        // and its text (EOSAT1/HudText). Each layer sits one step of the transparent queue above
        // the one it lies on, all after the space scene's glows and floor grid (up to
        // Transparent+5) and before the headset's own screens, menu and status panel
        // (Transparent+10 and up), so the satellite camera's picture, the VR menu and the status
        // panel always come out on top of the laptop, and nothing far away is drawn over it.
        const int QueueBody = 3006, QueueInset = 3007, QueueKeys = 3008, QueueTop = 3009;
        // the status panel's spot beside the laptop, raised from the lid's middle so its top is
        // level with the lid's and the speed bar under it clears the desk
        const float SideRaise = 0.045f;
        const float HorizonRadius = 0.024f, HorizonThickness = 0.0011f;

        // the keys that fly you while the flight keys are on (VrKeyFlight), lit amber
        static readonly string[] FlyLabels = { "W", "A", "S", "D", "E", "Q", "X", "Enter", "←", "→", "↑", "↓", "Shift" };
        static readonly Color FlyLabel = new Color(1f, 0.94f, 0.8f, 1f);

        Shader unlit, panelShader;
        Font font;
        Material textMat;
        bool fontHooked;
        readonly List<Material> owned = new List<Material>();   // made here, destroyed with it
        Material baseMat, lidMat, flyKeyMat, horizonMat;
        MaterialPropertyBlock keyBlock;
        readonly List<Renderer> flyKeys = new List<Renderer>();
        readonly Dictionary<Renderer, Material> normalMaterial = new Dictionary<Renderer, Material>();
        readonly Dictionary<Renderer, TextMesh> labelOf = new Dictionary<Renderer, TextMesh>();
        readonly Dictionary<Renderer, Color> labelColour = new Dictionary<Renderer, Color>();
        bool flyKeysLit;
        Transform display, horizon;
        Vector3 horizonCentre;
        GameObject splash, sideScreen, sideFoot;
        TextMesh modeText, keysState, keysNote, flightLabels, flightValues, flightNote;
        float nextScreenText;

        void Build()
        {
            Shader sh = Shader.Find("EOSAT1/UnlitColor");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Color");
            panelShader = Shader.Find("EOSAT1/UiPanel");
            if (sh == null && panelShader == null) return;
            unlit = sh;

            font = null;
            try { font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); }
            catch (System.Exception) { }
            if (font == null)
            {
                try { font = Resources.GetBuiltinResource<Font>("Arial.ttf"); }
                catch (System.Exception) { }
            }
            Shader textShader = Shader.Find("EOSAT1/HudText");
            if (font != null && textShader != null)
            {
                textMat = Own(new Material(textShader), "Text");
                textMat.renderQueue = QueueTop;
                if (font.material != null) textMat.SetTexture("_MainTex", font.material.mainTexture);
                Font.textureRebuilt += OnFontRebuilt;
                fontHooked = true;
            }
            else if (font != null) textMat = font.material;
            keyBlock = new MaterialPropertyBlock();

            marker = new GameObject("Real Laptop Marker (Legion 7)").transform;
            marker.SetParent(Room, false);
            float w = laptopSize.x, d = laptopSize.y, h = laptopSize.z, t = 0.005f;
            Quaternion flat = Quaternion.Euler(90f, 0f, 0f);   // lying on the deck, seen from above

            // the keyboard's back edge, and the hinge a little behind it
            float keysBack = 3.1f * Pitch;
            float back = keysBack + 0.028f;
            float keysFront = -2.5f * Pitch;
            // the touchpad: centred under the space bar
            float spaceX = (-TotalKeys * 0.5f + 4.25f + 2.625f) * Pitch;
            float padDepth = 0.075f;
            if (panelShader != null)
            {
                // the deck: a see-through navy slab with a glowing rim, the keys sunk in a darker well
                baseMat = PanelMat("Base", new Color(0.035f, 0.075f, 0.13f, 0.86f), new Color(0.02f, 0.045f, 0.08f, 0.86f), color,
                                   0.0035f, 0.014f, w, d, QueueBody);
                Plate("Base", marker, new Vector3(0f, -0.006f, back - d * 0.5f), flat, w, d, baseMat);
                float wellW = TotalKeys * Pitch + 0.006f, wellD = keysBack - keysFront + 0.008f;
                Plate("Keyboard Well", marker, new Vector3(0f, -0.004f, (keysBack + keysFront) * 0.5f), flat, wellW, wellD,
                      PanelMat("Well", new Color(0.008f, 0.018f, 0.032f, 0.9f), new Color(0.008f, 0.018f, 0.032f, 0.9f),
                               HudStyle.WithAlpha(color, 0.3f), 0.0012f, 0.005f, wellW, wellD, QueueInset));
                Plate("Touchpad", marker, new Vector3(spaceX, -0.004f, keysFront - 0.018f - padDepth * 0.5f), flat, 0.12f, padDepth,
                      PanelMat("Touchpad", new Color(0.05f, 0.1f, 0.17f, 0.85f), new Color(0.03f, 0.065f, 0.115f, 0.85f),
                               HudStyle.WithAlpha(color, 0.6f), 0.0013f, 0.008f, 0.12f, padDepth, QueueInset));
                Color hinge = HudStyle.WithAlpha(color, 0.35f);
                Plate("Hinge", marker, new Vector3(0f, -0.004f, back - 0.006f), flat, w * 0.86f, 0.005f,
                      PanelMat("Hinge", hinge, hinge, Color.clear, 0f, 0.0025f, w * 0.86f, 0.005f, QueueInset));
            }
            else
            {
                // no panel shader: the plain outline
                mat = new Material(sh) { name = "EOSAT1 Laptop Marker (runtime)" };
                Rect3(marker, new Vector3(0f, -0.004f, back - d * 0.5f), w, d, t);   // the base
                Rect3(marker, new Vector3(spaceX, -0.004f, keysFront - 0.018f - padDepth * 0.5f), 0.12f, padDepth, t * 0.6f);
            }

            // the keys: rounded caps, the ones the simulation uses in cyan
            if (panelShader != null)
            {
                keyMats = new[]
                {
                    KeyMat("Key (used)", new Color(0.06f, 0.34f, 0.43f, 0.96f), new Color(0.45f, 0.93f, 1f, 0.85f)),
                    KeyMat("Key", new Color(0.085f, 0.1f, 0.13f, 0.93f), new Color(0.32f, 0.46f, 0.56f, 0.5f)),
                };
                flyKeyMat = KeyMat("Key (flight)", new Color(0.42f, 0.29f, 0.06f, 0.96f), new Color(1f, 0.82f, 0.4f, 1f));
                pressMat = KeyMat("Key (pressed)", new Color(0.85f, 1f, 1f, 1f), Color.white);
                flashMat = KeyMat("Key (test)", new Color(1f, 0.6f, 0.18f, 1f), new Color(1f, 0.9f, 0.6f, 1f));
            }
            else
            {
                keyMats = new[] { Plain("Key (used)", new Color(0.05f, 0.35f, 0.42f, 1f)), Plain("Key", new Color(0.08f, 0.09f, 0.11f, 1f)) };
                flyKeyMat = Plain("Key (flight)", new Color(0.45f, 0.32f, 0.08f, 1f));
                pressMat = Plain("Key (pressed)", new Color(0.85f, 1f, 1f, 1f));
                flashMat = Plain("Key (test)", new Color(1f, 0.72f, 0.2f, 1f));
            }
            var kb = new GameObject("Keyboard").transform;
            kb.SetParent(marker, false);
            foreach (KeyCap k in Layout()) Key(kb, k);
            BuildPressTargets();
            foreach (KeyValuePair<KeyCap, Renderer> q in quadsInOrder)
                if (!q.Key.Pad && System.Array.IndexOf(FlyLabels, q.Key.Label) >= 0) flyKeys.Add(q.Value);

            var tt = new GameObject("Keyboard Test Text");
            tt.transform.SetParent(marker, false);
            tt.transform.localPosition = new Vector3(0f, 0.035f, keysBack + 0.012f);   // upright, just behind the top row
            testText = tt.AddComponent<TextMesh>();
            if (font != null) testText.font = font;
            if (textMat != null) tt.GetComponent<MeshRenderer>().sharedMaterial = textMat;
            testText.fontSize = 48;
            testText.characterSize = 0.0024f;
            testText.anchor = TextAnchor.LowerCenter;
            testText.alignment = TextAlignment.Center;
            testText.color = new Color(1f, 0.8f, 0.35f, 1f);
            tt.SetActive(false);

            // the screen: hinged at the back edge, leaning back 15 degrees
            var screen = new GameObject("Screen").transform;
            screen.SetParent(marker, false);
            screen.localPosition = new Vector3(0f, 0f, back);
            screen.localRotation = Quaternion.Euler(-75f, 0f, 0f);
            // turned to face you: forward = into the screen, up = up the lid
            Quaternion facing = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            if (panelShader != null)
            {
                var lid = new GameObject("Lid").transform;
                lid.SetParent(screen, false);
                lid.localPosition = new Vector3(0f, 0.0015f, h * 0.5f);
                lid.localRotation = facing;
                lidMat = PanelMat("Lid", new Color(0.035f, 0.065f, 0.115f, 0.95f), new Color(0.018f, 0.035f, 0.065f, 0.95f), color,
                                  0.003f, 0.012f, w, h, QueueBody);
                Plate("Bezel", lid, Vector3.zero, Quaternion.identity, w, h, lidMat);
                Color lens = new Color(0.01f, 0.02f, 0.03f, 1f);
                Plate("Webcam", lid, new Vector3(0f, h * 0.5f - 0.0065f, -0.0003f), Quaternion.identity, 0.004f, 0.004f,
                      PanelMat("Webcam", lens, lens, HudStyle.WithAlpha(color, 0.7f), 0.0006f, 0.002f, 0.004f, 0.004f, QueueInset));
            }
            else Rect3(screen, new Vector3(0f, 0f, h * 0.5f), w, h, t);

            // where the headset's screens go when the controllers are off: on the laptop's screen,
            // and beside it on the left
            screenAnchor = new GameObject("Screen Anchor").transform;
            screenAnchor.SetParent(screen, false);
            screenAnchor.localPosition = new Vector3(0f, 0.004f, h * 0.5f);
            screenAnchor.localRotation = facing;
            sideAnchor = new GameObject("Side Anchor").transform;
            sideAnchor.SetParent(screen, false);
            sideAnchor.localPosition = new Vector3(-(w * 0.5f + 0.2f), 0.004f, h * 0.5f + SideRaise);
            sideAnchor.localRotation = facing;
            if (panelShader != null)
            {
                BuildDisplay();
                BuildSideScreen();
            }
            // never in the satellite camera's own picture (which this laptop's screen shows)
            foreach (Transform part in marker.GetComponentsInChildren<Transform>(true))
                part.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;

            marker.gameObject.SetActive(false);
        }

        /// <summary>
        /// The laptop's screen: dark glass, a card of the flight keys on the left and one of where
        /// you are on the right (with a horizon, as in an aircraft), either side of where the
        /// satellite camera's square picture goes, and the mission's name in the middle while that
        /// picture isn't on. Hidden while the VR menu covers the screen. Seen along +Z (the anchor's
        /// forward points into the screen), x to the right, y up the lid.
        /// </summary>
        void BuildDisplay()
        {
            float dw = DisplaySize.x, dh = DisplaySize.y;
            display = MenuKit.Group("Display", screenAnchor, Vector3.zero);
            Plate("Glass", display, new Vector3(0f, 0f, 0.0015f), Quaternion.identity, dw, dh,
                  PanelMat("Glass", new Color(0.03f, 0.07f, 0.13f, 0.97f), new Color(0.01f, 0.022f, 0.045f, 0.97f),
                           HudStyle.WithAlpha(HudStyle.Accent, 0.4f), 0.0012f, 0.005f, dw, dh, QueueInset));

            // two cards, beside the camera's picture (a square as tall as the screen)
            float cardW = 0.069f, cardH = dh - 0.012f, cardX = dw * 0.5f - 0.005f - cardW * 0.5f;
            Color cardTop = new Color(0.05f, 0.11f, 0.19f, 0.92f), cardBottom = new Color(0.025f, 0.055f, 0.1f, 0.92f);
            Color rim = HudStyle.WithAlpha(HudStyle.Accent, 0.5f);
            Plate("Keys Card", display, new Vector3(-cardX, 0f, 0.001f), Quaternion.identity, cardW, cardH,
                  PanelMat("Card", cardTop, cardBottom, rim, 0.001f, 0.005f, cardW, cardH, QueueKeys));
            Plate("Flight Card", display, new Vector3(cardX, 0f, 0.001f), Quaternion.identity, cardW, cardH,
                  PanelMat("Card", cardTop, cardBottom, rim, 0.001f, 0.005f, cardW, cardH, QueueKeys));
            if (textMat == null || font == null) return;

            const float z = 0.0005f;
            float top = cardH * 0.5f - 0.011f;

            // left: the flight keys
            float left = -cardX - cardW * 0.5f + 0.0045f, right = -cardX + cardW * 0.5f - 0.0045f;
            Words("Keys Title", display, new Vector3(left, top, z), MenuKit.Spaced("KEYS"), 0.0085f, HudStyle.Accent, TextAnchor.MiddleLeft);
            keysState = Words("Keys State", display, new Vector3(right, top, z), "", 0.0065f, HudStyle.TextBright, TextAnchor.MiddleRight);
            Rule(display, new Vector3(-cardX, top - 0.0085f, z), cardW - 0.009f);
            TextMesh keys = Words("Keys", display, new Vector3(left, top - 0.015f, z),
                                  "W  S\nA  D\nE  Q\n←  →\n↑  ↓\nShift\nX\nEnter", 0.006f, HudStyle.Amber, TextAnchor.UpperLeft);
            keys.lineSpacing = 2.2f;
            TextMesh actions = Words("Key Actions", display, new Vector3(left + 0.0165f, top - 0.015f, z),
                                     "forward / back\nleft / right\nup / down\nturn\ntilt\n+ ← →  roll\nlevel out\nkeys on / off", 0.006f,
                                     HudStyle.TextBright, TextAnchor.UpperLeft);
            actions.lineSpacing = 2.2f;
            keysNote = Words("Keys Note", display, new Vector3(left, -cardH * 0.5f + 0.024f, z), "", 0.0046f, HudStyle.TextDim, TextAnchor.UpperLeft);
            keysNote.lineSpacing = 1.3f;

            // right: where you are, with a horizon
            float fl = cardX - cardW * 0.5f + 0.0045f, fr = cardX + cardW * 0.5f - 0.0045f;
            Words("Flight Title", display, new Vector3(fl, top, z), MenuKit.Spaced("FLIGHT"), 0.0085f, HudStyle.Accent, TextAnchor.MiddleLeft);
            Rule(display, new Vector3(cardX, top - 0.0085f, z), cardW - 0.009f);
            horizonCentre = new Vector3(cardX, top - 0.0145f - HorizonRadius, z);
            float ring = HorizonRadius * 2f;
            Plate("Horizon Ring", display, horizonCentre, Quaternion.identity, ring, ring,
                  PanelMat("Horizon Ring", Color.clear, Color.clear, HudStyle.WithAlpha(HudStyle.Accent, 0.75f), 0.0011f, HorizonRadius, ring, ring, QueueTop));
            Color line = new Color(0.6f, 0.95f, 1f, 1f);
            horizonMat = PanelMat("Horizon", line, line, Color.clear, 0f, HorizonThickness * 0.5f, ring, HorizonThickness, QueueTop);
            horizon = Plate("Horizon", display, horizonCentre, Quaternion.identity, ring, HorizonThickness, horizonMat).transform;
            if (unlit != null)
            {
                // you: a small amber mark in the middle, drawn solid so it stays on top of the horizon
                Material you = Plain("You", HudStyle.Amber);
                Plate("You Left", display, horizonCentre + new Vector3(-0.0085f, 0f, -0.0003f), Quaternion.identity, 0.008f, 0.0013f, you);
                Plate("You Right", display, horizonCentre + new Vector3(0.0085f, 0f, -0.0003f), Quaternion.identity, 0.008f, 0.0013f, you);
                Plate("You Dot", display, horizonCentre + new Vector3(0f, 0f, -0.0003f), Quaternion.identity, 0.0018f, 0.0018f, you);
            }
            float rows = horizonCentre.y - HorizonRadius - 0.008f;
            flightLabels = Words("Flight Labels", display, new Vector3(fl, rows, z), "", 0.0058f, HudStyle.TextDim, TextAnchor.UpperLeft);
            flightLabels.lineSpacing = 2f;
            flightValues = Words("Flight Values", display, new Vector3(fr, rows, z), "", 0.0058f, HudStyle.TextBright, TextAnchor.UpperRight);
            flightValues.lineSpacing = 2f;
            flightNote = Words("Flight Note", display, new Vector3(cardX, -cardH * 0.5f + 0.011f, z), "", 0.0052f, HudStyle.TextDim, TextAnchor.MiddleCenter);

            // the middle, while the satellite camera's picture isn't on the screen
            Transform s = MenuKit.Group("Splash", display, Vector3.zero);
            splash = s.gameObject;
            Words("Mission", s, new Vector3(0f, 0.04f, z), MenuKit.Spaced("EOS SAT-1"), 0.0155f, HudStyle.Accent, TextAnchor.MiddleCenter);
            modeText = Words("Mode", s, new Vector3(0f, 0.021f, z), "", 0.0062f, HudStyle.TextDim, TextAnchor.MiddleCenter);
            Rule(s, new Vector3(0f, 0.009f, z), 0.1f);
            if (rig == null || rig.app == null) return;   // the main menu room: none of these keys there
            TextMesh hintKeys = Words("Hint Keys", s, new Vector3(-0.016f, -0.003f, z), "C\nright-click\nV  /  F\nJ", 0.0058f,
                                      HudStyle.Amber, TextAnchor.UpperRight);
            hintKeys.lineSpacing = 1.9f;
            TextMesh hints = Words("Hints", s, new Vector3(-0.008f, -0.003f, z),
                                   "satellite camera here\nVR menu\nviewpoints\nmark the laptop again", 0.0058f, HudStyle.TextBright, TextAnchor.UpperLeft);
            hints.lineSpacing = 1.9f;
        }

        /// <summary>
        /// A second screen's bezel round the status panel (and the speed bar under it) when they
        /// stand beside the laptop, and its foot on the desk. Shown only while the panel is there.
        /// </summary>
        void BuildSideScreen()
        {
            const float bw = 0.372f, top = 0.083f, bottom = -0.1685f;   // the 34 x 14 cm panel, and the bar 11.5 cm under it
            float bh = top - bottom;
            sideScreen = new GameObject("Second Screen");
            sideScreen.transform.SetParent(sideAnchor, false);
            Plate("Bezel", sideScreen.transform, new Vector3(0f, (top + bottom) * 0.5f, 0.004f), Quaternion.identity, bw, bh,
                  PanelMat("Second Screen", new Color(0.03f, 0.06f, 0.105f, 0.94f), new Color(0.015f, 0.03f, 0.06f, 0.94f),
                           HudStyle.WithAlpha(color, 0.75f), 0.0025f, 0.01f, bw, bh, QueueBody));
            sideScreen.SetActive(false);
            Vector3 under = marker.InverseTransformPoint(sideAnchor.TransformPoint(new Vector3(0f, bottom, 0.004f)));
            sideFoot = Plate("Second Screen Foot", marker, new Vector3(under.x, -0.006f, under.z + 0.01f), Quaternion.Euler(90f, 0f, 0f), 0.15f, 0.07f,
                             PanelMat("Second Screen Foot", new Color(0.03f, 0.06f, 0.105f, 0.9f), new Color(0.02f, 0.04f, 0.075f, 0.9f),
                                      HudStyle.WithAlpha(color, 0.45f), 0.0015f, 0.01f, 0.15f, 0.07f, QueueBody)).gameObject;
            sideFoot.SetActive(false);
        }

        void Key(Transform parent, KeyCap k)
        {
            Quaternion flat = Quaternion.Euler(90f, 0f, 0f);   // lying on the deck, readable from above
            var pos = new Vector3(k.X, 0f, k.Z);
            MeshRenderer r = MenuKit.MeshObject("Key " + k.Label, parent, MenuKit.Quad, keyMats[k.Used ? 0 : 1], pos, new Vector3(k.Width, k.Depth, 1f));
            r.transform.localRotation = flat;
            if (panelShader != null)
            {
                // one material for every key: each cap's own width-to-depth goes in its property block
                r.GetPropertyBlock(keyBlock);
                keyBlock.SetFloat("_Aspect", k.Width / Mathf.Max(1e-4f, k.Depth));
                r.SetPropertyBlock(keyBlock);
            }
            if (!k.Pad && !keyQuads.ContainsKey(k.Label)) keyQuads[k.Label] = r;
            quadsInOrder.Add(new KeyValuePair<KeyCap, Renderer>(k, r));
            restMaterial[r] = r.sharedMaterial;
            normalMaterial[r] = r.sharedMaterial;

            var g = new GameObject("Label");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos + new Vector3(0f, 0.001f, 0f);
            g.transform.localRotation = flat;
            var tm = g.AddComponent<TextMesh>();
            var lr = g.GetComponent<MeshRenderer>();
            if (font != null) tm.font = font;
            if (textMat != null) lr.sharedMaterial = textMat;
            lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            lr.receiveShadows = false;
            tm.text = k.Label;
            tm.fontSize = 48;
            tm.characterSize = k.Label.Length > 2 ? 0.001f : 0.0018f;
            tm.anchor = TextAnchor.MiddleCenter;
            tm.alignment = TextAlignment.Center;
            tm.color = k.Used ? new Color(0.78f, 1f, 1f, 1f) : new Color(0.52f, 0.58f, 0.64f, 1f);
            labelOf[r] = tm;
            labelColour[r] = tm.color;
        }

        // ------------------------------------------------------------------ building blocks
        /// <summary>
        /// A material for one flat panel w x h metres (EOSAT1/UiPanel): its fill fading from 'top'
        /// to 'bottom', a rim 'border' metres wide, corners rounded 'radius' metres, in render
        /// queue 'queue'. A plain colour where the panel shader is missing.
        /// </summary>
        Material PanelMat(string name, Color top, Color bottom, Color rim, float border, float radius, float w, float h, int queue)
        {
            if (panelShader == null) return Plain(name, top);
            var m = new Material(panelShader);
            float hh = Mathf.Max(h, 1e-4f);
            m.SetColor("_Color", top);
            m.SetColor("_Color2", bottom);
            m.SetColor("_BorderColor", rim);
            m.SetFloat("_Border", border / hh);
            m.SetFloat("_Radius", radius / hh);
            m.SetFloat("_Aspect", w / hh);
            m.renderQueue = queue;
            return Own(m, name);
        }

        /// <summary>A key cap's material: rounded, with a thin rim (each cap sets its own width-to-depth).</summary>
        Material KeyMat(string name, Color fill, Color rim)
        {
            var bottom = new Color(fill.r * 0.8f, fill.g * 0.8f, fill.b * 0.8f, fill.a);
            return PanelMat(name, fill, bottom, rim, 0.0014f, 0.0034f, 0.0155f, 0.0155f, QueueKeys);
        }

        /// <summary>A solid colour (EOSAT1/UnlitColor), drawn before everything see-through.</summary>
        Material Plain(string name, Color c)
        {
            var m = new Material(unlit);
            SetColor(m, c);
            return Own(m, name);
        }

        Material Own(Material m, string name)
        {
            m.name = "EOSAT1 Laptop " + name + " (runtime)";
            owned.Add(m);
            return m;
        }

        /// <summary>A flat panel, w x h metres, in the XY plane of 'parent' turned by 'rot' (seen from -Z).</summary>
        static MeshRenderer Plate(string name, Transform parent, Vector3 pos, Quaternion rot, float w, float h, Material m)
        {
            MeshRenderer r = MenuKit.MeshObject(name, parent, MenuKit.Quad, m, pos, new Vector3(w, h, 1f));
            r.transform.localRotation = rot;
            return r;
        }

        /// <summary>A thin divider line.</summary>
        void Rule(Transform parent, Vector3 pos, float width)
        {
            Color c = HudStyle.WithAlpha(HudStyle.Accent, 0.35f);
            Plate("Rule", parent, pos, Quaternion.identity, width, 0.0006f, PanelMat("Rule", c, c, Color.clear, 0f, 0f, width, 0.0006f, QueueTop));
        }

        /// <summary>Text on the laptop's screen (read along +Z), ordered by render queue like the rest of the laptop.</summary>
        TextMesh Words(string name, Transform parent, Vector3 pos, string text, float lineHeight, Color c, TextAnchor anchor)
        {
            TextMesh tm = MenuKit.Text(name, parent, pos, text, lineHeight, c, anchor, font, textMat);
            tm.GetComponent<MeshRenderer>().sortingOrder = 0;
            return tm;
        }

        void OnFontRebuilt(Font f)
        {
            if (f == font && fontHooked && textMat != null && f.material != null) textMat.SetTexture("_MainTex", f.material.mainTexture);
        }

        static void SetColor(Material m, Color c)
        {
            if (m == null) return;
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
            if (m.HasProperty("_Color")) m.SetColor("_Color", c);
        }

        /// <summary>A rectangle of thin bars lying in the local XZ plane (width along X, depth along Z).</summary>
        void Rect3(Transform parent, Vector3 centre, float width, float depth, float bar)
        {
            Bar(parent, centre + new Vector3(0f, 0f, -depth * 0.5f), new Vector3(width + bar, bar, bar));
            Bar(parent, centre + new Vector3(0f, 0f, depth * 0.5f), new Vector3(width + bar, bar, bar));
            Bar(parent, centre + new Vector3(-width * 0.5f, 0f, 0f), new Vector3(bar, bar, depth + bar));
            Bar(parent, centre + new Vector3(width * 0.5f, 0f, 0f), new Vector3(bar, bar, depth + bar));
        }

        void Bar(Transform parent, Vector3 pos, Vector3 size)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            g.name = "Edge";
            Destroy(g.GetComponent<Collider>());
            g.transform.SetParent(parent, false);
            g.transform.localPosition = pos;
            g.transform.localScale = size;
            Renderer r = g.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        // ------------------------------------------------------------------ keeping it up to date
        void UpdateLook()
        {
            // a slow, gentle pulse on the rims, so it reads as a guide, not part of the space scene
            Color c = color * (0.75f + 0.25f * Mathf.Sin(Time.unscaledTime * 2f));
            c.a = 1f;
            if (panelShader != null)
            {
                if (baseMat != null) baseMat.SetColor("_BorderColor", c);
                if (lidMat != null) lidMat.SetColor("_BorderColor", c);
            }
            if (mat != null) SetColor(mat, c);

            bool fly = VrKeyFlight.KeysTaken && !testing;
            if (fly != flyKeysLit) LightFlyKeys(fly);

            if (sideScreen != null)
            {
                InfoPanel info = rig.infoPanel;
                bool panel = info != null && info.worldPanel != null && info.worldPanel.activeInHierarchy && info.worldPanel.transform.parent == sideAnchor;
                if (sideScreen.activeSelf != panel) sideScreen.SetActive(panel);
                if (sideFoot != null && sideFoot.activeSelf != panel) sideFoot.SetActive(panel);
            }

            if (display == null) return;
            // controllers off, the VR menu opens over the screen: it has the screen to itself
            VrMenu menu = rig.Menu;
            bool menuHere = menu != null && menu.IsOpen && !VrPreview.ControllersInUse;
            if (display.gameObject.activeSelf == menuHere) display.gameObject.SetActive(!menuHere);
            if (menuHere) return;
            ViewDirector v = rig.views;
            bool pictureHere = v != null && v.display == SatCameraDisplay.Inset && !VrPreview.ControllersInUse;
            if (splash != null && splash.activeSelf == pictureHere) splash.SetActive(!pictureHere);
            UpdateHorizon();
            if (Time.unscaledTime >= nextScreenText)
            {
                nextScreenText = Time.unscaledTime + 0.1f;
                UpdateScreenText();
            }
        }

        /// <summary>The flight keys turn amber on the drawn keyboard while they fly you (and back).</summary>
        void LightFlyKeys(bool on)
        {
            flyKeysLit = on;
            foreach (Renderer r in flyKeys)
            {
                Material normal;
                if (r == null || !normalMaterial.TryGetValue(r, out normal)) continue;
                Material rest = on && flyKeyMat != null ? flyKeyMat : normal;
                restMaterial[r] = rest;
                if (!glowUntil.ContainsKey(r) && r != flashing) r.sharedMaterial = rest;
                TextMesh label;
                Color was;
                if (labelOf.TryGetValue(r, out label) && label != null && labelColour.TryGetValue(r, out was)) label.color = on ? FlyLabel : was;
            }
        }

        /// <summary>
        /// The horizon on the flight card: it turns as you roll (the world's up, seen on the
        /// screen, which rolls with you) and slides down as you tilt up, like an aircraft's.
        /// </summary>
        void UpdateHorizon()
        {
            if (horizon == null || horizonMat == null) return;
            VrKeyFlight flight = VrKeyFlight.Current;
            float tilt = flight != null ? flight.Tilt : 0f;
            Vector3 up = screenAnchor.InverseTransformDirection(Vector3.up);
            var up2 = new Vector2(up.x, up.y);
            if (up2.sqrMagnitude < 1e-6f) up2 = Vector2.up;
            up2.Normalize();
            float offset = Mathf.Clamp(-tilt / 90f, -1f, 1f) * HorizonRadius * 0.85f;
            float length = 2f * Mathf.Sqrt(Mathf.Max(0f, HorizonRadius * HorizonRadius - offset * offset)) - 0.003f;
            length = Mathf.Max(length, 0.002f);
            horizon.localPosition = horizonCentre + new Vector3(up2.x, up2.y, 0f) * offset;
            horizon.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(-up2.x, up2.y) * Mathf.Rad2Deg);   // across 'up'
            horizon.localScale = new Vector3(length, HorizonThickness, 1f);
            horizonMat.SetFloat("_Aspect", length / HorizonThickness);
        }

        void UpdateScreenText()
        {
            VrKeyFlight flight = VrKeyFlight.Current;
            bool laptopMode = !VrPreview.ControllersInUse;
            bool on = flight != null && flight.On;
            if (modeText != null) SetText(modeText, MenuKit.Spaced(laptopMode ? "LAPTOP MODE" : "CONTROLLERS ON"));
            if (flight == null)
            {
                // the main menu room: no flying there
                if (keysState != null) SetText(keysState, "");
                if (keysNote != null) SetText(keysNote, "These keys fly you\nin the simulation.");
                if (flightNote != null) SetText(flightNote, "in the simulation");
                return;
            }
            if (keysState != null)
                SetText(keysState, !laptopMode ? "<color=" + HudStyle.DimHex + ">STICKS</color>"
                                   : on ? "<color=" + HudStyle.GoodHex + ">ON</color>"
                                        : "<color=" + HudStyle.WarnHex + ">OFF</color>");
            if (keysNote != null)
                SetText(keysNote, !laptopMode ? "Controllers on: the\nsticks fly. K hands\nflying to these keys."
                                  : on ? "S and ← → fly too.\nThe VR menu points\nat the Sun and skips."
                                       : "Keys off: S and ← →\ndo their usual jobs.\nEnter flies again.");
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            if (flightLabels != null) SetText(flightLabels, (flight.Above >= 0f ? "above" : "below") + " satellite\nfrom satellite\ntilt\nroll");
            if (flightValues != null)
                SetText(flightValues, Mathf.Abs(flight.Above).ToString("0.0", inv) + " m\n" + flight.Distance.ToString("0.0", inv) + " m\n" +
                                      Degrees(flight.Tilt, "up", "down") + "\n" + Degrees(flight.Roll, "left", "right"));
            if (flightNote != null)
            {
                bool tilted = Mathf.Abs(flight.Tilt) >= 2f || Mathf.Abs(flight.Roll) >= 2f;
                string note = flight.Levelling ? "<color=" + HudStyle.AccentHex + ">levelling out</color>"
                            : flight.UpsideDown ? "<color=" + HudStyle.WarnHex + ">upside down · X levels</color>"
                            : tilted ? "<color=" + HudStyle.WarnHex + ">X  levels you out</color>"
                            : "<color=" + HudStyle.GoodHex + ">level</color>";
                SetText(flightNote, note);
            }
        }

        static void SetText(TextMesh tm, string s)
        {
            if (tm.text != s) tm.text = s;
        }

        static string Degrees(float deg, string plus, string minus)
        {
            float a = Mathf.Round(Mathf.Abs(deg));
            if (a < 1f) return "level";
            return a.ToString("0", System.Globalization.CultureInfo.InvariantCulture) + "° " + (deg > 0f ? plus : minus);
        }

        void OnDestroy()
        {
            if (fontHooked) Font.textureRebuilt -= OnFontRebuilt;
            if (mat != null) Destroy(mat);
            foreach (Material m in owned) if (m != null) Destroy(m);
            owned.Clear();
        }
    }
}
