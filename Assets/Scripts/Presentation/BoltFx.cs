using UnityEngine;
namespace KernelSiege
{
    // Cosmetic projectile: flies from the muzzle to the target, then tells the target it was hit.
    // Optional (the Carousel's bomb): a wind-up delay riding in the thrower's hand, a parabolic arc, eased timing,
    // tumbling, stretch along the flight and a squash pop on impact.
    public class BoltFx : MonoBehaviour
    {
        Vector3 from, to; float time, duration; EnemyView target;
        float arc, delay, impact = -1; bool tumble; Transform hand; Vector3 baseScale = Vector3.one; Quaternion spin;

        public void Launch(Vector3 start, Vector3 end, float seconds, EnemyView hitTarget)
        {
            from = start; to = end; duration = Mathf.Max(.05f, seconds); target = hitTarget; time = 0;
            baseScale = transform.localScale;
            transform.position = start;
            if ((end - start).sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(end - start);
        }

        // A lobbed throw: rides in `holder` for `windUp` seconds, then flies an arc `height` high.
        public void Lob(Vector3 end, float seconds, EnemyView hitTarget, float height, float windUp, Transform holder)
        {
            Launch(holder != null ? holder.position : transform.position, end, seconds, hitTarget);
            arc = height; delay = windUp; hand = holder; tumble = true;
            spin = Quaternion.Euler(Random.Range(-1f, 1f) * 540, 720, Random.Range(-1f, 1f) * 360);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (delay > 0)
            {
                delay -= dt;
                if (hand != null) { transform.position = hand.position; from = hand.position; }
                return;
            }
            if (impact >= 0)
            {
                // impact: squash flat and pop, then vanish
                impact += dt;
                float u = impact / 0.12f;
                transform.localScale = Vector3.Scale(baseScale, new Vector3(1 + 0.6f * u, Mathf.Max(0.05f, 1 - 0.8f * u), 1 + 0.6f * u));
                if (u >= 1) Destroy(gameObject);
                return;
            }
            time += dt;
            float x = Mathf.Clamp01(time / duration);
            if (arc <= 0) transform.position = Vector3.Lerp(from, to, x);
            else
            {
                float e = x * x * (3 - 2 * x) * 0.35f + x * 0.65f;        // slow in / out, mostly linear so it still reads as a throw
                var prev = transform.position;
                transform.position = Vector3.Lerp(from, to, e) + Vector3.up * (4 * arc * e * (1 - e));
                var v = transform.position - prev;
                float speed = v.magnitude / Mathf.Max(1e-4f, dt);
                if (tumble) transform.rotation = Quaternion.Slerp(Quaternion.identity, spin, dt) * transform.rotation;
                float stretch = 1 + Mathf.Clamp(speed * 0.02f, 0, 0.35f);  // stretch with speed (volume kept)
                transform.localScale = baseScale * Mathf.Lerp(1, 1 / Mathf.Sqrt(stretch), 0.5f) + Vector3.Scale(baseScale, Vector3.up) * (stretch - 1) * 0.5f;
            }
            if (time >= duration)
            {
                if (target != null) target.Hit();
                if (arc > 0) { transform.position = to; transform.rotation = Quaternion.identity; impact = 0; }
                else Destroy(gameObject);
            }
        }
    }
}
