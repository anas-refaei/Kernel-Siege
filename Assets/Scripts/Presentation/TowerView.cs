using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Visual only: aims, fires and powers down. Targets and timing come from the replay.
    public class TowerView : MonoBehaviour
    {
        public Transform TurretPivot;
        public Transform MuzzlePoint;
        public Transform RangeIndicator;
        public TowerDefinition Definition;
        public Transform Gyro;        // Finisher: floating rings
        public Transform BarrelSpin;  // Finisher: gatling barrels

        public Transform Core;         // <Tower>_Core (tier-2 models); lights up on promotion

        Vector3 target; bool hasTarget; bool powered = true; float power = 1, recoil, spin;
        float promote = -1;           // seconds since the promotion started, -1 = not playing
        Vector3 baseScale = Vector3.one;
        readonly List<Material> glow = new List<Material>();
        readonly List<Color> glowColor = new List<Color>();
        readonly List<bool> glowIsCore = new List<bool>();
        readonly List<Material> instanced = new List<Material>();
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        // Finds the named transforms exported from Blender and collects the glowing materials.
        public void Bind()
        {
            if (TurretPivot == null) TurretPivot = Find(transform, "TurretPivot");
            if (MuzzlePoint == null) MuzzlePoint = Find(transform, "MuzzlePoint");
            if (Gyro == null) Gyro = Find(transform, "Gyro");
            if (BarrelSpin == null) BarrelSpin = Find(transform, "BarrelSpin");
            if (Core == null) Core = FindSuffix(transform, "_Core");
            baseScale = transform.localScale;
            glow.Clear(); glowColor.Clear(); glowIsCore.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                bool core = Core != null && r.transform.IsChildOf(Core);
                foreach (var m in r.materials)
                {
                    instanced.Add(m);
                    if (m.name.Contains("Glow") && m.HasProperty(EmissionColor)) { glow.Add(m); glowColor.Add(m.GetColor(EmissionColor)); glowIsCore.Add(core); }
                }
            }
        }

        static Transform FindSuffix(Transform root, string suffix)
        {
            if (root.name.EndsWith(suffix)) return root;
            foreach (Transform c in root) { var f = FindSuffix(c, suffix); if (f != null) return f; }
            return null;
        }

        // Takes over the aim and power state of the model it replaces (promotion swap).
        public void CopyPoseFrom(TowerView old)
        {
            if (old == null) return;
            if (TurretPivot != null && old.TurretPivot != null) TurretPivot.rotation = old.TurretPivot.rotation;
            target = old.target; hasTarget = old.hasTarget; powered = old.powered; power = old.power; spin = old.spin;
        }

        // Promotion animation: glow flash, scale pop (shrink, overshoot, settle) and the core lighting up.
        public void PlayPromotion() { promote = 0; power = 1; }
        public bool Promoting { get { return promote >= 0; } }
        public const float PromotionSeconds = 1.3f;

        public static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }

        public void AimAt(Vector3 position) { target = position; hasTarget = true; }
        public void SetPowered(bool on) { powered = on; }
        public void Fire() { recoil = 1; }
        public Vector3 MuzzlePosition { get { return MuzzlePoint != null ? MuzzlePoint.position : transform.position + Vector3.up; } }

        void Update()
        {
            float dt = Time.deltaTime;
            if (hasTarget && TurretPivot != null)
            {
                Vector3 direction = target - TurretPivot.position; direction.y = 0;
                if (direction.sqrMagnitude > .001f)
                    TurretPivot.rotation = Quaternion.Slerp(TurretPivot.rotation, Quaternion.LookRotation(direction), 1 - Mathf.Exp(-12 * dt));
            }
            float flash = 1, coreLight = 1;
            if (promote >= 0)
            {
                promote += dt;
                float t = promote;
                // scale pop: shrink to 0.8, overshoot to 1.18, settle at 1
                float s = t < 0.12f ? Mathf.Lerp(1f, 0.8f, t / 0.12f)
                        : t < 0.32f ? Mathf.Lerp(0.8f, 1.18f, Mathf.SmoothStep(0, 1, (t - 0.12f) / 0.2f))
                        : t < 0.6f ? Mathf.Lerp(1.18f, 1f, Mathf.SmoothStep(0, 1, (t - 0.32f) / 0.28f)) : 1f;
                transform.localScale = baseScale * s;
                flash = 1 + 3f * Mathf.Clamp01(1 - t / 0.35f);                       // short bright flash
                coreLight = t < 0.15f ? 0.1f                                        // core starts dark...
                          : t < 0.45f ? Mathf.Lerp(0.1f, 5f, (t - 0.15f) / 0.3f)    // ...lights up...
                          : Mathf.Lerp(5f, 1f, Mathf.Clamp01((t - 0.45f) / 0.85f)); // ...and settles
                if (t >= PromotionSeconds) { promote = -1; transform.localScale = baseScale; }
            }
            power = Mathf.MoveTowards(power, powered || promote >= 0 ? 1 : 0.06f, dt * 3);   // stays lit while promoting
            for (int i = 0; i < glow.Count; i++)
                if (glow[i] != null) glow[i].SetColor(EmissionColor, glowColor[i] * power * (glowIsCore[i] ? coreLight : flash));
            recoil = Mathf.MoveTowards(recoil, 0, dt * 6);
            spin = Mathf.Lerp(spin, powered ? 1 : 0, dt * 2);
            if (Gyro != null) Gyro.Rotate(0, 90 * spin * dt, 0, Space.Self);
            if (BarrelSpin != null) BarrelSpin.Rotate(0, 0, 900 * (recoil + .1f * spin) * dt, Space.Self);
        }

        void OnDestroy() { foreach (var m in instanced) if (m != null) Destroy(m); }
    }
}
