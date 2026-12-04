using UnityEngine;
namespace KernelSiege
{
    // Full-mode animation of one campaign tower's turret: a springy aim that overshoots and settles, an idle scan
    // over its range, a charge squeeze before each shot and a recoil after it. Runs after TowerView.Update
    // (LateUpdate), only on TurretPivot. Charge and recoil follow the playback clock, so they scale with the speed.
    public sealed class CampaignTowerAnimator
    {
        public readonly int Pad;
        readonly AnimTowerData td;
        readonly float scanCenter;
        TowerView view; Vector3 basePos, baseScale;
        float yaw, velocity, time; bool started;

        public CampaignTowerAnimator(int pad, AnimTowerData data, float scanCenterYaw)
        {
            Pad = pad; td = data; scanCenter = scanCenterYaw;
        }

        // aim: the target's aim point (null = idle scan). f = fraction of the turn; firing = it shoots this turn,
        // launching its projectile at launchAt after a charge of chargeTurns. dt is scaled by the playback speed.
        public void Apply(TowerView tv, Vector3? aim, float f, bool firing, float launchAt, float chargeTurns, float dt)
        {
            if (tv == null || tv.TurretPivot == null) { view = null; return; }
            var p = tv.TurretPivot;
            if (tv != view)
            {
                view = tv; basePos = p.localPosition; baseScale = p.localScale;
                if (!started) { yaw = p.eulerAngles.y; velocity = 0; started = true; }
            }
            time += dt;
            float want = yaw;
            if (aim.HasValue)
            {
                var d = aim.Value - p.position; d.y = 0;
                if (d.sqrMagnitude > 1e-4f) want = Quaternion.LookRotation(d).eulerAngles.y;
            }
            else want = scanCenter + td.idleScanDegrees * Mathf.Sin(2 * Mathf.PI * time / td.idleScanSeconds);

            // damped spring on the yaw: the damping ratio comes from the wanted overshoot
            float target = yaw + Mathf.DeltaAngle(yaw, want);
            float os = Mathf.Clamp(td.overshoot, 0.001f, 0.9f), ln = Mathf.Log(os);
            float zeta = td.overshoot <= 0.001f ? 1 : -ln / Mathf.Sqrt(Mathf.PI * Mathf.PI + ln * ln);
            float w = 2 * Mathf.PI * td.springFrequency;
            for (float left = dt; left > 1e-6f;)
            {
                float h = Mathf.Min(left, 1f / 240); left -= h;
                velocity += (w * w * (target - yaw) - 2 * zeta * w * velocity) * h;
                yaw += velocity * h;
            }
            p.rotation = Quaternion.Euler(0, yaw, 0);

            // charge (squeeze down) -> launch (pop + recoil back)
            float s = 1, r = 0;
            if (firing)
            {
                float c0 = launchAt - chargeTurns;
                if (chargeTurns > 0 && f >= c0 && f < launchAt) s = Mathf.Lerp(1, td.chargeScale, CampaignMotion.Ease((f - c0) / chargeTurns, 2));
                else if (f >= launchAt)
                {
                    float y = (f - launchAt) / 0.3f;
                    if (y < 1) { s = 1 + (1 - td.chargeScale) * 0.8f * Mathf.Sin(Mathf.PI * y) * (1 - y); r = (1 - y) * (1 - y); }
                }
            }
            float side = 1 + (1 - s) * 0.5f;
            p.localScale = Vector3.Scale(baseScale, new Vector3(side, s, side));
            var parent = p.parent;
            Vector3 back = parent != null ? Quaternion.Inverse(parent.rotation) * -p.forward / Mathf.Max(0.01f, parent.lossyScale.x) : -p.forward;
            p.localPosition = basePos + back * td.recoilDistance * r;
        }

        // Back to the model's own turret pose (Simple mode).
        public void Restore()
        {
            if (view != null && view.TurretPivot != null) { view.TurretPivot.localPosition = basePos; view.TurretPivot.localScale = baseScale; }
            view = null; started = false;
        }
    }
}
