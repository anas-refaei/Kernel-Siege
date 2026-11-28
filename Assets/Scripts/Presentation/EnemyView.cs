using UnityEngine;
namespace KernelSiege
{
    // Visual only: glides between tiles, hovers, flashes on hit and shrinks when destroyed.
    public class EnemyView : MonoBehaviour
    {
        public Transform VisualRoot;
        public Transform HealthBarAnchor;
        public Transform LabelAnchor;
        public int ProcessId { get; private set; }
        public int RemainingHP { get; private set; }
        public int BurstTime { get; private set; }
        public int Crystals { get; private set; }
        public bool Dying { get; private set; }

        Vector3 target; Quaternion facing = Quaternion.identity; bool initialized; float hit, death, seed;
        Vector3 visualBase; Vector3 baseScale = Vector3.one;

        public void Bind(ProcessData p)
        {
            ProcessId = p.Id; RemainingHP = p.BurstTime; BurstTime = p.BurstTime; Crystals = p.Priority;
            if (VisualRoot == null) VisualRoot = TowerView.Find(transform, "VisualRoot");
            if (HealthBarAnchor == null) HealthBarAnchor = TowerView.Find(transform, "HealthBarAnchor");
            if (LabelAnchor == null) LabelAnchor = TowerView.Find(transform, "LabelAnchor");
            var crystals = TowerView.Find(transform, "Crystals");
            if (crystals != null) crystals.gameObject.SetActive(p.Priority > 0);
            if (VisualRoot != null) visualBase = VisualRoot.localPosition;
            baseScale = transform.localScale; seed = p.Id * 1.7f;
        }

        // Kept for the older KernelSiegeWorld prototype.
        public void SetState(int id, int hp, Vector3 position)
        {
            ProcessId = id; RemainingHP = hp; target = position;
            if (!initialized) { transform.localPosition = target; initialized = true; }
        }

        public void Place(Vector3 position, Quaternion rotation, int hp, bool snap)
        {
            target = position; facing = rotation; RemainingHP = hp;
            if (snap || !initialized) { transform.position = position; transform.rotation = rotation; initialized = true; }
            if (Dying) { Dying = false; death = 0; transform.localScale = baseScale; }
        }

        public void Hit() { hit = 1; }
        public void Kill() { if (!Dying) { Dying = true; death = 0; } }
        public Vector3 TagPosition { get { return HealthBarAnchor != null ? HealthBarAnchor.position : transform.position + Vector3.up; } }
        public Vector3 AimPoint { get { return VisualRoot != null ? VisualRoot.position + Vector3.up * .12f : transform.position + Vector3.up * .3f; } }

        void Update()
        {
            if (!initialized) return;
            float dt = Time.deltaTime, k = 1 - Mathf.Exp(-10 * dt);
            transform.position = Vector3.Lerp(transform.position, target, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, facing, k);
            if (VisualRoot != null && visualBase.y > .05f)
                VisualRoot.localPosition = visualBase + Vector3.up * Mathf.Sin(Time.time * 3 + seed) * .04f;
            hit = Mathf.MoveTowards(hit, 0, dt * 5);
            float punch = 1 + .18f * Mathf.Sin(hit * Mathf.PI);
            if (Dying)
            {
                death = Mathf.MoveTowards(death, 1, dt * 2.5f);
                transform.localScale = baseScale * (1 - death) * punch;
                if (death >= 1) gameObject.SetActive(false);
            }
            else transform.localScale = baseScale * punch;
        }
    }
}
