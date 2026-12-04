using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace KernelSiege
{
    // Small pooled effects for the campaign animations: puffs (smoke, dust, fire, sparks), flashes and point lights.
    // Display only. Its clock runs at the playback speed (0 while paused), so every effect scales with 1x/2x/4x.
    public class CampaignFx : MonoBehaviour
    {
        public float TimeScale = 1;

        sealed class Puff
        {
            public Transform T; public Renderer R;
            public Vector3 Velocity; public float Age, Life, Size0, Size1, Drag, Gravity; public Color Color;
        }
        sealed class Flash { public UnityEngine.Light L; public float Age, Life, Intensity; }

        readonly List<Puff> live = new List<Puff>(), free = new List<Puff>();
        readonly List<Flash> lights = new List<Flash>(), freeLights = new List<Flash>();
        Material material;
        MaterialPropertyBlock block;
        System.Random random = new System.Random(7);
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        void Awake() { Init(); }

        void Init()
        {
            if (material != null) return;
            block = new MaterialPropertyBlock();
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader != null ? shader : Shader.Find("Unlit/Color")) { name = "CampaignFx" };
            material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 0); material.SetOverrideTag("RenderType", "Transparent");
            material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            material.SetInt("_ZWrite", 0); material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.renderQueue = (int)RenderQueue.Transparent;
        }

        public void Reseed(int seed) { random = new System.Random(seed); }
        float Rand(float a, float b) { return a + (float)random.NextDouble() * (b - a); }
        Vector3 RandDir() { var v = new Vector3(Rand(-1, 1), Rand(-1, 1), Rand(-1, 1)); return v.sqrMagnitude > 1e-4f ? v.normalized : Vector3.up; }

        // One puff. life in seconds at 1x.
        public void Puff1(Vector3 at, Vector3 velocity, Color color, float size0, float size1, float life, float drag = 2, float gravity = 0)
        {
            Init();
            Puff p;
            if (free.Count > 0) { p = free[free.Count - 1]; free.RemoveAt(free.Count - 1); p.T.gameObject.SetActive(true); }
            else
            {
                var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Kill(go.GetComponent<Collider>());
                go.name = "Puff"; go.layer = gameObject.layer;
                go.transform.SetParent(transform, false);
                p = new Puff { T = go.transform, R = go.GetComponent<Renderer>() };
                p.R.sharedMaterial = material; p.R.shadowCastingMode = ShadowCastingMode.Off; p.R.receiveShadows = false;
            }
            p.T.position = at; p.Velocity = velocity; p.Color = color; p.Size0 = size0; p.Size1 = size1;
            p.Age = 0; p.Life = Mathf.Max(0.02f, life); p.Drag = drag; p.Gravity = gravity;
            p.T.localScale = Vector3.one * size0;
            live.Add(p);
        }

        public void Burst(Vector3 at, Color color, int count, float speed, float size, float life, float gravity = 0, float upward = 0.3f)
        {
            for (int i = 0; i < count; i++)
            {
                var d = RandDir(); d.y = Mathf.Abs(d.y) + upward;
                Puff1(at, d.normalized * speed * Rand(0.5f, 1.2f), color, size * Rand(0.6f, 1.2f), size * 0.2f, life * Rand(0.7f, 1.2f), 1.5f, gravity);
            }
        }

        public void Smoke(Vector3 at, float size, float life, float darkness = 0.25f)
        {
            var c = new Color(darkness, darkness, darkness * 1.05f, 0.55f);
            Puff1(at + new Vector3(Rand(-0.08f, 0.08f), 0, Rand(-0.08f, 0.08f)), new Vector3(Rand(-0.1f, 0.1f), Rand(0.5f, 0.8f), Rand(-0.1f, 0.1f)), c, size * 0.4f, size * 1.4f, life, 1.2f);
        }

        public void Dust(Vector3 at, float size, float life)
        {
            var c = new Color(0.78f, 0.7f, 0.56f, 0.45f);
            Puff1(at + Vector3.up * 0.04f, new Vector3(Rand(-0.3f, 0.3f), Rand(0.1f, 0.3f), Rand(-0.3f, 0.3f)), c, size * 0.5f, size * 1.3f, life, 3f);
        }

        public void Glow(Vector3 at, Color color, float intensity, float range, float life)
        {
            Flash f;
            if (freeLights.Count > 0) { f = freeLights[freeLights.Count - 1]; freeLights.RemoveAt(freeLights.Count - 1); f.L.gameObject.SetActive(true); }
            else
            {
                var go = new GameObject("FxLight");
                go.transform.SetParent(transform, false);
                var l = go.AddComponent<UnityEngine.Light>(); l.type = LightType.Point; l.shadows = LightShadows.None;
                f = new Flash { L = l };
            }
            f.L.transform.position = at; f.L.color = color; f.L.range = range; f.L.intensity = intensity;
            f.Intensity = intensity; f.Age = 0; f.Life = Mathf.Max(0.02f, life);
            lights.Add(f);
        }

        // Bright core that pops and fades (muzzle flash, explosion core).
        public void FlashBall(Vector3 at, Color color, float size, float life)
        {
            Puff1(at, Vector3.zero, color, size * 0.3f, size, life, 0);
        }

        public void Explosion(Vector3 at, float size, bool extras)
        {
            FlashBall(at, new Color(1f, 0.85f, 0.45f, 0.95f), size * 1.2f, 0.22f);
            Burst(at, new Color(1f, 0.5f, 0.15f, 0.85f), 7, 1.6f * size, 0.28f * size, 0.45f, 0, 0.2f);
            if (!extras) return;
            Burst(at, new Color(1f, 0.95f, 0.6f, 1f), 10, 3.2f * size, 0.06f, 0.5f, -6f, 0.6f);
            for (int i = 0; i < 4; i++) Smoke(at + Vector3.up * 0.1f, 0.6f * size, 1.4f, 0.18f);
            Glow(at + Vector3.up * 0.4f, new Color(1f, 0.6f, 0.25f), 6, 4 * size, 0.4f);
        }

        public void Clear()
        {
            foreach (var p in live) { p.T.gameObject.SetActive(false); free.Add(p); }
            live.Clear();
            foreach (var f in lights) { f.L.gameObject.SetActive(false); freeLights.Add(f); }
            lights.Clear();
        }

        void Update() { Tick(Time.deltaTime * TimeScale); }

        // Advances every effect by dt seconds (already scaled by the playback speed).
        public void Tick(float dt)
        {
            if (dt <= 0 || block == null) return;
            for (int i = live.Count - 1; i >= 0; i--)
            {
                var p = live[i];
                p.Age += dt;
                if (p.Age >= p.Life) { p.T.gameObject.SetActive(false); live.RemoveAt(i); free.Add(p); continue; }
                float u = p.Age / p.Life;
                p.Velocity *= Mathf.Exp(-p.Drag * dt);
                p.Velocity.y += p.Gravity * dt;
                p.T.position += p.Velocity * dt;
                p.T.localScale = Vector3.one * Mathf.Lerp(p.Size0, p.Size1, Mathf.Sqrt(u));
                var c = p.Color; c.a *= 1 - u * u;
                block.SetColor(BaseColor, c);
                p.R.SetPropertyBlock(block);
            }
            for (int i = lights.Count - 1; i >= 0; i--)
            {
                var f = lights[i];
                f.Age += dt;
                if (f.Age >= f.Life) { f.L.gameObject.SetActive(false); lights.RemoveAt(i); freeLights.Add(f); continue; }
                f.L.intensity = f.Intensity * (1 - f.Age / f.Life);
            }
        }

        void OnDestroy() { if (material != null) Kill(material); }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
    }
}
