// EOSAT-1 VR - shows what is deployed: two solar wings and the antenna.
// Wing states STOWED -> DEPLOYING (fraction 0..1 over ~30 s) -> DEPLOYED.
// Antenna STOWED / DEPLOYED / JAMMED. The antenna is drawn as a folding dish (DishAntenna) on
// the top face (-Z) at the solar-panel end (-X), in place of the course's two UHF tape springs,
// which stay in the scene, hidden. A jam is made obvious: one wing of the dish stuck part-way
// and shaking, a pulsing red halo on it, and a floating label.
// A solar panel can be JAMMED too: it stops where the data says, shakes on its hinge,
// and gets its own "SOLAR PANEL JAMMED" label.
// This EOS SAT-1 model is drawn by default; Settings > Satellite model switches to the course's
// 6U CubeSat (CubeSatModel, ICD smo-vr/1 issue 2), which gets the same dish.
// The wings never turn with the solar-array drive: ICD section 6b marks sada_angle_deg DO NOT USE.
using Eosat1.Core;
using UnityEngine;

namespace Eosat1
{
    public sealed class SatelliteView : MonoBehaviour
    {
        [Header("Moving parts")]
        public DeployableJoint[] wingMinusY = new DeployableJoint[0];
        public DeployableJoint[] wingPlusY = new DeployableJoint[0];
        [Tooltip("Elements that deploy normally.")]
        public DeployableJoint[] antennaElements = new DeployableJoint[0];
        [Tooltip("The element that sticks when the antenna is JAMMED.")]
        public DeployableJoint antennaJamElement;
        [Range(0f, 1f)] public float jammedFraction = 0.35f;

        [Header("Jam warning")]
        public Renderer jamHalo;
        public GameObject jamLabel;

        [Header("Overlays")]
        public GameObject bodyAxes;
        public GameObject boresight;

        [Header("Solar cells (for the info panel and sun pointing)")]
        [Tooltip("The solar panel objects of each wing; their local +Z is the side with the cells.")]
        public Transform cellsMinusY;
        public Transform cellsPlusY;
        [Tooltip("Which way the cells face, in body axes, once the wings are out. EOS SAT-1 model: -X.")]
        public Vector3 deployedCellNormalBody = new Vector3(-1f, 0f, 0f);

        [Header("Dish antenna (in place of the course's UHF tape springs)")]
        [Tooltip("Draw the folding dish instead of the two UHF tape springs (applies when Play starts).")]
        public bool dishAntenna = true;
        [Tooltip("Where the dish's gimbal stands, body axes, metres: on the top face (-Z), at the solar-panel end (-X).")]
        public Vector3 dishMountBody = new Vector3(-0.34f, 0f, -0.4105f);
        [Tooltip("Reflector diameter, metres.")]
        public float dishDiameter = 0.5f;
        [Tooltip("From the top face to the middle of the reflector, metres.")]
        public float dishPedestal = 0.11f;

        [Header("Feel")]
        [Tooltip("Seconds for the model to catch up when the data jumps.")]
        public float catchUpTime = 0.25f;

        float shownMy, shownPy, shownAntenna, shownJam;
        DishAntenna dish;
        CubeSatModel cubeSat;
        GameObject wingJamLabelMy, wingJamLabelPy;
        int lastDiscontinuity = int.MinValue;
        MaterialPropertyBlock mpb;
        static readonly int ColorId = Shader.PropertyToID("_Color");

        /// <summary>The 6U CubeSat drawn in place of the EOS SAT-1 parts, or null.</summary>
        public CubeSatModel CubeSat { get { return cubeSat != null && cubeSat.Built ? cubeSat : null; } }

        /// <summary>The folding dish drawn on EOS SAT-1 in place of the UHF tape springs, or null.</summary>
        public DishAntenna Dish { get { return dish; } }

        void Awake()
        {
            if (Application.isPlaying && MenuSettings.UseCubeSat)
            {
                cubeSat = GetComponent<CubeSatModel>();
                if (cubeSat == null) cubeSat = gameObject.AddComponent<CubeSatModel>();
                cubeSat.Build(this);   // also points deployedCellNormalBody at zenith (-Z)
            }
            else if (Application.isPlaying && dishAntenna)
            {
                BuildDish();
            }
            // the sandbox's "point the wings at the Sun" mode uses the real model's cell direction
            var n = new Vec3d(deployedCellNormalBody.x, deployedCellNormalBody.y, deployedCellNormalBody.z);
            if (n.SqrLength > 0.25) Attitudes.SunFacingAxisBody = n.Normalized;
        }

        /// <summary>
        /// Put the folding dish on the top face at the solar-panel end and hide the course's UHF
        /// antenna (its board, the two tape elements and their hinges). The red jam halo moves onto
        /// the dish and the "ANTENNA JAMMED" label above it.
        /// </summary>
        void BuildDish()
        {
            var old = new System.Collections.Generic.List<GameObject>();
            Transform group = transform.Find("UHF antenna (course)");
            if (group != null) old.Add(group.gameObject);
            if (antennaElements != null)
                foreach (DeployableJoint j in antennaElements)
                    if (j != null) old.Add(j.gameObject);
            if (antennaJamElement != null) old.Add(antennaJamElement.gameObject);

            var mount = new Vec3d(dishMountBody.x, dishMountBody.y, dishMountBody.z);
            dish = DishAntenna.Create(transform, "Dish antenna", SimToUnity.Vec(mount), SimToUnity.Vec(new Vec3d(0, 0, -1)),
                                      SimToUnity.Vec(Vec3d.UnitY), dishDiameter, dishPedestal, 0.14f, DishAntenna.FromModel(transform));
            if (jamHalo != null) dish.SetJamGlow(jamHalo);   // out of the old antenna's group, onto the wing that sticks
            foreach (GameObject g in old) g.SetActive(false);
            if (jamLabel != null) jamLabel.transform.localPosition = SimToUnity.Vec(mount + new Vec3d(0, 0, -0.46));
        }

        /// <summary>
        /// Direction the cells of one wing face right now, in body axes (side -1 = wing -Y,
        /// +1 = wing +Y), read from the model itself.
        /// </summary>
        public bool TryGetCellNormalBody(int side, out Vec3d normal)
        {
            normal = Vec3d.Zero;
            Transform t = side < 0 ? cellsMinusY : cellsPlusY;
            if (t == null) return false;
            Vector3 local = transform.InverseTransformDirection(t.forward);
            normal = SimToUnity.ToSim(local).Normalized;
            return normal.SqrLength > 0.5;
        }

        public bool AxesVisible
        {
            get { return bodyAxes != null && bodyAxes.activeSelf; }
            set { if (bodyAxes != null) bodyAxes.SetActive(value); }
        }

        public bool BoresightVisible
        {
            get { return boresight != null && boresight.activeSelf; }
            set { if (boresight != null) boresight.SetActive(value); }
        }

        public void Apply(DisplayState s, float dt)
        {
            if (s == null || !s.Valid) return;
            bool snap = s.Discontinuity != lastDiscontinuity;
            lastDiscontinuity = s.Discontinuity;
            float k = snap ? 1f : 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, catchUpTime));

            if (CubeSat != null)
            {
                cubeSat.Apply(s, k, dt);
                if (jamLabel != null && jamLabel.activeSelf) jamLabel.SetActive(false);
                if (jamHalo != null && jamHalo.enabled) jamHalo.enabled = false;
                return;
            }

            shownMy = Mathf.Lerp(shownMy, (float)s.WingMinusY.EffectiveFraction, k);
            shownPy = Mathf.Lerp(shownPy, (float)s.WingPlusY.EffectiveFraction, k);
            if (Cinematic.WingsOverride >= 0f) shownMy = shownPy = Cinematic.WingsOverride;   // F6: the film unfolds them

            bool jammed = s.Antenna.Present && s.Antenna.State == DeployState.Jammed;
            float antennaTarget = (float)s.Antenna.EffectiveFraction;
            if (jammed) antennaTarget = 1f;
            shownAntenna = Mathf.Lerp(shownAntenna, antennaTarget, k);
            shownJam = Mathf.Lerp(shownJam, jammed ? jammedFraction : antennaTarget, k);

            bool jamMy = s.WingMinusY.Present && s.WingMinusY.State == DeployState.Jammed;
            bool jamPy = s.WingPlusY.Present && s.WingPlusY.State == DeployState.Jammed;
            float wingShake = Mathf.Sin(Time.time * 31f) * 0.9f + Mathf.Sin(Time.time * 13f) * 0.6f;   // degrees
            Drive(wingMinusY, shownMy, jamMy && shownMy > 0.03f ? wingShake : 0f);   // a folded panel has no room to shake
            Drive(wingPlusY, shownPy, jamPy && shownPy > 0.03f ? -wingShake : 0f);
            ShowWingJamLabel(ref wingJamLabelMy, cellsMinusY, jamMy);
            ShowWingJamLabel(ref wingJamLabelPy, cellsPlusY, jamPy);
            if (dish != null)
            {
                // the dish keeps its own pace (it takes a few seconds to unfold), so it gets the targets
                dish.Drive(antennaTarget, jammed ? jammedFraction : antennaTarget, jammed, snap, dt);
            }
            else
            {
                Drive(antennaElements, shownAntenna, 0f);
                if (antennaJamElement != null)
                {
                    float shake = jammed ? Mathf.Sin(Time.time * 37f) * 2.5f + Mathf.Sin(Time.time * 11f) * 1.5f : 0f;
                    antennaJamElement.Apply(shownJam, shake);
                }
            }

            if (jamLabel != null && jamLabel.activeSelf != jammed) jamLabel.SetActive(jammed);
            if (jamHalo != null)
            {
                if (jamHalo.enabled != jammed) jamHalo.enabled = jammed;
                if (jammed)
                {
                    if (mpb == null) mpb = new MaterialPropertyBlock();
                    float pulse = 0.55f + 0.45f * Mathf.Sin(Time.time * 6f);
                    mpb.SetColor(ColorId, new Color(1f, 0.12f, 0.08f, 1f) * pulse);
                    jamHalo.SetPropertyBlock(mpb);
                }
            }
        }

        /// <summary>A red "SOLAR PANEL JAMMED" label in front of a jammed panel, made from the antenna's label the first time it is needed.</summary>
        void ShowWingJamLabel(ref GameObject label, Transform panel, bool jammed)
        {
            if (label == null)
            {
                if (!jammed || jamLabel == null || panel == null) return;
                label = Instantiate(jamLabel, panel);
                label.name = "Panel Jam Label";
                label.transform.localPosition = new Vector3(0f, 0f, 0.3f);   // in front of the cells
                label.transform.localRotation = Quaternion.identity;
                label.layer = jamLabel.layer;
                TextMesh tm = label.GetComponent<TextMesh>();
                if (tm != null) tm.text = "SOLAR PANEL JAMMED";
            }
            if (label.activeSelf != jammed) label.SetActive(jammed);
        }

        static void Drive(DeployableJoint[] joints, float f, float wobble)
        {
            if (joints == null) return;
            for (int i = 0; i < joints.Length; i++)
                if (joints[i] != null) joints[i].Apply(f, wobble);
        }
    }
}
