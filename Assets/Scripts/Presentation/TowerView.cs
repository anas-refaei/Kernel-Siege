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
        public Transform ThrowArm;     // Carousel: the arm that throws the bomb (swings on Fire)
        readonly List<Transform> pips = new List<Transform>();   // Carousel: Pip_1..Pip_5, quantum turns left
        readonly List<Material> pipMats = new List<Material>();
        readonly List<Color> pipColor = new List<Color>();
        readonly List<int> pipOf = new List<int>();
        int pipsLit = -1; Quaternion armRest;
        // Carousel throw (12 principles): anticipation (wind-up, squash), a fast release (stretch), follow-through
        // (the arm overshoots and settles in a damped swing), overlapping action (the body lags the arm), slow in / out,
        // and secondary action (idle breathing, pips pulsing). -1 = not throwing.
        float throwT = -1, idleT;
        public const float ThrowWindUp = 0.16f;      // seconds of anticipation before the bomb leaves the hand
        const float ThrowRelease = 0.07f, ThrowSettle = 0.5f;
        // placing: the tower drops onto its pad and lands with squash and stretch (-1 = not playing)
        float placeT = -1; Vector3 placeBase;
        public const float PlaceSeconds = 0.55f;
        public static float ArmSign = 1;   // flip to -1 if the Carousel winds up forward instead of back

        Vector3 target; bool hasTarget; bool powered = true; float power = 1, recoil, spin;
        float turnVelocity;
        public const float TurnSmoothTime = 0.12f, TurnMaxSpeed = 420f;   // seconds to settle, degrees per second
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
            if (ThrowArm == null) ThrowArm = Find(transform, "ThrowArm");
            if (ThrowArm != null) armRest = ThrowArm.localRotation;
            pips.Clear();
            for (int i = 1; i <= 5; i++) { var p = Find(transform, "Pip_" + i); if (p != null) pips.Add(p); }
            baseScale = transform.localScale;
            glow.Clear(); glowColor.Clear(); glowIsCore.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
            {
                bool core = Core != null && r.transform.IsChildOf(Core);
                int pip = -1;
                for (int i = 0; i < pips.Count; i++) if (r.transform.IsChildOf(pips[i])) pip = i;
                foreach (var m in r.materials)
                {
                    instanced.Add(m);
                    if (pip >= 0 && m.HasProperty(EmissionColor)) { pipMats.Add(m); pipColor.Add(m.GetColor(EmissionColor)); pipOf.Add(pip); }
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

        static float Ease(float x) { x = Mathf.Clamp01(x); return x * x * (3 - 2 * x); }   // slow in, slow out

        public static Transform Find(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root) { var f = Find(c, name); if (f != null) return f; }
            return null;
        }

        public void AimAt(Vector3 position) { target = position; hasTarget = true; }
        public void SetPowered(bool on) { powered = on; }
        public void Fire() { recoil = 1; if (ThrowArm != null) throwT = 0; }
        public bool IsThrower { get { return ThrowArm != null; } }

        // The tower lands on its pad: falls in (slow in = gravity), squashes on impact, rebounds, settles.
        public void PlayPlace() { placeBase = transform.localPosition; placeT = 0; }

        // Quantum pips (Carousel): pips 1..quantum are shown, the first `left` of them glow. -1 hides nothing and lights all.
        public void SetPips(int left)
        {
            if (pips.Count == 0 || left == pipsLit) return;
            pipsLit = left;
            int shown = left < 0 ? pips.Count : Mathf.Min(pips.Count, GameRules.RoundRobinQuantum);
            for (int i = 0; i < pips.Count; i++) pips[i].gameObject.SetActive(i < shown);
            for (int i = 0; i < pipMats.Count; i++)
                if (pipMats[i] != null) pipMats[i].SetColor(EmissionColor, pipColor[i] * (left < 0 || pipOf[i] < left ? 1.6f : 0.05f));
        }
        public Vector3 MuzzlePosition { get { return MuzzlePoint != null ? MuzzlePoint.position : transform.position + Vector3.up; } }

        void Update()
        {
            float dt = Time.deltaTime;
            if (hasTarget && TurretPivot != null)
            {
                // critically damped turn with a speed cap: eases in and out, never snaps across a big angle
                Vector3 direction = target - TurretPivot.position; direction.y = 0;
                if (direction.sqrMagnitude > .001f)
                {
                    float cur = TurretPivot.eulerAngles.y, want = Quaternion.LookRotation(direction).eulerAngles.y;
                    float next = Mathf.SmoothDampAngle(cur, want, ref turnVelocity, TurnSmoothTime, TurnMaxSpeed, dt);
                    TurretPivot.rotation = Quaternion.Euler(0, next, 0);
                }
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
            // body squash / stretch (volume kept: x and z scale by 1/sqrt(y)), from the throw and the landing
            float squash = 1;
            if (ThrowArm != null)
            {
                idleT += dt;
                float arm = 0;
                if (throwT >= 0)
                {
                    throwT += dt;
                    float t = throwT;
                    if (t < ThrowWindUp)
                    {
                        float u = Ease(t / ThrowWindUp);                  // anticipation: pull back, crouch
                        arm = -70 * u; squash = 1 - 0.1f * u;
                    }
                    else if (t < ThrowWindUp + ThrowRelease)
                    {
                        float u = (t - ThrowWindUp) / ThrowRelease;       // release: a fast whip, the body stretches
                        arm = Mathf.Lerp(-70, 40, u * u); squash = Mathf.Lerp(0.9f, 1.1f, u);
                    }
                    else
                    {
                        float u = t - ThrowWindUp - ThrowRelease;         // follow-through: damped swing back to rest
                        arm = 40 * Mathf.Exp(-7 * u) * Mathf.Cos(14 * u);
                        squash = 1 + 0.1f * Mathf.Exp(-9 * u) * Mathf.Cos(18 * u);   // overlapping: the body wobbles after the arm
                        if (u > ThrowSettle) throwT = -1;
                    }
                }
                else squash = 1 + 0.015f * Mathf.Sin(idleT * 2 * Mathf.PI / 2.2f);   // secondary: idle breathing
                ThrowArm.localRotation = armRest * Quaternion.Euler(ArmSign * arm, 0, 0);
                for (int i = 0; i < pipMats.Count; i++)   // secondary: lit pips pulse gently
                    if (pipMats[i] != null && (pipsLit < 0 || pipOf[i] < pipsLit))
                        pipMats[i].SetColor(EmissionColor, pipColor[i] * (1.4f + 0.4f * Mathf.Sin(idleT * 5 + pipOf[i])));
            }
            float drop = 0;
            if (placeT >= 0)
            {
                placeT += dt;
                float t = placeT, fall = 0.22f;
                if (t < fall) { float u = t / fall; drop = 1.2f * (1 - u * u); squash *= 1 + 0.12f * u; }          // falls in, stretched
                else
                {
                    float u = t - fall;                                                                            // lands: squash, rebound, settle
                    squash *= 1 - 0.22f * Mathf.Exp(-10 * u) * Mathf.Cos(16 * u);
                }
                if (t >= PlaceSeconds) { placeT = -1; drop = 0; transform.localPosition = placeBase; }
                else transform.localPosition = placeBase + Vector3.up * drop;
            }
            if (promote < 0 && (ThrowArm != null || placeT >= 0 || Mathf.Abs(squash - 1) > 1e-4f))
            {
                float side = 1 / Mathf.Sqrt(Mathf.Max(0.3f, squash));
                transform.localScale = Vector3.Scale(baseScale, new Vector3(side, squash, side));
            }
            spin = Mathf.Lerp(spin, powered ? 1 : 0, dt * 2);
            if (Gyro != null) Gyro.Rotate(0, 90 * spin * dt, 0, Space.Self);
            if (BarrelSpin != null) BarrelSpin.Rotate(0, 0, 900 * (recoil + .1f * spin) * dt, Space.Self);
        }

        void OnDestroy() { foreach (var m in instanced) if (m != null) Destroy(m); }
    }
}
