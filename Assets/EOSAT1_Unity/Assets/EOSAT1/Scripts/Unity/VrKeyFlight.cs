// EOSAT-1 VR - fly with the laptop's keyboard while you wear the headset, so you can stay
// seated at the laptop and still see the spacecraft from every side. It works with the headset
// controllers switched off (K, "laptop mode") and in the headset preview (F9 or `).
//
//   W / S           forward / back            ← / →           turn left / right
//   A / D           slide left / right        ↑ / ↓           tilt up / down
//   E / Q           up / down                 Shift + ← / →   roll left / right
//   X               level out: undo the tilt and the roll, keep the heading
//   Enter           flight keys on / off. While they are on, S and ← → fly instead of pointing
//                   the panels at the Sun and skipping a minute (the VR menu has both anyway).
//
// The keys move you the way you face at the laptop (the drawn laptop's way once it is set with
// J, otherwise where you look), and that way tilts and rolls with you, so all six motions work:
// along and around all three axes. You turn about your own head, so the scene swings round you
// rather than you swinging round the room. The drawn laptop (LaptopMarker) and the screens on it
// hang on the headset's tracking space, which is what moves, so they travel and turn with you
// and the real keys stay under your fingers however you fly.
//
// Moves and turns speed up and slow down smoothly. The jetpack's flight zone, edge grid, puffs
// and height line (VrJetpack) apply as with the sticks. When the controllers come back on the
// rig levels itself out, as the sticks fly upright.
// VrRig adds this component by itself in the simulation.
using UnityEngine;

namespace Eosat1
{
    public sealed class VrKeyFlight : MonoBehaviour
    {
        public VrRig rig;

        [Header("Turning")]
        [Tooltip("Top speed turning left / right (← →), degrees per second.")]
        public float turnSpeed = 45f;
        [Tooltip("Top speed tilting up / down (↑ ↓), degrees per second.")]
        public float tiltSpeed = 35f;
        [Tooltip("Top speed rolling (Shift + ← →), degrees per second.")]
        public float rollSpeed = 35f;
        [Tooltip("How quickly a turn builds up, degrees per second, per second.")]
        public float turnAcceleration = 120f;
        [Tooltip("How quickly a turn dies away when you let go, degrees per second, per second.")]
        public float turnBraking = 200f;
        [Tooltip("How fast X (or switching the controllers back on) levels you out, degrees per second.")]
        public float levelSpeed = 60f;

        const string KeyOn = "eosat1.vr.keyFlight";

        Vector3 spin;   // degrees per second: x tilt (up +), y turn (right +), z roll (left +)
        bool hinted;

        /// <summary>The scene's keyboard flight (null outside the simulation).</summary>
        public static VrKeyFlight Current { get; private set; }

        /// <summary>The flight keys are switched on (Enter switches them; remembered between runs).</summary>
        public bool On { get; private set; }

        /// <summary>
        /// True while the laptop's keys fly the person in the headset: a headset (or its preview)
        /// with the controllers off and the flight keys on. S and ← → then fly instead of doing
        /// their usual jobs (DesktopControls leaves them alone).
        /// </summary>
        public static bool KeysTaken
        {
            get { return Current != null && Current.On && Current.isActiveAndEnabled && VrPreview.Headset && !VrPreview.ControllersInUse; }
        }

        /// <summary>How far you are tilted up (+) or down, and rolled left (+) or right, from level, degrees.</summary>
        public float Tilt { get; private set; }
        public float Roll { get; private set; }
        /// <summary>True when your feet point more up than down.</summary>
        public bool UpsideDown { get; private set; }
        /// <summary>Your head against the spacecraft's middle: how far above it (+) or below, and how far from it, metres.</summary>
        public float Above { get; private set; }
        public float Distance { get; private set; }
        /// <summary>True while X is levelling you out.</summary>
        public bool Levelling { get; private set; }

        void Awake()
        {
            // in Awake, not Start: VrRig adds this in its own Start and may call Fly the same frame
            On = PlayerPrefs.GetInt(KeyOn, 1) == 1;
            if (rig == null) rig = GetComponent<VrRig>();
        }

        void OnEnable()
        {
            Current = this;
        }

        void OnDisable()
        {
            if (Current == this) Current = null;
        }

        /// <summary>Stop turning at once (going to a viewpoint, back to the start).</summary>
        public void Stop()
        {
            spin = Vector3.zero;
        }

        // ------------------------------------------------------------------ flying (VrRig calls these every frame)
        /// <summary>The controllers are off: read the laptop's keys and fly.</summary>
        public void Fly(float dt)
        {
            if (rig == null || rig.head == null) return;
            bool keys = !HudStyle.ModalActive && !InputShim.Ctrl;   // Ctrl + arrows move the drawn laptop instead
            if (keys && InputShim.Down(KeyCode.Return)) SetOn(!On, true);
            if (On && !hinted)
            {
                hinted = true;
                Say("Fly with the laptop keys: W A S D, E / Q up and down, arrows turn and tilt, Shift + arrows roll, X levels out. Enter turns them off");
            }

            Vector3 move = Vector3.zero;   // x right, y up, z forward: your own, at the laptop
            Vector3 turn = Vector3.zero;   // x tilt up, y turn right, z roll left
            bool level = false;
            if (keys && On)
            {
                bool shift = InputShim.Held(KeyCode.LeftShift) || InputShim.Held(KeyCode.RightShift);
                move = new Vector3(Pair(KeyCode.D, KeyCode.A), Pair(KeyCode.E, KeyCode.Q), Pair(KeyCode.W, KeyCode.S));
                float leftRight = Pair(KeyCode.RightArrow, KeyCode.LeftArrow);
                turn = new Vector3(Pair(KeyCode.UpArrow, KeyCode.DownArrow), shift ? 0f : leftRight, shift ? -leftRight : 0f);
                level = InputShim.Held(KeyCode.X);
            }
            if (move.sqrMagnitude > 1f) move.Normalize();   // no faster on a diagonal

            Quaternion body = Body();
            VrJetpack jet = rig.Jetpack;
            if (jet != null)
            {
                Vector3 wish = body * new Vector3(move.x * jet.flySpeed, move.y * jet.climbSpeed, move.z * jet.flySpeed);
                jet.FlyFree(wish, move.magnitude, dt);
            }
            Turn(turn, body, dt);
            Levelling = level && !IsLevel();
            if (level) LevelOut(dt);
        }

        /// <summary>The controllers are on: the sticks fly upright, so stop turning and level out.</summary>
        public void Settle(float dt)
        {
            spin = Vector3.zero;
            Levelling = false;
            if (rig != null && rig.head != null) LevelOut(dt);
        }

        static float Pair(KeyCode plus, KeyCode minus)
        {
            return (InputShim.Held(plus) ? 1f : 0f) - (InputShim.Held(minus) ? 1f : 0f);
        }

        /// <summary>Turn, tilt and roll about your head, building up and dying away smoothly.</summary>
        void Turn(Vector3 input, Quaternion body, float dt)
        {
            spin.x = Approach(spin.x, input.x * tiltSpeed, dt);
            spin.y = Approach(spin.y, input.y * turnSpeed, dt);
            spin.z = Approach(spin.z, input.z * rollSpeed, dt);
            if (spin.sqrMagnitude < 1e-6f) return;
            Transform t = rig.transform;
            Vector3 pivot = rig.head.position;
            if (spin.y != 0f) t.RotateAround(pivot, body * Vector3.up, spin.y * dt);
            if (spin.x != 0f) t.RotateAround(pivot, body * Vector3.right, -spin.x * dt);    // nose up
            if (spin.z != 0f) t.RotateAround(pivot, body * Vector3.forward, spin.z * dt);   // right side up
        }

        float Approach(float value, float target, float dt)
        {
            float rate = Mathf.Abs(target) > 1e-3f ? turnAcceleration : turnBraking;
            return Mathf.MoveTowards(value, target, rate * dt);
        }

        bool IsLevel()
        {
            return Vector3.Angle(rig.transform.up, Vector3.up) < 0.05f;
        }

        /// <summary>Turn back towards upright (the room's up on the world's up), keeping the heading.</summary>
        void LevelOut(float dt)
        {
            Transform t = rig.transform;
            float tilt = Vector3.Angle(t.up, Vector3.up);
            if (tilt < 0.05f) return;
            Vector3 axis = Vector3.Cross(t.up, Vector3.up);
            if (axis.sqrMagnitude < 1e-8f) axis = Body() * Vector3.forward;   // upside down: roll back over
            float rate = levelSpeed * Mathf.Clamp(tilt / 25f, 0.25f, 1f);    // eases in over the last 25 degrees
            t.RotateAround(rig.head.position, axis.normalized, Mathf.Min(tilt, rate * dt));
            spin.x = 0f;
            spin.z = 0f;
        }

        /// <summary>
        /// The way you face at the laptop, in the world: the drawn laptop's heading in the headset's
        /// tracking space, or where you look if the laptop isn't set. Tilts and rolls with the rig.
        /// </summary>
        Quaternion Body()
        {
            Transform room = rig.cameraOffset != null ? rig.cameraOffset : rig.transform;
            Quaternion facing;
            if (LaptopMarker.Current != null && LaptopMarker.Current.TryGetFacing(out facing)) return room.rotation * facing;
            Vector3 f = room.InverseTransformDirection(rig.head.forward);
            f.y = 0f;
            if (f.sqrMagnitude < 1e-4f) f = Vector3.forward;
            return room.rotation * Quaternion.LookRotation(f.normalized, Vector3.up);
        }

        void SetOn(bool on, bool say)
        {
            On = on;
            PlayerPrefs.SetInt(KeyOn, on ? 1 : 0);
            PlayerPrefs.Save();
            if (!on) spin = Vector3.zero;
            if (!say) return;
            Say(on ? "Flight keys ON: W A S D, E / Q up and down, arrows turn and tilt, Shift + arrows roll, X levels out"
                   : "Flight keys OFF: S points at the Sun and the arrows skip a minute again. Enter turns flying back on");
        }

        void Say(string message)
        {
            if (rig != null && rig.app != null) rig.app.Say(message);
        }

        // ------------------------------------------------------------------ where you are (for the drawn laptop's screen)
        void Update()
        {
            if (rig == null || rig.head == null) return;
            Quaternion body = Body();
            Vector3 f = body * Vector3.forward, r = body * Vector3.right;
            Tilt = Mathf.Asin(Mathf.Clamp(f.y, -1f, 1f)) * Mathf.Rad2Deg;
            Roll = Mathf.Asin(Mathf.Clamp(r.y, -1f, 1f)) * Mathf.Rad2Deg;
            UpsideDown = (body * Vector3.up).y < 0f;
            Vector3 centre = rig.transform.position;
            SpaceScene space = rig.app != null ? rig.app.space : null;
            if (space != null) centre = space.satellite != null ? space.satellite.position : space.transform.position;
            Vector3 d = rig.head.position - centre;
            Above = d.y;
            Distance = d.magnitude;
        }
    }
}
