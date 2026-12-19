using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Campaign defeat (every crystal stolen): after the stage's last turn the Crystal Tower breaks apart.
    // Display only: the records are final by then. The intact tower is swapped for CrystalTower_Fractured
    // (pieces that fit together, glowing cut faces) and CrystalTower_Cracks. Runs in real time, can be skipped,
    // every timing comes from the animation data file (defeat block). Seeded random, so it plays the same each time.
    //   0 .. push      the camera pushes in on the tower
    //   crack phase    glowing cracks spread, the tower shakes, its lights flicker, the pieces open a little
    //   break phase    pieces break off from the top and fall (one bounce), with sparks and dust
    //   collapse       the core implodes, the ring falls, the light dies, fade to dark, then the text
    public sealed class CampaignDefeatCinematic : MonoBehaviour
    {
        sealed class Piece
        {
            public Transform T; public Vector3 RestPos, Out; public Quaternion RestRot;
            public float Height, Floor, Release; public bool Stump, Flying, Bounced, Landed;
            public Vector3 Vel, Axis; public float Spin;
        }
        sealed class Strip { public Transform T; public Vector3 Scale; public float At, Grow; }

        public bool Playing { get; private set; }       // from Begin until Stop
        public bool Done { get; private set; }          // the tower is gone and the text is up: show the defeat panel
        public float Fade { get; private set; }         // alpha of the dark overlay
        public float TextAlpha { get; private set; }    // "KERNEL PANIC - System Failure"
        public float Age { get; private set; }          // seconds since Begin

        CampaignMapView map; AnimDefeatData d;
        Transform vault, tower, core, ring;
        UnityEngine.Light coreLight;
        CampaignFx fx;
        readonly List<Piece> pieces = new List<Piece>();
        readonly List<Transform> shards = new List<Transform>();
        readonly List<Vector3> shardPos = new List<Vector3>(), shardScale = new List<Vector3>();
        readonly List<Strip> strips = new List<Strip>();
        readonly List<Renderer> glowing = new List<Renderer>();
        readonly List<Color[]> glowBase = new List<Color[]>();
        float zoom0, groundY, scale = 1, lightBase, nextShake, ringFloor, ringSpin, coreAngle, ringAngle;
        Vector2 pan0, panTo; bool snap0, silent, collapsed, ringBounced, ringLanded;
        Vector3 corePos, ringVel, ringAxis;
        System.Random random;
        static MaterialPropertyBlock block;
        static readonly int EmissionId = Shader.PropertyToID("_EmissionColor");

        void Update() { if (Playing && !Done) Tick(Time.unscaledDeltaTime); }

        public void Begin(CampaignMapView map, CampaignAnimation anim)
        {
            Stop();
            if (block == null) block = new MaterialPropertyBlock();
            this.map = map; d = anim.Data.defeat;
            random = new System.Random(4242);
            Age = 0; Fade = 0; TextAlpha = 0; Done = false; Playing = true; nextShake = d.crackStart; collapsed = false;
            zoom0 = map.Zoom; pan0 = map.Pan; snap0 = map.Snap; map.Snap = false;
            vault = map.Vault;
            var prefab = map.Art != null ? map.Art.MapModel("CrystalTower_Fractured") : null;
            if (vault == null || prefab == null || !map.IsCrystalTower) { panTo = pan0; return; }   // no 3D: the fade, the text and the panel only
            int damage = map.TowerDamage;
            var go = Instantiate(prefab, vault.position, vault.rotation, map.Root);
            go.name = "CrystalTower_Breaking"; go.transform.localScale = vault.localScale;
            tower = go.transform; scale = Mathf.Max(0.01f, tower.lossyScale.y); groundY = vault.position.y;
            panTo = map.PanFor(vault.position + Vector3.up * 1.1f * scale);
            vault.gameObject.SetActive(false);

            // pieces: the top ones break first; the lowest ring of pieces stays as a stump and slumps outward
            var holder = TowerView.Find(tower, "Pieces");
            if (holder != null)
                foreach (Transform c in holder)
                {
                    var p = new Piece { T = c, RestPos = c.position, RestRot = c.rotation, Height = c.position.y - groundY };
                    var o = c.position - tower.position; o.y = 0;
                    p.Out = o.sqrMagnitude > 1e-6f ? o.normalized : tower.forward;
                    var r = c.GetComponent<Renderer>();
                    p.Floor = groundY + (r != null ? Mathf.Min(r.bounds.extents.x, Mathf.Min(r.bounds.extents.y, r.bounds.extents.z)) : 0.05f * scale);
                    pieces.Add(p);
                }
            pieces.Sort((a, b) => b.Height.CompareTo(a.Height));
            int stump = Mathf.Min(8, pieces.Count / 4);
            float span = d.breakEnd - d.breakStart;
            for (int i = 0; i < pieces.Count; i++)
            {
                var p = pieces[i];
                p.Stump = i >= pieces.Count - stump;
                float rank = pieces.Count > 1 ? (float)i / (pieces.Count - 1) : 0;
                p.Release = d.breakStart + span * 0.88f * rank + span * 0.05f * (float)random.NextDouble();
                p.Axis = new Vector3((float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f, (float)random.NextDouble() - 0.5f).normalized;
                p.Spin = 120 + 260 * (float)random.NextDouble();
            }

            // the core (four shards) and its ring keep spinning like on the intact tower until the collapse
            core = TowerView.Find(tower, "Core");
            ring = TowerView.Find(tower, "CoreRing");
            if (core != null) foreach (Transform s in core) { shards.Add(s); shardPos.Add(s.localPosition); shardScale.Add(s.localScale); }
            coreAngle = Time.time * 40; ringAngle = -Time.time * 25;
            var lightAt = TowerView.Find(tower, "CoreLight");
            corePos = lightAt != null ? lightAt.position : tower.position + Vector3.up * 1.55f * scale;
            var lg = new GameObject("DefeatLight");
            lg.transform.SetParent(tower, false); lg.transform.position = corePos;
            coreLight = lg.AddComponent<UnityEngine.Light>();
            coreLight.type = LightType.Point; coreLight.color = new Color(0.45f, 0.9f, 1f); coreLight.range = 4.5f * scale; coreLight.intensity = 0; coreLight.shadows = LightShadows.None;
            lightBase = 2.2f;

            // cracks: grown in order (crack 1..N, segment 1..3); the ones the warning damage already shows start grown.
            // Each strip moves with the piece it lies on.
            var cracksPrefab = map.Art.MapModel("CrystalTower_Cracks");
            if (cracksPrefab != null)
            {
                var cg = Instantiate(cracksPrefab, tower);
                cg.name = "Cracks"; cg.transform.localPosition = Vector3.zero; cg.transform.localRotation = Quaternion.identity; cg.transform.localScale = Vector3.one;
                var list = new List<Transform>();
                Collect(cg.transform, list);
                list.Sort((a, b) => string.CompareOrdinal(a.name, b.name));
                int count = 0;
                foreach (var s in list) count = Mathf.Max(count, CrackIndex(s.name));
                float crackSpan = d.crackEnd - d.crackStart, grow = Mathf.Max(0.08f, crackSpan * 0.14f);
                foreach (var s in list)
                {
                    int k = CrackIndex(s.name), j = CrackSegment(s.name);
                    var st = new Strip { T = s, Grow = grow };
                    bool shown = CampaignMapView.CrackShown(damage, k, j);
                    st.At = shown ? -1 : d.crackStart + crackSpan * 0.62f * (count > 1 ? (k - 1f) / (count - 1) : 0) + (j - 1) * grow * 0.9f;
                    var near = Nearest(s.position);
                    if (near != null) s.SetParent(near.T, true);
                    st.Scale = s.localScale;
                    strips.Add(st);
                }
            }

            // everything that glows flickers and then dies
            foreach (var r in tower.GetComponentsInChildren<Renderer>(true))
            {
                var mats = r.sharedMaterials; var e = new Color[mats.Length];
                for (int i = 0; i < mats.Length; i++) e[i] = mats[i] != null && mats[i].HasProperty(EmissionId) ? mats[i].GetColor(EmissionId) : Color.black;
                glowing.Add(r); glowBase.Add(e);
            }

            var fxGo = new GameObject("DefeatFx");
            fxGo.transform.SetParent(map.Root, false); fxGo.layer = map.Root.gameObject.layer;
            fx = fxGo.AddComponent<CampaignFx>();
            fx.Reseed(91);
            Animate(0, 0);
        }

        static void Collect(Transform t, List<Transform> list)
        {
            if (t.name.StartsWith("Crack_") && t.GetComponent<Renderer>() != null) list.Add(t);
            foreach (Transform c in t) Collect(c, list);
        }

        // "Crack_07_2" -> 7 and 2
        public static int CrackIndex(string name) { int v; var p = name.Split('_'); return p.Length >= 3 && int.TryParse(p[1], out v) ? v : 0; }
        public static int CrackSegment(string name) { int v; var p = name.Split('_'); return p.Length >= 3 && int.TryParse(p[2], out v) ? v : 0; }

        Piece Nearest(Vector3 at)
        {
            Piece best = null; float bd = float.MaxValue;
            foreach (var p in pieces)
            {
                var r = p.T.GetComponent<Renderer>();
                float dist = r != null ? (r.bounds.ClosestPoint(at) - at).sqrMagnitude : (p.T.position - at).sqrMagnitude;
                if (dist < bd) { bd = dist; best = p; }
            }
            return best;
        }

        // Jump to the end (the text and the panel), without effects.
        public void Skip()
        {
            if (!Playing || Done) return;
            silent = true;
            for (int i = 0; i < 2000 && !Done; i++) Tick(1f / 30);
            silent = false;
        }

        public void Tick(float dt)
        {
            if (!Playing || Done) return;
            Age += dt;
            float t = Age;
            float push = CampaignMotion.Ease(Mathf.Clamp01(t / Mathf.Max(0.01f, d.pushSeconds)), 2);
            map.Zoom = Mathf.Lerp(zoom0, d.pushZoom, push); map.Pan = Vector2.Lerp(pan0, panTo, push);
            if (tower != null) Animate(t, dt);
            float f0 = d.collapseStart + (d.fadeEnd - d.collapseStart) * 0.25f;
            Fade = d.darkness * CampaignMotion.Ease(Mathf.Clamp01((t - f0) / Mathf.Max(0.01f, d.fadeEnd - f0)), 2);
            TextAlpha = Mathf.Clamp01((t - d.fadeEnd) / Mathf.Max(0.01f, d.textSeconds));
            if (t >= d.fadeEnd + d.textSeconds) { Done = true; TextAlpha = 1; Fade = d.darkness; }
        }

        float Rand() { return (float)random.NextDouble(); }

        void Animate(float t, float dt)
        {
            float crackSpan = d.crackEnd - d.crackStart;
            float crack = Mathf.Clamp01((t - d.crackStart) / crackSpan);
            float breaking = Mathf.Clamp01((t - d.breakStart) / (d.breakEnd - d.breakStart));

            // cracks spread
            foreach (var s in strips)
            {
                if (s.T == null) continue;
                float g = s.At < 0 ? 1 : Mathf.Clamp01((t - s.At) / s.Grow);
                bool on = g > 0;
                if (s.T.gameObject.activeSelf != on) s.T.gameObject.SetActive(on);
                if (on) s.T.localScale = s.Scale * CampaignMotion.Ease(g, 2);
            }

            // shaking harder and harder while it cracks; the pieces open along the cuts
            float amp = t < d.crackStart || collapsed ? 0 : 0.01f * scale * (0.3f + crack + breaking);
            var jitter = new Vector3(Mathf.PerlinNoise(t * 23, 0.4f) - 0.5f, 0, Mathf.PerlinNoise(0.9f, t * 23) - 0.5f) * 2 * amp;
            float open = CampaignMotion.Ease(crack, 2) * d.gap * scale;
            if (!silent && t >= nextShake && t < d.breakEnd && map != null) { map.Shake(d.shake * (0.35f + 0.4f * crack + 0.5f * breaking), 0.3f); nextShake = t + 0.28f; }
            foreach (var p in pieces)
            {
                if (!p.Flying && t >= p.Release) Release(p);
                if (!p.Flying) { p.T.position = p.RestPos + p.Out * open + jitter; p.T.rotation = p.RestRot; continue; }
                if (p.Stump)       // slumps outward and sinks a little
                {
                    float x = CampaignMotion.Ease(Mathf.Clamp01((t - p.Release) / 0.4f), 2);
                    var axis = Vector3.Cross(Vector3.up, p.Out);
                    p.T.rotation = Quaternion.AngleAxis(16 * x, axis) * p.RestRot;
                    p.T.position = p.RestPos + p.Out * (open + 0.07f * scale * x) + Vector3.down * 0.03f * scale * x;
                    continue;
                }
                if (!p.Landed) Fly(p, dt);
            }

            // the core and its ring
            float lightK = 1;
            if (!collapsed)
            {
                coreAngle += 40 * dt * (1 + 2 * breaking); ringAngle -= 25 * dt * (1 + 2 * breaking);
                if (core != null) core.localRotation = Quaternion.Euler(0, coreAngle, 0);
                if (ring != null) ring.localRotation = Quaternion.Euler(0, ringAngle, 0);
                if (t >= d.collapseStart) Collapse();
            }
            if (collapsed)
            {
                float c = Mathf.Clamp01((t - d.collapseStart) / 0.45f), ce = c * c;
                for (int i = 0; i < shards.Count; i++)
                {
                    if (shards[i] == null) continue;
                    shards[i].localPosition = Vector3.Lerp(shardPos[i], Vector3.zero, ce);
                    shards[i].localScale = shardScale[i] * Mathf.Max(0.0001f, 1 - ce);
                    if (c >= 1 && shards[i].gameObject.activeSelf) shards[i].gameObject.SetActive(false);
                }
                if (core != null) core.localRotation = Quaternion.Euler(0, coreAngle += 400 * dt, 0);
                if (ring != null && !ringLanded) FlyRing(dt);
                lightK = Mathf.Clamp01(1 - (t - d.collapseStart) / Mathf.Max(0.05f, (d.fadeEnd - d.collapseStart) * 0.6f));
                lightK *= lightK;
            }

            // lights: fade in, flicker while it breaks, die with the core
            float flicker = t < d.crackStart ? 1 : 0.55f + 0.9f * Mathf.PerlinNoise(t * 17, 3.1f) * (Mathf.PerlinNoise(t * 41, 7.7f) > 0.32f ? 1 : 0.25f);
            float rise = Mathf.Clamp01(t / 0.3f);
            if (coreLight != null) coreLight.intensity = lightBase * rise * flicker * lightK * (collapsed && t - d.collapseStart < 0.12f ? 3 : 1);
            SetGlow(Mathf.Lerp(1, flicker, Mathf.Clamp01(crack * 2)) * lightK);
        }

        void Release(Piece p)
        {
            p.Flying = true;
            if (p.Stump) { if (!silent && fx != null) fx.Dust(p.RestPos + p.Out * 0.2f * scale, 0.35f * scale, 0.9f); return; }
            float h = Mathf.Clamp01(p.Height / (1.8f * scale));
            p.Vel = (p.Out * (0.4f + 0.8f * Rand()) * (0.6f + 0.9f * h) + Vector3.up * (0.3f + 0.9f * Rand())) * scale;
            if (silent || fx == null) return;
            fx.Burst(p.T.position, new Color(1f, 0.72f, 0.3f, 1f), 7, 2.4f * scale, 0.05f * scale, 0.45f, -6f * scale, 0.5f);
            fx.Dust(p.T.position, 0.22f * scale, 0.6f);
        }

        void Fly(Piece p, float dt)
        {
            p.Vel += Vector3.down * d.gravity * scale * dt;
            var pos = p.T.position + p.Vel * dt;
            p.T.rotation = Quaternion.AngleAxis(p.Spin * dt, p.Axis) * p.T.rotation;
            if (pos.y < p.Floor && p.Vel.y < 0)
            {
                pos.y = p.Floor;
                if (p.Bounced) { p.Landed = true; p.Vel = Vector3.zero; }
                else
                {
                    p.Bounced = true; p.Vel = new Vector3(p.Vel.x * 0.4f, -p.Vel.y * 0.28f, p.Vel.z * 0.4f); p.Spin *= 0.35f;
                    if (!silent && fx != null) fx.Dust(pos, 0.32f * scale, 0.8f);
                }
            }
            p.T.position = pos;
        }

        void Collapse()
        {
            collapsed = true;
            ringVel = (new Vector3(Rand() - 0.5f, 0, Rand() - 0.5f) * 0.6f + Vector3.up * 0.4f) * scale;
            ringAxis = new Vector3(1, 0, Rand() - 0.5f).normalized; ringSpin = 140;
            ringFloor = groundY + 0.05f * scale;
            if (silent) return;
            if (fx != null)
            {
                fx.FlashBall(corePos, new Color(0.55f, 0.95f, 1f, 0.95f), 1.3f * scale, 0.35f);
                fx.Burst(corePos, new Color(0.6f, 0.95f, 1f, 1f), 18, 3f * scale, 0.06f * scale, 0.6f, -5f * scale, 0.3f);
                fx.Dust(new Vector3(corePos.x, groundY, corePos.z), 0.7f * scale, 1.2f);
            }
            if (map != null) map.Shake(d.shake * 1.6f, 0.6f);
        }

        void FlyRing(float dt)
        {
            ringVel += Vector3.down * d.gravity * scale * dt;
            var pos = ring.position + ringVel * dt;
            ring.rotation = Quaternion.AngleAxis(ringSpin * dt, ringAxis) * ring.rotation;
            if (pos.y < ringFloor && ringVel.y < 0)
            {
                pos.y = ringFloor;
                if (ringBounced) ringLanded = true;
                else { ringBounced = true; ringVel = new Vector3(ringVel.x * 0.4f, -ringVel.y * 0.25f, ringVel.z * 0.4f); ringSpin *= 0.3f; if (!silent && fx != null) fx.Dust(pos, 0.4f * scale, 0.8f); }
            }
            ring.position = pos;
        }

        void SetGlow(float k)
        {
            for (int i = 0; i < glowing.Count; i++)
            {
                var r = glowing[i];
                if (r == null) continue;
                var e = glowBase[i];
                for (int m = 0; m < e.Length; m++)
                {
                    if (e[m].maxColorComponent <= 0) continue;
                    r.GetPropertyBlock(block, m);
                    block.SetColor(EmissionId, e[m] * k);
                    r.SetPropertyBlock(block, m);
                }
            }
        }

        // Back to the intact tower and the camera as it was (the stage ends, retry, menu).
        public void Stop()
        {
            if (tower != null) Kill(tower.gameObject);
            if (fx != null) Kill(fx.gameObject);
            tower = core = ring = null; fx = null; coreLight = null;
            pieces.Clear(); shards.Clear(); shardPos.Clear(); shardScale.Clear(); strips.Clear(); glowing.Clear(); glowBase.Clear();
            ringBounced = ringLanded = collapsed = false;
            if (vault != null) vault.gameObject.SetActive(true);
            if (map != null && Playing) { map.Zoom = zoom0; map.Pan = pan0; map.Snap = snap0; }
            vault = null;
            Playing = false; Done = false; Fade = 0; TextAlpha = 0; Age = 0;
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }

        void OnDestroy() { Stop(); }
    }
}
