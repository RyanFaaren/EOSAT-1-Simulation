// EOSAT-1 VR - the F6 film in the headset. Moving someone's view about the way the laptop film's
// camera does (swinging, shaking, speeding up) makes people sick, so in the headset the film is
// told as a run of places to stand instead: at each cut the view fades to black for a moment and
// you are put somewhere new, facing the action; then you stay put (or drift at a steady, gentle
// speed, never speeding up) and look around freely while it all happens round you. The rocket
// at full size beside you, the flame below, the satellite tumbling right in front of you.
// The countdown, captions and title float in front of you; the flash and fades are a sphere
// round your head. Your place and turn are put back afterwards.
// Skip: click either thumbstick in (or Space / Esc on the laptop).
using System;
using UnityEngine;
using UnityEngine.XR;

namespace Eosat1
{
    public sealed class CinematicVr
    {
        VrRig rig;
        Transform head;
        Vector3 rigPosWas;
        Quaternion rigRotWas;
        GameObject root;
        Material fadeMat, textMat;
        Font font;
        Transform fade, board;
        TextMesh big, cap, tele, titleText, subText, loadText;
        int shot = int.MinValue;
        float cutStart = -10f, placedAt;
        bool placed;
        Vector3 pendingEye, pendingLook, pendingDrift, basePos, drift;
        Quaternion baseRot;
        float lastNow;

        /// <summary>The headset version, or null if there is no VR rig to move.</summary>
        public static CinematicVr Begin()
        {
            VrRig r = UnityEngine.Object.FindAnyObjectByType<VrRig>();
            if (r == null || r.head == null) return null;
            var v = new CinematicVr { rig = r, head = r.head };
            v.rigPosWas = r.transform.position;
            v.rigRotWas = r.transform.rotation;
            v.Build();
            return v;
        }

        void Build()
        {
            Shader sh = Shader.Find("EOSAT1/VrOverlay");
            if (sh == null) sh = Shader.Find("EOSAT1/HudText");
            root = new GameObject("Film (headset)");
            // the fade: a sphere round the head
            GameObject s = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Collider c = s.GetComponent<Collider>();
            if (c != null) UnityEngine.Object.Destroy(c);
            s.name = "Film fade";
            s.transform.SetParent(head, false);
            s.transform.localScale = Vector3.one * 0.5f;
            fadeMat = new Material(sh) { name = "EOSAT1 Film Fade", renderQueue = 4000 };
            fadeMat.SetColor("_Color", Color.black);
            s.GetComponent<MeshRenderer>().sharedMaterial = fadeMat;
            fade = s.transform;

            // the words: a board that follows your gaze lazily, two metres out
            font = LoadFont();
            textMat = new Material(sh) { name = "EOSAT1 Film Text", renderQueue = 4010 };
            if (textMat.HasProperty("_UseVertexColor")) textMat.SetFloat("_UseVertexColor", 1f);
            if (font != null && font.material != null) textMat.SetTexture("_MainTex", font.material.mainTexture);
            Font.textureRebuilt += OnFontRebuilt;
            board = new GameObject("Film words").transform;
            board.SetParent(root.transform, false);
            big = Text("Countdown", new Vector3(0f, 0.12f, 0f), 0.32f);
            cap = Text("Caption", new Vector3(0f, -0.32f, 0f), 0.085f);
            tele = Text("Numbers", new Vector3(0f, -0.48f, 0f), 0.042f);
            titleText = Text("Title", new Vector3(0f, 0.1f, 0f), 0.24f);
            subText = Text("Subtitle", new Vector3(0f, -0.12f, 0f), 0.05f);
            loadText = Text("Loading", new Vector3(0f, 0f, 0f), 0.07f);
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;
            fade.gameObject.layer = ViewDirector.HiddenFromSatCameraLayer;
            PlaceBoard(true);
        }

        void OnFontRebuilt(Font f)
        {
            if (f == font && textMat != null && f.material != null) textMat.SetTexture("_MainTex", f.material.mainTexture);
        }

        static Font LoadFont()
        {
            Font f = null;
            try { f = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); } catch (Exception) { f = null; }
            if (f == null) { try { f = Resources.GetBuiltinResource<Font>("Arial.ttf"); } catch (Exception) { f = null; } }
            if (f == null) f = Font.CreateDynamicFontFromOSFont("Arial", 64);
            return f;
        }

        TextMesh Text(string name, Vector3 at, float lineHeight)
        {
            TextMesh tm = MenuKit.Text(name, board, at, "", lineHeight, Color.white, TextAnchor.MiddleCenter, font, textMat);
            tm.richText = false;
            return tm;
        }

        void PlaceBoard(bool now)
        {
            if (board == null || head == null) return;
            Vector3 f = head.forward;
            Vector3 up = rig.transform.up;
            Vector3 flat = Vector3.ProjectOnPlane(f, up);
            if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(head.up, up);
            flat.Normalize();
            Vector3 want = head.position + flat * 2.2f - up * 0.15f;
            float k = now ? 1f : 1f - Mathf.Exp(-Time.unscaledDeltaTime * 2.5f);
            board.position = Vector3.Lerp(board.position, want, k);
            Vector3 away = board.position - head.position;
            if (away.sqrMagnitude > 1e-6f) board.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(away, up).normalized, up);
        }

        /// <summary>
        /// Each frame: which shot this is, where to stand for it (eye), what to face (look) and a
        /// steady drift (m/s). A new id cuts: a quick fade out, the move, a fade back in.
        /// </summary>
        public void Shot(int id, Vector3 eye, Vector3 look, Vector3 driftPerSecond, float now)
        {
            lastNow = now;
            if (id != shot)
            {
                bool first = shot == int.MinValue;
                shot = id;
                pendingEye = eye;
                pendingLook = look;
                pendingDrift = driftPerSecond;
                placed = false;
                cutStart = first ? now - 0.25f : now;   // the first one: already black
            }
            if (!placed && now - cutStart >= 0.25f)
            {
                Place(pendingEye, pendingLook);
                drift = pendingDrift;
                placedAt = now;
                placed = true;
            }
            if (placed)
                rig.transform.SetPositionAndRotation(basePos + drift * (now - placedAt), baseRot);
        }

        void Place(Vector3 eye, Vector3 look)
        {
            Transform t = rig.transform;
            Vector3 headLocal = t.InverseTransformPoint(head.position);
            Vector3 headForward = t.InverseTransformDirection(head.forward);
            float headYaw = Mathf.Atan2(headForward.x, headForward.z) * Mathf.Rad2Deg;
            Vector3 to = look - eye;
            to.y = 0f;
            float wantYaw = to.sqrMagnitude > 1e-6f ? Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg : t.eulerAngles.y + headYaw;
            baseRot = Quaternion.Euler(0f, wantYaw - headYaw, 0f);   // always upright: no tilting the world
            basePos = eye - baseRot * headLocal;
            t.SetPositionAndRotation(basePos, baseRot);
            PlaceBoard(true);
        }

        /// <summary>Each frame: the fade, flash and the floating words.</summary>
        public void Overlay(float black, float flash, bool loading, string title, string countdown, string caption,
                            float captionAlpha, string numbers, string bigTitle, string subtitle, float titleAlpha)
        {
            float k = Time.unscaledTime;   // (the cut uses the film's clock)
            float c = lastNow - cutStart;
            float cut = shot == int.MinValue ? 1f
                      : c < 0.25f ? Mathf.Clamp01(c / 0.25f)
                      : c < 0.35f ? 1f
                      : 1f - Mathf.Clamp01((c - 0.35f) / 0.3f);
            float dark = Mathf.Max(black, cut);
            if (fadeMat != null)
            {
                if (flash > dark) fadeMat.SetColor("_Color", new Color(1f, 0.95f, 0.85f, flash * 0.85f));
                else fadeMat.SetColor("_Color", new Color(0f, 0f, 0f, dark));
            }
            if (fade != null) fade.gameObject.SetActive(dark > 0.002f || flash > 0.002f);
            PlaceBoard(false);
            Set(big, countdown, 0.92f);
            Set(cap, caption, caption != null ? captionAlpha : 0f);
            Set(tele, numbers, 0.85f);
            Set(titleText, titleAlpha > 0.001f ? string.Join("  ", bigTitle.ToCharArray()) : null, titleAlpha);
            Set(subText, titleAlpha > 0.001f ? subtitle : null, titleAlpha * 0.85f);
            float pulse = 0.45f + 0.35f * Mathf.Sin(k * 3f);
            Set(loadText, loading ? string.Join("  ", (title + "   LOADING").ToCharArray()) : null, pulse);
        }

        static void Set(TextMesh tm, string s, float alpha)
        {
            if (tm == null) return;
            bool on = !string.IsNullOrEmpty(s) && alpha > 0.01f;
            tm.gameObject.SetActive(on);
            if (!on) return;
            tm.text = s;
            tm.color = new Color(1f, 1f, 1f, alpha);
        }

        Transform screen;
        Material screenMat;

        /// <summary>A cinema screen 6 m wide, 4.5 m in front of you, showing tex (null = gone).</summary>
        public void Screen(Texture tex, float alpha)
        {
            if (tex == null || alpha <= 0.001f)
            {
                if (screen != null) screen.gameObject.SetActive(false);
                return;
            }
            if (screen == null)
            {
                Shader sh = Shader.Find("EOSAT1/VrOverlay");
                if (sh == null) return;
                GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Collider c = q.GetComponent<Collider>();
                if (c != null) UnityEngine.Object.Destroy(c);
                q.name = "Film screen";
                q.layer = ViewDirector.HiddenFromSatCameraLayer;
                q.transform.SetParent(root.transform, false);
                screenMat = new Material(sh) { name = "EOSAT1 Film Screen", renderQueue = 4005 };
                screenMat.SetFloat("_TexColor", 1f);
                q.GetComponent<MeshRenderer>().sharedMaterial = screenMat;
                screen = q.transform;
                Vector3 up = rig.transform.up;
                Vector3 flat = Vector3.ProjectOnPlane(head.forward, up);
                if (flat.sqrMagnitude < 1e-4f) flat = Vector3.ProjectOnPlane(head.up, up);
                flat.Normalize();
                screen.position = head.position + flat * 4.5f;
                screen.rotation = Quaternion.LookRotation(flat, up);
                screen.localScale = new Vector3(6f, 6f * 9f / 16f, 1f);
            }
            screen.gameObject.SetActive(true);
            screenMat.SetTexture("_MainTex", tex);
            screenMat.SetColor("_Color", new Color(1f, 1f, 1f, alpha));
        }

        /// <summary>Either thumbstick clicked in: skip the film.</summary>
        public static bool SkipPressed()
        {
            return Clicked(XRNode.LeftHand, ref leftWas) | Clicked(XRNode.RightHand, ref rightWas);
        }

        static bool leftWas, rightWas;

        static bool Clicked(XRNode node, ref bool was)
        {
            InputDevice d = InputDevices.GetDeviceAtXRNode(node);
            bool now = false;
            if (d.isValid) d.TryGetFeatureValue(CommonUsages.primary2DAxisClick, out now);
            bool down = now && !was;
            was = now;
            return down;
        }

        /// <summary>Put you back where you were and remove the film's things.</summary>
        public void End()
        {
            Font.textureRebuilt -= OnFontRebuilt;
            if (rig != null) rig.transform.SetPositionAndRotation(rigPosWas, rigRotWas);
            if (fade != null) UnityEngine.Object.Destroy(fade.gameObject);
            if (root != null) UnityEngine.Object.Destroy(root);
            if (fadeMat != null) UnityEngine.Object.Destroy(fadeMat);
            if (textMat != null) UnityEngine.Object.Destroy(textMat);
            if (screenMat != null) UnityEngine.Object.Destroy(screenMat);
        }
    }
}
