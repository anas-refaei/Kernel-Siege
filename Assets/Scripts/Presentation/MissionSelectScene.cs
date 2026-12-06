using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
namespace KernelSiege
{
    // The mission select backdrop: a key-art scene of our own game built from mission_select_scene.json.
    // Foreground: a raised ledge of the map kit with our towers firing at the spider Boss; enemies coming out of the
    // fog; behind, far islands (the Mission 1 island with its beam), the data city far below and old tier-1 towers as
    // monuments. Display only. It has its own perspective camera, layer, lights and bloom volume, so nothing else sees it.
    // Fog is baked into each model's colours (MaterialPropertyBlock), so no global render setting changes and no
    // shader variant is needed; cards, beams and bolts use the URP Unlit shader the art library already references.
    public class MissionSelectScene : MonoBehaviour
    {
        public Camera Camera { get; private set; }
        public MissionSelectSceneData Data { get; private set; }
        public IReadOnlyList<string> Missing { get { return missing; } }
        public bool Visible { get; private set; }
        public int Objects { get; private set; }

        sealed class Turret { public Transform Pivot; public Quaternion Aim; public float Phase; }
        sealed class Breather { public Transform T; public Vector3 Scale; public float Phase; }
        sealed class Bobber { public Transform T; public Vector3 Pos; public float Phase; }
        sealed class Bolt { public Transform Core, Tail; public Transform From; public Vector3 FromPos, To; public float Phase; }
        sealed class Ribbon { public Transform T; public Vector3 Base, Top; public float Width; }
        sealed class Riser { public Transform T; public float Speed, Bottom, Top; }
        sealed class Drifter { public Transform T; public Vector3 Pos; public Vector3 Axis; public float Phase; }
        sealed class CoverCloud { public Transform T; public Vector2 Start, Dir; public float Delay, Size, Depth, Radius; }
        enum Look { Normal, Monument, City, Clear }

        KernelSiegeArt art;
        Transform root, sky;
        Volume volume;
        readonly List<string> missing = new List<string>();
        readonly List<KeyValuePair<GameObject, Look>> spawned = new List<KeyValuePair<GameObject, Look>>();
        readonly List<Turret> turrets = new List<Turret>();
        readonly List<Breather> breathers = new List<Breather>();
        readonly List<Bobber> bobbers = new List<Bobber>();
        readonly List<Bolt> bolts = new List<Bolt>();
        readonly List<Ribbon> ribbons = new List<Ribbon>();
        readonly List<Riser> risers = new List<Riser>();
        readonly List<Drifter> drifters = new List<Drifter>();
        readonly List<CoverCloud> cover = new List<CoverCloud>();
        readonly List<Transform> beams = new List<Transform>();
        readonly List<Vector3> beamScale = new List<Vector3>();
        readonly List<Light> ownLights = new List<Light>();
        readonly List<Light> mutedLights = new List<Light>();
        readonly List<Object> owned = new List<Object>();
        readonly Dictionary<float, Mesh> tapers = new Dictionary<float, Mesh>();
        Mesh quadMesh;
        Texture2D softTex, beamTex;
        float flyT = -1, coverOpen = 1, cloudClearFraction = 0.8f;
        AmbientMode savedMode; Color savedSky, savedEquator, savedGround;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");
        static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        static readonly int BaseMap = Shader.PropertyToID("_BaseMap");

        public static MissionSelectScene Create(Transform parent)
        {
            var go = new GameObject("MissionSelectScene");
            go.transform.SetParent(parent, false);
            return go.AddComponent<MissionSelectScene>();
        }

        // ------------------------------------------------------------------ build
        public void Build(KernelSiegeArt library, MissionSelectSceneData data)
        {
            art = library; Data = data;
            var F = data.File;
            if (root != null) Kill(root.gameObject);
            Clear();
            root = new GameObject("KeyArt").transform; root.SetParent(transform, false);
            var rng = new System.Random(F.seed);
            System.Func<float, float, float> R = (a, b) => a + (float)rng.NextDouble() * (b - a);
            System.Func<float[], float> RS = s => R(s[0], s[1]);
            softTex = MakeTexture(64, 64, (u, v) => Mathf.Pow(Mathf.Clamp01(1 - 2 * Mathf.Sqrt((u - 0.5f) * (u - 0.5f) + (v - 0.5f) * (v - 0.5f))), 1.8f));
            beamTex = MakeTexture(32, 64, (u, v) => Mathf.Pow(Mathf.Sin(Mathf.PI * u), 2) * Mathf.Pow(1 - v, 2.2f));
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); quadMesh = q.GetComponent<MeshFilter>().sharedMesh; Kill(q);

            // camera, its bloom volume, lights
            var camGo = new GameObject("KeyArtCamera"); camGo.transform.SetParent(transform, false);
            Camera = camGo.AddComponent<Camera>();
            Camera.clearFlags = CameraClearFlags.SolidColor; Camera.backgroundColor = MissionSelectSceneData.ParseColor(F.camera.background);
            Camera.fieldOfView = F.camera.fov; Camera.nearClipPlane = 0.1f; Camera.farClipPlane = F.camera.far;
            Camera.cullingMask = 1 << F.layer; Camera.depth = 10;
            var cd = Camera.GetUniversalAdditionalCameraData();
            cd.renderPostProcessing = true; cd.volumeLayerMask = 1 << F.layer; cd.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            var vol = new GameObject("KeyArtVolume"); vol.transform.SetParent(transform, false); vol.layer = F.layer;
            volume = vol.AddComponent<Volume>(); volume.isGlobal = true; volume.priority = 10;
            var profile = ScriptableObject.CreateInstance<VolumeProfile>(); owned.Add(profile);
            var bloom = profile.Add<Bloom>(true); bloom.intensity.Override(F.post.bloomIntensity); bloom.threshold.Override(F.post.bloomThreshold); bloom.scatter.Override(F.post.bloomScatter);
            var tone = profile.Add<Tonemapping>(true); tone.mode.Override(TonemappingMode.ACES);
            var vig = profile.Add<Vignette>(true); vig.intensity.Override(F.post.vignette);
            volume.profile = profile;
            foreach (var l in F.lights)
            {
                var lg = new GameObject("KeyArtLight"); lg.transform.SetParent(root, false);
                var light = lg.AddComponent<Light>(); light.type = LightType.Directional;
                light.color = MissionSelectSceneData.ParseColor(l.color); light.intensity = l.intensity; light.cullingMask = 1 << F.layer;
                light.shadows = ownLights.Count == 0 ? LightShadows.Soft : LightShadows.None; light.shadowStrength = 0.7f;
                lg.transform.rotation = Quaternion.LookRotation(new Vector3(l.direction[0], l.direction[1], l.direction[2]).normalized);
                ownLights.Add(light);
            }
            sky = MakeQuad("Sky", Unlit(MissionSelectSceneData.ParseColor(F.sky.tint), art.SkyTexture, false, false), Camera.transform);
            sky.localPosition = new Vector3(0, 0, F.sky.distance);

            BuildGround(R);
            BuildBattle(R);
            BuildBackground(R, RS);
            BuildAir(R, RS);
            SetLayer(root, F.layer); SetLayer(sky, F.layer);
            Bake();
            Objects = root.GetComponentsInChildren<Transform>(true).Length;
            if (missing.Count > 0) Debug.LogWarning("Mission select scene: models not found in the art library: " + string.Join(", ", missing.ToArray()) + " (run Kernel Siege > Rebuild Art Library)");
            Show(false);
        }

        void BuildGround(System.Func<float, float, float> R)
        {
            var F = Data.File; float yaw = Data.StripYaw;
            Vector3 D = Data.StripDirection, N = Data.StripRight;
            System.Func<int> turn = () => Mathf.FloorToInt(R(0, 3.999f));
            for (float u = F.island.fromU; u < F.island.toU - 0.001f; u += F.island.tile)
            {
                foreach (float v in F.island.v) Spawn(F.groundModels[turn() % F.groundModels.Length], Data.Strip(u, v), Quaternion.Euler(0, yaw - 90 * turn(), 0), 1, Look.Normal);
                Spawn(F.edgeModel, Data.Strip(u, F.island.edgeV), Quaternion.LookRotation(-N), 1, Look.Normal);
            }
            foreach (float v in F.island.v) Spawn(F.edgeModel, Data.Strip(F.island.endU, v), Quaternion.LookRotation(-D), 1, Look.Normal);
            for (float u = F.road.fromU; u < F.road.toU - 0.001f; u += 1) Spawn(F.roadModel, Data.Strip(u, 0, F.road.tileY), Quaternion.Euler(0, yaw, 0), 1, Look.Normal);
            float h = F.ledge.height;
            for (float u = F.ledge.fromU; u < F.ledge.toU - 0.001f; u += F.island.tile)
            {
                foreach (float v in F.ledge.v) Spawn(F.groundModels[turn() % F.groundModels.Length], Data.Strip(u, v, h), Quaternion.Euler(0, yaw - 90 * turn(), 0), 1, Look.Normal);
                Spawn(F.edgeModel, Data.Strip(u, F.ledge.roadEdgeV, h), Quaternion.LookRotation(-N), 1, Look.Normal);
                Spawn(F.edgeModel, Data.Strip(u, F.ledge.backEdgeV, h), Quaternion.LookRotation(N), 1, Look.Normal);
            }
            foreach (float v in F.ledge.v) Spawn(F.edgeModel, Data.Strip(F.ledge.endU, v, h), Quaternion.LookRotation(-D), 1, Look.Normal);
        }

        void BuildBattle(System.Func<float, float, float> R)
        {
            var F = Data.File; var S = F.shots; float yaw = Data.StripYaw;
            Vector3 D = Data.StripDirection;
            var targets = new Vector3[F.enemies.Length];
            for (int i = 0; i < F.enemies.Length; i++)
            {
                var e = F.enemies[i];
                var p = Data.Strip(e.u, e.v, e.height > 0 ? e.height : F.road.tileY);
                targets[i] = p + Vector3.up * e.aimHeight;
                var go = Spawn(e.model, p, Quaternion.LookRotation(-D) * Quaternion.Euler(0, R(-8.6f, 8.6f), 0), e.scale, Look.Normal);
                if (go == null) continue;
                if (e.height > 0) bobbers.Add(new Bobber { T = go.transform, Pos = p, Phase = R(0, 6.28f) });
                else breathers.Add(new Breather { T = go.transform, Scale = go.transform.localScale, Phase = R(0, 6.28f) });
                if (i == 0)
                {
                    Spawn(F.boss.ring, p + Vector3.up * 0.03f, Quaternion.identity, e.scale, Look.Normal);
                    PointLight(p + Vector3.up * 1.8f, MissionSelectSceneData.ParseColor(F.boss.glow), F.boss.glowIntensity, F.boss.glowRange);
                }
            }
            foreach (var t in F.towers)
            {
                var rock = Spawn(t.rock, Data.Strip(t.u, t.v, F.ledge.height), Quaternion.Euler(0, yaw + R(-17, 17), 0), 1, Look.Normal);
                Vector3 top = Data.Strip(t.u, t.v, F.ledge.height + 0.55f);
                var anchor = rock != null ? TowerView.Find(rock.transform, "BuildAnchor") : null;
                if (anchor != null) top = anchor.position;
                var tower = Spawn(t.model, top, Quaternion.identity, 1, Look.Normal);
                if (tower == null) continue;
                Vector3 target = targets[t.target];
                var pivot = TowerView.Find(tower.transform, "TurretPivot");
                if (pivot != null)
                {
                    var flat = target - pivot.position; flat.y = 0;
                    if (flat.sqrMagnitude > 1e-4f) pivot.rotation = Quaternion.LookRotation(flat);
                    if (t.shot != "beam") turrets.Add(new Turret { Pivot = pivot, Aim = pivot.rotation, Phase = R(0, 6.28f) });   // the Sniper holds its beam on the Boss
                }
                var mz = TowerView.Find(tower.transform, "MuzzlePoint");
                Vector3 muzzle = mz != null ? mz.position : top + Vector3.up * 1.15f;
                var col = MissionSelectSceneData.ParseColor(t.color);
                var glow = MakeSphere("Muzzle", Unlit(col * S.muzzleIntensity, null, false, false), mz != null ? mz : root);
                glow.position = muzzle; glow.localScale = Vector3.one * S.muzzleSize;
                PointLight(muzzle, col, S.muzzleLight, S.muzzleRange);
                if (t.shot == "beam")
                {
                    var b = Spawn(S.beamModel, muzzle, Quaternion.identity, 1, Look.Clear);
                    if (b != null)
                    {
                        var span = target - muzzle;
                        b.transform.SetPositionAndRotation(muzzle + span * 0.5f, Quaternion.LookRotation(span));
                        var sc = new Vector3(S.beamWidth, S.beamWidth, span.magnitude);
                        b.transform.localScale = sc; beams.Add(b.transform); beamScale.Add(sc);
                    }
                }
                else
                {
                    var core = Unlit(col * S.coreIntensity, softTex, true, true);
                    var tail = Unlit(col * S.tailIntensity, beamTex, true, true);
                    for (int k = 0; k < S.boltsPerTower; k++)
                    {
                        var c = MakeQuad("BoltCore", core, root); var tl = MakeQuad("BoltTail", tail, root);
                        tl.GetComponent<MeshFilter>().sharedMesh = Taper(S.tailTaper);
                        bolts.Add(new Bolt { Core = c, Tail = tl, From = mz, FromPos = muzzle, To = target, Phase = (float)k / Mathf.Max(1, S.boltsPerTower) });
                    }
                }
            }
        }

        void BuildBackground(System.Func<float, float, float> R, System.Func<float[], float> RS)
        {
            var F = Data.File;
            foreach (var fi in F.farIslands)
            {
                var p = Data.Ahead(fi.angle, fi.distance, fi.height);
                Spawn(F.islandModel, p, Quaternion.Euler(0, R(0, 360), 0), fi.scale, Look.Normal);
                if (fi.beamAlpha > 0)
                {
                    var c = MissionSelectSceneData.ParseColor(fi.beam) * F.missionBeam.intensity; c.a = F.missionBeam.alpha * fi.beamAlpha;
                    AddRibbon("MissionBeam", p + Vector3.up * F.missionBeam.@base, p + Vector3.up * F.missionBeam.height,
                        2 * F.missionBeam.bottomWidth * fi.scale, 2 * F.missionBeam.topWidth * fi.scale, Unlit(c, beamTex, true, true));
                }
            }
            var C = F.city;
            for (int i = 0; i < C.count; i++)
            {
                float x = RS(C.x), z = RS(C.z), h = R(0, 1);
                float top = C.top - C.topSpread * Mathf.Pow(1 - h, 1.5f);
                float sy = (top - C.@base) / C.modelHeight;
                var go = Spawn(C.model, new Vector3(x, C.@base, z), Quaternion.Euler(0, R(0, 360), 0), 1, Look.City);
                if (go != null) { float w = RS(C.width); go.transform.localScale = new Vector3(w, sy, w); }
            }
            foreach (var m in F.monuments)
            {
                var p = Data.Ahead(m.angle, m.distance, m.@base);
                var toCam = Data.CameraPosition - p; toCam.y = 0;
                Spawn(m.model, p, Quaternion.LookRotation(toCam) * Quaternion.Euler(0, F.monumentLook.turn, 0), m.scale, Look.Monument);
            }
            foreach (var c in F.cards)
                for (int i = 0; i < c.count; i++)
                {
                    bool accent = c.accentEvery > 0 && i % c.accentEvery == 0;
                    var col = MissionSelectSceneData.ParseColor(accent ? c.accent : c.color) * c.intensity; col.a = accent ? c.accentAlpha : c.alpha;
                    float a = RS(c.x), b = RS(c.y), d = RS(c.z);
                    Vector3 pos = c.space == "strip" ? Data.Strip(d, a, b) : new Vector3(a, b, d);
                    col = Hazed(col, Vector3.Distance(Data.CameraPosition, pos));
                    float yaw = (c.space == "strip" ? Data.StripYaw : 0) + R(-17, 17);
                    var t = MakeQuad(c.name, Unlit(col, softTex, true, false), root);
                    t.SetPositionAndRotation(pos, Quaternion.Euler(RS(c.tilt), yaw, 0));
                    t.localScale = new Vector3(RS(c.width), RS(c.height), 1);
                    drifters.Add(new Drifter { T = t, Pos = pos, Axis = t.right, Phase = R(0, 6.28f) });
                }
            foreach (var h in F.horizon)
            {
                var col = MissionSelectSceneData.ParseColor(h.color) * h.intensity; col.a = h.alpha;
                var t = MakeQuad("Horizon", Unlit(col, softTex, true, false), root);
                t.position = new Vector3(h.position[0], h.position[1], h.position[2]); t.localScale = new Vector3(h.size[0], h.size[1], 1);
            }
            foreach (var sb in F.skyBeams)
            {
                var col = MissionSelectSceneData.ParseColor(sb.color) * sb.intensity; col.a = sb.alpha;
                var b = Data.Strip(sb.u, sb.v, 0);
                AddRibbon("SkyBeam", b, b + new Vector3(sb.to[0], sb.to[1], sb.to[2]), 2 * sb.bottomWidth, 2 * sb.topWidth, Unlit(col, beamTex, true, true));
            }
        }

        void BuildAir(System.Func<float, float, float> R, System.Func<float[], float> RS)
        {
            var F = Data.File; float top = F.animation.top;
            for (int i = 0; i < F.motes.count; i++)
            {
                var go = Spawn(F.motes.model, Data.Strip(RS(F.motes.u), RS(F.motes.v), RS(F.motes.height)), Quaternion.Euler(0, R(0, 360), 0), RS(F.motes.scale), Look.Normal);
                if (go != null) risers.Add(new Riser { T = go.transform, Speed = F.motes.rise * R(0.6f, 1.4f), Bottom = F.motes.height[0], Top = top });
            }
            for (int i = 0; i < F.streaks.count; i++)
            {
                var go = Spawn(F.streaks.model, Data.Strip(RS(F.streaks.u), RS(F.streaks.v), RS(F.streaks.height)), Quaternion.Euler(-90, 0, 0), 1, Look.Normal);
                if (go != null) risers.Add(new Riser { T = go.transform, Speed = F.streaks.rise * R(0.7f, 1.3f), Bottom = F.streaks.height[0], Top = top });
            }
        }

        // Exponential fog on a glass card: its colour moves toward the fog colour with distance (alpha kept).
        Color Hazed(Color c, float distance)
        {
            var fog = MissionSelectSceneData.ParseColor(Data.File.fog.color);
            var h = Color.Lerp(c, fog, Data.FogAt(distance)); h.a = c.a;
            return h;
        }

        // Fog (lit models move toward the fog colour, lit by fog.lift; glows fade), the monuments' and the city's look and the glow boost, baked into each model's colours.
        void Bake()
        {
            var F = Data.File; var block = new MaterialPropertyBlock();
            Vector3 cam = Data.CameraPosition;
            Color monGlow = MissionSelectSceneData.ParseColor(F.monumentLook.glow) * F.monumentLook.glowIntensity;
            Color windows = MissionSelectSceneData.ParseColor(F.city.windows) * F.city.windowsIntensity;
            Color fogLit = MissionSelectSceneData.ParseColor(F.fog.color) * F.fog.lift;
            foreach (var kv in spawned)
            {
                if (kv.Key == null) continue;
                foreach (var r in kv.Key.GetComponentsInChildren<Renderer>(true))
                {
                    r.shadowCastingMode = kv.Value == Look.Normal ? ShadowCastingMode.On : ShadowCastingMode.Off;
                    float keep = kv.Value == Look.Clear ? 1 : 1 - Data.FogAt(Vector3.Distance(cam, r.bounds.center));
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var m = mats[i]; if (m == null) continue;
                        block.Clear();
                        bool glow = m.name.Contains("Glow");
                        if (m.HasProperty(BaseColor))
                        {
                            var c = m.GetColor(BaseColor);
                            float k = kv.Value == Look.Monument ? F.monumentLook.body : 1;
                            var lit = Color.Lerp(new Color(c.r * k, c.g * k, c.b * k), fogLit, 1 - keep);
                            block.SetColor(BaseColor, new Color(lit.r, lit.g, lit.b, c.a));
                        }
                        if (m.HasProperty(EmissionColor))
                        {
                            var e = m.GetColor(EmissionColor);
                            if (kv.Value == Look.Monument) e = glow ? monGlow : Color.black;
                            else if (kv.Value == Look.City && m.name.StartsWith("KS_Glow_FarLight")) e = windows;
                            else if (glow) e *= F.glowBoost;
                            block.SetColor(EmissionColor, e * keep);
                        }
                        r.SetPropertyBlock(block, i);
                    }
                }
            }
        }

        // ------------------------------------------------------------------ show, clouds, fly-down
        public void Show(bool on)
        {
            if (root == null) return;
            if (on == Visible && root.gameObject.activeSelf == on) return;
            Visible = on;
            root.gameObject.SetActive(on); Camera.enabled = on; volume.gameObject.SetActive(on);
            if (on)
            {
                // our lights only: other directional lights (the board's sun) would light the scene too
                mutedLights.Clear();
                foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                    if (l.enabled && l.type == LightType.Directional && !ownLights.Contains(l)) { l.enabled = false; mutedLights.Add(l); }
                savedMode = RenderSettings.ambientMode; savedSky = RenderSettings.ambientSkyColor; savedEquator = RenderSettings.ambientEquatorColor; savedGround = RenderSettings.ambientGroundColor;
                var A = Data.File.ambient;
                RenderSettings.ambientMode = AmbientMode.Trilight;
                RenderSettings.ambientSkyColor = MissionSelectSceneData.ParseColor(A.sky); RenderSettings.ambientEquatorColor = MissionSelectSceneData.ParseColor(A.equator); RenderSettings.ambientGroundColor = MissionSelectSceneData.ParseColor(A.ground);
            }
            else
            {
                foreach (var l in mutedLights) if (l != null) l.enabled = true;
                mutedLights.Clear();
                RenderSettings.ambientMode = savedMode; RenderSettings.ambientSkyColor = savedSky; RenderSettings.ambientEquatorColor = savedEquator; RenderSettings.ambientGroundColor = savedGround;
                ClearCover(); flyT = -1;
            }
        }

        // The opening: clouds in front of the camera part from the centre (0 closed .. 1 gone), as on the map.
        public void SetCloudsOpen(float open, float clearFraction)
        {
            cloudClearFraction = clearFraction;
            if (cover.Count == 0 && open < 1) BuildCover();
            coverOpen = Mathf.Clamp01(open);
            if (coverOpen >= 1) ClearCover();
            else PlaceCover();
        }

        // The fly-down at t (0..1): the camera arcs to the Mission 1 island while clouds close in front of it.
        public void SetFly(float t, float clearFraction)
        {
            flyT = Mathf.Clamp01(t);
            SetCloudsOpen(1 - Data.FlyClouds(flyT), clearFraction);
            PoseCamera();
        }

        public void EndFly() { flyT = -1; ClearCover(); }

        void BuildCover()
        {
            ClearCover();
            int count = Data.File.intro.clouds;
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
                SetLayer(go.transform, Data.File.layer);
                go.transform.localRotation = Quaternion.Euler(-90, 0, 0) * Quaternion.Euler(0, (i * 137.5f) % 360, 0);
                var start = CampaignMapView.CloudStart(i, count); float r = start.magnitude; maxR = Mathf.Max(maxR, r);
                float k = CampaignMapView.CloudSpan(i);
                cover.Add(new CoverCloud { T = go.transform, Start = start, Dir = start.sqrMagnitude > 0.0001f ? start.normalized : Vector2.right, Delay = r, Size = k / foot, Depth = Data.File.intro.distance + i * 0.02f, Radius = CampaignMapView.CloudReach(k) });
            }
            foreach (var c in cover) c.Delay = maxR > 0 ? 0.5f * c.Delay / maxR : 0;
        }

        void PlaceCover()
        {
            float aspect = Mathf.Max(0.1f, Camera.aspect);
            foreach (var c in cover)
            {
                if (c.T == null) continue;
                float halfH = c.Depth * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad), halfW = halfH * aspect;
                var p = CampaignMapView.CloudPosition(c.Start, c.Dir, c.Delay, c.Radius, coverOpen, cloudClearFraction, aspect);
                c.T.localPosition = new Vector3(p.x * halfW, p.y * halfH, c.Depth);
                c.T.localScale = Vector3.one * c.Size * halfH;
            }
        }

        void ClearCover() { foreach (var c in cover) if (c.T != null) Kill(c.T.gameObject); cover.Clear(); coverOpen = 1; }

        // ------------------------------------------------------------------ per frame
        void Update()
        {
            if (!Visible) return;
            var A = Data.File.animation; float t = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            foreach (var tu in turrets)
                tu.Pivot.rotation = tu.Aim * Quaternion.Euler(0, A.turretScanDegrees * Mathf.Sin(t * 2 * Mathf.PI / A.turretScanSeconds + tu.Phase), 0);
            foreach (var b in breathers)
            {
                float s = 1 + A.breathe * Mathf.Sin(t * 2 * Mathf.PI / A.breatheSeconds + b.Phase);
                b.T.localScale = new Vector3(b.Scale.x * (2 - s), b.Scale.y * s, b.Scale.z * (2 - s));
            }
            foreach (var b in bobbers) b.T.position = b.Pos + Vector3.up * A.bob * Mathf.Sin(t * 2 * Mathf.PI / A.bobSeconds + b.Phase);
            foreach (var r in risers)
            {
                var p = r.T.position; p.y += r.Speed * dt;
                if (p.y > r.Top) p.y = r.Bottom;
                r.T.position = p;
            }
            foreach (var d in drifters) d.T.position = d.Pos + d.Axis * A.cardDrift * Mathf.Sin(t * 0.21f + d.Phase);
            var S = Data.File.shots;
            for (int i = 0; i < beams.Count; i++)
            {
                float k = 1 + 0.18f * Mathf.Sin(t * 2 * Mathf.PI / S.beamPulseSeconds + i);
                beams[i].localScale = new Vector3(beamScale[i].x * k, beamScale[i].y * k, beamScale[i].z);
            }
        }

        void LateUpdate()
        {
            if (!Visible || Camera == null) return;
            PoseCamera();
            float halfH = Data.File.sky.distance * Mathf.Tan(Camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            sky.localScale = new Vector3(2.1f * halfH * Mathf.Max(0.1f, Camera.aspect), 2.1f * halfH, 1);
            if (cover.Count > 0) PlaceCover();
            Vector3 cam = Camera.transform.position;
            var S = Data.File.shots; float now = Time.unscaledTime;
            foreach (var b in bolts)
            {
                Vector3 from = b.From != null ? b.From.position : b.FromPos, span = b.To - from;
                float f = Mathf.Repeat(now / S.boltSeconds + b.Phase, 1);
                float fade = Mathf.Clamp01(f / 0.12f) * Mathf.Clamp01((1 - f) / 0.12f);
                Vector3 head = from + span * f, dir = span.normalized;
                Orient(b.Core, head - dir * S.coreLength * 0.5f, dir, cam, new Vector3(S.coreWidth * fade, S.coreLength, 1));
                Orient(b.Tail, head, -dir, cam, new Vector3(S.tailWidth * fade, S.tailLength * Mathf.Min(1, f * span.magnitude / S.tailLength), 1));
            }
            foreach (var r in ribbons) Orient(r.T, r.Base, (r.Top - r.Base).normalized, cam, new Vector3(r.Width, (r.Top - r.Base).magnitude, 1));
        }

        void PoseCamera()
        {
            if (flyT >= 0)
            {
                Vector3 p; Quaternion r; Data.FlyPose(flyT, out p, out r);
                Camera.transform.SetPositionAndRotation(p, r);
                return;
            }
            var C = Data.File.camera; float w = 2 * Mathf.PI * Time.unscaledTime / C.driftSeconds;
            var off = new Vector3(C.driftAmplitude[0] * Mathf.Sin(w), C.driftAmplitude[1] * Mathf.Sin(w * 1.7f + 1), C.driftAmplitude[2] * Mathf.Sin(w * 0.6f + 2));
            Camera.transform.SetPositionAndRotation(Data.CameraPosition + off, Data.CameraRotation * Quaternion.Euler(0, C.driftYawDegrees * Mathf.Sin(w * 0.8f), 0));
        }

        // A flat strip from base along dir (its local +Y), turned about dir to face the camera.
        static void Orient(Transform t, Vector3 basePos, Vector3 dir, Vector3 cam, Vector3 scale)
        {
            var side = Vector3.Cross(dir, cam - basePos);
            if (side.sqrMagnitude < 1e-8f) side = Vector3.Cross(dir, Vector3.up);
            var fwd = Vector3.Cross(side.normalized, dir);
            t.SetPositionAndRotation(basePos, Quaternion.LookRotation(fwd, dir));
            t.localScale = scale;
        }

        // ------------------------------------------------------------------ helpers
        GameObject Model(string name)
        {
            var m = art != null ? art.AnyModel(name) : null;
            if (m == null && !missing.Contains(name)) missing.Add(name);
            return m;
        }

        GameObject Spawn(string model, Vector3 position, Quaternion rotation, float scale, Look look)
        {
            var prefab = Model(model);
            if (prefab == null) return null;
            var go = Instantiate(prefab, position, rotation, root);
            go.name = model;
            if (Mathf.Abs(scale - 1) > 0.0001f) go.transform.localScale = Vector3.one * scale;
            spawned.Add(new KeyValuePair<GameObject, Look>(go, look));
            return go;
        }

        void PointLight(Vector3 at, Color c, float intensity, float range)
        {
            if (intensity <= 0 || range <= 0) return;
            var g = new GameObject("KeyArtGlow"); g.transform.SetParent(root, false); g.transform.position = at;
            var l = g.AddComponent<Light>(); l.type = LightType.Point; l.color = c; l.intensity = intensity; l.range = range;
            l.shadows = LightShadows.None; l.cullingMask = 1 << Data.File.layer;
        }

        void AddRibbon(string name, Vector3 b, Vector3 t, float w0, float w1, Material m)
        {
            var tr = MakeQuad(name, m, root);
            tr.GetComponent<MeshFilter>().sharedMesh = Taper(w1 / Mathf.Max(0.0001f, w0));
            ribbons.Add(new Ribbon { T = tr, Base = b, Top = t, Width = w0 });
        }

        // A strip one unit long (local +Y) and one wide at its base, 'ratio' wide at its end; uv.y runs base to end.
        Mesh Taper(float ratio)
        {
            ratio = Mathf.Round(ratio * 100) / 100;
            Mesh m;
            if (tapers.TryGetValue(ratio, out m)) return m;
            m = new Mesh { name = "Taper" + ratio };
            m.vertices = new[] { new Vector3(-0.5f, 0, 0), new Vector3(0.5f, 0, 0), new Vector3(0.5f * ratio, 1, 0), new Vector3(-0.5f * ratio, 1, 0) };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
            m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
            m.RecalculateNormals(); m.RecalculateBounds();
            m.bounds = new Bounds(new Vector3(0, 0.5f, 0), new Vector3(Mathf.Max(1, ratio), 1, 1));
            tapers[ratio] = m; owned.Add(m);
            return m;
        }

        Transform MakeQuad(string name, Material m, Transform parent)
        {
            var go = new GameObject(name); go.transform.SetParent(parent, false);
            go.AddComponent<MeshFilter>().sharedMesh = quadMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go.transform;
        }

        Transform MakeSphere(string name, Material m, Transform parent)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Sphere); Kill(go.GetComponent<Collider>());
            go.name = name; go.transform.SetParent(parent, false);
            var r = go.GetComponent<Renderer>(); r.sharedMaterial = m; r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
            return go.transform;
        }

        // URP Unlit (the art library references it, so player builds include it): opaque, alpha-blended or additive.
        Material Unlit(Color c, Texture tex, bool transparent, bool additive)
        {
            var shader = art != null && art.UnlitShader != null ? art.UnlitShader : Shader.Find("Universal Render Pipeline/Unlit");
            var template = !transparent || art == null ? null : additive ? art.KeyArtAdditive : art.KeyArtAlpha;
            var m = template != null ? new Material(template) : new Material(shader);
            m.name = "KeyArt";
            if (tex != null) { m.SetTexture(BaseMap, tex); m.mainTexture = tex; }
            m.SetColor(BaseColor, c);
            m.SetFloat("_Cull", 0);
            if (transparent)
            {
                m.SetFloat("_Surface", 1); m.SetFloat("_Blend", additive ? 2 : 0); m.SetOverrideTag("RenderType", "Transparent");
                m.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha); m.SetInt("_DstBlend", (int)(additive ? BlendMode.One : BlendMode.OneMinusSrcAlpha));
                m.SetInt("_ZWrite", 0); m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                m.renderQueue = (int)RenderQueue.Transparent;
            }
            owned.Add(m);
            return m;
        }

        Texture2D MakeTexture(int w, int h, System.Func<float, float, float> alpha)
        {
            var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, name = "KeyArtAlpha" };
            var px = new Color[w * h];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) px[y * w + x] = new Color(1, 1, 1, Mathf.Clamp01(alpha((x + 0.5f) / w, (y + 0.5f) / h)));
            t.SetPixels(px); t.Apply(); owned.Add(t);
            return t;
        }

        static void SetLayer(Transform t, int layer) { t.gameObject.layer = layer; foreach (Transform c in t) SetLayer(c, layer); }

        void Clear()
        {
            spawned.Clear(); turrets.Clear(); breathers.Clear(); bobbers.Clear(); bolts.Clear(); ribbons.Clear(); risers.Clear(); drifters.Clear();
            beams.Clear(); beamScale.Clear(); ownLights.Clear(); missing.Clear(); cover.Clear();
            foreach (var o in owned) Kill(o);
            owned.Clear(); tapers.Clear();
            if (Camera != null) Kill(Camera.gameObject);
            if (volume != null) Kill(volume.gameObject);
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void OnDestroy()
        {
            if (Visible) Show(false);
            foreach (var o in owned) Kill(o);
        }
    }
}
