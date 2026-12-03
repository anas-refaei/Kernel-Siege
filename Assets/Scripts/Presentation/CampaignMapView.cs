using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace KernelSiege
{
    // Defense Campaign map, built from a level JSON (LevelFile). Display only: it never decides anything.
    // Layers: a background camera (base) draws the data sky, the 'far' background group and the fog
    // vignette; the map camera (overlay, clears depth) draws the island, road, pads, towers and 'near' clouds.
    public class CampaignMapView : MonoBehaviour
    {
        public const int BackgroundLayer = 30;
        public Camera Camera { get; private set; }
        public Rect Focus = new Rect(0, 0, 1, 1);          // viewport region the island is framed into
        public LevelFile Level { get; private set; }
        public MissionDefinition Mission { get; private set; }
        public IReadOnlyList<string> Missing { get { return missing; } }   // model names not found in the art library

        sealed class Pad
        {
            public int Spot; public Transform Root; public Vector3 Anchor;
            public Renderer[] Glow; public TowerView Tower; public SchedulingAlgorithm? Algorithm;
        }
        sealed class Drifter { public Transform T; public float Speed; }

        KernelSiegeArt art;
        Camera background;
        Transform root, sky, fog;
        Material skyMaterial, fogMaterial;
        readonly Dictionary<int, Pad> pads = new Dictionary<int, Pad>();
        readonly List<Vector3> road = new List<Vector3>();
        readonly List<Transform> vaultCrystals = new List<Transform>();
        readonly List<Drifter> drifters = new List<Drifter>();
        readonly List<string> missing = new List<string>();
        Transform vaultCore, vaultRing, portalField;
        Vector3 drift = Vector3.right; float wrapMin, wrapMax;
        Bounds bounds; bool framed;
        MaterialPropertyBlock block;

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        // ------------------------------------------------------------------ setup
        public void Init()
        {
            if (Camera != null) return;
            art = KernelSiegeArt.Load();
            block = new MaterialPropertyBlock();

            var bg = new GameObject("CampaignBackgroundCamera");
            bg.transform.SetParent(transform, false);
            background = bg.AddComponent<Camera>();
            background.orthographic = true;
            background.clearFlags = CameraClearFlags.SolidColor;
            background.backgroundColor = new Color(0.02f, 0.03f, 0.07f);
            background.cullingMask = 1 << BackgroundLayer;
            background.nearClipPlane = 0.1f; background.farClipPlane = 400;
            background.depth = -2;
            var bgData = background.GetUniversalAdditionalCameraData();
            bgData.renderPostProcessing = false;   // the board volume (bloom/grading) washes the fog and clouds out to bright cyan
            bgData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var main = new GameObject("CampaignMapCamera");
            main.transform.SetParent(transform, false);
            Camera = main.AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.cullingMask = ~(1 << BackgroundLayer);
            Camera.nearClipPlane = 0.1f; Camera.farClipPlane = 400;
            var data = Camera.GetUniversalAdditionalCameraData();
            data.renderType = CameraRenderType.Overlay;
            data.renderPostProcessing = false;   // no post-processing on the campaign map (see the background camera)
            bgData.cameraStack.Add(Camera);

            sky = ScreenQuad("Sky", 380, out skyMaterial, art.SkyTexture, false);
            fog = ScreenQuad("FogVignette", 2, out fogMaterial, art.FogTexture, true);
            SetVisible(false);
        }

        // A quad in front of the background camera that always fills the screen.
        Transform ScreenQuad(string name, float distance, out Material material, Texture2D texture, bool transparent)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Kill(q.GetComponent<Collider>());
            q.name = name; q.layer = BackgroundLayer;
            q.transform.SetParent(background.transform, false);
            q.transform.localPosition = new Vector3(0, 0, distance);
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            material = new Material(shader != null ? shader : Shader.Find("Unlit/Texture"));
            material.SetTexture(BaseMap, texture); material.mainTexture = texture;
            material.SetColor(BaseColor, Color.white);
            if (transparent)
            {
                material.SetFloat("_Surface", 1); material.SetFloat("_Blend", 0); material.SetOverrideTag("RenderType", "Transparent");
                material.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); material.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                material.SetInt("_ZWrite", 0); material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                material.renderQueue = (int)RenderQueue.Transparent;
            }
            var r = q.GetComponent<Renderer>();
            r.sharedMaterial = material; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            q.SetActive(texture != null);
            return q.transform;
        }

        public void SetVisible(bool on)
        {
            if (background != null) background.enabled = on;
            if (Camera != null) Camera.enabled = on;
            if (root != null) root.gameObject.SetActive(on);
            if (on) framed = false;
        }

        // ------------------------------------------------------------------ build
        public void Build(LevelFile level, MissionDefinition mission)
        {
            Init();
            Level = level; Mission = mission;
            if (root != null) Kill(root.gameObject);
            root = new GameObject("CampaignMap").transform; root.SetParent(transform, false);
            pads.Clear(); road.Clear(); vaultCrystals.Clear(); drifters.Clear(); missing.Clear();
            vaultCore = vaultRing = portalField = null;

            float tileY = level.road.tile_y > 0 ? level.road.tile_y : KernelSiegeBoard.TileY;
            foreach (var w in level.road.waypoints)
            {
                var p = new Vector3(w.x, 0, w.z);
                road.Add(p);
                Spawn(Model(w.piece), p + Vector3.up * tileY, w.yaw, 1, "Road_" + w.i);
            }
            foreach (var g in level.ground ?? new LevelPlaced[0]) Spawn(Model(g.model), g.Position, g.yaw, g.Scale, g.model);
            foreach (var e in level.island_edges ?? new LevelPlaced[0]) Spawn(Model(e.model), e.Position, e.yaw, e.Scale, e.model);
            foreach (var d in level.decorations ?? new LevelPlaced[0]) Spawn(Model(d.model), d.Position, d.yaw, d.Scale, d.model);

            // gate and the Crystal Tower (the v1 DataVault, showing the mission's crystals)
            var gate = Spawn(art.SpawnPortal, level.gate.Position, level.gate.yaw, 1, "Gate");
            portalField = gate != null ? TowerView.Find(gate.transform, "PortalField") : null;
            var vault = Spawn(art.DataVault, level.vault.Position, level.vault.yaw, 1, "CrystalTower");
            if (vault != null)
            {
                vaultCore = TowerView.Find(vault.transform, "CoreCrystal");
                vaultRing = TowerView.Find(vault.transform, "CoreRing");
                var slots = TowerView.Find(vault.transform, "CrystalSlots");
                if (slots != null) { foreach (Transform c in slots) vaultCrystals.Add(c); vaultCrystals.Sort((a, b) => string.CompareOrdinal(a.name, b.name)); }
            }
            SetCrystals(mission != null ? mission.Crystals : vaultCrystals.Count);

            // platforms with their tintable pads (towers stand on BuildAnchor)
            foreach (var p in level.platforms)
            {
                var go = Spawn(Model(p.rock), p.Position, p.yaw, 1, "Pad_" + p.spot);
                var pad = new Pad { Spot = p.spot, Root = go != null ? go.transform : null, Anchor = p.Position + Vector3.up * p.build_anchor_y };
                if (go != null)
                {
                    var anchor = TowerView.Find(go.transform, "BuildAnchor");
                    if (anchor != null) pad.Anchor = anchor.position;
                    var glow = TowerView.Find(go.transform, "PadGlow");
                    pad.Glow = glow != null ? glow.GetComponentsInChildren<Renderer>() : new Renderer[0];
                }
                else pad.Glow = new Renderer[0];
                pads[p.spot] = pad;
            }

            BuildBackground(level.background);
            var r = level.grid.island_rect;
            bounds = new Bounds();
            bounds.SetMinMax(new Vector3(r.x_min, -1f, r.z_min), new Vector3(r.x_max, 2.6f, r.z_max));
            if (missing.Count > 0) Debug.LogWarning("Campaign map: models not found in the art library: " + string.Join(", ", missing.ToArray()) + " (run Kernel Siege > Rebuild Art Library)");
            framed = false;
            SetVisible(true);
        }

        void BuildBackground(LevelBackground b)
        {
            if (b == null || b.items == null) return;
            if (b.drift != null && b.drift.direction != null && b.drift.direction.Length == 3)
                drift = new Vector3(b.drift.direction[0], b.drift.direction[1], b.drift.direction[2]).normalized;
            float speed = b.drift != null && b.drift.suggested_speed > 0 ? b.drift.suggested_speed : 0.08f;
            wrapMin = float.MaxValue; wrapMax = float.MinValue;
            for (int i = 0; i < b.items.Length; i++)
            {
                var item = b.items[i];
                var go = Spawn(Model(item.model), item.Position, item.yaw, item.Scale, item.model);
                if (go == null) continue;
                foreach (var rend in go.GetComponentsInChildren<Renderer>()) { rend.shadowCastingMode = ShadowCastingMode.Off; rend.receiveShadows = false; }
                if (item.group == "far") SetLayer(go.transform, BackgroundLayer);
                wrapMin = Mathf.Min(wrapMin, item.Position.x); wrapMax = Mathf.Max(wrapMax, item.Position.x);
                bool drifts = item.model.StartsWith("Cloud_") || item.model.StartsWith("FX_Data");
                if (drifts) drifters.Add(new Drifter { T = go.transform, Speed = speed * (0.8f + 0.4f * ((i * 37) % 11) / 10f) });
            }
            wrapMin -= 3; wrapMax += 3;
        }

        static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; foreach (Transform c in t) SetLayer(c, layer); }

        GameObject Model(string name)
        {
            var m = art.MapModel(name);
            if (m == null && !missing.Contains(name)) missing.Add(name);
            return m;
        }

        GameObject Spawn(GameObject prefab, Vector3 position, float yaw, float scale, string name)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, position, Quaternion.Euler(0, yaw, 0), root);
            go.name = name;
            if (Mathf.Abs(scale - 1) > 0.0001f) go.transform.localScale = Vector3.one * scale;
            return go;
        }

        // ------------------------------------------------------------------ towers, pads, crystals
        public IEnumerable<int> PadNumbers { get { return pads.Keys; } }
        public Vector3 PadAnchor(int spot) { Pad p; return pads.TryGetValue(spot, out p) ? p.Anchor : Vector3.zero; }
        public SchedulingAlgorithm? TowerOn(int spot) { Pad p; return pads.TryGetValue(spot, out p) ? p.Algorithm : null; }

        // Places a v1 tower on the pad (or removes it with null) and tints the pad's PadGlow with the tower colour.
        public void SetTower(int spot, SchedulingAlgorithm? algorithm)
        {
            Pad pad;
            if (!pads.TryGetValue(spot, out pad)) return;
            if (pad.Tower != null) Kill(pad.Tower.gameObject);
            pad.Tower = null; pad.Algorithm = algorithm;
            TintPad(pad, algorithm.HasValue ? KsColors.Tower(algorithm.Value) : (Color?)null);
            if (!algorithm.HasValue) return;
            var go = Spawn(art.Tower(algorithm.Value), pad.Anchor, 0, 1, "Tower_" + spot + "_" + algorithm.Value);
            if (go == null) return;
            go.transform.rotation = Quaternion.LookRotation(Flat(FacingTarget(spot) - pad.Anchor));
            TowerView view; if (!go.TryGetComponent(out view)) view = go.AddComponent<TowerView>();
            view.Bind(); view.SetPowered(false);
            pad.Tower = view;
        }

        public void ClearTowers() { foreach (var spot in new List<int>(pads.Keys)) SetTower(spot, null); }

        // The middle of the pad's range tiles (mission data), or the island centre.
        Vector3 FacingTarget(int spot)
        {
            var mp = Mission != null ? Mission.Pad(spot) : null;
            if (mp == null || mp.RangeTiles.Count == 0 || road.Count == 0) return bounds.center;
            var sum = Vector3.zero; int n = 0;
            foreach (int t in mp.RangeTiles) if (t >= 0 && t < road.Count) { sum += road[t]; n++; }
            return n > 0 ? sum / n : bounds.center;
        }

        static Vector3 Flat(Vector3 v) { v.y = 0; return v.sqrMagnitude > 0.0001f ? v : Vector3.forward; }

        // null = neutral (the pad's own dim white material)
        void TintPad(Pad pad, Color? color)
        {
            foreach (var r in pad.Glow)
            {
                if (r == null) continue;
                if (!color.HasValue) { r.SetPropertyBlock(null); continue; }
                r.GetPropertyBlock(block);
                block.SetColor(BaseColor, color.Value * 0.5f);
                block.SetColor(EmissionColor, color.Value * 1.6f);
                r.SetPropertyBlock(block);
                block.Clear();
            }
        }

        public void SetCrystals(int remaining)
        {
            for (int i = 0; i < vaultCrystals.Count; i++) vaultCrystals[i].gameObject.SetActive(i < remaining);
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            if (root == null || !root.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            foreach (var d in drifters)
            {
                if (d.T == null) continue;
                var p = d.T.position + drift * d.Speed * dt;
                if (p.x > wrapMax) p.x = wrapMin;
                d.T.position = p;
            }
            if (vaultCore != null) vaultCore.localRotation = Quaternion.Euler(0, Time.time * 40, 0);
            if (vaultRing != null) vaultRing.localRotation = Quaternion.Euler(0, -Time.time * 25, 0);
            if (portalField != null) portalField.localScale = Vector3.one * (1 + Mathf.Sin(Time.time * 2.4f) * 0.03f);
        }

        void LateUpdate()
        {
            if (root == null || Camera == null || !Camera.enabled) return;
            Frame(!framed); framed = true;
            background.transform.SetPositionAndRotation(Camera.transform.position, Camera.transform.rotation);
            background.orthographicSize = Camera.orthographicSize;
            float h = Camera.orthographicSize * 2, w = h * Mathf.Max(0.1f, Camera.aspect);
            if (sky != null) sky.localScale = new Vector3(w * 1.02f, h * 1.02f, 1);
            if (fog != null) fog.localScale = new Vector3(w * 1.02f, h * 1.02f, 1);
        }

        // Fits the island (x/z rectangle, y -1 .. tallest tower) into the Focus region at the level's camera angle.
        void Frame(bool instant)
        {
            var rotation = Level != null && Level.camera != null && Level.camera.rotation != null && Level.camera.rotation.Length == 3
                ? Quaternion.Euler(Level.camera.rotation[0], Level.camera.rotation[1], Level.camera.rotation[2]) : Quaternion.Euler(48, -32, 0);
            Camera.transform.rotation = rotation;
            Vector3 right = rotation * Vector3.right, up = rotation * Vector3.up, fwd = rotation * Vector3.forward;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                float x = Vector3.Dot(c, right), y = Vector3.Dot(c, up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            float aspect = Mathf.Max(0.1f, Camera.aspect);
            float size = Mathf.Max((maxY - minY) / (2 * Focus.height), (maxX - minX) / (2 * Focus.width * aspect)) * 1.04f;
            float ox = (Focus.center.x - 0.5f) * 2 * size * aspect, oy = (Focus.center.y - 0.5f) * 2 * size;
            Vector3 center = right * ((minX + maxX) / 2 - ox) + up * ((minY + maxY) / 2 - oy) + fwd * Vector3.Dot(bounds.center, fwd);
            Vector3 position = center - fwd * 80;
            float k = instant ? 1 : 1 - Mathf.Exp(-6 * Time.deltaTime);
            Camera.orthographicSize = Mathf.Lerp(Camera.orthographicSize, size, k);
            Camera.transform.position = Vector3.Lerp(Camera.transform.position, position, k);
        }

        // Frame the island at once (also usable outside Play mode, e.g. for an editor screenshot).
        public void SnapFrame() { framed = false; LateUpdate(); }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        public bool ScreenPoint(Vector3 world, out Vector2 screen)
        {
            var p = Camera.WorldToScreenPoint(world);
            screen = new Vector2(p.x, Screen.height - p.y);
            return p.z > 0;
        }

        void OnDestroy()
        {
            Kill(skyMaterial); Kill(fogMaterial);
        }
    }
}
