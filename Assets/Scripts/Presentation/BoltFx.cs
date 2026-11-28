using UnityEngine;
namespace KernelSiege
{
    // Cosmetic projectile: flies from the muzzle to the target, then tells the target it was hit.
    public class BoltFx : MonoBehaviour
    {
        Vector3 from, to; float time, duration; EnemyView target;

        public void Launch(Vector3 start, Vector3 end, float seconds, EnemyView hitTarget)
        {
            from = start; to = end; duration = Mathf.Max(.05f, seconds); target = hitTarget; time = 0;
            transform.position = start;
            if ((end - start).sqrMagnitude > .0001f) transform.rotation = Quaternion.LookRotation(end - start);
        }

        void Update()
        {
            time += Time.deltaTime;
            transform.position = Vector3.Lerp(from, to, time / duration);
            if (time >= duration)
            {
                if (target != null) target.Hit();
                Destroy(gameObject);
            }
        }
    }
}
