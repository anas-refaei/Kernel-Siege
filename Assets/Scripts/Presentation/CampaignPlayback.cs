using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace KernelSiege
{
    // Plays one campaign stage back on the CampaignMapView. Display only: every position, hit, kill,
    // promotion and stolen crystal comes from the StageResult records made by MissionSimulator.
    // Clock is in turns: turn k runs from k to k+1 (shots at its start, moves in its second half).
    // Two looks: Simple (plain movement, for explaining the scheduling step by step) and Full (the
    // campaign animations: CampaignMotion paths, enemy/tower animators, effects, Boss staging). Both
    // put every enemy on the tile the simulation recorded at the end of each turn.
    public class CampaignPlayback : MonoBehaviour
    {
        public float Speed = 1;
        public bool Paused;
        public float Clock { get; private set; }
        public StageResult Stage { get; private set; }
        public bool Finished { get { return Stage != null && Clock >= Stage.Turns.Count; } }
        public int TurnNumber { get { return Stage == null || Stage.Turns.Count == 0 ? 0 : Stage.Turns[Index].Turn; } }
        public int CrystalsShown { get; private set; }
        public int EnemiesLeft { get; private set; }
        public int EnemiesTotal { get { return Stage != null ? Stage.Enemies.Count : 0; } }
        public bool Full { get; private set; }
        public CampaignAnimation Animation { get; private set; }
        public string Banner { get; private set; }          // "BOSS INCOMING" (Full only); null = none
        public float BannerAlpha { get; private set; }
        public bool Holding { get { return holdLeft > 0; } }

        const float ShotAt = 0.3f, MoveFrom = 0.4f;   // fractions of a turn
        const float LaneWidth = 0.24f;                // side offset so enemies sharing a tile don't stack (3 lanes fit a 1-unit road)

        CampaignMapView map;
        MissionDefinition mission;
        int crystalsAtStart, applied = -1;
        readonly Dictionary<int, EnemyView> views = new Dictionary<int, EnemyView>();
        readonly Dictionary<int, MissionEnemy> info = new Dictionary<int, MissionEnemy>();
        readonly Dictionary<int, int> destroyedAt = new Dictionary<int, int>(), missedAt = new Dictionary<int, int>();
        readonly List<Dictionary<int, EnemyTurn>> byTurn = new List<Dictionary<int, EnemyTurn>>();
        MaterialPropertyBlock block;

        // Full mode
        readonly Dictionary<int, CampaignEnemyAnimator> animators = new Dictionary<int, CampaignEnemyAnimator>();
        readonly Dictionary<int, CampaignTowerAnimator> towerAnims = new Dictionary<int, CampaignTowerAnimator>();
        readonly List<Vector3> towerSpots = new List<Vector3>();
        CampaignFx fx;
        float prevClock, holdLeft, bannerAge;
        bool jumped, focusing;
        float savedZoom; Vector2 savedPan;
        int bossId = -1, bossTurn = -1;

        int Index { get { return Mathf.Clamp(Mathf.FloorToInt(Clock), 0, Mathf.Max(0, Stage.Turns.Count - 1)); } }
        public int TurnIndex { get { return Stage == null ? 0 : Index; } }    // the record being played (the HUD reads this turn)

        // Enemies on screen (not dying) and the point to hover them by, for the HUD's hover info.
        public void VisibleEnemies(List<KeyValuePair<int, Vector3>> into)
        {
            into.Clear();
            foreach (var kv in views)
                if (kv.Value != null && kv.Value.gameObject.activeInHierarchy && !kv.Value.Dying) into.Add(new KeyValuePair<int, Vector3>(kv.Key, kv.Value.AimPoint));
        }

        public void Begin(CampaignMapView map, MissionDefinition mission, StageResult stage, int crystalsAtStart, CampaignAnimation animation = null, bool full = false)
        {
            Stop();
            this.map = map; this.mission = mission; Stage = stage; this.crystalsAtStart = crystalsAtStart;
            Animation = animation; Full = full && animation != null && map.Motion != null;
            Clock = 0; applied = -1; Paused = false; prevClock = -0.001f; jumped = false;
            if (block == null) block = new MaterialPropertyBlock();
            foreach (var e in mission.Stages[stage.StageIndex].Enemies) info[e.Id] = e;
            foreach (var t in stage.Turns)
            {
                var d = new Dictionary<int, EnemyTurn>();
                foreach (var e in t.Enemies) d[e.Id] = e;
                byTurn.Add(d);
                foreach (var ev in t.Events)
                {
                    if (ev.Kind == MissionEventKind.Destroyed && !destroyedAt.ContainsKey(ev.EnemyId)) destroyedAt[ev.EnemyId] = byTurn.Count - 1;
                    if (ev.Kind == MissionEventKind.Missed && !missedAt.ContainsKey(ev.EnemyId)) missedAt[ev.EnemyId] = byTurn.Count - 1;
                }
            }
            foreach (var e in info.Values) views[e.Id] = SpawnEnemy(e);
            CrystalsShown = crystalsAtStart; EnemiesLeft = EnemiesTotal;
            map.SetCrystals(crystalsAtStart);
            if (Animation != null) BeginFull();
            if (Full) ApplyFull(0); else Apply();
        }

        public void Stop()
        {
            EndHold();
            foreach (var a in animators.Values) a.Restore();
            foreach (var t in towerAnims.Values) t.Restore();
            animators.Clear(); towerAnims.Clear(); towerSpots.Clear();
            if (fx != null) fx.Clear();
            Banner = null; BannerAlpha = 0; bossId = -1; bossTurn = -1;
            foreach (var v in views.Values) if (v != null) Destroy(v.gameObject);
            views.Clear(); info.Clear(); destroyedAt.Clear(); missedAt.Clear(); byTurn.Clear();
            Stage = null;
        }

        // While paused: jump to the start of the next turn.
        public void Step()
        {
            if (Stage == null) return;
            Paused = true;
            Clock = Mathf.Min(Stage.Turns.Count, Mathf.Floor(Clock) + 1);
            if (Full) { jumped = true; EndHold(); ApplyFull(0); } else Apply();
        }

        // Switches between the Simple and Full looks (keeps the clock).
        public void SetFull(bool on)
        {
            on = on && Animation != null && map != null && map.Motion != null;
            if (on == Full) return;
            Full = on;
            if (Stage == null) return;
            EndHold();
            Banner = null; BannerAlpha = 0;
            foreach (var a in animators.Values) a.Restore();
            foreach (var t in towerAnims.Values) t.Restore();
            if (fx != null) fx.Clear();
            foreach (var v in views.Values) if (v != null) v.enabled = !on;
            jumped = true;
            if (Full) ApplyFull(0); else Apply();
        }

        void Update()
        {
            if (Stage == null || map == null) return;
            prevClock = Clock;
            if (Full && holdLeft > 0)
            {
                if (!Paused) { holdLeft -= Time.deltaTime * Speed; if (holdLeft <= 0) EndHold(); }
            }
            else if (!Paused && !Finished)
            {
                float spt = mission.Presentation != null ? mission.Presentation.SecondsPerTurn : 1;
                Clock = Mathf.Min(Stage.Turns.Count, Clock + Time.deltaTime * Speed / spt);
            }
            if (!Full) Apply();
        }

        void LateUpdate()   // Full mode: after EnemyView/TowerView updates, so the animators have the last word
        {
            if (Stage == null || map == null || !Full) return;
            ApplyFull(Paused ? 0 : Time.deltaTime * Speed);
        }

        EnemyView SpawnEnemy(MissionEnemy e)
        {
            var art = map.Art;
            // the campaign has its own animated Boss (spider) and Tank; Trials and the Lab keep the original models
            string model = e.Type == EnemyPreset.Boss ? "Enemy_Boss_Spider" : e.Type == EnemyPreset.Tank ? "Enemy_Tank_Anim" : null;
            var prefab = model != null ? art.MapModel(model) : null;
            var go = Instantiate(prefab != null ? prefab : art.Enemy(e.Type), map.RoadPoint(e.Road, 0), Quaternion.identity, map.Root);
            go.name = "E" + e.Id + "_" + e.Type;
            MissionEnemyType et;
            if (mission.EnemyTypes.TryGetValue(e.Type, out et)) go.transform.localScale *= et.Scale;   // before Bind: it records the base scale
            EnemyView v; if (!go.TryGetComponent(out v)) v = go.AddComponent<EnemyView>();
            v.Bind(e.Process);
            string ringName = e.Type == EnemyPreset.Tank ? "FX_EnemyRing_Tank" : e.Type == EnemyPreset.Boss ? "FX_EnemyRing_Boss" : "FX_EnemyRing";
            var ringPrefab = art.MapModel(ringName);
            if (ringPrefab != null)
            {
                var ring = Instantiate(ringPrefab, go.transform);
                ring.name = "Ring"; ring.transform.localPosition = Vector3.up * 0.02f; ring.transform.localRotation = Quaternion.identity;
                Color c = KsColors.Enemy(e.Id);
                foreach (var r in ring.GetComponentsInChildren<Renderer>())
                {
                    r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false;
                    r.GetPropertyBlock(block);
                    block.SetColor("_BaseColor", c); block.SetColor("_EmissionColor", c * 1.6f);
                    r.SetPropertyBlock(block); block.Clear();
                }
            }
            go.SetActive(false);
            return v;
        }

        void Apply()
        {
            if (Stage.Turns.Count == 0) return;
            int k = Index;
            float f = Finished ? 1 : Clock - k;
            bool live = k == applied + 1;   // a normal step forward (not a jump): fire projectiles
            for (int t = applied + 1; t <= k; t++) StartTurn(t, live && t == k);
            applied = Mathf.Max(applied, k);

            var turn = Stage.Turns[k];
            int gone = 0;
            foreach (var kv in views)
            {
                int id = kv.Key; var v = kv.Value;
                if (v == null) continue;
                EnemyTurn e;
                if (!byTurn[k].TryGetValue(id, out e) || e.State == ProcessState.NotArrived) { v.gameObject.SetActive(false); continue; }
                int dk, mk;
                bool destroyed = destroyedAt.TryGetValue(id, out dk), missed = missedAt.TryGetValue(id, out mk);
                bool dead = (destroyed && (dk < k || (dk == k && f >= ShotAt))) || (missed && (mk < k || (mk == k && f >= 0.92f)));
                if (dead)
                {
                    gone++;
                    if (v.gameObject.activeSelf && !v.Dying) v.Kill();
                    continue;
                }
                bool appear = !v.gameObject.activeSelf;
                if (appear) v.gameObject.SetActive(true);

                float tile = e.Tile;
                if (f > MoveFrom && e.NextTile != e.Tile)
                {
                    float u = Mathf.Clamp01((f - MoveFrom) / (1 - MoveFrom));
                    tile = Mathf.Lerp(e.Tile, missed && mk == k ? Mathf.Max(e.NextTile, mission.RoadLengthOf(info[id].Road)) : e.NextTile, u * u * (3 - 2 * u));
                }
                int road = info[id].Road;
                int prevHp = k > 0 && byTurn[k - 1].ContainsKey(id) && byTurn[k - 1][id].State != ProcessState.NotArrived ? byTurn[k - 1][id].HP : info[id].HP;
                int hp = f < ShotAt ? prevHp : e.HP;
                var dir = map.RoadDirection(road, tile);
                var side = Vector3.Cross(Vector3.up, dir).normalized * (((id % 3) - 1) * LaneWidth);
                v.Place(map.RoadPoint(road, tile) + side, Quaternion.LookRotation(dir), hp, appear);
            }
            EnemiesLeft = EnemiesTotal - gone;

            // towers keep tracking their target
            foreach (var tt in turn.Towers)
            {
                var tv = map.TowerViewOn(tt.Pad);
                if (tv == null) continue;
                if (tt.Algorithm == SchedulingAlgorithm.RoundRobin) tv.SetPips(tt.QuantumLeft);   // Carousel: shots left in the quantum
                EnemyView target;
                if (tt.Target.HasValue && f < 1 && views.TryGetValue(tt.Target.Value, out target) && target != null && target.gameObject.activeSelf)
                { tv.AimAt(target.AimPoint); tv.SetPowered(true); }
                else tv.SetPowered(false);
            }

            int crystals = f >= 0.92f ? turn.CrystalsLeft : k > 0 ? Stage.Turns[k - 1].CrystalsLeft : crystalsAtStart;
            if (crystals != CrystalsShown) { CrystalsShown = crystals; map.SetCrystals(crystals); }
        }

        // Start of turn t: promotions (completed totals), and the shots of that turn.
        void StartTurn(int t, bool fire)
        {
            var turn = Stage.Turns[t];
            foreach (var tt in turn.Towers)
            {
                SetTier(t, tt, fire && t > 0);   // a tier carried into the stage appears without the animation
                if (!fire || !tt.Target.HasValue) continue;
                var tv = map.TowerViewOn(tt.Pad);
                EnemyView target;
                if (tv == null || !views.TryGetValue(tt.Target.Value, out target) || target == null) continue;
                EnemyTurn e;
                if (!byTurn[t].TryGetValue(tt.Target.Value, out e)) continue;
                var aim = map.RoadPoint(info[tt.Target.Value].Road, e.Tile) + Vector3.up * 0.35f;
                tv.AimAt(aim); tv.SetPowered(true); tv.Fire();
                KsAudio.Shot(tt.Algorithm);
                if (destroyedAt.TryGetValue(tt.Target.Value, out var dt0) && dt0 == t) KsAudio.Sfx("destroy", 0.6f);
                bool sniper = tt.Algorithm == SchedulingAlgorithm.SJF;
                var prefab = Projectile(map.Art, tt.Algorithm);
                if (prefab == null) continue;
                var bolt = Instantiate(prefab, tv.MuzzlePosition, Quaternion.identity, map.Root);
                foreach (var r in bolt.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
                float spt = mission.Presentation != null ? mission.Presentation.SecondsPerTurn : 1;
                float boltSeconds = (sniper ? 0.12f : 0.24f) * Mathf.Min(1, spt / Mathf.Max(0.25f, Speed));
                if (tv.IsThrower) bolt.AddComponent<BoltFx>().Lob(aim, Mathf.Max(0.3f, boltSeconds), target, 0.9f, TowerView.ThrowWindUp, tv.MuzzlePoint);   // the Carousel lobs its bomb
                else bolt.AddComponent<BoltFx>().Launch(tv.MuzzlePosition, aim, boltSeconds, target);
            }
        }

        void SetTier(int t, TowerTurn tt, bool animate)
        {
            var turn = Stage.Turns[t];
            int done = t > 0 ? Stage.Turns[t - 1].Towers.Find(x => x.Pad == tt.Pad).CompletedTotal : tt.CompletedTotal - (TowerKilledThisTurn(turn, tt.Pad) ? 1 : 0);
            map.SetTowerTier(tt.Pad, done >= mission.PromotionThreshold ? 2 : 1, animate);
        }

        static bool TowerKilledThisTurn(MissionTurn turn, int pad)
        {
            foreach (var ev in turn.Events) if (ev.Kind == MissionEventKind.Destroyed && ev.Pad == pad) return true;
            return false;
        }

        // ---------------- Full mode ----------------

        void BeginFull()
        {
            if (fx == null)
            {
                var go = new GameObject("CampaignFx");
                go.transform.SetParent(map.Root, false); go.layer = map.Root.gameObject.layer;
                fx = go.AddComponent<CampaignFx>();
            }
            fx.Reseed(Stage.StageIndex * 977 + 13);
            if (map.Motion == null) return;
            foreach (var kv in views)
            {
                animators[kv.Key] = new CampaignEnemyAnimator(kv.Value, info[kv.Key].Type, kv.Key, Animation, map, fx);
                kv.Value.enabled = !Full;
            }
            foreach (var e in info.Values)
                if (e.Type == EnemyPreset.Boss && bossId < 0)
                {
                    bossId = e.Id;
                    for (int t = 0; t < byTurn.Count; t++) { EnemyTurn et; if (byTurn[t].TryGetValue(e.Id, out et) && et.State != ProcessState.NotArrived) { bossTurn = t; break; } }
                }
        }

        bool Crossed(float at) { return prevClock < at && Clock >= at; }

        void ApplyFull(float dt)
        {
            if (Stage.Turns.Count == 0) return;
            var d = Animation.Data;
            int k = Index;
            float f = Finished ? 1 : Clock - k;
            bool live = !jumped && Clock >= prevClock && Clock - prevClock < 1.5f;
            jumped = false;
            bool extras = Animation.Extras(Speed);
            float spt = mission.Presentation != null ? mission.Presentation.SecondsPerTurn : 1;
            if (fx != null) fx.TimeScale = Paused ? 0 : Speed;

            for (int t = applied + 1; t <= k; t++)
                foreach (var tt in Stage.Turns[t].Towers) SetTier(t, tt, live && t == k && t > 0);
            applied = Mathf.Max(applied, k);

            // one-shot events crossed since the last frame: shots, thefts, the Boss entrance
            if (live)
            {
                for (int t = Mathf.Max(0, Mathf.FloorToInt(prevClock)); t <= k; t++) Events(t, extras, spt);
                if (bossTurn >= 0)
                {
                    if (Crossed(Mathf.Max(0, bossTurn - 0.6f))) StartFocus(extras);
                    if (Crossed(bossTurn + d.turn.spawnTurns) && focusing) { if (extras) holdLeft = d.boss.focusSeconds; else EndHold(); }
                }
            }
            if (focusing && !extras) EndHold();
            if (Banner != null)
            {
                bannerAge += dt;
                BannerAlpha = Mathf.Clamp01(bannerAge / 0.25f) * Mathf.Clamp01((d.boss.bannerSeconds - bannerAge) / 0.5f);
                if (bannerAge >= d.boss.bannerSeconds) { Banner = null; BannerAlpha = 0; }
            }

            var turn = Stage.Turns[k];
            towerSpots.Clear();
            foreach (var tt in turn.Towers) { var tv = map.TowerViewOn(tt.Pad); if (tv != null) towerSpots.Add(tv.transform.position); }
            int gone = 0;
            foreach (var kv in animators)
            {
                int id = kv.Key; var a = kv.Value; var v = a.View;
                if (v == null) continue;
                EnemyTurn e;
                if (!byTurn[k].TryGetValue(id, out e) || e.State == ProcessState.NotArrived) { if (v.gameObject.activeSelf) v.gameObject.SetActive(false); continue; }
                int dk, mk;
                bool destroyed = destroyedAt.TryGetValue(id, out dk), missed = missedAt.TryGetValue(id, out mk);
                bool dead = (destroyed && (dk < k || (dk == k && f >= d.turn.shotAt))) || (missed && mk < k);
                if (dead)
                {
                    gone++;
                    if (a.DeathPlaying) a.Update(map.MotionOf(info[id].Road), default(EnemyFrame), dt, extras);
                    else if (!a.Dead) a.Hide();
                    continue;
                }
                bool theft = missed && mk == k;
                if (theft && f >= d.theft.startTurns + d.theft.grabTurns) gone++;
                EnemyTurn before = null;
                if (k > 0) byTurn[k - 1].TryGetValue(id, out before);
                bool wasOn = before != null && before.State != ProcessState.NotArrived;
                var fr = new EnemyFrame
                {
                    Clock = Clock, F = f, From = e.Tile, To = theft ? Mathf.Max(e.NextTile, mission.RoadLengthOf(info[id].Road)) : e.NextTile,
                    ArrivalTurn = !wasOn, MovedBefore = wasOn && before.NextTile != before.Tile, Theft = theft, Live = live,
                    Hp = f < d.turn.shotAt ? (wasOn ? before.HP : info[id].HP) : e.HP, Tower = Nearest(a.Position),
                };
                a.Update(map.MotionOf(info[id].Road), fr, dt, extras);
            }
            EnemiesLeft = EnemiesTotal - gone;

            // towers: springy aim, idle scan, charge and recoil
            foreach (var tt in turn.Towers)
            {
                var tv = map.TowerViewOn(tt.Pad);
                if (tv == null) continue;
                if (tt.Algorithm == SchedulingAlgorithm.RoundRobin) tv.SetPips(tt.QuantumLeft);
                CampaignEnemyAnimator target;
                Vector3? aim = null;
                if (tt.Target.HasValue && f < 1 && animators.TryGetValue(tt.Target.Value, out target) && !target.Dead && target.View.gameObject.activeSelf) aim = target.AimPoint;
                tv.SetPowered(aim.HasValue);
                if (aim.HasValue) tv.AimAt(aim.Value);
                CampaignTowerAnimator ta;
                if (!towerAnims.TryGetValue(tt.Pad, out ta)) towerAnims[tt.Pad] = ta = NewTowerAnimator(tt.Pad);
                float proj = tt.Algorithm == SchedulingAlgorithm.SJF ? d.turn.beamTurns : d.turn.boltTurns;
                ta.Apply(tv, aim, f, tt.Target.HasValue, d.turn.shotAt - proj, d.turn.chargeTurns, dt);
            }

            int crystals = f >= d.theft.startTurns ? turn.CrystalsLeft : k > 0 ? Stage.Turns[k - 1].CrystalsLeft : crystalsAtStart;
            if (crystals != CrystalsShown) { CrystalsShown = crystals; map.SetCrystals(crystals); }
        }

        void Events(int t, bool extras, float spt)
        {
            var d = Animation.Data;
            foreach (var tt in Stage.Turns[t].Towers)
            {
                if (!tt.Target.HasValue) continue;
                bool sniper = tt.Algorithm == SchedulingAlgorithm.SJF;
                float proj = sniper ? d.turn.beamTurns : d.turn.boltTurns;
                int id = tt.Target.Value;
                CampaignEnemyAnimator a;
                if (!animators.TryGetValue(id, out a)) continue;
                if (Crossed(t + d.turn.shotAt - proj)) { Launch(tt.Pad, a, sniper, proj, spt, extras); KsAudio.Shot(tt.Algorithm); }
                if (Crossed(t + d.turn.shotAt))
                {
                    int dk;
                    if (destroyedAt.TryGetValue(id, out dk) && dk == t) { a.Die(true, extras); KsAudio.Sfx("destroy", 0.7f); } else a.Hit(extras);
                }
            }
            if (Crossed(t + d.theft.startTurns))
            {
                if (missedAt.ContainsValue(t)) KsAudio.Sfx("steal", 0.9f);
                int before = t > 0 ? Stage.Turns[t - 1].CrystalsLeft : crystalsAtStart, slot = before, after = Stage.Turns[t].CrystalsLeft;
                var thieves = new List<int>();
                foreach (var kv in missedAt) if (kv.Value == t) thieves.Add(kv.Key);
                thieves.Sort();
                foreach (int id in thieves)
                {
                    CampaignEnemyAnimator a;
                    if (!animators.TryGetValue(id, out a)) continue;
                    int take = Mathf.Min(mission.StealOf(info[id]), slot - after);
                    for (int i = 0; i < take; i++) { slot--; a.Steal(map.Art.Crystal, map.CrystalSlot(slot), map.Root); }
                }
            }
        }

        void Launch(int pad, CampaignEnemyAnimator target, bool sniper, float projectileTurns, float spt, bool extras)
        {
            var tv = map.TowerViewOn(pad);
            if (tv == null || target.Dead) return;
            var aim = target.AimPoint;
            tv.Fire();
            var c = sniper ? new Color(1f, 0.55f, 0.9f, 0.95f) : new Color(0.55f, 0.9f, 1f, 0.95f);
            if (fx != null)
            {
                fx.FlashBall(tv.MuzzlePosition, c, Animation.Data.tower.muzzleFlashSize, 0.12f);
                if (extras) fx.Glow(tv.MuzzlePosition, c, 3, 2.5f, 0.15f);
            }
            var prefab = Projectile(map.Art, map.TowerOn(pad) ?? (sniper ? SchedulingAlgorithm.SJF : SchedulingAlgorithm.FCFS));
            if (prefab == null) return;
            var bolt = Instantiate(prefab, tv.MuzzlePosition, Quaternion.identity, map.Root);
            foreach (var r in bolt.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
            float seconds = CampaignAnimation.Seconds(projectileTurns, spt, Speed);
            if (tv.IsThrower) bolt.AddComponent<BoltFx>().Lob(aim, Mathf.Max(0.3f, seconds), null, 0.9f, TowerView.ThrowWindUp, tv.MuzzlePoint);   // the Carousel lobs its bomb
            else bolt.AddComponent<BoltFx>().Launch(tv.MuzzlePosition, aim, seconds, null);
        }

        // Each tower type fires its own projectile model (FX_*); the plain bolt when a model is missing.
        public static GameObject Projectile(KernelSiegeArt art, SchedulingAlgorithm a)
        {
            var m = art.AnyModel(KernelSiegeArt.ProjectileName(a));
            if (m == null) m = art.MapModel("FX_Bolt_Sentinel");
            return m != null ? m : art.Bolt;
        }

        CampaignTowerAnimator NewTowerAnimator(int pad)
        {
            var c = map.RangeCenter(pad) - map.PadAnchor(pad); c.y = 0;
            return new CampaignTowerAnimator(pad, Animation.Data.tower, c.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(c).eulerAngles.y : 0);
        }

        Vector3? Nearest(Vector3 from)
        {
            float best = float.MaxValue; Vector3? at = null;
            foreach (var p in towerSpots) { var dlt = p - from; dlt.y = 0; float s = dlt.sqrMagnitude; if (s < best) { best = s; at = p; } }
            return at;
        }

        void StartFocus(bool extras)
        {
            Banner = "BOSS INCOMING"; bannerAge = 0; BannerAlpha = 0;
            if (!extras || focusing) return;
            focusing = true; savedZoom = map.Zoom; savedPan = map.Pan;
            map.Zoom = Mathf.Min(map.Zoom, Animation.Data.boss.focusZoom);
            map.Pan = map.PanFor(map.GatePosition);
        }

        void EndHold()
        {
            holdLeft = 0;
            if (focusing && map != null) { map.Zoom = savedZoom; map.Pan = savedPan; }
            focusing = false;
        }

        void OnDestroy() { Stop(); }
    }
}
