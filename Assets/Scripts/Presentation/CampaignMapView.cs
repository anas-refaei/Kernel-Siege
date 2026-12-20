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
        // Camera: null = the level's own angle. Zoom > 1 shows more around the island. Snap = no smoothing.
        public Vector3? ViewRotation;
        public float Zoom = 1;
        public bool Snap;
        public Vector2 Pan;                                  // camera offset along its right/up axes, clamped to the island
        public Transform Root { get { return root; } }
        public KernelSiegeArt Art { get { return art; } }
        public Transform Vault { get; private set; }          // the intact Crystal Tower (or Level 2's Core)
        // The target's broken models (null when it has none: no warning cracks, no breaking target, see BrokenModels)
        public GameObject FracturedModel { get; private set; }
        public GameObject CracksModel { get; private set; }
        public string TargetModel { get; private set; }          // "DataVault" = the Crystal Tower, else the level's model
        public int TowerDamage { get; private set; }          // warning cracks shown: 0 none, 1 small, 2 big

        sealed class Pad
        {
            public int Spot; public Transform Root; public Vector3 Anchor;
            public Renderer[] Glow; public TowerView Tower; public SchedulingAlgorithm? Algorithm; public float Radius = 1; public int Tier = 1;
        }
        sealed class Drifter { public Transform T; public float Speed; }
        sealed class CoverCloud { public Transform T; public Vector2 Start, Dir; public float Delay, Size, Depth, Radius; }

        KernelSiegeArt art;
        Camera background;
        Transform root, sky, fog;
        Material skyMaterial, fogMaterial;
        readonly Dictionary<int, Pad> pads = new Dictionary<int, Pad>();
        readonly List<Vector3> road = new List<Vector3>();          // road 0 (Mission 1: the only road)
        readonly List<List<Vector3>> roads = new List<List<Vector3>>();   // every road (Mission 2: A, B)
        readonly List<List<float>> roadTops = new List<List<float>>();
        readonly List<CampaignMotion> motions = new List<CampaignMotion>();
        readonly List<Vector3> roadGates = new List<Vector3>();
        readonly List<Transform> gateObjects = new List<Transform>();       // one per road (null when its model is missing)
        readonly List<Transform> gateFields = new List<Transform>();
        readonly List<Vector3> gateTops = new List<Vector3>();
        int[] gateIntel; bool gateIntelOn;
        readonly List<Transform> vaultCrystals = new List<Transform>();
        readonly List<Transform> damageStrips = new List<Transform>();
        readonly List<Vector3> damageScale = new List<Vector3>();
        readonly List<float> damageGrow = new List<float>();
        readonly List<Drifter> drifters = new List<Drifter>();
        readonly List<string> missing = new List<string>();
        readonly List<float> roadTop = new List<float>();
        readonly List<CoverCloud> cover = new List<CoverCloud>();
        readonly List<Transform> rangeMarkers = new List<Transform>();
        Material markerMaterial;
        float coverOpen = 1;
        int hoverPad;
        Transform vaultCore, vaultRing, portalField;
        Vector3 drift = Vector3.right; float wrapMin, wrapMax;
        Bounds bounds; bool framed;
        Vector3 vaultPos, gatePos;
        // camera shake (campaign animations) and the last framing, for PanFor
        Vector3 shakeApplied; float shakeStrength, shakeSeconds, shakeAge;
        Quaternion frameRotation = Quaternion.identity; Vector2 frameMid;
        // Road paths for the campaign animations (built with the road): road 0, and one per road.
        public CampaignMotion Motion { get; private set; }
        public CampaignMotion MotionOf(int roadIndex) { return roadIndex >= 0 && roadIndex < motions.Count ? motions[roadIndex] : Motion; }
        public int RoadCount { get { return roads.Count; } }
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
            var t = MakeQuad(name, out material, texture, transparent);
            t.gameObject.layer = BackgroundLayer;
            t.SetParent(background.transform, false);
            t.localPosition = new Vector3(0, 0, distance);
            t.gameObject.SetActive(texture != null);
            return t;
        }

        static Transform MakeQuad(string name, out Material material, Texture2D texture, bool transparent)
        {
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
            Kill(q.GetComponent<Collider>());
            q.name = name;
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
            return q.transform;
        }

        public void SetVisible(bool on)
        {
            if (background != null) background.enabled = on;
            if (Camera != null) Camera.enabled = on;
            if (root != null) root.gameObject.SetActive(on);
            ScreenQuadsActive(on);
            if (on) framed = false;
        }

        // The sky and fog quads sit outside the map root: hide them with the view so no other camera sees them.
        void ScreenQuadsActive(bool on)
        {
            if (sky != null) sky.gameObject.SetActive(on && art.SkyTexture != null);
            if (fog != null) fog.gameObject.SetActive(on && art.FogTexture != null);
        }

        // ------------------------------------------------------------------ build
        public void Build(LevelFile level, MissionDefinition mission)
        {
            Init();
            Level = level; Mission = mission;
            if (root != null) Kill(root.gameObject);
            root = new GameObject("CampaignMap").transform; root.SetParent(transform, false);
            pads.Clear(); road.Clear(); roadTop.Clear(); vaultCrystals.Clear(); drifters.Clear(); missing.Clear(); rangeMarkers.Clear();
            roads.Clear(); roadTops.Clear(); motions.Clear(); roadGates.Clear(); gateObjects.Clear(); gateFields.Clear(); gateTops.Clear(); gateIntel = null; gateIntelOn = false;
            ClearCloudCover(); hoverPad = 0;
            vaultCore = vaultRing = portalField = null;
            Vault = null; TowerDamage = 0; damageStrips.Clear(); damageScale.Clear(); damageGrow.Clear();

            var levelRoads = level.Roads != null && level.Roads.Count > 0 ? level.Roads : new List<LevelRoad> { level.road };
            for (int ri = 0; ri < levelRoads.Count; ri++)
            {
                var lr = levelRoads[ri];
                float tileY = lr.tile_y > 0 ? lr.tile_y : KernelSiegeBoard.TileY;
                var pts = new List<Vector3>(); var tops = new List<float>();
                string prefix = levelRoads.Count > 1 ? "Road" + (level.RoadIds != null && ri < level.RoadIds.Count ? level.RoadIds[ri] : ri.ToString()) + "_" : "Road_";
                foreach (var w in lr.waypoints)
                {
                    var p = new Vector3(w.x, 0, w.z);
                    pts.Add(p);
                    var piece = Spawn(Model(w.piece), p + Vector3.up * tileY, w.yaw, 1, prefix + w.i);
                    float top = tileY + 0.1f;
                    if (piece != null) foreach (var rend in piece.GetComponentsInChildren<Renderer>()) top = Mathf.Max(top, rend.bounds.max.y);
                    tops.Add(top);
                }
                roads.Add(pts); roadTops.Add(tops);
                if (ri == 0) { road.AddRange(pts); roadTop.AddRange(tops); }
            }
            foreach (var g in level.ground ?? new LevelPlaced[0]) Spawn(Model(g.model), g.Position, g.yaw, g.Scale, g.model);
            foreach (var e in level.island_edges ?? new LevelPlaced[0]) Spawn(Model(e.model), e.Position, e.yaw, e.Scale, e.model);
            foreach (var d in level.decorations ?? new LevelPlaced[0]) Spawn(Model(d.model), d.Position, d.yaw, d.Scale, d.model);

            // gates and the Crystal Tower (the v1 DataVault) or the Core (Level 2), showing the mission's crystals
            var target = level.Target;
            vaultPos = target.Position; gatePos = level.gate.Position;
            Motion = null;
            for (int ri = 0; ri < roads.Count; ri++)
            {
                if (roads[ri].Count == 0) { motions.Add(null); continue; }
                var centers = new List<Vector3>();
                for (int i = 0; i < roads[ri].Count; i++) centers.Add(roads[ri][i] + Vector3.up * roadTops[ri][i]);
                var mo = new CampaignMotion(centers, RoadPoint(ri, roads[ri].Count));
                motions.Add(mo);
                if (ri == 0) Motion = mo;
            }
            var gates = level.RoadGates != null && level.RoadGates.Count > 0 ? level.RoadGates : new List<LevelPlaced> { level.gate };
            for (int gi = 0; gi < gates.Count; gi++)
            {
                var gp = gates[gi] ?? level.gate;
                roadGates.Add(gp.Position);
                var gate = Spawn(art.SpawnPortal, gp.Position, gp.yaw, 1, gates.Count > 1 ? "Gate_" + level.RoadIds[gi] : "Gate");
                if (gi == 0) portalField = gate != null ? TowerView.Find(gate.transform, "PortalField") : null;
                gateObjects.Add(gate != null ? gate.transform : null);
                gateFields.Add(gate != null ? TowerView.Find(gate.transform, "PortalField") : null);
            }
            foreach (var sg in level.SealedGates ?? new List<LevelPlaced>()) Spawn(Model(string.IsNullOrEmpty(sg.model) ? "SpawnPortal_Sealed" : sg.model), sg.Position, sg.yaw, 1, "SealedGate");
            var vaultPrefab = string.IsNullOrEmpty(target.model) || target.model == "DataVault" ? art.DataVault : Model(target.model) ?? art.DataVault;
            var vault = Spawn(vaultPrefab, target.Position, target.yaw, 1, "CrystalTower");
            TargetModel = vaultPrefab == art.DataVault ? "DataVault" : target.model;
            var broken = BrokenModels(TargetModel);
            FracturedModel = art.MapModel(broken[0]); CracksModel = art.MapModel(broken[1]);
            if (vault != null)
            {
                Vault = vault.transform;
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
                    foreach (var g in pad.Glow) pad.Radius = Mathf.Max(pad.Radius, Mathf.Max(g.bounds.extents.x, g.bounds.extents.z));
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
            pad.Tower = null; pad.Algorithm = algorithm; pad.Tier = 1;
            TintPad(pad, algorithm.HasValue ? KsColors.Tower(algorithm.Value) : (Color?)null);
            if (!algorithm.HasValue) return;
            var go = Spawn(art.Tower(algorithm.Value), pad.Anchor, 0, 1, "Tower_" + spot + "_" + algorithm.Value);
            if (go == null) return;
            go.transform.rotation = Quaternion.LookRotation(Flat(FacingTarget(spot) - pad.Anchor));
            TowerView view; if (!go.TryGetComponent(out view)) view = go.AddComponent<TowerView>();
            view.Bind(); view.SetPowered(false);
            pad.Tower = view;
        }

        public TowerView TowerViewOn(int spot) { Pad p; return pads.TryGetValue(spot, out p) ? p.Tower : null; }

        // Tier 1 or 2 model on the pad. Going up with animate = true keeps the aim and plays the promotion.
        public void SetTowerTier(int spot, int tier, bool animate)
        {
            Pad pad;
            if (!pads.TryGetValue(spot, out pad) || pad.Tower == null || !pad.Algorithm.HasValue) return;
            tier = Mathf.Clamp(tier, 1, TowerPromotion.MaxTier);
            if (tier == pad.Tier) return;
            var old = pad.Tower;
            var go = Spawn(art.Tower(pad.Algorithm.Value, tier), old.transform.position, old.transform.eulerAngles.y, 1, old.name);
            if (go == null) return;
            go.transform.rotation = old.transform.rotation;
            TowerView next; if (!go.TryGetComponent(out next)) next = go.AddComponent<TowerView>();
            next.Bind(); next.CopyPoseFrom(old);
            bool up = tier > pad.Tier;
            pad.Tier = tier; pad.Tower = next;
            old.gameObject.SetActive(false); Kill(old.gameObject);
            if (up && animate) { next.PlayPromotion(); KsAudio.Sfx("promote", 0.7f); }
        }

        // Road position at a (fractional) tile index; tiles past the end lead into the Crystal Tower.
        public Vector3 RoadPoint(float tile) { return RoadPoint(0, tile); }
        public Vector3 RoadPoint(int roadIndex, float tile)
        {
            var road = Road(roadIndex, out var roadTop);
            if (road.Count == 0) return Vector3.zero;
            int last = road.Count - 1;
            if (tile <= 0) return road[0] + Vector3.up * roadTop[0];
            if (tile >= last)
            {
                var end = road[last] + Vector3.up * roadTop[last];
                var into = vaultPos + Vector3.up * roadTop[last];
                return Vector3.Lerp(end, into, Mathf.Clamp01(tile - last) * 0.7f);
            }
            int i = Mathf.FloorToInt(tile); float f = tile - i;
            return Vector3.Lerp(road[i] + Vector3.up * roadTop[i], road[i + 1] + Vector3.up * roadTop[i + 1], f);
        }

        // Direction of travel at a tile.
        public Vector3 RoadDirection(float tile) { return RoadDirection(0, tile); }
        public Vector3 RoadDirection(int roadIndex, float tile)
        {
            var road = Road(roadIndex, out var roadTop);
            if (road.Count < 2) return Vector3.forward;
            int i = Mathf.Clamp(Mathf.FloorToInt(tile), 0, road.Count - 2);
            var d = tile >= road.Count - 1 ? vaultPos - road[road.Count - 1] : road[i + 1] - road[i];
            return Flat(d);
        }

        List<Vector3> Road(int roadIndex, out List<float> tops)
        {
            if (roadIndex > 0 && roadIndex < roads.Count) { tops = roadTops[roadIndex]; return roads[roadIndex]; }
            tops = roadTop; return road;
        }

        public Vector3 GatePosition { get { return gatePos; } }
        public Vector3 GateOf(int roadIndex) { return roadIndex >= 0 && roadIndex < roadGates.Count ? roadGates[roadIndex] : gatePos; }

        public void ClearTowers() { foreach (var spot in new List<int>(pads.Keys)) SetTower(spot, null); }

        public Vector3 RangeCenter(int spot) { return FacingTarget(spot); }

        // The middle of the pad's range tiles (mission data), or the island centre.
        Vector3 FacingTarget(int spot)
        {
            var mp = Mission != null ? Mission.Pad(spot) : null;
            if (mp == null || mp.TileCount == 0 || road.Count == 0) return bounds.center;
            var sum = Vector3.zero; int n = 0;
            for (int ri = 0; ri < Mathf.Max(1, roads.Count); ri++)
            {
                var rd = Road(ri, out var _);
                foreach (int t in mp.TilesOn(ri)) if (t >= 0 && t < rd.Count) { sum += rd[t]; n++; }
            }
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

        // WAVE INTEL on the map (display only): counts per road (null = off). A gate whose road has enemies this wave
        // glows in the accent colour and its field pulses; the other gates go dark. Property blocks only, so no
        // material is made at run time.
        public void ShowGateIntel(int[] countsPerRoad, Color accent)
        {
            bool on = countsPerRoad != null;
            if (on == gateIntelOn && (!on || SameCounts(countsPerRoad))) return;
            gateIntelOn = on; gateIntel = on ? (int[])countsPerRoad.Clone() : null;
            if (block == null) block = new MaterialPropertyBlock();
            for (int i = 0; i < gateObjects.Count; i++)
            {
                var g = gateObjects[i];
                if (g == null) continue;
                bool used = on && i < countsPerRoad.Length && countsPerRoad[i] > 0;
                foreach (var r in g.GetComponentsInChildren<Renderer>(true))
                {
                    bool field = gateFields[i] != null && r.transform.IsChildOf(gateFields[i]);
                    if (!on || (used && !field)) { r.SetPropertyBlock(null); continue; }
                    r.GetPropertyBlock(block);
                    if (used) { block.SetColor(BaseColor, accent * 0.6f); block.SetColor(EmissionColor, accent * 2.2f); }
                    else { block.SetColor(BaseColor, new Color(0.07f, 0.08f, 0.1f)); block.SetColor(EmissionColor, Color.black); }
                    r.SetPropertyBlock(block);
                    block.Clear();
                }
                if (!used && gateFields[i] != null) gateFields[i].localScale = Vector3.one;
            }
        }

        bool SameCounts(int[] c)
        {
            if (gateIntel == null || gateIntel.Length != c.Length) return false;
            for (int i = 0; i < c.Length; i++) if (gateIntel[i] != c[i]) return false;
            return true;
        }

        public int GateCount { get { return gateObjects.Count; } }

        // The top of a road's gate in world space (for the count above it); false when the gate is missing.
        // Measured once per level (the gates do not move).
        public bool GateTop(int roadIndex, out Vector3 top)
        {
            top = GateOf(roadIndex);
            var g = roadIndex >= 0 && roadIndex < gateObjects.Count ? gateObjects[roadIndex] : null;
            if (g == null) return false;
            if (gateTops.Count != gateObjects.Count)
            {
                gateTops.Clear();
                foreach (var go in gateObjects)
                {
                    var t = go != null ? go.position : Vector3.zero;
                    if (go != null) foreach (var r in go.GetComponentsInChildren<Renderer>()) t.y = Mathf.Max(t.y, r.bounds.max.y);
                    gateTops.Add(t);
                }
            }
            top = gateTops[roadIndex];
            return true;
        }

        // World position of the vault's crystal slot (0 = first), for the theft animation.
        public Vector3 CrystalSlot(int index)
        {
            if (index >= 0 && index < vaultCrystals.Count) return vaultCrystals[index].position;
            return vaultPos + Vector3.up;
        }

        // Shakes the map camera (display only). A stronger shake replaces a weaker one still playing.
        public void Shake(float strength, float seconds)
        {
            if (strength <= 0 || seconds <= 0) return;
            float left = shakeSeconds > 0 ? shakeStrength * Mathf.Clamp01(1 - shakeAge / shakeSeconds) : 0;
            if (strength < left) return;
            shakeStrength = strength; shakeSeconds = seconds; shakeAge = 0;
        }

        // The Pan that centres the view on a world point (clamped by the zoom when framed).
        public Vector2 PanFor(Vector3 world)
        {
            return new Vector2(Vector3.Dot(world, frameRotation * Vector3.right) - frameMid.x, Vector3.Dot(world, frameRotation * Vector3.up) - frameMid.y);
        }

        // Warning damage while crystals are stolen (display only): 1 = small cracks at the base,
        // 2 = bigger cracks up the pillars. The strips come from CrystalTower_Cracks and grow in.
        public void SetTowerDamage(int level)
        {
            level = Mathf.Clamp(level, 0, 2);
            if (level == TowerDamage) return;
            TowerDamage = level;
            if (level > 0 && damageStrips.Count == 0 && Vault != null && CracksModel != null)
            {
                var prefab = CracksModel;
                if (prefab != null)
                {
                    var go = Instantiate(prefab, Vault);
                    go.name = "WarningCracks"; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
                    foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                        if (r.name.StartsWith("Crack_")) { damageStrips.Add(r.transform); damageScale.Add(r.transform.localScale); damageGrow.Add(0); r.gameObject.SetActive(false); }
                }
            }
            for (int i = 0; i < damageStrips.Count; i++)
            {
                var s = damageStrips[i];
                bool on = CrackShown(level, CampaignDefeatCinematic.CrackIndex(s.name), CampaignDefeatCinematic.CrackSegment(s.name));
                if (on && !s.gameObject.activeSelf) { damageGrow[i] = 0; s.localScale = damageScale[i] * 0.001f; }
                s.gameObject.SetActive(on);
            }
        }

        // The fractured and cracks model names of a target model: the v2 DataVault is the Crystal Tower
        // (CrystalTower_Fractured / _Cracks); any other target X has X_Fractured / X_Cracks (DataVault_Core).
        public static string[] BrokenModels(string targetModel)
        {
            string b = string.IsNullOrEmpty(targetModel) || targetModel == "DataVault" ? "CrystalTower" : targetModel;
            return new[] { b + "_Fractured", b + "_Cracks" };
        }

        // Which crack strips (crack 1.., segment 1..3) the warning damage shows.
        public static bool CrackShown(int level, int crack, int segment)
        {
            return level == 1 ? crack >= 1 && crack <= 4 && segment == 1 : level >= 2 && crack >= 1 && crack <= 8 && segment <= 2;
        }

        public void SetCrystals(int remaining)
        {
            for (int i = 0; i < vaultCrystals.Count; i++) vaultCrystals[i].gameObject.SetActive(i < remaining);
        }

        // Intro: the Crystal Tower lights up (0 = dark, 1 = all the mission's crystals and the core on).
        public void SetTowerLight(float t)
        {
            int n = Mission != null ? Mission.Crystals : vaultCrystals.Count;
            SetCrystals(Mathf.CeilToInt(Mathf.Clamp01(t) * n));
            if (vaultCore != null) vaultCore.gameObject.SetActive(t > 0);
            if (vaultRing != null) vaultRing.gameObject.SetActive(t >= 1);
        }

        public float PadRadius(int spot) { Pad p; return pads.TryGetValue(spot, out p) ? p.Radius : 1; }

        // Hovered empty pad glows in the accent colour (0 = none). Pads with towers keep their tower colour.
        public void SetHoverPad(int spot)
        {
            if (spot == hoverPad) return;
            Pad p;
            if (pads.TryGetValue(hoverPad, out p)) TintPad(p, p.Algorithm.HasValue ? KsColors.Tower(p.Algorithm.Value) : (Color?)null);
            hoverPad = spot;
            if (pads.TryGetValue(spot, out p) && !p.Algorithm.HasValue) TintPad(p, KsColors.Accent * 0.7f);
        }

        // Highlights the pad's range tiles on the road (spot 0 = none).
        public void ShowRange(int spot, Color color)
        {
            var mp = spot > 0 && Mission != null ? Mission.Pad(spot) : null;
            // every range tile on every road, as (road, tile)
            var tiles = new List<KeyValuePair<int, int>>();
            if (mp != null) for (int ri = 0; ri < Mathf.Max(1, roads.Count); ri++) foreach (int t in mp.TilesOn(ri)) tiles.Add(new KeyValuePair<int, int>(ri, t));
            int n = tiles.Count;
            if (n > 0 && markerMaterial == null)
            {
                Transform unused;
                unused = MakeQuad("RangeMarkerTemplate", out markerMaterial, null, true);
                Kill(unused.gameObject);
            }
            while (rangeMarkers.Count < n)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Kill(q.GetComponent<Collider>());
                q.name = "RangeMarker"; q.transform.SetParent(root, false);
                var r = q.GetComponent<Renderer>(); r.sharedMaterial = markerMaterial; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                rangeMarkers.Add(q.transform);
            }
            if (markerMaterial != null) markerMaterial.SetColor(BaseColor, new Color(color.r, color.g, color.b, 0.55f));
            for (int i = 0; i < rangeMarkers.Count; i++)
            {
                var rd = i < n ? Road(tiles[i].Key, out var tops) : null;
                bool on = i < n && tiles[i].Value < rd.Count;
                rangeMarkers[i].gameObject.SetActive(on);
                if (!on) continue;
                int t = tiles[i].Value;
                Road(tiles[i].Key, out var tp);
                rangeMarkers[i].SetPositionAndRotation(rd[t] + Vector3.up * (tp[t] + 0.03f), Quaternion.Euler(90, 0, 0));
                rangeMarkers[i].localScale = Vector3.one * 0.9f;
            }
        }

        // ------------------------------------------------------------------ intro cloud cover
        // Clouds in front of the camera that part from the centre outward (progress 0 = closed, 1 = gone).
        public void BuildCloudCover(int count)
        {
            ClearCloudCover();
            string[] models = { "Cloud_Large", "Cloud_Medium", "Cloud_Large", "Cloud_Small" };
            float maxR = 0;
            for (int i = 0; i < count; i++)
            {
                var prefab = Model(models[i % models.Length]);
                if (prefab == null) continue;
                var go = Instantiate(prefab);
                go.name = "IntroCloud_" + i;
                float foot = 0.01f;
                foreach (var rend in go.GetComponentsInChildren<Renderer>())
                {
                    foot = Mathf.Max(foot, Mathf.Max(rend.bounds.size.x, rend.bounds.size.z));
                    rend.shadowCastingMode = ShadowCastingMode.Off; rend.receiveShadows = false;
                }
                go.transform.SetParent(Camera.transform, false);
                go.transform.localRotation = Quaternion.Euler(-90, 0, 0) * Quaternion.Euler(0, (i * 137.5f) % 360, 0);
                // sunflower spiral over the screen, in half-screen units
                var start = CloudStart(i, count); float r = start.magnitude;
                maxR = Mathf.Max(maxR, r);
                float k = CloudSpan(i);
                // on screen the cloud spans k half-heights across its footprint; turned by its spin it reaches at most k/sqrt(2) from its centre
                cover.Add(new CoverCloud { T = go.transform, Start = start, Dir = start.sqrMagnitude > 0.0001f ? start.normalized : Vector2.right, Delay = r, Size = k / foot, Depth = 10 + i * 0.4f, Radius = CloudReach(k) });
            }
            foreach (var c in cover) c.Delay = maxR > 0 ? 0.5f * c.Delay / maxR : 0;
            coverOpen = 0;
        }

        // the part of the opening by which every cloud is fully off screen (campaign_ui.json timings.cloudClearFraction)
        public float CloudClearFraction = 0.8f;

        // Sunflower spiral over the screen in half-screen units, and each cloud's width in half-heights.
        public static Vector2 CloudStart(int i, int count)
        {
            float r = 1.3f * Mathf.Sqrt((i + 0.5f) / Mathf.Max(1, count)), a = i * 2.39996f;
            return new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r);
        }
        public static float CloudSpan(int i) { return 1.15f + 0.25f * ((i * 7) % 5) / 4f; }

        public static float CloudReach(float span) { return span * 0.7072f + 0.02f; }

        // Where a cover cloud is (x in half-widths, y in half-heights from the screen centre) at an opening progress.
        // Each cloud starts moving at delay * clearAt and is fully past the screen edge, its whole size included,
        // at clearAt: from then on nothing covers the map. radius is in half-heights.
        public static Vector2 CloudPosition(Vector2 start, Vector2 dir, float delay, float radius, float progress, float clearAt, float aspect)
        {
            aspect = Mathf.Max(0.1f, aspect); clearAt = Mathf.Clamp(clearAt, 0.05f, 1);
            float begin = Mathf.Clamp01(delay) * clearAt;
            float t = Mathf.Clamp01((progress - begin) / Mathf.Max(0.01f, clearAt - begin));
            t = t * t * (3 - 2 * t);
            float need = float.MaxValue;
            if (Mathf.Abs(dir.x) > 0.001f) need = Mathf.Min(need, (1 + radius / aspect + 0.04f - start.x * Mathf.Sign(dir.x)) / Mathf.Abs(dir.x));
            if (Mathf.Abs(dir.y) > 0.001f) need = Mathf.Min(need, (1 + radius + 0.04f - start.y * Mathf.Sign(dir.y)) / Mathf.Abs(dir.y));
            if (need == float.MaxValue) need = 0;
            return start + dir * Mathf.Max(0, need) * t;
        }

        public void SetCloudCover(float progress) { coverOpen = Mathf.Clamp01(progress); if (coverOpen >= 1) ClearCloudCover(); }

        void ClearCloudCover() { foreach (var c in cover) if (c.T != null) Kill(c.T.gameObject); cover.Clear(); coverOpen = 1; }

        void PlaceCloudCover()
        {
            float halfH = Camera.orthographicSize, halfW = halfH * Mathf.Max(0.1f, Camera.aspect);
            foreach (var c in cover)
            {
                if (c.T == null) continue;
                var p = CloudPosition(c.Start, c.Dir, c.Delay, c.Radius, coverOpen, CloudClearFraction, halfW / halfH);
                c.T.localPosition = new Vector3(p.x * halfW, p.y * halfH, c.Depth);
                c.T.localScale = Vector3.one * c.Size * halfH;
            }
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
            if (gateIntelOn)
                for (int i = 0; i < gateFields.Count && i < gateIntel.Length; i++)
                    if (gateFields[i] != null && gateIntel[i] > 0) gateFields[i].localScale = Vector3.one * (1.06f + Mathf.Sin(Time.time * 4f) * 0.06f);
            for (int i = 0; i < damageStrips.Count; i++)
                if (damageStrips[i] != null && damageStrips[i].gameObject.activeSelf && damageGrow[i] < 1)
                {
                    damageGrow[i] = Mathf.Min(1, damageGrow[i] + dt / 0.6f);
                    damageStrips[i].localScale = damageScale[i] * Mathf.Max(0.001f, CampaignMotion.Ease(damageGrow[i], 2));
                }
        }

        void LateUpdate()
        {
            if (root == null || Camera == null || !Camera.enabled) return;
            Camera.transform.position -= shakeApplied;
            Frame(!framed || Snap); framed = true;
            shakeApplied = Vector3.zero;
            if (shakeSeconds > 0)
            {
                shakeAge += Time.unscaledDeltaTime;
                float a = shakeStrength * Mathf.Pow(Mathf.Clamp01(1 - shakeAge / shakeSeconds), 2), n = Time.unscaledTime * 38;
                if (shakeAge >= shakeSeconds) shakeSeconds = 0;
                else shakeApplied = Camera.transform.rotation * new Vector3((Mathf.PerlinNoise(n, 0.3f) - 0.5f) * 2 * a, (Mathf.PerlinNoise(0.7f, n) - 0.5f) * 2 * a, 0);
                Camera.transform.position += shakeApplied;
            }
            background.transform.SetPositionAndRotation(Camera.transform.position, Camera.transform.rotation);
            background.orthographicSize = Camera.orthographicSize;
            float h = Camera.orthographicSize * 2, w = h * Mathf.Max(0.1f, Camera.aspect);
            if (sky != null) sky.localScale = new Vector3(w * 1.02f, h * 1.02f, 1);
            if (fog != null) fog.localScale = new Vector3(w * 1.02f, h * 1.02f, 1);
            if (cover.Count > 0) PlaceCloudCover();
        }

        // Fits the island (x/z rectangle, y -1 .. tallest tower) into the Focus region at the level's camera angle.
        void Frame(bool instant)
        {
            var rotation = ViewRotation.HasValue ? Quaternion.Euler(ViewRotation.Value) : Level != null && Level.camera != null && Level.camera.rotation != null && Level.camera.rotation.Length == 3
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
            float size = Mathf.Max((maxY - minY) / (2 * Focus.height), (maxX - minX) / (2 * Focus.width * aspect)) * 1.04f * Mathf.Max(0.1f, Zoom);
            float ox = (Focus.center.x - 0.5f) * 2 * size * aspect, oy = (Focus.center.y - 0.5f) * 2 * size;
            Vector3 center = right * ((minX + maxX) / 2 - ox) + up * ((minY + maxY) / 2 - oy) + fwd * Vector3.Dot(bounds.center, fwd);
            float hx = (maxX - minX) / 2, hy = (maxY - minY) / 2, freedom = Mathf.Clamp01(1 - Zoom);
            frameRotation = rotation; frameMid = new Vector2((minX + maxX) / 2, (minY + maxY) / 2);
            Pan = new Vector2(Mathf.Clamp(Pan.x, -hx * freedom, hx * freedom), Mathf.Clamp(Pan.y, -hy * freedom, hy * freedom));
            center += right * Pan.x + up * Pan.y;
            Vector3 position = center - fwd * 80;
            float k = instant ? 1 : 1 - Mathf.Exp(-6 * Time.deltaTime);
            Camera.orthographicSize = Mathf.Lerp(Camera.orthographicSize, size, k);
            Camera.transform.position = Vector3.Lerp(Camera.transform.position, position, k);
        }

        // Renders the island once into a texture (menu thumbnails and the still menu background).
        public void RenderTo(RenderTexture target)
        {
            if (background == null || root == null) return;
            bool was = background.enabled;
            SetVisibleKeepFrame(true);
            SnapFrame();
            background.targetTexture = target;
            background.Render();
            background.targetTexture = null;
            if (!was) SetVisibleKeepFrame(false);
        }

        void SetVisibleKeepFrame(bool on)
        {
            if (background != null) background.enabled = on;
            if (Camera != null) Camera.enabled = on;
            if (root != null) root.gameObject.SetActive(on);
            ScreenQuadsActive(on);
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
            Kill(skyMaterial); Kill(fogMaterial); Kill(markerMaterial);
        }
    }
}
