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

        Vector3 target; bool hasTarget; bool powered = true; float power = 1, recoil, spin;
        readonly List<Material> glow = new List<Material>();
        readonly List<Color> glowColor = new List<Color>();
        readonly List<Material> instanced = new List<Material>();
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        // Finds the named transforms exported from Blender and collects the glowing materials.
        public void Bind()
        {
            if (TurretPivot == null) TurretPivot = Find(transform, "TurretPivot");
            if (MuzzlePoint == null) MuzzlePoint = Find(transform, "MuzzlePoint");
            if (Gyro == null) Gyro = Find(transform, "Gyro");
            if (BarrelSpin == null) BarrelSpin = Find(transform, "BarrelSpin");
            glow.Clear(); glowColor.Clear();
            foreach (var r in GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.materials)
                {
                    instanced.Add(m);
                    if (m.name.Contains("Glow") && m.HasProperty(EmissionColor)) { glow.Add(m); glowColor.Add(m.GetColor(EmissionColor)); }
                }
        }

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
            power = Mathf.MoveTowards(power, powered ? 1 : 0.06f, dt * 3);
            for (int i = 0; i < glow.Count; i++) if (glow[i] != null) glow[i].SetColor(EmissionColor, glowColor[i] * power);
            recoil = Mathf.MoveTowards(recoil, 0, dt * 6);
            spin = Mathf.Lerp(spin, powered ? 1 : 0, dt * 2);
            if (Gyro != null) Gyro.Rotate(0, 90 * spin * dt, 0, Space.Self);
            if (BarrelSpin != null) BarrelSpin.Rotate(0, 0, 900 * (recoil + .1f * spin) * dt, Space.Self);
        }

        void OnDestroy() { foreach (var m in instanced) if (m != null) Destroy(m); }
    }
}
