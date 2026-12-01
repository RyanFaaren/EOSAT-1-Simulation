// EOSAT-1 VR - the launch part of the F6 film: NASA's Ares I-X rocket (NASA 3D Resources model, see
// BuildAres), or a simple generic launcher if that model is missing, carrying EOSAT-1 and four small
// rideshare satellites in its nose, from the countdown to the payload's release. Film seconds:
//
//   0     black fading up: "T - 10 ... 1" (CinematicVoice speaks it), a slow crane up the rocket
//   10    ignition flash, "LIFTOFF": the rocket pulls away from a camera by the flame, heavy shake;
//         it rises straight away from the Earth, then pitches over (Cinematic turns it)
//   13    on board, looking down past the flame as the Earth falls away (a dolly zoom)
//   14    "MAX-Q": the thrust eases off (the throttle bucket), a hard buffet
//   18    "FIRST STAGE BURNOUT": the flame sputters out over a second, silence
//   19.5  "STAGE SEPARATION": the first stage falls away, tumbling
//   21    "UPPER STAGE IGNITION": a bright start, then a huge, faint vacuum plume; on board again,
//         looking down at the spent stage falling towards the Earth
//   24    "FAIRING SEPARATION": the nose splits in two and peels away: the satellites are revealed
//   29    "UPPER STAGE CUTOFF": coast; two rideshare satellites are pushed off
//   32    "PAYLOAD DEPLOY" 3 2 1 - then EOSAT-1 is released (Cinematic takes over: the tumble);
//         the other two rideshares follow it
//
// The plumes are glowing volumes (EosatPlume.shader): a tight column with shock diamonds low down,
// ballooning wide and faint as the air thins. Real size, the nose along the satellite's +Z (the root's
// +Y), riding on the satellite's back; after the release the root (the upper stage, with whatever is
// left) falls away. A launch webcast's numbers (mission time, speed, altitude) run in the corner,
// time-compressed.
using System.Collections.Generic;
using UnityEngine;

namespace Eosat1
{
    public sealed class CinematicLaunch
    {
        /// <summary>The countdown is 10 s; everything after it is timed from Pre seconds earlier (a 5 s countdown).</summary>
        public const float Pre = 5f;
        public const float Seconds = 30f + Pre;   // from the black screen to the release
        public Transform Root { get; private set; }

        readonly List<Object> owned = new List<Object>();
        Transform firstStage, secondStage, fairingA, fairingB, plume1, plume2;
        Material plume1Mat, plume2Mat;
        float plume1Width = 11f, plume1Length = 95f;
        float StackBottom = 61f;   // from the satellite down to the bottom of the first stage
        Light light1, light2;
        Vector3 firstVel, fairVelA, fairVelB;
        bool firstGone, fairGone;
        AudioSource rumble;

        // ---- the events, for the captions and the numbers
        static readonly float[] EventAt = { 5f, 9f, 13f, 14.5f, 16f, 19f, 24f, 27f };
        static readonly string[] EventText =
        {
            "LIFTOFF", "MAX-Q", "FIRST STAGE BURNOUT", "STAGE SEPARATION", "UPPER STAGE IGNITION",
            "FAIRING SEPARATION", "UPPER STAGE CUTOFF", "PAYLOAD DEPLOY",
        };
        // film second -> mission time (s), speed (km/h), altitude (km): a plausible, time-compressed profile
        static readonly float[] ProfT = { 5f, 9f, 13f, 16f, 19f, 24f, 27f, 30f };
        static readonly float[] ProfMet = { 0f, 72f, 155f, 167f, 200f, 510f, 3300f, 3420f };
        static readonly float[] ProfSpeed = { 0f, 1700f, 8100f, 8000f, 9400f, 27200f, 27350f, 27360f };
        static readonly float[] ProfAlt = { 0f, 12f, 68f, 80f, 112f, 210f, 505f, 513f };

        public void Build(Transform parentForNothing)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null) lit = Shader.Find("EOSAT1/UnlitColor");
            Shader plume = Shader.Find("EOSAT1/Plume");
            Mat white = new Mat(this, lit, new Color(0.9f, 0.9f, 0.9f), 0.05f, 0.45f);
            Mat black = new Mat(this, lit, new Color(0.05f, 0.05f, 0.055f), 0.2f, 0.35f);
            Mat metal = new Mat(this, lit, new Color(0.3f, 0.29f, 0.28f), 0.85f, 0.55f);
            Mat soot = new Mat(this, lit, new Color(0.14f, 0.13f, 0.12f), 0.1f, 0.2f);

            var root = new GameObject("Launcher (film)");
            owned.Add(root);
            Root = root.transform;

            if (BuildAres(lit, plume, white, black, metal)) { BuildRideshare(lit); Layers(); return; }

            // the stack along +Y (the nose), y = 0 at the satellite's rear face: below it the adapter,
            // the second stage, its engine, the interstage and the first stage; above it the fairing
            const float R = 1.85f;   // 3.7 m wide
            secondStage = Group("Second stage", Root);
            Cyl(secondStage, metal.M, 0.12f, 0.12f, 1.1f);                 // payload adapter
            Cyl(secondStage, white.M, -6.3f, 6.2f, R * 2f);                // second stage tank, 12.4 m
            Cone(secondStage, metal.M, -12.4f, -16f, 3.0f);                // the big vacuum engine bell
            plume2 = PlumeObj(secondStage, plume, -16f, 80f, 40f, out plume2Mat,
                              new Color(0.85f, 0.9f, 1f), new Color(0.45f, 0.55f, 1f), 2.6f, 2.0f, 0.04f);
            light2 = PlumeLight(secondStage, -20f, new Color(0.7f, 0.78f, 1f), 60f);

            firstStage = Group("First stage", Root);
            Cyl(firstStage, black.M, -14.6f, 4.4f, R * 2f);                // interstage (black), around the engine
            Cyl(firstStage, white.M, -37.6f, 41.6f, R * 2f);               // first stage, ~42 m
            Cyl(firstStage, soot.M, -58.9f, 1.0f, R * 2.02f);              // sooty base
            Cone(firstStage, metal.M, -59.4f, -61f, 0.9f);                 // nine engines: one in the middle...
            for (int i = 0; i < 8; i++)                                     // ...and a ring of eight
            {
                float a = i * Mathf.PI / 4f;
                Transform e = Cone(firstStage, metal.M, -59.4f, -61f, 0.85f);
                e.localPosition += new Vector3(Mathf.Cos(a) * 1.25f, 0f, Mathf.Sin(a) * 1.25f);
            }
            plume1Width = 11f;
            plume1Length = 110f;
            plume1 = PlumeObj(firstStage, plume, -61f, plume1Length, plume1Width, out plume1Mat,
                              new Color(1f, 0.93f, 0.78f), new Color(1f, 0.55f, 0.18f), 7f, 2.6f, 0.17f);
            if (plume1Mat != null) plume1Mat.SetFloat("_Diamonds", 1f);
            light1 = PlumeLight(firstStage, -68f, new Color(1f, 0.7f, 0.4f), 140f);

            // the nose fairing: two half shells, 5.2 m wide, 13 m tall
            fairingA = Group("Fairing half A", Root);
            fairingB = Group("Fairing half B", Root);
            Mesh ha = FairingHalf(0f), hb = FairingHalf(Mathf.PI);
            Part(fairingA, ha, white.M);
            Part(fairingB, hb, white.M);

            BuildRideshare(lit);
            Layers();
        }

        void Layers()
        {
            foreach (Transform t in Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;
        }

        // ------------------------------------------------------------------ NASA's Ares I-X model
        // Resources/EosatAres1A.bytes: NASA 3D Resources "Ares 1 (A)" (NASA / Michael D. Carbajal,
        // https://science.nasa.gov/3d-resources/ares-1-a/), converted for this film: scaled to real size
        // (the first stage 3.7 m wide, the upper stage 5.4 m, ~85 m tall), y = 0 at the top of the upper
        // stage where EOSAT-1 rides, cut into the first stage, the upper stage and the nose (crew capsule
        // mock-up and abort tower) split in two halves, which open like a fairing. Triangles, unindexed.
        bool BuildAres(Shader lit, Shader plume, Mat white, Mat black, Mat metal)
        {
            TextAsset data = Resources.Load<TextAsset>("EosatAres1A");
            if (data == null || data.bytes == null || data.bytes.Length < 16) return false;
            var parts = new Dictionary<string, Mesh>();
            try
            {
                using (var br = new System.IO.BinaryReader(new System.IO.MemoryStream(data.bytes)))
                {
                    if (new string(br.ReadChars(4)) != "ARES") return false;
                    int count = br.ReadInt32();
                    for (int p = 0; p < count; p++)
                    {
                        string name = new string(br.ReadChars(br.ReadInt32()));
                        int n = br.ReadInt32();
                        var v = new Vector3[n];
                        for (int i = 0; i < n; i++) v[i] = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                        var tri = new int[n];
                        for (int i = 0; i + 2 < n; i += 3) { tri[i] = i; tri[i + 1] = i + 2; tri[i + 2] = i + 1; }   // mirrored: flip the winding
                        var m = new Mesh { name = "EOSAT1 Ares I-X " + name };
                        m.vertices = v;
                        m.triangles = tri;
                        m.RecalculateNormals();
                        m.RecalculateBounds();
                        parts[name] = m;
                    }
                }
            }
            catch (System.Exception e)
            {
                Debug.LogWarning("EOSAT-1 film: the Ares I-X model didn't load (" + e.Message + "), using the simple launcher");
                return false;
            }
            if (!parts.ContainsKey("stage1") || !parts.ContainsKey("stage2")) return false;

            secondStage = Group("Upper stage", Root);
            Part(secondStage, parts["stage2"], white.M);
            Cyl(secondStage, metal.M, -0.08f, 0.12f, 1.6f);                       // the satellite's adapter ring
            Cone(secondStage, metal.M, -26.2f, -29f, 2.6f);                       // the upper stage's engine bell
            plume2 = PlumeObj(secondStage, plume, -29f, 90f, 44f, out plume2Mat,
                              new Color(0.85f, 0.9f, 1f), new Color(0.4f, 0.5f, 1f), 2.6f, 2.0f, 0.04f);
            light2 = PlumeLight(secondStage, -32f, new Color(0.7f, 0.78f, 1f), 70f);

            firstStage = Group("First stage", Root);
            Part(firstStage, parts["stage1"], white.M);
            Cyl(firstStage, black.M, -25.4f, 1.6f, 4.9f);                         // the black ring where the stages meet
            Cyl(firstStage, black.M, -64.6f, 2.2f, 4.4f);                         // the dark skirt round the nozzle
            Cone(firstStage, metal.M, -65.4f, -67f, 2.4f);                        // the booster's nozzle
            plume1Width = 10f;
            plume1Length = 120f;
            plume1 = PlumeObj(firstStage, plume, -67f, plume1Length, plume1Width, out plume1Mat,
                              new Color(1f, 0.95f, 0.84f), new Color(1f, 0.56f, 0.2f), 7.5f, 2.4f, 0.12f);
            if (plume1Mat != null) plume1Mat.SetFloat("_Diamonds", 1f);
            light1 = PlumeLight(firstStage, -74f, new Color(1f, 0.7f, 0.4f), 170f);
            StackBottom = 67f;

            // the mirrored model: its +x half ends up on the -x side
            fairingA = Group("Nose half A", Root);
            fairingB = Group("Nose half B", Root);
            if (parts.ContainsKey("noseB")) Part(fairingA, parts["noseB"], white.M);
            if (parts.ContainsKey("noseA")) Part(fairingB, parts["noseA"], white.M);
            return true;
        }


        public void Destroy()
        {
            if (rumble != null) rumble.Stop();
            foreach (Rider r in riders) if (r.T != null) Object.Destroy(r.T.gameObject);
            riders.Clear();
            foreach (Object o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
        }

        /// <summary>The camera's field of view for this frame (Frame sets it), degrees.</summary>
        public float Fov { get; private set; } = 40f;
        /// <summary>For the headset (CinematicVr): which shot, where to stand, what to face, a steady drift (m/s).</summary>
        public int Shot { get; private set; }
        public Vector3 VrEye { get; private set; }
        public Vector3 VrLook { get; private set; }
        public Vector3 VrDrift { get; private set; }

        /// <summary>
        /// One frame of the launch at film time t (0..Seconds): animates the rocket and returns the
        /// camera's pose. S = the satellite, a = the nose direction, up = away from the Earth, side =
        /// level and square to the flight.
        /// </summary>
        public void Frame(float t, float dt, Vector3 S, Vector3 a, Vector3 up, Vector3 side, out Vector3 pos, out Quaternion rot, out float shake)
        {
            t -= Pre;   // the events below are timed from a 5 s countdown: 0 = T-5, 5 = liftoff
            UpdateRideshare(t, dt);

            // ---- the engines, as real ones behave
            // First stage (a solid rocket): lights at T-0 with a flash and the flame growing out of the
            // nozzle, eases off through max-Q (the "throttle bucket"), then burns out over a second,
            // sputtering. Low down its flame is a tight column with shock diamonds; as the air thins
            // it balloons out wide and faint.
            float ign1 = Mathf.Clamp01((t - 4.9f) / 0.35f);
            float bucket = 1f - 0.25f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8.2f, 8.9f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10.2f, 10.9f, t)));
            float tail = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.1f, 13.2f, t));
            float sputter = t > 12.1f && t < 13.3f ? 0.75f + 0.25f * Mathf.PerlinNoise(t * 31f, 0.7f) : 1f;
            float burn1 = ign1 * bucket * tail * sputter;
            float height = Mathf.Pow(Mathf.Clamp01((t - 5f) / 8f), 1.3f);
            // Upper stage (a vacuum engine): a bright start-up transient, then an almost see-through,
            // very wide pale plume, as engines look in space.
            float ign2 = Mathf.Clamp01((t - 16f) / 0.5f) * (1f - Mathf.Clamp01((t - 24f) / 0.4f));
            float start2 = Bump(t, 16f, 0.5f);
            float burn2 = Mathf.Clamp01(ign2 * 0.75f + start2 * 0.8f);

            if (plume1Mat != null)
            {
                plume1Mat.SetFloat("_Throttle", burn1);
                plume1Mat.SetFloat("_Expand", height);
                plume1Mat.SetFloat("_Smoke", 1f - height * 0.85f);
                plume1Mat.SetFloat("_Intensity", Mathf.Lerp(7.5f, 4.5f, height) * (1f + 1.8f * Bump(t, 4.9f, 0.35f)));
            }
            if (plume1 != null)
            {
                float w = plume1Width * Mathf.Lerp(1f, 3.4f, height);
                float l = plume1Length * Mathf.Lerp(0.15f, 1f, ign1) * Mathf.Lerp(1f, 1.5f, height) * Mathf.Lerp(0.6f, 1f, tail);
                plume1.localScale = new Vector3(w, l, w);
                plume1.gameObject.SetActive(burn1 > 0.01f);
            }
            if (plume2Mat != null)
            {
                plume2Mat.SetFloat("_Throttle", burn2);
                plume2Mat.SetFloat("_Expand", 1f);
                plume2Mat.SetFloat("_Smoke", 0f);
            }
            if (plume2 != null) plume2.gameObject.SetActive(burn2 > 0.01f);
            if (light1 != null) light1.intensity = 9f * burn1 * (0.8f + 0.2f * Mathf.PerlinNoise(t * 40f, 3.3f)) * (1f + 2.5f * Bump(t, 4.9f, 0.3f));
            if (light2 != null) light2.intensity = 4f * burn2;

            // ---- the first stage falls away (and keeps tumbling down towards the Earth)
            if (t >= 14.5f && !firstGone)
            {
                firstVel += Vector3.down * 2.5f * dt;   // pushed back by the separation, then left behind
                firstStage.localPosition += firstVel * dt;
                firstStage.localRotation = Quaternion.AngleAxis(5f * dt, new Vector3(1f, 0f, 0.4f).normalized) * firstStage.localRotation;
                if (t > 27f) { firstStage.gameObject.SetActive(false); firstGone = true; }
            }
            // ---- the nose peels open in two
            if (t >= 19f && !fairGone)
            {
                float k = t - 19f;
                fairVelA = new Vector3(2.2f, -0.6f, 0f);
                fairVelB = new Vector3(-2.2f, -0.6f, 0f);
                fairingA.localPosition = fairVelA * k + new Vector3(0.5f, 0f, 0f) * k * k;
                fairingB.localPosition = fairVelB * k + new Vector3(-0.5f, 0f, 0f) * k * k;
                fairingA.localRotation = Quaternion.AngleAxis(-Mathf.Min(70f, 22f * k), Vector3.forward);
                fairingB.localRotation = Quaternion.AngleAxis(Mathf.Min(70f, 22f * k), Vector3.forward);
                if (k > 9f) { fairingA.gameObject.SetActive(false); fairingB.gameObject.SetActive(false); fairGone = true; }
            }

            // ---- the camera
            Vector3 fwd = Vector3.Cross(side, a).normalized;   // square to the rocket and to "side"
            Vector3 nozzle = S - a * (StackBottom + 0.5f);
            shake = 0f;
            Fov = 40f;
            VrDrift = Vector3.zero;
            if (t < 5f)
            {
                Shot = 0;   // by the flame end of the rocket, rising slowly up its side
                VrEye = nozzle + a * 6f + side * 20f + fwd * 4f;
                VrLook = S - a * 35f;
                VrDrift = a * 3f;
                // the countdown: a slow crane up the length of the rocket, standing silent
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-5f, 5f, t));
                pos = S - a * Mathf.Lerp(StackBottom - 6f, 4f, k) + side * Mathf.Lerp(30f, 24f, k) + fwd * 9f;
                Vector3 look = S - a * Mathf.Lerp(StackBottom - 14f, 2f, k);
                rot = Quaternion.LookRotation(look - pos, a);
                Fov = 38f;
                shake = t > 3.5f ? 0.08f * (t - 3.5f) : 0f;   // something stirring
            }
            else if (t < 8.2f)
            {
                Shot = 1;   // beside the flame as it lights; the rocket climbs away (you drift back, steadily)
                VrEye = nozzle - a * 4f + side * 26f;
                VrLook = S - a * 40f;
                VrDrift = -a * 11f;
                // liftoff: from a camera low by the plume, the rocket pulling away from it, faster and faster
                float k = t - 5f;
                pos = nozzle - a * (8f + 2.2f * k * k * k) + side * 26f + fwd * 6f;
                Vector3 look = S - a * (StackBottom * 0.55f);
                rot = Quaternion.LookRotation(look - pos, a);
                Fov = 50f;
                shake = burn1 * (0.9f + 1.4f * Bump(t, 5f, 0.9f));
            }
            else if (t < 12.6f)
            {
                Shot = 2;   // standing on the rocket's side halfway down: look down past the flame at the Earth
                VrEye = nozzle + a * 36f + side * 6f;
                VrLook = nozzle - a * 40f;
                // on board, looking down the rocket's side past the flame at the Earth: a dolly zoom
                // (the camera slides in as the lens widens) keeps the rocket the same size while the
                // Earth falls away into the distance
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8.2f, 12.6f, t));
                float d = Mathf.Lerp(78f, 22f, k);
                Fov = 2f * Mathf.Atan(15f / d) * Mathf.Rad2Deg;
                pos = nozzle + a * d + side * 6.5f + fwd * 2.5f;
                Vector3 look = nozzle - a * 30f;
                rot = Quaternion.LookRotation(look - pos, side);
                shake = burn1 * (0.3f + 1.1f * Bump(t, 9.3f, 1.6f));   // max-Q
            }
            else if (t < 16.2f)
            {
                Shot = 3;   // off to the side of the join, as the first stage drops away
                VrEye = S - a * 29f + side * 17f + fwd * 4f;
                VrLook = S - a * 26f;
                // staging: close on the join between the stages as the first stage drops away
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.6f, 16.2f, t));
                pos = S - a * Mathf.Lerp(30f, 34f, k) + side * Mathf.Lerp(18f, 22f, k) + fwd * 5f;
                Vector3 look = S - a * Mathf.Lerp(24f, 30f, k);
                rot = Quaternion.LookRotation(look - pos, a);
                shake = 0.3f * burn1 + 0.5f * Bump(t, 14.5f, 0.6f);
            }
            else if (t < 19f)
            {
                Shot = 4;   // on the upper stage: look down at its pale flame and the spent stage falling away
                VrEye = S - a * 12f + side * 5.5f;
                VrLook = S - a * 60f;
                // on board the upper stage, looking down past its pale flame at the spent first stage
                // tumbling away towards the Earth, which falls away again (another dolly zoom)
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(16.2f, 19f, t));
                Vector3 bell = S - a * 26.5f;
                float d = Mathf.Lerp(40f, 14f, k);
                Fov = 2f * Mathf.Atan(10f / d) * Mathf.Rad2Deg;
                pos = bell + a * d + side * 5.2f + fwd * 1.5f;
                rot = Quaternion.LookRotation(bell - a * 40f - pos, side);
                shake = 0.25f * burn2 + 0.6f * Bump(t, 16f, 0.5f);
            }
            else if (t < 24f)
            {
                Shot = 5;   // ahead and to the side of the nose as it splits
                VrEye = S + a * 18f + side * 16f + fwd * 4f;
                VrLook = S + a * 5f;
                // the nose: ahead and to the side as it splits
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(19f, 24f, t));
                pos = S + a * Mathf.Lerp(28f, 18f, k) + side * Mathf.Lerp(24f, 17f, k) + fwd * 4f;
                rot = Quaternion.LookRotation(S + a * 5f - pos, a);
                shake = 0.18f * burn2 + 0.3f * Bump(t, 19f, 0.5f);
            }
            else
            {
                Shot = 6;   // right by the satellites: the rideshares float off past you
                VrEye = S - a * 2.5f + side * 6.5f + fwd * 2f;
                VrLook = S;
                // coast and the deploy countdown: by the upper stage, the other satellites pushed off
                // first, EOSAT-1 on top waiting its turn
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(24f, Seconds - Pre, t));
                pos = S - a * Mathf.Lerp(9f, 6f, k) + side * Mathf.Lerp(10f, 7f, k) + fwd * 3f;
                rot = Quaternion.LookRotation(S - pos, a);
            }
        }

        // ------------------------------------------------------------------ rideshare: other small satellites
        // Real launches often carry several satellites. Four small ones ride round the top of the upper
        // stage: two are pushed off before EOSAT-1 (after the nose opens), two after it, each spinning off
        // slowly on its own way.
        sealed class Rider { public Transform T; public float At; public Vector3 Push; public Vector3 Spin; public bool Gone; }
        readonly List<Rider> riders = new List<Rider>();
        static readonly float[] RiderAt = { 26.5f, 28.2f, 31.5f, 33.5f };   // after the 5 s countdown; the release is at 30

        void BuildRideshare(Shader lit)
        {
            if (lit == null) return;
            Mat gold = new Mat(this, lit, new Color(0.95f, 0.72f, 0.32f), 0.9f, 0.6f);
            Mat cells = new Mat(this, lit, new Color(0.05f, 0.08f, 0.22f), 0.3f, 0.85f);
            Mat frame = new Mat(this, lit, new Color(0.75f, 0.75f, 0.78f), 0.8f, 0.5f);
            for (int i = 0; i < RiderAt.Length; i++)
            {
                float ang = (45f + 90f * i) * Mathf.Deg2Rad;
                Vector3 at = new Vector3(Mathf.Cos(ang) * 1.75f, 0.45f, Mathf.Sin(ang) * 1.75f);
                Transform r = Group("Rideshare satellite " + (i + 1), Root);
                r.localPosition = at;
                r.localRotation = Quaternion.Euler(0f, -ang * Mathf.Rad2Deg, 0f);
                float s = i % 2 == 0 ? 1f : 0.75f;                       // two sizes
                Box(r, gold.M, Vector3.zero, new Vector3(0.55f, 0.75f, 0.55f) * s);
                Box(r, frame.M, new Vector3(0f, 0.4f * s, 0f), new Vector3(0.6f, 0.05f, 0.6f) * s);
                Box(r, cells.M, new Vector3(0f, 0f, 0.29f * s), new Vector3(0.5f, 0.7f, 0.01f) * s);   // body-mounted cells
                Box(r, cells.M, new Vector3(0.55f * s, 0.1f, 0f), new Vector3(0.55f, 0.01f, 0.45f) * s);   // a small wing
                Vector3 outward = new Vector3(Mathf.Cos(ang), 0.25f, Mathf.Sin(ang)).normalized;
                riders.Add(new Rider
                {
                    T = r, At = RiderAt[i], Push = outward * (0.55f + 0.15f * i),
                    Spin = new Vector3(Random.Range(-25f, 25f), Random.Range(-40f, 40f), Random.Range(-25f, 25f)),
                });
            }
        }

        void Box(Transform parent, Material m, Vector3 at, Vector3 size)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = at;
            g.transform.localScale = size;
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        void UpdateRideshare(float t, float dt)
        {
            foreach (Rider r in riders)
            {
                if (r.T == null || t < r.At) continue;
                if (!r.Gone)
                {
                    // pushed off: from here on it flies on its own (in the world, not with the stage)
                    r.Gone = true;
                    Vector3 worldPush = r.T.parent != null ? r.T.parent.TransformDirection(r.Push) : r.Push;
                    r.T.SetParent(null, true);
                    r.Push = worldPush;
                }
                r.T.position += r.Push * dt;
                r.T.rotation = Quaternion.Euler(r.Spin * dt) * r.T.rotation;
            }
        }

        /// <summary>After the film's own release: keep the riders moving (Cinematic calls this every frame).</summary>
        public void AfterRelease(float tAfter, float dt)
        {
            UpdateRideshare(tAfter + Seconds - Pre, dt);
        }

        static float Bump(float t, float at, float width)
        {
            float x = (t - at) / width;
            return x < 0f ? 0f : Mathf.Exp(-x * 2.5f) * Mathf.Clamp01(x * 6f);
        }

        // ---- the webcast captions and numbers
        public string Countdown(float t)
        {
            float end = 5f + Pre;
            if (t >= end) return null;
            int n = Mathf.CeilToInt(end - t);
            return n >= 1 && n <= 10 ? "T − " + n : null;
        }

        public string Caption(float t, out float alpha)
        {
            t -= Pre;
            alpha = 0f;
            for (int i = EventAt.Length - 1; i >= 0; i--)
            {
                if (t < EventAt[i]) continue;
                float k = t - EventAt[i];
                if (k > 3f) return null;
                alpha = Mathf.Clamp01(k / 0.25f) * Mathf.Clamp01((3f - k) / 0.6f);
                if (i == EventAt.Length - 1)
                {
                    int n = Mathf.CeilToInt(Seconds - Pre - t);
                    return n >= 1 ? "PAYLOAD DEPLOY  IN  " + n : "PAYLOAD DEPLOY";
                }
                return EventText[i];
            }
            return null;
        }

        public string Telemetry(float t)
        {
            t -= Pre;
            if (t < 5f) return null;
            float met = Lerp(ProfT, ProfMet, t), v = Lerp(ProfT, ProfSpeed, t), h = Lerp(ProfT, ProfAlt, t);
            int m = Mathf.FloorToInt(met / 60f), s = Mathf.FloorToInt(met % 60f), hh = m / 60;
            m %= 60;
            string stage = t < 14.5f ? "STAGE 1" : "STAGE 2";
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            return "T+ " + hh.ToString("00", inv) + ":" + m.ToString("00", inv) + ":" + s.ToString("00", inv) +
                   "      " + stage + "      SPEED  " + v.ToString("N0", inv) + " km/h      ALTITUDE  " + h.ToString("0.0", inv) + " km";
        }

        static float Lerp(float[] xs, float[] ys, float x)
        {
            if (x <= xs[0]) return ys[0];
            for (int i = 1; i < xs.Length; i++)
                if (x <= xs[i]) return Mathf.Lerp(ys[i - 1], ys[i], (x - xs[i - 1]) / (xs[i] - xs[i - 1]));
            return ys[ys.Length - 1];
        }

        // ---- sound: a low rocket roar made from filtered noise, louder with the first stage
        public void Sound(GameObject host, float t, float master)
        {
            t -= Pre;
            if (rumble == null)
            {
                rumble = host.AddComponent<AudioSource>();
                owned.Add(rumble);
                rumble.loop = true;
                rumble.playOnAwake = false;
                rumble.spatialBlend = 0f;
                rumble.clip = Roar();
                owned.Add(rumble.clip);
                rumble.volume = 0f;
                rumble.Play();
            }
            float pre = Mathf.Clamp01((t + Pre) / 10f) * 0.18f;                                         // the countdown hum
            float roar = Mathf.Clamp01((t - 4.9f) / 0.2f) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(12.1f, 13.2f, t)))   // dies with the burnout
                         * (1f - 0.2f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(8.2f, 8.9f, t)) * (1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(10.2f, 10.9f, t))));
            float second = Mathf.Clamp01((t - 16f) / 0.6f) * (1f - Mathf.Clamp01((t - 24f) / 0.4f)) * 0.25f;
            rumble.volume = master * Mathf.Max(pre * (t < 5f ? 1f : 0f), Mathf.Max(roar, second));
            rumble.pitch = t < 13f ? 0.8f + 0.25f * Mathf.Clamp01((t - 5f) / 8f) : 0.7f;
        }

        static AudioClip Roar()
        {
            const int rate = 22050;
            int n = rate * 4;
            var data = new float[n];
            var rnd = new System.Random(7);
            float lp1 = 0f, lp2 = 0f, crackle = 0f;
            for (int i = 0; i < n; i++)
            {
                float white = (float)(rnd.NextDouble() * 2.0 - 1.0);
                lp1 += (white - lp1) * 0.04f;          // deep rumble
                lp2 += (white - lp2) * 0.25f;          // the hiss on top
                if (rnd.NextDouble() < 0.002) crackle = (float)(rnd.NextDouble() * 2.0 - 1.0);
                crackle *= 0.995f;
                data[i] = lp1 * 3.2f + lp2 * 0.35f + crackle * 0.25f;
            }
            // seamless loop: cross-fade the end into the start
            int fade = rate / 4;
            for (int i = 0; i < fade; i++)
            {
                float k = (float)i / fade;
                data[n - fade + i] = data[n - fade + i] * (1f - k) + data[i] * k;
            }
            float peak = 0.001f;
            for (int i = 0; i < n; i++) peak = Mathf.Max(peak, Mathf.Abs(data[i]));
            for (int i = 0; i < n; i++) data[i] = data[i] / peak * 0.9f;
            AudioClip c = AudioClip.Create("EOSAT1 Rocket Roar", n - fade, 1, rate, false);
            var trimmed = new float[n - fade];
            System.Array.Copy(data, fade, trimmed, 0, n - fade);
            c.SetData(trimmed, 0);
            return c;
        }

        // ---- building blocks
        sealed class Mat
        {
            public Material M;
            public Mat(CinematicLaunch owner, Shader sh, Color c, float metallic, float smooth)
            {
                M = new Material(sh) { name = "EOSAT1 Launcher (film)" };
                if (M.HasProperty("_BaseColor")) M.SetColor("_BaseColor", c);
                if (M.HasProperty("_Color")) M.SetColor("_Color", c);
                if (M.HasProperty("_Metallic")) M.SetFloat("_Metallic", metallic);
                if (M.HasProperty("_Smoothness")) M.SetFloat("_Smoothness", smooth);
                if (M.HasProperty("_Cull")) M.SetFloat("_Cull", 0f);   // both sides (the fairing shells)
                owner.owned.Add(M);
            }
        }

        static Transform Group(string name, Transform parent)
        {
            var g = new GameObject(name);
            g.transform.SetParent(parent, false);
            return g.transform;
        }

        /// <summary>A cylinder centred at y (along +Y), height h, diameter d.</summary>
        void Cyl(Transform parent, Material m, float y, float h, float d)
        {
            GameObject g = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Collider c = g.GetComponent<Collider>();
            if (c != null) Object.Destroy(c);
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(0f, y, 0f);
            g.transform.localScale = new Vector3(d, h * 0.5f, d);   // Unity's cylinder is 2 tall
            g.GetComponent<MeshRenderer>().sharedMaterial = m;
        }

        Mesh coneMesh;

        /// <summary>An engine bell: its narrow end (throat) at yTop, opening to diameter d at yBottom.</summary>
        Transform Cone(Transform parent, Material m, float yTop, float yBottom, float d)
        {
            if (coneMesh == null) { coneMesh = ProceduralMeshes.Cone(28, "EOSAT1 Bell"); owned.Add(coneMesh); }
            var g = new GameObject("Engine bell");
            g.transform.SetParent(parent, false);
            // the cone's base (wide) at y = 0, tip at 1: base at yBottom, tip (throat) towards yTop
            g.transform.localPosition = new Vector3(0f, yBottom, 0f);
            g.transform.localScale = new Vector3(d, (yTop - yBottom) * 1.25f, d);
            g.AddComponent<MeshFilter>().sharedMesh = coneMesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
            return g.transform;
        }

        Mesh boxMesh;

        /// <summary>A box x, z -0.5..0.5, y 0..1, for the plume shader to march through.</summary>
        static Mesh PlumeBox()
        {
            var v = new Vector3[8];
            for (int i = 0; i < 8; i++) v[i] = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? 0f : 1f, (i & 4) == 0 ? -0.5f : 0.5f);
            int[] tri =
            {
                0, 2, 1, 1, 2, 3,   4, 5, 6, 5, 7, 6,   0, 1, 4, 1, 5, 4,
                2, 6, 3, 3, 6, 7,   0, 4, 2, 2, 4, 6,   1, 3, 5, 3, 7, 5,
            };
            var m = new Mesh { name = "EOSAT1 Plume Box" };
            m.vertices = v;
            m.triangles = tri;
            m.RecalculateBounds();
            return m;
        }

        Transform PlumeObj(Transform parent, Shader sh, float yNozzle, float length, float width, out Material mat,
                           Color core, Color edge, float intensity, float falloff, float nozzle)
        {
            mat = null;
            if (sh == null) return null;
            if (boxMesh == null) { boxMesh = PlumeBox(); owned.Add(boxMesh); }
            mat = new Material(sh) { name = "EOSAT1 Plume (film)" };
            mat.SetColor("_Core", core);
            mat.SetColor("_Edge", edge);
            mat.SetFloat("_Intensity", intensity);
            mat.SetFloat("_Falloff", falloff);
            mat.SetFloat("_Throttle", 0f);
            if (mat.HasProperty("_Nozzle")) mat.SetFloat("_Nozzle", nozzle);
            owned.Add(mat);
            var g = new GameObject("Plume");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(0f, yNozzle, 0f);
            g.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);   // streaming back (-Y)
            g.transform.localScale = new Vector3(width, length, width);
            g.AddComponent<MeshFilter>().sharedMesh = boxMesh;
            var r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            g.SetActive(false);
            return g.transform;
        }

        static Light PlumeLight(Transform parent, float y, Color c, float range)
        {
            var g = new GameObject("Engine light");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(0f, y, 0f);
            Light l = g.AddComponent<Light>();
            l.type = LightType.Point;
            l.color = c;
            l.range = range;
            l.intensity = 0f;
            l.shadows = LightShadows.None;
            return l;
        }

        void Part(Transform parent, Mesh mesh, Material m)
        {
            owned.Add(mesh);
            var g = new GameObject("Shell");
            g.transform.SetParent(parent, false);
            g.AddComponent<MeshFilter>().sharedMesh = mesh;
            g.AddComponent<MeshRenderer>().sharedMaterial = m;
        }

        /// <summary>Half of the nose fairing (angles a0 .. a0 + pi): a 5.2 m cylinder 6.5 m tall, then an ogive to the tip at 13 m.</summary>
        static Mesh FairingHalf(float a0)
        {
            var prof = new List<Vector2>();   // (radius, y)
            prof.Add(new Vector2(2.6f, -0.3f));
            prof.Add(new Vector2(2.6f, 6.2f));
            for (int i = 1; i <= 12; i++)
            {
                float k = i / 12f;
                prof.Add(new Vector2(2.6f * Mathf.Sqrt(1f - k * k * 0.98f) * (1f - k * 0.15f), 6.2f + 6.8f * k));
            }
            const int seg = 24;
            var v = new List<Vector3>();
            var tri = new List<int>();
            for (int j = 0; j < prof.Count; j++)
                for (int i = 0; i <= seg; i++)
                {
                    float a = a0 + Mathf.PI * i / seg;
                    v.Add(new Vector3(Mathf.Cos(a) * prof[j].x, prof[j].y, Mathf.Sin(a) * prof[j].x));
                }
            int cols = seg + 1;
            for (int j = 0; j < prof.Count - 1; j++)
                for (int i = 0; i < seg; i++)
                {
                    int p = j * cols + i, q = p + cols;
                    tri.Add(p); tri.Add(q); tri.Add(p + 1);
                    tri.Add(p + 1); tri.Add(q); tri.Add(q + 1);
                }
            var m = new Mesh { name = "EOSAT1 Fairing Half" };
            m.SetVertices(v);
            m.SetTriangles(tri, 0);
            m.RecalculateNormals();
            m.RecalculateBounds();
            return m;
        }
    }
}
