using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace KernelSiege
{
    // Small renders of the game's own models (enemy types, towers, the Crystal Tower) for the campaign screens.
    // Each model is placed far below the world on its own layer, framed from a three-quarter view, rendered once
    // into a transparent texture and removed again. Nothing here is visible to the game cameras.
    // URP refuses a camera render from inside OnGUI (a frame is already being rendered), so a request made while
    // drawing is queued and rendered in LateUpdate; the icon appears from the next frame. Later() queues any
    // other off-screen render (the blurred backdrop) the same way.
    public sealed class ModelIconStudio : MonoBehaviour
    {
        public const int Layer = 29;
        static readonly Vector3 StagePosition = new Vector3(0, -600, 0);
        Camera cam; Light key;
        readonly Dictionary<string, RenderTexture> cache = new Dictionary<string, RenderTexture>();
        readonly HashSet<string> queued = new HashSet<string>();
        readonly Queue<Action> later = new Queue<Action>();

        public void Later(Action render) { later.Enqueue(render); }

        void LateUpdate()
        {
            int n = later.Count;                     // only what was queued before this frame's renders
            for (int i = 0; i < n; i++) later.Dequeue()();
        }

        public static ModelIconStudio Create(Transform parent)
        {
            var go = new GameObject("ModelIconStudio");
            go.transform.SetParent(parent, false);
            var s = go.AddComponent<ModelIconStudio>();
            s.cam = new GameObject("IconCamera").AddComponent<Camera>();
            s.cam.transform.SetParent(go.transform, false);
            s.cam.enabled = false;
            s.cam.cullingMask = 1 << Layer;
            s.cam.clearFlags = CameraClearFlags.SolidColor;
            s.cam.backgroundColor = new Color(0, 0, 0, 0);
            s.cam.fieldOfView = 24; s.cam.nearClipPlane = 0.05f; s.cam.farClipPlane = 200;
            var data = s.cam.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = false; data.renderShadows = false;
            s.key = new GameObject("IconKeyLight").AddComponent<Light>();
            s.key.transform.SetParent(go.transform, false);
            s.key.type = LightType.Point; s.key.range = 40; s.key.intensity = 2.2f; s.key.color = new Color(0.85f, 0.93f, 1f);
            s.key.cullingMask = 1 << Layer; s.key.enabled = false;
            return s;
        }

        // The icon of a model (null until it is rendered). yaw/pitch: the view; the model fills about 90% of the square.
        public Texture Icon(string id, GameObject prefab, int pixels, float yaw = 35, float pitch = 20)
        {
            RenderTexture rt;
            if (cache.TryGetValue(id, out rt) && rt != null && rt.IsCreated()) return rt;
            if (prefab == null || queued.Contains(id)) return null;
            queued.Add(id);
            later.Enqueue(() => { queued.Remove(id); Render(id, prefab, pixels, yaw, pitch); });
            return null;
        }

        void Render(string id, GameObject prefab, int pixels, float yaw, float pitch)
        {
            RenderTexture rt;
            var go = Instantiate(prefab, StagePosition, Quaternion.Euler(0, 180 + yaw, 0));
            go.name = "Icon_" + id;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
            foreach (var b in go.GetComponentsInChildren<Behaviour>(true)) b.enabled = false;
            var bounds = new Bounds(StagePosition, Vector3.zero); bool any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>())
            {
                r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                if (r is ParticleSystemRenderer) continue;
                if (!any) { bounds = r.bounds; any = true; } else bounds.Encapsulate(r.bounds);
            }
            float radius = Mathf.Max(0.05f, bounds.extents.magnitude);
            float dist = radius / Mathf.Sin(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) * 0.74f;   // the bounding sphere is loose: frame a little tighter
            cam.transform.rotation = Quaternion.Euler(pitch, 0, 0);
            cam.transform.position = bounds.center - cam.transform.forward * dist;
            key.transform.position = bounds.center + cam.transform.rotation * new Vector3(-0.8f, 1.2f, -1f) * dist * 0.6f;

            rt = new RenderTexture(pixels, pixels, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "Icon_" + id };
            rt.Create();
            cam.targetTexture = rt; key.enabled = true;
            cam.Render();
            key.enabled = false; cam.targetTexture = null;
            go.SetActive(false); Destroy(go);
            RenderTexture old;
            if (cache.TryGetValue(id, out old) && old != null) { old.Release(); Destroy(old); }
            cache[id] = rt;
        }

        void OnDestroy()
        {
            foreach (var rt in cache.Values) if (rt != null) { rt.Release(); Destroy(rt); }
            cache.Clear();
        }
    }
}
