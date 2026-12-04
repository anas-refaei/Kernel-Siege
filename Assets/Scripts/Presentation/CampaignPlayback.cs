using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace KernelSiege
{
    // Plays one campaign stage back on the CampaignMapView. Display only: every position, hit, kill,
    // promotion and stolen crystal comes from the StageResult records made by MissionSimulator.
    // Clock is in turns: turn k runs from k to k+1 (shots at its start, moves in its second half).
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

        int Index { get { return Mathf.Clamp(Mathf.FloorToInt(Clock), 0, Mathf.Max(0, Stage.Turns.Count - 1)); } }

        public void Begin(CampaignMapView map, MissionDefinition mission, StageResult stage, int crystalsAtStart)
        {
            Stop();
            this.map = map; this.mission = mission; Stage = stage; this.crystalsAtStart = crystalsAtStart;
            Clock = 0; applied = -1; Paused = false;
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
            Apply();
        }

        public void Stop()
        {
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
            Apply();
        }

        void Update()
        {
            if (Stage == null || map == null) return;
            if (!Paused && !Finished)
            {
                float spt = mission.Presentation != null ? mission.Presentation.SecondsPerTurn : 1;
                Clock = Mathf.Min(Stage.Turns.Count, Clock + Time.deltaTime * Speed / spt);
            }
            Apply();
        }

        EnemyView SpawnEnemy(MissionEnemy e)
        {
            var art = map.Art;
            var go = Instantiate(art.Enemy(e.Type), map.RoadPoint(0), Quaternion.identity, map.Root);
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
                    tile = Mathf.Lerp(e.Tile, missed && mk == k ? Mathf.Max(e.NextTile, mission.RoadLength) : e.NextTile, u * u * (3 - 2 * u));
                }
                int prevHp = k > 0 && byTurn[k - 1].ContainsKey(id) && byTurn[k - 1][id].State != ProcessState.NotArrived ? byTurn[k - 1][id].HP : info[id].HP;
                int hp = f < ShotAt ? prevHp : e.HP;
                var dir = map.RoadDirection(tile);
                var side = Vector3.Cross(Vector3.up, dir).normalized * (((id % 3) - 1) * LaneWidth);
                v.Place(map.RoadPoint(tile) + side, Quaternion.LookRotation(dir), hp, appear);
            }
            EnemiesLeft = EnemiesTotal - gone;

            // towers keep tracking their target
            foreach (var tt in turn.Towers)
            {
                var tv = map.TowerViewOn(tt.Pad);
                if (tv == null) continue;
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
                int done = t > 0 ? Stage.Turns[t - 1].Towers.Find(x => x.Pad == tt.Pad).CompletedTotal : tt.CompletedTotal - (TowerKilledThisTurn(turn, tt.Pad) ? 1 : 0);
                map.SetTowerTier(tt.Pad, done >= mission.PromotionThreshold ? 2 : 1, fire && t > 0);   // a tier carried into the stage appears without the animation
                if (!fire || !tt.Target.HasValue) continue;
                var tv = map.TowerViewOn(tt.Pad);
                EnemyView target;
                if (tv == null || !views.TryGetValue(tt.Target.Value, out target) || target == null) continue;
                EnemyTurn e;
                if (!byTurn[t].TryGetValue(tt.Target.Value, out e)) continue;
                var aim = map.RoadPoint(e.Tile) + Vector3.up * 0.35f;
                tv.AimAt(aim); tv.SetPowered(true); tv.Fire();
                bool sniper = tt.Algorithm == SchedulingAlgorithm.SJF;
                var prefab = map.Art.MapModel(sniper ? "FX_Beam_Sniper" : "FX_Bolt_Sentinel");
                if (prefab == null) prefab = map.Art.Bolt;
                if (prefab == null) continue;
                var bolt = Instantiate(prefab, tv.MuzzlePosition, Quaternion.identity, map.Root);
                foreach (var r in bolt.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; }
                float spt = mission.Presentation != null ? mission.Presentation.SecondsPerTurn : 1;
                bolt.AddComponent<BoltFx>().Launch(tv.MuzzlePosition, aim, (sniper ? 0.12f : 0.24f) * Mathf.Min(1, spt / Mathf.Max(0.25f, Speed)), target);
            }
        }

        static bool TowerKilledThisTurn(MissionTurn turn, int pad)
        {
            foreach (var ev in turn.Events) if (ev.Kind == MissionEventKind.Destroyed && ev.Pad == pad) return true;
            return false;
        }

        void OnDestroy() { Stop(); }
    }
}
