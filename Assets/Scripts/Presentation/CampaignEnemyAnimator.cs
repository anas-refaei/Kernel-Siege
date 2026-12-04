using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // What the playback knows about one enemy at this moment (all from the simulation records).
    public struct EnemyFrame
    {
        public float Clock;          // playback clock in turns
        public float F;              // fraction of the current turn (0..1)
        public int From, To;         // tiles this turn (To = road length when it walks into the Crystal Tower)
        public bool ArrivalTurn;     // its first turn on the road
        public bool MovedBefore;     // it moved in the previous turn (follow-through)
        public bool Theft;           // it reaches the Crystal Tower this turn
        public bool Live;            // normal forward playback (not a jump): one-shot effects may start
        public int Hp;
        public Vector3? Tower;       // nearest tower (the Tank's turret tracks it)
    }

    // Full-mode animation of one campaign enemy: road motion with easing and arcs, secondary motion per type,
    // hits, deaths and the crystal theft. Display only: the pose at the end of every turn lies on the tile the
    // simulation recorded. Effects run on dt already scaled by the playback speed (0 while paused).
    public sealed class CampaignEnemyAnimator
    {
        public readonly int Id;
        public readonly EnemyPreset Type;
        public readonly EnemyView View;
        public bool Dead { get; private set; }            // death played (or skipped): hidden from now on
        public bool DeathPlaying { get { return deathAge >= 0; } }

        readonly CampaignAnimation anim;
        readonly AnimTypeData td;
        readonly CampaignMapView map;
        readonly CampaignFx fx;
        readonly Transform root, visual, turret, crystals;
        readonly Vector3 rootScale, visualPos, visualScale, turretPos, crystalsPos;
        readonly Quaternion visualRot, turretRot, crystalsRot;
        readonly int upAxis;                 // VisualRoot local axis pointing up
        readonly Vector3 turretUp, crystalsUp;   // world up in the turret's / crystals' parent space
        readonly float lane;
        readonly List<Renderer> renderers = new List<Renderer>();
        readonly List<Color[]> baseColor = new List<Color[]>(), baseEmission = new List<Color[]>();
        readonly List<bool> isCrystal = new List<bool>();
        readonly List<Transform> stolen = new List<Transform>();
        readonly List<Vector3> stolenFrom = new List<Vector3>(), stolenScale = new List<Vector3>();
        static MaterialPropertyBlock block;
        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor"), EmissionId = Shader.PropertyToID("_EmissionColor");

        float time, seed, hitAge = -1, deathAge = -1, deathPrev, turretYaw, lastClock = float.NaN, lastFlash = -1, lastDark = -1;
        Vector3 lastPos; Quaternion lastRot = Quaternion.identity; bool turretSet, extras;
        readonly CampaignSpiderRig spider;   // Enemy_Boss_Spider: legs on IK, tetrapod gait
        readonly CampaignTankRig tankRig;    // Enemy_Tank_Anim: tracks, wheels, hatch, exhausts
        CampaignGait gait; int gaitFrom = -1, gaitTo = -1;

        public CampaignEnemyAnimator(EnemyView view, EnemyPreset type, int id, CampaignAnimation anim, CampaignMapView map, CampaignFx fx)
        {
            View = view; Type = type; Id = id; this.anim = anim; td = anim.Type(type); this.map = map; this.fx = fx;
            if (block == null) block = new MaterialPropertyBlock();
            root = view.transform; visual = view.VisualRoot != null ? view.VisualRoot : root;
            rootScale = root.localScale;
            var saved = root.rotation; root.rotation = Quaternion.identity;   // measure the axes upright
            visualPos = visual.localPosition; visualScale = visual.localScale; visualRot = visual.localRotation;
            var up = Quaternion.Inverse(visual.rotation) * Vector3.up;
            upAxis = Mathf.Abs(up.x) > Mathf.Abs(up.y) ? (Mathf.Abs(up.x) > Mathf.Abs(up.z) ? 0 : 2) : (Mathf.Abs(up.y) > Mathf.Abs(up.z) ? 1 : 2);
            turret = TowerView.Find(visual, "TurretPivot");
            if (turret != null) { turretPos = turret.localPosition; turretRot = turret.localRotation; turretUp = Quaternion.Inverse(turret.parent.rotation) * Vector3.up; }
            crystals = TowerView.Find(visual, "Crystals");
            if (crystals != null) { crystalsPos = crystals.localPosition; crystalsRot = crystals.localRotation; crystalsUp = Quaternion.Inverse(crystals.parent.rotation) * Vector3.up; }
            spider = CampaignSpiderRig.TryCreate(root, visual);
            tankRig = CampaignTankRig.TryCreate(root, visual, anim.Data.tank);
            root.rotation = saved;
            seed = id * 1.7f;
            lane = td.centerLane ? 0 : ((id % 3) - 1) * anim.Data.laneWidth;
            if (visual != root)
                foreach (var r in visual.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    var c = new Color[mats.Length]; var e = new Color[mats.Length];
                    for (int i = 0; i < mats.Length; i++)
                    {
                        c[i] = mats[i] != null && mats[i].HasProperty(BaseColorId) ? mats[i].GetColor(BaseColorId) : Color.white;
                        e[i] = mats[i] != null && mats[i].HasProperty(EmissionId) ? mats[i].GetColor(EmissionId) : Color.black;
                    }
                    renderers.Add(r); baseColor.Add(c); baseEmission.Add(e);
                    isCrystal.Add(crystals != null && r.transform.IsChildOf(crystals));
                }
        }

        public Vector3 AimPoint { get { return View.AimPoint; } }
        public Vector3 Position { get { return root.position; } }

        // A shot landed. Sparks only with extras.
        public void Hit(bool extras)
        {
            if (Dead || DeathPlaying) return;
            hitAge = 0;
            if (extras && fx != null) fx.Burst(View.AimPoint, new Color(1f, 0.9f, 0.55f, 1f), anim.Data.hit.sparks, 1.8f, 0.05f, 0.3f, -4f, 0.4f);
        }

        // Destroyed. animate = false (a jump in the playback): just disappear.
        public void Die(bool animate, bool extras)
        {
            if (Dead || DeathPlaying) return;
            ClearStolen();
            if (!animate) { Hide(); return; }
            deathAge = 0; deathPrev = 0; hitAge = -1;
            this.extras = extras;
            if (extras && fx != null) fx.Burst(View.AimPoint, new Color(1f, 0.85f, 0.4f, 1f), anim.Data.hit.sparks + 4, 2.2f, 0.06f, 0.4f, -5f, 0.5f);
        }

        public void Hide()
        {
            Dead = true; deathAge = -1; ClearStolen();
            if (View.gameObject.activeSelf) View.gameObject.SetActive(false);
        }

        // Back to the model's own pose (switching to Simple, or the stage ends).
        public void Restore()
        {
            ClearStolen();
            root.localScale = rootScale;
            visual.localPosition = visualPos; visual.localRotation = visualRot; visual.localScale = visualScale;
            if (turret != null) { turret.localPosition = turretPos; turret.localRotation = turretRot; }
            if (crystals != null) { crystals.localPosition = crystalsPos; crystals.localRotation = crystalsRot; }
            lastFlash = lastDark = -1; Tint(0, 0, 1);
            hitAge = -1; deathAge = -1; Dead = false; turretSet = false; lastClock = float.NaN;
            if (spider != null) spider.Restore();
            if (tankRig != null) tankRig.Restore();
            gait = null;
        }

        // Crystals taken from the vault: they fly to this enemy during the grab, then warp out with it.
        public void Steal(GameObject crystalPrefab, Vector3 from, Transform parent)
        {
            if (crystalPrefab == null) return;
            var c = Object.Instantiate(crystalPrefab, from, Quaternion.identity, parent);
            c.name = "Stolen";
            foreach (var r in c.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            stolen.Add(c.transform); stolenFrom.Add(from); stolenScale.Add(c.transform.localScale);
        }

        void ClearStolen()
        {
            foreach (var s in stolen) if (s != null) Object.Destroy(s.gameObject);
            stolen.Clear(); stolenFrom.Clear(); stolenScale.Clear();
        }

        // ---------- per frame ----------

        public void Update(CampaignMotion m, EnemyFrame fr, float dt, bool extrasOn)
        {
            if (Dead) return;
            time += dt;
            if (DeathPlaying) { UpdateDeath(dt); return; }
            var d = anim.Data;
            if (!View.gameObject.activeSelf) View.gameObject.SetActive(true);
            bool moving = fr.To != fr.From;
            float moveEnd = fr.Theft ? d.theft.startTurns : 1;
            float u = moving ? Mathf.Clamp01((fr.F - d.turn.moveFrom) / (moveEnd - d.turn.moveFrom)) : 0;
            bool crossed = fr.Live && !float.IsNaN(lastClock) && fr.Clock > lastClock;
            float turnStart = fr.Clock - fr.F;

            // ----- root: position and heading on the road -----
            Vector3 pos, heading; float velocity = 0, accel = 0, turnLean = 0, rotRoll = 0;
            if (spider != null)          // bursts of steps; turns by shuffling in place on the corner tile
            {
                EnsureGait(m, fr.From, fr.To);
                Quaternion r; gait.Pose(u, out pos, out r);
                heading = r * Vector3.forward;
            }
            else if (td.pivotTurns)
            {
                var p = m.Tank(fr.From, fr.To, u, td.ease, d.tank.turnWeight);
                pos = p.Position; heading = p.Heading; velocity = p.Velocity / td.ease;
                if (p.Rotating) rotRoll = d.tank.suspensionRoll * p.TurnSign * Mathf.Sin(Mathf.PI * p.Local);
                else if (moving) accel = Accel(p.Local);
            }
            else
            {
                float tile = m.LightTile(fr.From, fr.To, u, td.ease);
                heading = m.Tangent(tile);
                pos = m.Point(tile) + Vector3.Cross(Vector3.up, heading).normalized * lane;
                if (moving)
                {
                    float x = u, h = 0.02f;
                    velocity = (CampaignMotion.Ease(Mathf.Min(1, x + h), td.ease) - CampaignMotion.Ease(Mathf.Max(0, x - h), td.ease)) / (2 * h) / td.ease;
                    accel = Accel(u);
                    float bend = Vector3.SignedAngle(m.Tangent(tile - 0.25f), m.Tangent(tile + 0.25f), Vector3.up);
                    turnLean = Mathf.Clamp(bend / 60f, -1, 1) * velocity;
                }
            }
            var rot = Quaternion.LookRotation(heading);
            View.Place(pos, rot, fr.Hp, true);
            lastPos = pos; lastRot = rot;
            if (tankRig != null) tankRig.Move();

            // ----- secondary motion on VisualRoot (root space: y up, z forward) -----
            float pitch = 0, roll = 0, yaw = 0; Vector3 offset = Vector3.zero; float squash = 0;
            float antFrom = d.turn.moveFrom - d.turn.anticipationTurns;
            if (spider != null) offset.y += d.spider.bodyBob * gait.Bob(u);    // the spider glides low and level
            else
            {
                if (moving && fr.F >= antFrom && fr.F < d.turn.moveFrom && d.turn.anticipationTurns > 0)
                    pitch -= td.anticipation * Mathf.Sin(Mathf.PI * (fr.F - antFrom) / d.turn.anticipationTurns);   // lean back
                if (moving) pitch += td.anticipation * 0.5f * velocity;                                             // lunge forward while running
                if (fr.MovedBefore && !moving && fr.F < 0.18f) pitch -= td.anticipation * 0.35f * Mathf.Sin(Mathf.PI * fr.F / 0.18f);   // settle
                roll -= td.lean * turnLean;
                if (td.hover > 0 || td.bob > 0) offset.y += td.hover + td.bob * Mathf.Sin(time * td.bobSpeed + seed);
                if (moving && (td.hopHeight > 0 || td.landSquash > 0))
                {
                    int steps = Mathf.Max(1, Mathf.Abs(fr.To - fr.From)) * (td.hopHeight > 0 ? 1 : 2);
                    float e = CampaignMotion.Ease(u, td.ease) * steps, ph = e - Mathf.Floor(e);
                    if (u >= 1) ph = 1;
                    if (td.hopHeight > 0 && u > 0 && u < 1) { float h = 4 * ph * (1 - ph); offset.y += td.hopHeight * h; squash -= 0.12f * h; }   // stretch in the air
                    float land = Mathf.Clamp01(1 - Mathf.Min(ph, 1 - ph) / 0.14f);
                    if (u > 0) squash += td.landSquash * land;
                }
            }
            if (td.pivotTurns && spider == null)
            {
                pitch -= d.tank.suspensionPitch * accel;
                roll += rotRoll;
                if (moving && u > 0 && u < 1) offset.y += 0.006f * Mathf.Sin(time * 47);
                UpdateTurret(fr.Tower, dt);
            }
            if (crystals != null && crystals.gameObject.activeSelf)
                crystals.localRotation = Quaternion.AngleAxis(time * 50, crystalsUp) * crystalsRot;

            // hit: white flash + squash; the Boss rears up
            float flash = 0, hitRear = 0;
            if (hitAge >= 0)
            {
                hitAge += dt;
                float fl = Mathf.Max(0.01f, d.hit.flashSeconds), ph = hitAge / (fl * 2);
                flash = Mathf.Clamp01(1 - hitAge / fl);
                if (ph >= 1) hitAge = -1;
                else
                {
                    float s = Mathf.Sin(Mathf.PI * ph) * (1 - ph);
                    if (spider != null) { hitRear = Mathf.Sin(Mathf.PI * ph); pitch -= d.boss.rearDegrees * hitRear; }   // rears up on its back legs
                    else
                    {
                        squash += d.hit.squash * s;
                        if (Type == EnemyPreset.Boss) pitch -= d.boss.rearDegrees * Mathf.Sin(Mathf.PI * ph);
                        else pitch -= 6 * s;
                    }
                }
            }

            // arrival: pop in at the gate
            float appear = 1;
            if (fr.ArrivalTurn && d.turn.spawnTurns > 0 && fr.F < d.turn.spawnTurns)
            {
                float a = fr.F / d.turn.spawnTurns;
                appear = BackOut(a);
                if (Type == EnemyPreset.Boss) { offset.y += (1 - a) * (1 - a) * 2.5f; appear = Mathf.Max(appear, 0.4f); }
            }

            // theft: grab the crystals, then warp out
            Vector3 rootScaleNow = rootScale * appear;
            if (fr.Theft)
            {
                float g0 = d.theft.startTurns, g1 = g0 + d.theft.grabTurns;
                if (fr.F >= g1)
                {
                    float w = Mathf.Clamp01((fr.F - g1) / (1 - g1)), we = w * w;
                    rootScaleNow = Vector3.Scale(rootScale, new Vector3(1 - we, 1 + 1.6f * we, 1 - we));
                    offset.y += 0.9f * we;
                    flash = Mathf.Max(flash, 0.6f * w);
                    if (crossed && lastClock < turnStart + g1 && fx != null) { fx.FlashBall(View.AimPoint, new Color(0.75f, 0.45f, 1f, 0.9f), 0.9f, 0.3f); if (extrasOn) fx.Glow(View.AimPoint, new Color(0.7f, 0.4f, 1f), 4, 3, 0.35f); }
                }
                for (int i = 0; i < stolen.Count; i++)
                {
                    if (stolen[i] == null) continue;
                    float x = Mathf.Clamp01((fr.F - g0) / Mathf.Max(0.001f, g1 - g0));
                    float xe = CampaignMotion.Ease(x, 2);
                    var dest = View.AimPoint + Vector3.up * (0.25f + 0.08f * i);
                    stolen[i].position = Vector3.Lerp(stolenFrom[i], dest, xe) + Vector3.up * (Mathf.Sin(Mathf.PI * xe) * 0.8f);
                    float s = fr.F >= g1 ? 1 - Mathf.Clamp01((fr.F - g1) / (1 - g1)) : 1;
                    stolen[i].localScale = stolenScale[i] * Mathf.Max(0.001f, s);
                }
            }
            root.localScale = rootScaleNow;

            var sq = Vector3.one * (1 + squash * 0.5f); sq[upAxis] = 1 - squash;
            if (spider != null) offset += RearUp(Quaternion.Euler(pitch, yaw, roll));
            visual.localPosition = visualPos + offset;
            visual.localRotation = Quaternion.Euler(pitch, yaw, roll) * visualRot;
            visual.localScale = Vector3.Scale(visualScale, sq);
            float glow = hasCrystals ? 1 + 0.7f * Mathf.Sin(time * 4 + seed) : 1;
            Tint(flash, 0, glow);
            if (spider != null && !(fr.Theft && fr.F >= d.theft.startTurns + d.theft.grabTurns))
            {
                float dangle = fr.ArrivalTurn && d.turn.spawnTurns > 0 && fr.F < d.turn.spawnTurns ? Mathf.Clamp01((1 - fr.F / d.turn.spawnTurns) * 4) : 0;
                spider.Update(new CampaignSpiderRig.Frame { Gait = gait, U = u, Moving = moving, Dangle = dangle, Time = time, Hit = hitRear, Scale = root.lossyScale.x }, d.spider, dt);
            }

            // one-shot effects on clock crossings (forward playback only)
            if (crossed)
            {
                float mv = turnStart + d.turn.moveFrom;
                if (moving && lastClock < mv && fr.Clock >= mv && spider == null)
                {
                    if (Type == EnemyPreset.Boss && extrasOn && map != null) map.Shake(d.shake.bossStep, d.shake.seconds);
                    if (td.pivotTurns && extrasOn) Exhaust(pos, heading, 0.35f, d.tank.exhaustSeconds * 1.6f, 0.12f);   // revs before driving off
                }
                if (spider != null && moving && extrasOn) Stomps(turnStart + d.turn.moveFrom, moveEnd - d.turn.moveFrom, fr.Clock);
                if (td.dust && spider == null && moving && extrasOn && fx != null && u > 0 && u < 1)
                {
                    float every = d.tank.dustEveryTurns;
                    if (Mathf.Floor(lastClock / every) != Mathf.Floor(fr.Clock / every))
                    {
                        var side = Vector3.Cross(Vector3.up, heading) * 0.22f * rootScale.x;
                        var back = pos - heading * 0.3f * rootScale.x;
                        fx.Dust(back + side, 0.3f, 0.6f); fx.Dust(back - side, 0.3f, 0.6f);
                        if (td.pivotTurns && tankRig == null && Mathf.Floor(lastClock / (every * 2)) != Mathf.Floor(fr.Clock / (every * 2)))
                            fx.Smoke(pos + Vector3.up * 0.45f - heading * 0.4f, 0.18f, d.tank.exhaustSeconds, 0.3f);
                    }
                }
                if (fr.ArrivalTurn && Type == EnemyPreset.Boss && d.turn.spawnTurns > 0)
                {
                    float land = turnStart + d.turn.spawnTurns;
                    if (lastClock < land && fr.Clock >= land && fx != null)
                    {
                        if (map != null) map.Shake(d.shake.bossEntrance, d.shake.seconds * 1.5f);
                        if (extrasOn) for (int i = 0; i < 10; i++) { float a = i * Mathf.PI / 5; fx.Dust(pos + new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * 0.5f, 0.45f, 0.9f); }
                    }
                }
            }
            if (tankRig != null && extrasOn && dt > 0)     // idle exhaust puffs (bigger while driving)
            {
                float every = Mathf.Max(0.05f, d.tank.exhaustEverySeconds);
                if (Mathf.Floor((time - dt) / every) != Mathf.Floor(time / every)) Exhaust(pos, heading, moving && u > 0 && u < 1 ? 0.2f : 0.13f, d.tank.exhaustSeconds, 0.3f);
            }
            lastClock = fr.Clock;
        }
        bool hasCrystals { get { return crystals != null && crystals.gameObject.activeSelf; } }

        void EnsureGait(CampaignMotion m, int from, int to)
        {
            if (gait != null && gaitFrom == from && gaitTo == to) return;
            gait = new CampaignGait(m, from, to, anim.Data.tank.turnWeight, anim.Data.spider, td.ease);
            gaitFrom = from; gaitTo = to;
        }

        // Offset that makes a VisualRoot rotation turn about the spider's rear hips instead of its own origin.
        Vector3 RearUp(Quaternion r) { var q = spider.RearPivot - visualPos; return q - r * q; }

        // The spider's feet plant at the end of each burst: a heavy stomp (a little shake) and dust under that leg group.
        void Stomps(float moveStart, float moveTurns, float clock)
        {
            if (gait == null || fx == null) return;
            var d = anim.Data;
            for (int j = 0; j < gait.Bursts.Count; j++)
            {
                float at = moveStart + gait.LandAt(j) * moveTurns;
                if (!(lastClock < at && clock >= at)) continue;
                foreach (var leg in spider.Legs) if (leg.Group == j % 2) fx.Dust(leg.Target, d.spider.stompDust, 0.55f);
                if (map != null) map.Shake(d.shake.bossStep, d.shake.seconds * 0.6f);
            }
        }

        // Exhaust puffs from the tank's pipes (or from behind the hull on a model without them).
        void Exhaust(Vector3 pos, Vector3 heading, float size, float life, float darkness)
        {
            if (fx == null) return;
            if (tankRig != null && tankRig.Exhausts.Count > 0) { foreach (var e in tankRig.Exhausts) fx.Smoke(e.position, size * 0.7f, life, darkness); }
            else fx.Smoke(pos + Vector3.up * 0.5f - heading * 0.35f, size, life, darkness);
        }

        // -1..1: how hard the ease is speeding up (+) or braking (-), for nose-up / nose-down.
        float Accel(float u)
        {
            float h = 0.03f;
            float v0 = (CampaignMotion.Ease(Mathf.Clamp01(u), td.ease) - CampaignMotion.Ease(Mathf.Clamp01(u - h), td.ease)) / h;
            float v1 = (CampaignMotion.Ease(Mathf.Clamp01(u + h), td.ease) - CampaignMotion.Ease(Mathf.Clamp01(u), td.ease)) / h;
            return Mathf.Clamp((v1 - v0) / (h * td.ease * td.ease * 2), -1, 1);
        }

        static float BackOut(float x)
        {
            x = Mathf.Clamp01(x); const float c = 1.7f;
            float y = x - 1;
            return 1 + (c + 1) * y * y * y + c * y * y;
        }

        void UpdateTurret(Vector3? tower, float dt)
        {
            if (turret == null) return;
            float want = 0;
            if (tower.HasValue)
            {
                var to = tower.Value - root.position; to.y = 0;
                if (to.sqrMagnitude > 1e-4f) want = Vector3.SignedAngle(root.forward, to, Vector3.up);
            }
            if (!turretSet) { turretYaw = want; turretSet = true; }
            turretYaw = Mathf.LerpAngle(turretYaw, want, 1 - Mathf.Exp(-anim.Data.tank.turretSpeed * dt));
            turret.localRotation = Quaternion.AngleAxis(turretYaw, turretUp) * turretRot;
        }

        // flash 0..1 = towards white; dark 0..1 = burnt; glow = emission multiplier for the crystals.
        void Tint(float flash, float dark, float glow)
        {
            bool crystalsGlow = glow != 1;
            if (!crystalsGlow && Mathf.Abs(flash - lastFlash) < 0.002f && Mathf.Abs(dark - lastDark) < 0.002f) return;
            lastFlash = flash; lastDark = dark;
            for (int i = 0; i < renderers.Count; i++)
            {
                var r = renderers[i];
                if (r == null) continue;
                var c = baseColor[i]; var e = baseEmission[i];
                for (int m = 0; m < c.Length; m++)
                {
                    var col = Color.Lerp(c[m] * (1 - 0.8f * dark), Color.white, flash); col.a = c[m].a;
                    var em = e[m] * (1 - dark) * (isCrystal[i] ? glow : 1) + Color.white * (1.2f * flash);
                    r.GetPropertyBlock(block, m);
                    block.SetColor(BaseColorId, col); block.SetColor(EmissionId, em);
                    r.SetPropertyBlock(block, m);
                }
            }
        }

        // ---------- deaths (key poses per type) ----------

        void UpdateDeath(float dt)
        {
            var d = anim.Data;
            float D = Mathf.Max(0.1f, td.deathSeconds);
            deathAge += dt;
            float p = Mathf.Clamp01(deathAge / D), prev = deathPrev;
            deathPrev = p;
            bool At(float key) { return prev < key && p >= key; }
            float pitch = 0, roll = 0, yaw = 0, squash = 0, dark = 0, flash = 0, spRear = 0, spCurl = 0;
            Vector3 offset = Vector3.zero, scale = Vector3.one;
            var aim = View.AimPoint;
            switch (Type)
            {
                case EnemyPreset.Scout:      // spin, topple, drop, vanish in a puff
                {
                    float e = CampaignMotion.Ease(p, 2);
                    yaw = 540 * e; roll = 90 * Mathf.Clamp01(p / 0.6f);
                    offset.y = -visualPos.y * 0.7f * Mathf.Clamp01((p - 0.2f) / 0.5f);
                    scale = Vector3.one * (1 - Mathf.Clamp01((p - 0.7f) / 0.3f));
                    flash = Mathf.Clamp01(1 - p * 5);
                    if (At(0.65f) && fx != null) fx.Burst(root.position + Vector3.up * 0.2f, new Color(0.9f, 0.9f, 0.9f, 0.6f), 5, 0.6f, 0.18f, 0.5f);
                    break;
                }
                case EnemyPreset.Swarm:      // swells, then pops
                {
                    float sw = Mathf.Clamp01(p / 0.55f);
                    scale = Vector3.one * (1 + 0.45f * sw * sw);
                    flash = sw * 0.8f;
                    offset.y = 0.03f * Mathf.Sin(time * 70) * sw;
                    if (p >= 0.55f) scale = Vector3.zero;
                    if (At(0.55f) && fx != null)
                    {
                        fx.FlashBall(aim, new Color(1f, 0.95f, 0.5f, 0.9f), 0.6f, 0.18f);
                        fx.Burst(aim, new Color(1f, 0.85f, 0.25f, 1f), extras ? 14 : 6, 2.6f, 0.07f, 0.45f, -5f, 0.5f);
                    }
                    break;
                }
                case EnemyPreset.Carrier:    // engines cut: drops, crashes, crystals scatter, sinks
                {
                    float fall = Mathf.Clamp01(p / 0.35f);
                    offset.y = Mathf.Lerp(td.hover, -visualPos.y * 0.75f, fall * fall);
                    pitch = 18 * fall; roll = -10 * fall;
                    if (p >= 0.35f) squash = 0.25f * Mathf.Clamp01(1 - (p - 0.35f) / 0.15f);
                    if (crystals != null && p >= 0.35f) crystals.gameObject.SetActive(false);
                    if (At(0.35f) && fx != null)
                    {
                        fx.Burst(root.position + Vector3.up * 0.3f, new Color(0.45f, 0.95f, 1f, 1f), extras ? 12 : 6, 2.2f, 0.09f, 0.7f, -6f, 0.9f);
                        if (extras) { fx.Dust(root.position, 0.6f, 0.8f); fx.Dust(root.position, 0.6f, 0.8f); }
                    }
                    dark = 0.4f * Mathf.Clamp01((p - 0.35f) / 0.3f);
                    offset.y -= 0.5f * Mathf.Clamp01((p - 0.6f) / 0.4f);
                    scale = Vector3.one * (1 - 0.6f * Mathf.Clamp01((p - 0.7f) / 0.3f));
                    if (p >= 1) scale = Vector3.zero;
                    break;
                }
                case EnemyPreset.Tank:       // the hatch bursts open, smoke pours out, explodes (turret pops), burnt wreck sinks away
                {
                    const float boom = 0.22f;
                    if (tankRig != null) tankRig.SetHatch(CampaignMotion.Ease(Mathf.Clamp01((p - 0.06f) / 0.1f), 2));
                    if (p < boom)
                    {
                        offset = new Vector3(Mathf.Sin(time * 61) * 0.02f, 0, Mathf.Cos(time * 53) * 0.02f);
                        bool hatch = tankRig != null && tankRig.Hatch != null;
                        if (extras && fx != null && (!hatch || p >= 0.08f) && Mathf.Floor(prev * 40) != Mathf.Floor(p * 40))
                            fx.Smoke(hatch ? tankRig.Hatch.position + Vector3.up * 0.08f : root.position + Vector3.up * 0.55f, 0.35f, 1.2f, 0.12f);
                    }
                    if (At(boom))
                    {
                        if (fx != null) fx.Explosion(aim, 1.1f, extras);
                        if (extras && map != null) map.Shake(d.shake.explosion, d.shake.seconds);
                    }
                    if (p >= boom)
                    {
                        float x = (p - boom) / (1 - boom);
                        dark = Mathf.Clamp01(x * 6);
                        flash = Mathf.Clamp01(1 - x * 12);
                        squash = 0.15f * Mathf.Sin(Mathf.PI * Mathf.Clamp01(x * 8)) ;
                        if (turret != null)
                        {
                            float tx = Mathf.Clamp01(x / 0.35f);
                            turret.localPosition = turretPos + turretUp * (1.6f * tx - 2.2f * tx * tx) * 0.6f;
                            turret.localRotation = Quaternion.AngleAxis(25 * tx, Vector3.right) * Quaternion.AngleAxis(turretYaw + 120 * tx, turretUp) * turretRot;
                        }
                        offset.y = -0.45f * Mathf.Clamp01((x - 0.55f) / 0.45f);
                        scale = Vector3.one * (1 - 0.35f * Mathf.Clamp01((x - 0.75f) / 0.25f));
                        if (extras && fx != null && x < 0.8f && Mathf.Floor(prev * 14) != Mathf.Floor(p * 14)) fx.Smoke(root.position + Vector3.up * 0.4f, 0.4f, 1.6f, 0.1f);
                    }
                    if (p >= 1) scale = Vector3.zero;
                    break;
                }
                default:                     // Boss: rears up, collapses with blasts along the body, big explosion
                {
                    if (spider != null)          // the spider rears and flails, its legs curl in, the body drops, blasts, big explosion
                    {
                        float up = Mathf.Clamp01(p / 0.12f), down = Mathf.Clamp01((p - 0.2f) / 0.2f);
                        spRear = Mathf.Sin(Mathf.PI * 0.5f * up) * (1 - down);
                        pitch = -d.boss.rearDegrees * 1.3f * spRear;
                        spCurl = CampaignMotion.Ease(Mathf.Clamp01((p - 0.2f) / 0.35f), 2);
                        offset.y = -d.spider.deathDrop * CampaignMotion.Ease(Mathf.Clamp01((p - 0.28f) / 0.25f), 2);
                        offset += new Vector3(Mathf.Sin(time * 43), 0, Mathf.Cos(time * 37)) * 0.02f * (1 - spCurl);
                        if (fx != null)
                        {
                            if (At(0.3f)) fx.Explosion(aim + root.right * 0.3f, 0.6f, extras);
                            if (At(0.45f)) fx.Explosion(aim - root.right * 0.35f - root.forward * 0.25f, 0.6f, extras);
                            if (At(0.62f)) { fx.Explosion(aim, 1.8f, extras); if (extras && map != null) map.Shake(d.shake.explosion * 1.5f, d.shake.seconds * 1.4f); }
                        }
                        dark = Mathf.Clamp01((p - 0.58f) * 4);
                        flash = Mathf.Clamp01(1 - Mathf.Abs(p - 0.62f) * 12);
                        offset.y -= 0.5f * Mathf.Clamp01((p - 0.75f) / 0.25f);
                        scale = Vector3.one * (1 - 0.5f * Mathf.Clamp01((p - 0.78f) / 0.22f));
                        if (p >= 1) scale = Vector3.zero;
                        break;
                    }
                    float rear = Mathf.Clamp01(p / 0.25f), fall = Mathf.Clamp01((p - 0.25f) / 0.3f);
                    pitch = -d.boss.rearDegrees * 1.4f * Mathf.Sin(Mathf.PI * 0.5f * rear) * (1 - fall) + 12 * fall;
                    offset.y = -0.25f * fall * fall;
                    offset += new Vector3(Mathf.Sin(time * 43), 0, Mathf.Cos(time * 37)) * 0.025f * (1 - fall);
                    if (fx != null)
                    {
                        if (At(0.3f)) fx.Explosion(aim + root.right * 0.3f, 0.6f, extras);
                        if (At(0.45f)) fx.Explosion(aim - root.right * 0.35f + root.forward * 0.2f, 0.6f, extras);
                        if (At(0.6f)) { fx.Explosion(aim, 1.8f, extras); if (extras && map != null) map.Shake(d.shake.explosion * 1.5f, d.shake.seconds * 1.4f); }
                    }
                    dark = Mathf.Clamp01((p - 0.55f) * 4);
                    flash = Mathf.Clamp01(1 - Mathf.Abs(p - 0.6f) * 12);
                    offset.y -= 0.6f * Mathf.Clamp01((p - 0.7f) / 0.3f);
                    scale = Vector3.one * (1 - 0.5f * Mathf.Clamp01((p - 0.75f) / 0.25f));
                    if (p >= 1) scale = Vector3.zero;
                    break;
                }
            }
            root.position = lastPos; root.rotation = lastRot;
            var sq = Vector3.one * (1 + squash * 0.5f); sq[upAxis] = 1 - squash;
            if (spider != null) offset += RearUp(Quaternion.Euler(pitch, yaw, roll));
            visual.localPosition = visualPos + offset;
            visual.localRotation = Quaternion.Euler(pitch, yaw, roll) * visualRot;
            visual.localScale = Vector3.Scale(Vector3.Scale(visualScale, sq), scale);
            Tint(flash, dark, 1);
            if (spider != null && p < 1) spider.Update(new CampaignSpiderRig.Frame { Dying = true, Time = time, Hit = spRear, Curl = spCurl, Scale = root.lossyScale.x }, d.spider, dt);
            if (p >= 1) Hide();
        }
    }
}
