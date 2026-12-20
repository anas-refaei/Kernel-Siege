using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace KernelSiege
{
    // The 3D board for single-tower modes (Trials and Wave Lab). It only DISPLAYS replay frames.
    public class KernelSiegeBoard : MonoBehaviour
    {
        public const float TileY = 0.04f;
        public Camera Camera { get; private set; }
        public int PathLength { get; private set; }
        public Rect Focus = new Rect(0, 0, 1, 1);   // viewport region the board is framed into

        KernelSiegeArt art;
        Transform root;
        readonly List<Vector3> points = new List<Vector3>();
        readonly List<Vector3> dirs = new List<Vector3>();
        readonly Dictionary<int, EnemyView> enemies = new Dictionary<int, EnemyView>();
        readonly Dictionary<int, float> pendingKill = new Dictionary<int, float>();
        readonly List<Transform> vaultCrystals = new List<Transform>();
        TowerView tower; Transform slotAnchor; Vector3 towerPos, vaultPos, portalPos;
        Transform vaultCore, vaultRing, portalField;
        Bounds bounds; Material[] boltMaterials; bool framed;
        readonly List<Material> owned = new List<Material>();

        // tower promotion (visual only, see TowerPromotion)
        SchedulingAlgorithm? towerAlgorithm; int towerTier = 1;
        GameObject burst; Light burstLight; float burstT = -1, burstSize = 1; Color burstColor;
        readonly List<Material> burstMaterials = new List<Material>();
        public const float BurstSeconds = 0.8f;
        public int TowerTier { get { return towerTier; } }
        public SchedulingAlgorithm? TowerAlgorithm { get { return towerAlgorithm; } }
        public float PromotedAt { get; private set; } = -99;
        public Vector3 TowerLabelPosition { get { return (tower != null ? tower.transform.position : towerPos) + Vector3.up * 2.15f; } }

        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        public IEnumerable<EnemyView> Enemies { get { return enemies.Values; } }
        public bool HasArt { get { return art != null && art.PathTile != null; } }

        public void Init()
        {
            art = KernelSiegeArt.Load();
            var camObject = new GameObject("BoardCamera");
            camObject.transform.SetParent(transform, false);
            Camera = camObject.AddComponent<Camera>();
            Camera.orthographic = true;
            Camera.clearFlags = CameraClearFlags.SolidColor;
            Camera.backgroundColor = new Color(0.018f, 0.028f, 0.05f);
            Camera.nearClipPlane = 0.1f; Camera.farClipPlane = 200;
            Camera.transform.rotation = Quaternion.Euler(48, -32, 0);
            var data = Camera.GetUniversalAdditionalCameraData();
            data.renderPostProcessing = true;
            data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            var lightObject = new GameObject("BoardSun");
            lightObject.transform.SetParent(transform, false);
            var sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional; sun.intensity = 1.25f; sun.color = new Color(1f, 0.95f, 0.88f);
            sun.shadows = LightShadows.Soft; sun.shadowStrength = 0.75f;
            lightObject.transform.rotation = Quaternion.Euler(55, -60, 0);
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.32f, 0.38f, 0.52f);
            RenderSettings.ambientEquatorColor = new Color(0.16f, 0.18f, 0.26f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.05f, 0.08f);

            if (FindAnyObjectByType<Volume>() == null) CreateVolume();
        }

        void CreateVolume()
        {
            var v = new GameObject("BoardVolume").AddComponent<Volume>();
            v.transform.SetParent(transform, false);
            v.isGlobal = true;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>();
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(0.9f); bloom.threshold.Override(0.9f); bloom.scatter.Override(0.65f);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var vignette = profile.Add<Vignette>(true); vignette.intensity.Override(0.25f);
            v.profile = profile;
        }

        // ------------------------------------------------------------------ build
        public void Build(int pathLength, IReadOnlyList<ProcessData> wave, SchedulingAlgorithm? algorithm, int seed = 7)
        {
            if (root != null) Destroy(root.gameObject);
            root = new GameObject("Board").transform; root.SetParent(transform, false);
            enemies.Clear(); pendingKill.Clear(); vaultCrystals.Clear(); tower = null;
            EndBurst();
            PathLength = Mathf.Clamp(pathLength, 2, 60);
            LayoutPath(PathLength);

            // tiles
            for (int i = 0; i <= PathLength; i++)
                Spawn(art.PathTile, points[i] + Vector3.up * TileY, Quaternion.LookRotation(dirs[i]) * Quaternion.Euler(0, 90, 0), "Tile_" + i);   // tile arrow (local -X) -> walking direction

            // spawn portal (spans across the path) and the data vault
            portalPos = points[0] - dirs[0] * 1.15f;
            var portal = Spawn(art.SpawnPortal, portalPos, Quaternion.LookRotation(dirs[0]) * Quaternion.Euler(0, -90, 0), "SpawnPortal");
            portalField = portal != null ? TowerView.Find(portal.transform, "PortalField") : null;
            vaultPos = points[PathLength] + dirs[PathLength] * 1.55f;
            var vault = Spawn(art.DataVault, vaultPos, Quaternion.identity, "DataVault");
            if (vault != null)
            {
                vaultCore = TowerView.Find(vault.transform, "CoreCrystal");
                vaultRing = TowerView.Find(vault.transform, "CoreRing");
                var slots = TowerView.Find(vault.transform, "CrystalSlots");
                if (slots != null)
                {
                    foreach (Transform c in slots) vaultCrystals.Add(c);
                    vaultCrystals.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                }
            }

            // one tower slot whose range covers the whole path
            towerPos = TowerSpot();
            var slot = Spawn(art.TowerSlot, towerPos, Quaternion.identity, "TowerSlot");
            slotAnchor = slot != null ? TowerView.Find(slot.transform, "BuildAnchor") : null;
            SetTower(algorithm);

            // bounds -> ground + decoration
            bounds = new Bounds(points[0], Vector3.zero);
            foreach (var p in points) bounds.Encapsulate(p);
            bounds.Encapsulate(vaultPos + new Vector3(1, 2.4f, 1)); bounds.Encapsulate(vaultPos - new Vector3(1, 0, 1));
            bounds.Encapsulate(portalPos + new Vector3(0, 2.2f, 1.4f)); bounds.Encapsulate(portalPos - new Vector3(0, 0, 1.4f));
            bounds.Encapsulate(towerPos + new Vector3(0.8f, 2f, 0.8f)); bounds.Encapsulate(towerPos - new Vector3(0.8f, 0, 0.8f));
            BuildGround(seed);

            foreach (var p in wave)
            {
                var go = Spawn(art.Enemy(EnemyCatalog.Classify(p)), points[0], Quaternion.LookRotation(dirs[0]), "E" + p.Id);
                if (go == null) continue;
                EnemyView view; if (!go.TryGetComponent(out view)) view = go.AddComponent<EnemyView>();
                view.Bind(p);
                go.SetActive(false);
                enemies[p.Id] = view;
            }
            SetVaultCrystals(GameRules.StartingCrystals);
            framed = false;
        }

        // Hides the board and its camera (the Defense Campaign map has its own cameras).
        public void SetVisible(bool on)
        {
            if (root != null) root.gameObject.SetActive(on);
            if (Camera != null) Camera.enabled = on;
        }

        public void SetTower(SchedulingAlgorithm? algorithm)
        {
            if (tower != null) Destroy(tower.gameObject);
            tower = null; towerAlgorithm = algorithm; towerTier = 1; PromotedAt = -99; EndBurst();
            if (!algorithm.HasValue || root == null) return;
            var at = slotAnchor != null ? slotAnchor.position : towerPos + Vector3.up * 0.26f;
            var go = Spawn(art.Tower(algorithm.Value), at, Quaternion.LookRotation(points[PathLength / 2] - towerPos), "Tower_" + algorithm.Value);
            if (go == null) return;
            if (!go.TryGetComponent(out tower)) tower = go.AddComponent<TowerView>();
            tower.Bind();
            tower.SetPowered(false);
            TintBolts(KsColors.Tower(algorithm.Value));
        }

        // Shows the tower as tier 1 or 2. A promotion (tier going up, animate = true) keeps the turret's aim
        // and position and plays the flash, ring burst, scale pop and core light; stepping back swaps silently.
        public void SetTowerTier(int tier, bool animate)
        {
            tier = Mathf.Clamp(tier, 1, TowerPromotion.MaxTier);
            if (tower == null || !towerAlgorithm.HasValue || tier == towerTier) return;
            var old = tower;
            var go = Spawn(art.Tower(towerAlgorithm.Value, tier), old.transform.position, old.transform.rotation, old.name);
            if (go == null) return;
            bool up = tier > towerTier;
            towerTier = tier;
            TowerView next; if (!go.TryGetComponent(out next)) next = go.AddComponent<TowerView>();
            next.Bind();
            next.CopyPoseFrom(old);
            old.gameObject.SetActive(false); Destroy(old.gameObject);
            tower = next;
            if (up && animate)
            {
                next.PlayPromotion();
                KsAudio.Sfx("promote", 0.7f);
                RingBurst(KsColors.Tower(towerAlgorithm.Value));
                PromotedAt = Time.time;
            }
            else { EndBurst(); PromotedAt = -99; }
        }

        // A ring of light in the tower's colour that expands from its pad, with a short point-light flash.
        void RingBurst(Color c)
        {
            EndBurst();
            if (art.RangeRing == null || root == null) return;
            var at = (slotAnchor != null ? slotAnchor.position : towerPos + Vector3.up * 0.26f) + Vector3.up * 0.03f;
            burst = Spawn(art.RangeRing, at, Quaternion.identity, "PromotionBurst");
            if (burst == null) return;
            float size = 0;
            foreach (var r in burst.GetComponentsInChildren<Renderer>())
            {
                size = Mathf.Max(size, r.bounds.size.x);
                r.shadowCastingMode = ShadowCastingMode.Off;
                foreach (var m in r.materials)
                {
                    burstMaterials.Add(m);
                    // URP Lit -> transparent, so the ring can fade out
                    m.SetFloat("_Surface", 1); m.SetOverrideTag("RenderType", "Transparent");
                    m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
                    m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.EnableKeyword("_EMISSION");
                    m.renderQueue = (int)RenderQueue.Transparent;
                }
            }
            burstSize = size > 0.01f ? size : 1;
            var flash = new GameObject("PromotionFlash");
            flash.transform.SetParent(root, false);
            flash.transform.position = at + Vector3.up * 1.0f;
            burstLight = flash.AddComponent<Light>();
            burstLight.type = LightType.Point; burstLight.color = c; burstLight.range = 5f; burstLight.intensity = 0;
            burstColor = c; burstT = 0;
            AnimateBurst();
        }

        void AnimateBurst()
        {
            float k = burstT / BurstSeconds;
            if (k >= 1 || burst == null) { EndBurst(); return; }
            float diameter = Mathf.Lerp(0.6f, 3.4f, 1 - (1 - k) * (1 - k));        // fast out, slowing down
            burst.transform.localScale = new Vector3(diameter / burstSize, 1, diameter / burstSize);
            float fade = (1 - k) * (1 - k);
            var baseColor = new Color(burstColor.r, burstColor.g, burstColor.b, fade);
            foreach (var m in burstMaterials) { m.SetColor(BaseColor, baseColor); m.SetColor(EmissionColor, burstColor * 6f * fade); }
            if (burstLight != null) burstLight.intensity = 12f * Mathf.Clamp01(burstT / 0.05f) * Mathf.Clamp01(1 - burstT / 0.45f);
        }

        void EndBurst()
        {
            burstT = -1;
            foreach (var m in burstMaterials) if (m != null) Destroy(m);
            burstMaterials.Clear();
            if (burst != null) Destroy(burst);
            if (burstLight != null) Destroy(burstLight.gameObject);
            burst = null; burstLight = null;
        }

        void LayoutPath(int length)
        {
            points.Clear(); dirs.Clear();
            const int connector = 5;                      // back steps between rows (room for the tower)
            int count = length + 1;
            int rows = count <= 14 ? 1 : count <= 31 ? 2 : 3;
            int rowLength = (int)Math.Ceiling((count - (rows - 1) * (connector - 1)) / (double)rows);
            Vector3 p = Vector3.zero, d = Vector3.right; int run = 1, back = 0, rowsLeft = rows;
            points.Add(p);
            for (int i = 1; i <= length; i++)
            {
                Vector3 step;
                if (back > 0) { step = Vector3.back; back--; if (back == 0) { d = -d; run = 1; } }
                else if (run >= rowLength && rowsLeft > 1) { step = Vector3.back; back = connector - 1; rowsLeft--; }
                else { step = d; run++; }
                p += step; points.Add(p);
            }
            for (int i = 0; i < points.Count; i++)
                dirs.Add(i < points.Count - 1 ? (points[i + 1] - points[i]).normalized : dirs.Count > 0 ? dirs[i - 1] : Vector3.right);
        }

        Vector3 TowerSpot()
        {
            float minX = float.MaxValue, maxX = float.MinValue, minZ = float.MaxValue;
            foreach (var p in points) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); minZ = Mathf.Min(minZ, p.z); }
            float x = Mathf.Round((minX + maxX) / 2);
            return minZ < -0.5f ? new Vector3(x, 0, -2.5f) : new Vector3(x, 0, 2.2f);
        }

        void BuildGround(int seed)
        {
            var rng = new System.Random(seed);
            int x0 = Mathf.FloorToInt((bounds.min.x - 4) / 2) * 2, x1 = Mathf.CeilToInt((bounds.max.x + 4) / 2) * 2;
            int z0 = Mathf.FloorToInt((bounds.min.z - 4) / 2) * 2, z1 = Mathf.CeilToInt((bounds.max.z + 4) / 2) * 2;
            for (int x = x0; x <= x1; x += 2)
                for (int z = z0; z <= z1; z += 2)
                {
                    var c = new Vector3(x, 0, z);
                    Spawn(art.GroundTile, c, Quaternion.Euler(0, 90 * rng.Next(4), 0), "Ground");
                    double roll = rng.NextDouble();
                    if (Clearance(c) < 2.2f) continue;
                    var jitter = new Vector3((float)rng.NextDouble() - .5f, 0, (float)rng.NextDouble() - .5f);
                    if (roll < 0.16) { var r = Spawn(art.Rocks, c + jitter, Quaternion.Euler(0, rng.Next(360), 0), "Rocks"); if (r != null) r.transform.localScale = Vector3.one * (0.7f + (float)rng.NextDouble() * 0.6f); }
                    else if (roll < 0.21) Spawn(art.Pylon, c + jitter, Quaternion.identity, "Pylon");
                }
        }

        float Clearance(Vector3 c)
        {
            float best = Mathf.Min(Vector3.Distance(c, towerPos), Vector3.Distance(c, vaultPos) - 0.6f, Vector3.Distance(c, portalPos) - 0.6f);
            foreach (var p in points) best = Mathf.Min(best, Vector3.Distance(c, p));
            return best;
        }

        GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation, string name)
        {
            if (prefab == null) return null;
            var go = Instantiate(prefab, position, rotation, root);
            go.name = name;
            return go;
        }

        void TintBolts(Color c)
        {
            foreach (var m in owned) if (m != null) Destroy(m);
            owned.Clear(); boltMaterials = null;
            if (art.Bolt == null) return;
            var r = art.Bolt.GetComponentInChildren<Renderer>();
            if (r == null) return;
            boltMaterials = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < boltMaterials.Length; i++)
            {
                var m = new Material(r.sharedMaterials[i]); owned.Add(m);
                if (m.name.Contains("Cyan")) { m.SetColor(BaseColor, c); m.SetColor(EmissionColor, c * 4); }
                boltMaterials[i] = m;
            }
        }

        // ------------------------------------------------------------------ display
        public Vector3 EnemyPosition(int id, int tile)
        {
            if (tile >= PathLength)
            {
                float a = id * 2.4f;
                return vaultPos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 1.25f + Vector3.up * TileY;
            }
            tile = Mathf.Clamp(tile, 0, PathLength);
            var side = Vector3.Cross(Vector3.up, dirs[tile]);
            return points[tile] + side * (((id % 3) - 1) * 0.27f) - dirs[tile] * (((id / 3) % 2) * 0.2f) + Vector3.up * TileY;
        }

        Quaternion EnemyFacing(int tile, Vector3 position)
        {
            if (tile >= PathLength) { var to = vaultPos - position; to.y = 0; return to.sqrMagnitude > .01f ? Quaternion.LookRotation(to) : Quaternion.identity; }
            return Quaternion.LookRotation(dirs[Mathf.Clamp(tile, 0, PathLength)]);
        }

        public void Show(TurnSnapshot frame, bool snap)
        {
            pendingKill.Clear();
            if (frame == null)
            {
                foreach (var e in enemies.Values) e.gameObject.SetActive(false);
                if (tower != null) tower.SetPowered(false);
                SetVaultCrystals(GameRules.StartingCrystals);
                return;
            }
            int? target = null;
            foreach (var a in frame.Actions) if (a.TargetProcessId.HasValue) target = a.TargetProcessId;
            foreach (var s in frame.Enemies)
            {
                EnemyView e;
                if (!enemies.TryGetValue(s.ProcessId, out e)) continue;
                bool alive = s.Status == EnemyStatus.Ready || s.Status == EnemyStatus.Executing;
                bool killedNow = s.Status == EnemyStatus.Destroyed && s.CompletionTime == frame.Turn + 1;
                if (alive || killedNow)
                {
                    bool appear = !e.gameObject.activeSelf;
                    e.gameObject.SetActive(true);
                    var pos = EnemyPosition(s.ProcessId, s.PathTile);
                    if (appear && !snap) e.Place(s.PathTile == 0 ? portalPos + Vector3.up * TileY : pos, EnemyFacing(s.PathTile, pos), s.RemainingHP, true);
                    e.Place(pos, EnemyFacing(s.PathTile, pos), s.RemainingHP, snap);
                    if (killedNow) { pendingKill[s.ProcessId] = snap ? 0 : 0.22f; if (!snap) KsAudio.Sfx("destroy", 0.6f); }
                }
                else if (s.Status == EnemyStatus.Destroyed && e.gameObject.activeSelf)
                {
                    if (snap) e.gameObject.SetActive(false); else e.Kill();
                }
                else if (s.Status == EnemyStatus.NotArrived) e.gameObject.SetActive(false);
            }
            if (tower != null)
            {
                EnemyView t;
                if (target.HasValue && enemies.TryGetValue(target.Value, out t))
                {
                    var state = frame.Enemies.Find(x => x.ProcessId == target.Value);
                    var aim = EnemyPosition(target.Value, state.PathTile) + Vector3.up * 0.35f;
                    tower.AimAt(aim); tower.SetPowered(true); tower.Fire();
                    if (!snap && towerAlgorithm.HasValue) KsAudio.Shot(towerAlgorithm.Value);
                    // each tower type fires its own projectile model (baked colours); the tinted plain bolt as a fallback
                    var shot = towerAlgorithm.HasValue ? CampaignPlayback.Projectile(art, towerAlgorithm.Value) : art.Bolt;
                    if (!snap && shot != null)
                    {
                        var bolt = Instantiate(shot, tower.MuzzlePosition, Quaternion.identity, root);
                        if (shot == art.Bolt && boltMaterials != null) foreach (var r in bolt.GetComponentsInChildren<Renderer>()) r.sharedMaterials = boltMaterials;
                        var fx = bolt.AddComponent<BoltFx>();
                        if (tower.IsThrower) fx.Lob(aim, 0.38f, t, 0.9f, TowerView.ThrowWindUp, tower.MuzzlePoint);   // the Carousel lobs its bomb
                        else fx.Launch(tower.MuzzlePosition, aim, 0.2f, t);
                    }
                }
                else tower.SetPowered(false);
            }
            SetVaultCrystals(frame.CrystalsRemaining);
        }

        // The tower just chosen lands on its slot (drop-in, squash and stretch) with the placing sound.
        public void PlaceFx() { if (tower != null) tower.PlayPlace(); KsAudio.Sfx("place", 0.8f); }

        // Carousel (Round Robin): light as many quantum pips as turns are left in the current slice (-1 = not a Carousel).
        public void SetQuantumPips(int left) { if (tower != null) tower.SetPips(left); }

        void SetVaultCrystals(int remaining)
        {
            for (int i = 0; i < vaultCrystals.Count; i++) vaultCrystals[i].gameObject.SetActive(i < remaining);
        }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            if (pendingKill.Count > 0)
            {
                var done = new List<int>();
                var keys = new List<int>(pendingKill.Keys);
                foreach (var id in keys)
                {
                    pendingKill[id] -= Time.deltaTime;
                    if (pendingKill[id] <= 0) { EnemyView e; if (enemies.TryGetValue(id, out e)) e.Kill(); done.Add(id); }
                }
                foreach (var id in done) pendingKill.Remove(id);
            }
            if (vaultCore != null) vaultCore.localRotation = Quaternion.Euler(0, Time.time * 40, 0);
            if (vaultRing != null) vaultRing.localRotation = Quaternion.Euler(0, -Time.time * 25, 0);
            if (burstT >= 0) { burstT += Time.deltaTime; AnimateBurst(); }
            if (portalField != null) portalField.localScale = Vector3.one * (1 + Mathf.Sin(Time.time * 2.4f) * 0.03f);
        }

        void LateUpdate() { if (root != null && Camera != null) Frame(!framed); framed = true; }

        // Fits the board bounds into the Focus region of the screen (fixed isometric angle).
        void Frame(bool instant)
        {
            var rot = Camera.transform.rotation;
            Vector3 right = rot * Vector3.right, up = rot * Vector3.up, fwd = rot * Vector3.forward;
            float minX = float.MaxValue, maxX = float.MinValue, minY = float.MaxValue, maxY = float.MinValue;
            for (int i = 0; i < 8; i++)
            {
                var c = new Vector3((i & 1) == 0 ? bounds.min.x : bounds.max.x, (i & 2) == 0 ? bounds.min.y : bounds.max.y, (i & 4) == 0 ? bounds.min.z : bounds.max.z);
                float x = Vector3.Dot(c, right), y = Vector3.Dot(c, up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x); minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
            float aspect = Mathf.Max(0.1f, Camera.aspect);
            float size = Mathf.Max((maxY - minY) / (2 * Focus.height), (maxX - minX) / (2 * Focus.width * aspect)) * 1.06f;
            float ox = (Focus.center.x - 0.5f) * 2 * size * aspect, oy = (Focus.center.y - 0.5f) * 2 * size;
            Vector3 center = right * ((minX + maxX) / 2 - ox) + up * ((minY + maxY) / 2 - oy) + fwd * Vector3.Dot(bounds.center, fwd);
            Vector3 position = center - fwd * 60;
            float k = instant ? 1 : 1 - Mathf.Exp(-6 * Time.deltaTime);
            Camera.orthographicSize = Mathf.Lerp(Camera.orthographicSize, size, k);
            Camera.transform.position = Vector3.Lerp(Camera.transform.position, position, k);
        }

        public bool ScreenPoint(Vector3 world, out Vector2 screen)
        {
            var p = Camera.WorldToScreenPoint(world);
            screen = new Vector2(p.x, Screen.height - p.y);
            return p.z > 0;
        }

        void OnDestroy() { foreach (var m in owned) if (m != null) Destroy(m); EndBurst(); }
    }
}
