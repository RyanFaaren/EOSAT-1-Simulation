// EOSAT-1 VR - the launch part of the F6 film: a generic two-stage launcher (no maker's names or
// markings) carrying EOSAT-1 inside its nose fairing, from ignition to the payload's release.
//
//   0     black: "T - 5 ... 1", a low rumble rising
//   5     ignition flash, "LIFTOFF": chase camera on the whole rocket, first-stage plume, heavy shake
//   9     "MAX-Q": a hard buffet
//   13    "MAIN ENGINE CUTOFF": the plume dies, silence
//   14.5  "STAGE SEPARATION": the first stage falls away, tumbling
//   16    "SECOND ENGINE START": the vacuum engine lights, a huge pale plume
//   19    "FAIRING SEPARATION": the nose fairing splits in two and peels away: EOSAT-1 is revealed
//   24    "SECOND ENGINE CUTOFF": coast
//   27    "PAYLOAD DEPLOY" 3 2 1 - then the satellite is released (Cinematic takes over: the tumble)
//
// The rocket is built from simple shapes at real size (a 3.7 m wide, ~70 m stack: the satellite is
// small beside it), its nose along the satellite's +Z (the Unity root's +Y), riding on the satellite's
// back exactly as Cinematic's earlier upper stage did; after the release the root (the second stage,
// with whatever is left) falls away. Engine light from point lights at the plumes. A launch webcast's
// numbers (mission time, speed, altitude) run in the corner, time-compressed.
using System.Collections.Generic;
using UnityEngine;

namespace Eosat1
{
    public sealed class CinematicLaunch
    {
        public const float Seconds = 30f;   // from the black screen to the release
        public Transform Root { get; private set; }

        readonly List<Object> owned = new List<Object>();
        Transform firstStage, secondStage, fairingA, fairingB, plume1, plume2;
        Material plume1Mat, plume2Mat;
        Light light1, light2;
        Vector3 firstVel, fairVelA, fairVelB;
        bool firstGone, fairGone;
        AudioSource rumble;

        // ---- the events, for the captions and the numbers
        static readonly float[] EventAt = { 5f, 9f, 13f, 14.5f, 16f, 19f, 24f, 27f };
        static readonly string[] EventText =
        {
            "LIFTOFF", "MAX-Q", "MAIN ENGINE CUTOFF", "STAGE SEPARATION", "SECOND ENGINE START",
            "FAIRING SEPARATION", "SECOND ENGINE CUTOFF", "PAYLOAD DEPLOY",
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

            // the stack along +Y (the nose), y = 0 at the satellite's rear face: below it the adapter,
            // the second stage, its engine, the interstage and the first stage; above it the fairing
            const float R = 1.85f;   // 3.7 m wide
            secondStage = Group("Second stage", Root);
            Cyl(secondStage, metal.M, 0.12f, 0.12f, 1.1f);                 // payload adapter
            Cyl(secondStage, white.M, -6.3f, 6.2f, R * 2f);                // second stage tank, 12.4 m
            Cone(secondStage, metal.M, -12.4f, -16f, 3.0f);                // the big vacuum engine bell
            plume2 = PlumeObj(secondStage, plume, -16f, 70f, 34f, out plume2Mat,
                              new Color(0.85f, 0.9f, 1f), new Color(0.45f, 0.55f, 1f), 3.2f, 2.2f);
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
            plume1 = PlumeObj(firstStage, plume, -61f, 95f, 11f, out plume1Mat,
                              new Color(1f, 0.93f, 0.78f), new Color(1f, 0.55f, 0.18f), 7f, 2.6f);
            light1 = PlumeLight(firstStage, -68f, new Color(1f, 0.7f, 0.4f), 140f);

            // the nose fairing: two half shells, 5.2 m wide, 13 m tall
            fairingA = Group("Fairing half A", Root);
            fairingB = Group("Fairing half B", Root);
            Mesh ha = FairingHalf(0f), hb = FairingHalf(Mathf.PI);
            Part(fairingA, ha, white.M);
            Part(fairingB, hb, white.M);

            foreach (Transform t in Root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;
        }

        public void Destroy()
        {
            if (rumble != null) rumble.Stop();
            foreach (Object o in owned) if (o != null) Object.Destroy(o);
            owned.Clear();
        }

        /// <summary>
        /// One frame of the launch at film time t (0..Seconds): animates the rocket and returns the
        /// camera's pose. S = the satellite, a = the nose direction, up = away from the Earth.
        /// </summary>
        public void Frame(float t, float dt, Vector3 S, Vector3 a, Vector3 up, Vector3 side, out Vector3 pos, out Quaternion rot, out float shake)
        {
            // ---- engines
            float burn1 = Mathf.Clamp01((t - 4.9f) / 0.25f) * (1f - Mathf.Clamp01((t - 13f) / 0.3f));
            float burn2 = Mathf.Clamp01((t - 16f) / 0.6f) * (1f - Mathf.Clamp01((t - 24f) / 0.4f));
            if (plume1Mat != null) plume1Mat.SetFloat("_Throttle", burn1);
            if (plume2Mat != null) plume2Mat.SetFloat("_Throttle", burn2);
            if (light1 != null) light1.intensity = 9f * burn1 * (0.85f + 0.15f * Mathf.Sin(Time.time * 47f));
            if (light2 != null) light2.intensity = 4f * burn2;
            if (plume1 != null) plume1.gameObject.SetActive(burn1 > 0.01f);
            if (plume2 != null) plume2.gameObject.SetActive(burn2 > 0.01f);

            // ---- the first stage falls away
            if (t >= 14.5f && !firstGone)
            {
                firstVel += Vector3.down * 2.5f * dt;   // pushed back by the separation, then left behind
                firstStage.localPosition += firstVel * dt;
                firstStage.localRotation = Quaternion.AngleAxis(4f * dt, new Vector3(1f, 0f, 0.4f).normalized) * firstStage.localRotation;
                if (t > 26f) { firstStage.gameObject.SetActive(false); firstGone = true; }
            }
            // ---- the fairing peels off in two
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
            shake = 0f;
            if (t < 13f)
            {
                // the chase: the whole rocket climbing, its plume streaming back
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(5f, 13f, t));
                pos = S - a * Mathf.Lerp(78f, 62f, k) + side * Mathf.Lerp(46f, 34f, k) - up * 12f;
                Vector3 look = S - a * Mathf.Lerp(40f, 32f, k);
                rot = Quaternion.LookRotation(look - pos, up);
                shake = burn1 * (0.55f + 0.9f * Bump(t, 5f, 0.7f) + 0.8f * Bump(t, 9.3f, 1.4f));   // liftoff, max-Q
            }
            else if (t < 18.5f)
            {
                // staging: close on the interstage, the first stage dropping away, the second engine lighting
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(13f, 18.5f, t));
                pos = S - a * Mathf.Lerp(26f, 30f, k) + side * Mathf.Lerp(16f, 19f, k) + up * 5f;
                Vector3 look = S - a * Mathf.Lerp(15f, 20f, k);
                rot = Quaternion.LookRotation(look - pos, up);
                shake = 0.35f * Bump(t, 14.5f, 0.6f) + 0.25f * burn2;
            }
            else if (t < 24f)
            {
                // the fairing: ahead and to the side of the nose as it splits
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(18.5f, 24f, t));
                pos = S + a * Mathf.Lerp(16f, 11f, k) + side * Mathf.Lerp(18f, 13f, k) + up * 4f;
                rot = Quaternion.LookRotation(S + a * 3f - pos, up);
                shake = 0.18f * burn2 + 0.3f * Bump(t, 19f, 0.5f);
            }
            else
            {
                // coast and the deploy countdown: behind the second stage, looking at EOSAT-1 on top
                float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(24f, Seconds, t));
                pos = S - a * Mathf.Lerp(9f, 7f, k) + side * Mathf.Lerp(8f, 6f, k) + up * 2.5f;
                rot = Quaternion.LookRotation(S - pos, up);
            }
        }

        static float Bump(float t, float at, float width)
        {
            float x = (t - at) / width;
            return x < 0f ? 0f : Mathf.Exp(-x * 2.5f) * Mathf.Clamp01(x * 6f);
        }

        // ---- the webcast captions and numbers
        public string Countdown(float t)
        {
            if (t >= 5f) return null;
            int n = Mathf.CeilToInt(5f - t);
            return n >= 1 && n <= 5 ? "T − " + n : null;
        }

        public string Caption(float t, out float alpha)
        {
            alpha = 0f;
            for (int i = EventAt.Length - 1; i >= 0; i--)
            {
                if (t < EventAt[i]) continue;
                float k = t - EventAt[i];
                if (k > 3f) return null;
                alpha = Mathf.Clamp01(k / 0.25f) * Mathf.Clamp01((3f - k) / 0.6f);
                if (i == EventAt.Length - 1)
                {
                    int n = Mathf.CeilToInt(Seconds - t);
                    return n >= 1 ? "PAYLOAD DEPLOY  IN  " + n : "PAYLOAD DEPLOY";
                }
                return EventText[i];
            }
            return null;
        }

        public string Telemetry(float t)
        {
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
            float pre = Mathf.Clamp01(t / 5f) * 0.15f;                                         // the countdown hum
            float roar = Mathf.Clamp01((t - 4.9f) / 0.2f) * (1f - Mathf.Clamp01((t - 13f) / 0.15f));   // dead silence at cutoff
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

        Transform PlumeObj(Transform parent, Shader sh, float yNozzle, float length, float width, out Material mat,
                           Color core, Color edge, float intensity, float falloff)
        {
            mat = null;
            if (sh == null) return null;
            if (coneMesh == null) { coneMesh = ProceduralMeshes.Cone(28, "EOSAT1 Bell"); owned.Add(coneMesh); }
            mat = new Material(sh) { name = "EOSAT1 Plume (film)" };
            mat.SetColor("_Core", core);
            mat.SetColor("_Edge", edge);
            mat.SetFloat("_Intensity", intensity);
            mat.SetFloat("_Falloff", falloff);
            mat.SetFloat("_Throttle", 0f);
            owned.Add(mat);
            var g = new GameObject("Plume");
            g.transform.SetParent(parent, false);
            g.transform.localPosition = new Vector3(0f, yNozzle, 0f);
            g.transform.localRotation = Quaternion.Euler(180f, 0f, 0f);   // streaming back (-Y)
            g.transform.localScale = new Vector3(width, length, width);
            g.AddComponent<MeshFilter>().sharedMesh = coneMesh;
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
