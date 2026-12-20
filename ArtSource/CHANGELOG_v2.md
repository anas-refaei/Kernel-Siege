# Kernel Siege – Art v2 changelog

## MISSION 1 - HANDOFF

**Status:** Phases 0, 1, 2A and 2B done on branch `Hashad`. Not pushed, not merged, `master` untouched.
Commits: `b216284` (Phase 1: data, simulation, tests), `fe2e204` (2A: map + menu entry), `07a4e09` (2B: stage tower lock,
intro, briefing, deployment). Self tests: `PASS: 19147 assertions` (batch: `-executeMethod KernelSiegeTestMenu.Run`, Unity closed).
`KernelSiegeApp.cs`, `KernelSiegeWorld.cs`, `SchedulerEngine` and the four algorithms are untouched; Trials and the Lab are unchanged.

**What works in Unity:** Play → main menu card **3 DEFENSE CAMPAIGN** →
1. The intro: clouds part, the camera descends to the top-down view, the Crystal Tower lights up and the title fades in. Any key or click skips it.
2. The briefing: Stage 1 enemy counts, 10 crystals, star rules and tower availability.
3. Deployment: click a platform to place or remove a Sentinel (budget 4), with the range tiles shown on hover. Sniper is locked ("Unlocks after Stage 1").
4. **Start Stage 1** shows a "Deployment locked in" placeholder. Phase 3 starts here.

### Decisions that override the original spec (agreed with the user)
- Enemy HP/crystals: Scout 2/0, Swarm 1/0, Carrier 4/3, Tank 8/1, Boss 14/3. Speeds: 2/2/1/1/1 tiles per turn.
- **In range** = the enemy stands on a range tile OR passed over one during its last move (so fast enemies can't skip a range).
- Range tiles: the nearest 4 road tiles plus ties, at most 5 (pad 5 = 18, 19, 20, 41).
- Locks: valid locks are handled first and keep their target. Then free towers pick, in pad order.
- After the one change, the tower keeps the pad's completed count.
- **Stage 1 is Sentinel (FCFS) only.** Sniper is shown locked ("Unlocks after Stage 1") and unlocks between stages for the ONE change. This is set in the mission JSON per stage (`allowedTowers`).
- Missed deadlines (enemies that reach the Crystal Tower) never count as completed. In Trials and the Lab, vault-reaching enemies still count as completed, as before.
- **Stage 1 rebalanced (Phase 3B):** the same 20 enemies now arrive in 4 bursts: t0-3 (Swarm, Carrier, Tank, Carrier, Swarm), t6-9 (Carrier, Swarm, Carrier, Swarm, Swarm), t17 (Swarm + 5 Scouts) and the convoy preview t24-28 (Tank, then 3 Scouts).
  - Stage 1 losses over the 35 Sentinel-only placements: **best 0, median 2, worst 4**.
  - Whole mission, 3 stars: **0/35 with no switch, 8/35 with the best single switch**.
  - Earlier versions: calm Stage 1 gave 2/35 vs 20/35. Before the stage lock: all-Sentinel 2/35, all-Sniper 27/35, best mix 28/35.
- **Display only:** enemy scale per type is in `enemyTypes[].scale` (1.35, Tank 1.5, Boss 1.7). `playbackSecondsPerTurn` is 0.5. The analysis hint thresholds are `hintConvoyMinHp` 4, `hintConvoyMinWaiting` 2, `hintStarveTurns` 5 and `hintIdleUtilization` 0.3.
- **Analysis and results:** "Missed" is the main score. Add a **fair-comparison line**: avg WT/TAT/RT over only the enemies destroyed in BOTH runs. Its one-line note: averages cover only destroyed enemies, so runs that destroy different sets aren't comparable. Example: all-SJF WT 10.95 vs one-switch 9.26 makes SJF look like it is "losing".
- **Gantt:** the palette repeats with 40 enemies, so every block shows the enemy id.
- Phase 3 is split: **3A** = Stage 1 playback, the angled camera, playback controls, a simple HUD and a "Stage 1 complete" panel. **3B** = analysis, the one change, Stage 2 and results with "What if?".
  - Status: **3A done (`5043b8d`). 3B done (`27e08d7`).**
- **Phase 3C (animation upgrade), campaign only:** 3C-1 done = Full/Simple playback toggle (button + `A`; default in the data file), tuning in `Assets/GameData/Animation/campaign_animation.json` (`CampaignAnimationData.cs` validates it), paths in `CampaignMotion.cs` (eased moves, corner arcs, tank turn-in-place then drive inside the move window), `CampaignEnemyAnimator.cs` / `CampaignTowerAnimator.cs` / `CampaignFx.cs`, Boss banner + camera focus, screen shake. Extras (smoke, dust, sparks, lights, shake, Boss focus) only at speeds <= `extrasMaxSpeed` (2). Simple = the 3A/3B movement, unchanged. Tests check every enemy ends each turn on its recorded tile. 3C-2 done = new Blender models from `ArtSource/blender/anim_models.py` (imports the v2 builder read-only; the originals stay): `Enemy_Boss_Spider` (8 legs Leg_<L|R><1-4>_Femur > _Tibia > _Meta > _Foot, Abdomen, Palp_L/R), `Enemy_Tank_Anim` (Track_L/R belts with tread UVs, Wheel_*, TurretPivot > Hatch, ExhaustPoint/2), `CrystalTower_Fractured` (29 pieces + 4 core shards, glowing cut faces) and `CrystalTower_Cracks` (Crack_KK_S strips, origin at their start so they grow by scaling), all in `Assets/Art/Models/Map/Anim/`. The campaign spawns the spider as the Boss and the animated tank (both looks); Trials/Lab keep the original models. `CampaignSpiderRig.cs`: tetrapod gait in bursts (`CampaignGait`, a pure function of the move progress: ends exactly on the recorded tile, corners turned on the spot), 3-joint leg IK (knees up, planted feet fixed), abdomen lag/sway, palps, idle probing/twitches, hit rear-up, death curl; stomps (dust + small shake) per planted group. `CampaignTankRig.cs`: tread scroll per track (pivot turns run the tracks in opposite directions), wheels, hatch (opens on death, smoke from it), exhaust puffs. `CampaignDefeatCinematic.cs`: after a lost stage the tower is swapped for the fractured one (push-in, cracks, pieces breaking off top-first, core collapse, fade, "KERNEL PANIC - System Failure", Retry / Back to menu, plus "See the results"); skippable; runs in real time; timings in the `defeat` block. Warning cracks on the intact tower at `warnSmallStolen` / `warnBigStolen` crystals stolen (`CampaignMapView.SetTowerDamage`). Spider tuning in the `spider` block.
  - 3B files: `Assets/Scripts/Campaign/MissionAnalysis.cs` (served WT, hints, fair comparison) and `Assets/Scripts/Modes/KernelSiegeGame.CampaignReport.cs` (the screens).
  - **Phase 4 (HUD) done:** see "Phase 4 (HUD)" below. Next: the final summary for the report (mission rules, OS concept per game element, test list).
  - **Main menu redesign done:** see "Main menu" below.
  - **Campaign theme (Part A) done:** see "Campaign theme (Part A)" below. Next: Part B (mission select over a key-art scene, save file, skippable fly-down).

### Files
**Simulation (pure C#, deterministic, no UnityEngine except the loader):**
- `Assets/Scripts/Campaign/MissionData.cs`: JSON DTOs.
- `MissionDefinition.cs`: the checked mission and `MissionValidator`.
- `MissionLoader.cs`: loads the mission file.
- `MissionRecords.cs`: per-turn records and the metrics.
- `MissionSimulator.cs`, with these entry points:
  - `ValidatePlacement(m, placements, stageIndex)`
  - `ValidateChange(m, before, after, stageIndex)`
  - `ApplyChange(m, before, pad, alg, stageIndex)` (pad 0 = keep all)
  - `RunStage(m, stageIndex, placements, crystalsAtStart, completedBefore)`
  - `RunMission(m, firstStage, params TowerPlacement[] changes)`
  - `InRange(...)`

**Level:**
- `Assets/Scripts/Campaign/LevelLayout.cs` reads the level map file (format `kernel-siege-level/2`) and checks it against the mission.
- `Assets/GameData/Levels/level1_power_on_v2.json` is a copy of the Blender export.

**Presentation:**
- `Assets/Scripts/Presentation/CampaignMapView.cs` builds the map and handles:
  - cameras: a background base camera on layer 30 plus the map overlay camera, both with post-processing **off**
  - `ViewRotation`/`Zoom`/`Snap`, the cloud cover, the range markers, pad hover and `SetTowerLight`
  - towers: `SetTower(pad, alg?)`
- `Assets/Scripts/Modes/KernelSiegeGame.Campaign.cs` holds the screens: intro, briefing, deployment and the Phase 3 placeholder `DrawLaunched`.
- `KernelSiegeGame.cs` only adds `View.CampaignMap` hooks. `KernelSiegeBoard.SetVisible` was added.
- Art: map models and textures are in `Assets/Art/Models/Map/` and `Assets/Art/Textures/Map/`. They are referenced through `KernelSiegeArt` (MapModels, SkyTexture, FogTexture, Mission1, Level1). After adding art, run **Kernel Siege > Rebuild Art Library** (`KernelSiegeArtLibraryBuilder.Rebuild`).

**Tests:** `Assets/Tests/EditMode/KernelSiegeMissionTests.cs`, called from `KernelSiegeSelfTests`.

**Tools:** `ArtSource/maps/pad_ranges.py` computes the pad range tiles (`--write` updates the mission file).

### Data format: `Assets/GameData/Missions/mission1_power_on.json` (format `kernel-siege-mission/1`)
- **Header:**
  - `crystals` 10, `crystalsPerMiss` 1, `towerBudget` 4, `promotionThreshold` 10, `roadLength` 46
  - `towerTypes`: name, algorithm and a one-line explanation (Sentinel = FCFS, Sniper = SJF)
  - `enemyTypes`: hp/crystals/speed are Scout 2/0/2, Swarm 1/0/2, Carrier 4/3/1, Tank 8/1/1, Boss 14/3/1
- **`stars`:** each row is `maxStolen` → stars: 1 → 3, 4 → 2, 9 → 1. 10 stolen = defeat.
- **`pads`:** pad number plus `rangeTiles`. The rule: the nearest 4 road tiles plus ties, at most 5.
- **`stages`:** name, workload, hint, `allowedTowers`, and `enemies` (id, type, spawn turn).
  - Stage 1 allows `["FCFS"]`; Stage 2 allows `["FCFS","SJF"]`.
  - `allowedTowers` must be known, in `towerTypes`, without duplicates, and must never shrink from one stage to the next.
- **`presentation`:** intro timings, cloud count and `deployCameraRotation` [90,0,0].

**Rules (approved):**
- Turn order: spawn → valid locks keep their target → free towers pick in pad order (`SchedulerEngine.Compare`) → 1 damage each (CT = t+1) → move.
- Non-preemptive locks.
- In range = standing on a range tile OR having passed over one during the last move.
- Reaching tile ≥ roadLength = Missed: steals crystals and does not count as completed. Defeat stops the run.
- Between stages: same pads, at most ONE tower changes algorithm, and the tower keeps the pad's completed count.
- Process states: NotArrived/New/Ready/Running/Terminated/Missed.

### Test list (mission part)
- The hand-checked scenario.
- Non-preemptive and reserved locks.
- Fast enemies cannot skip a range (swept rule).
- Stars and defeat.
- Placement and one-change rules.
- Validator messages, including `allowedTowers` and `presentation`.
- Real mission data: stats, ranges, stage contents, the stage tower lock, intro settings.
- Invariants over many placements: one target per tower per turn, exact damage, deterministic, complete records.
- Completed counts carry across stages.
- Stage 2 convoy lesson at pads 2,3,4,5: all-FCFS 3 missed, best one switch (pad 2 → SJF) 1, all-SJF 0. All-SJF is better in ≥30/35 placements and never worse.
- **Stage lock lesson:** over the 35 placements, 3 stars with no switch 2/35 and with the best single switch 20/35.
- The level matches the mission, and all map art is present.

### Open questions
- Phase 3 playback speed (turns per second) and whether there is a fast-forward. Both belong in `presentation`.
- Should the one change be allowed to *keep* SJF → FCFS (it is allowed by the rules today), or only FCFS → SJF?
- When the Boss reaches the tower: same 1-crystal steal (current rule), or a bigger visual only?
- Tower promotion (`promotionThreshold` 10) is counted per pad but not shown on the map yet.

### Phase 3 still to do (stage playback, analysis, one change, Stage 2, results)
1. **Playback.** On **Start Stage 1**, call `MissionSimulator.RunStage(m, 0, placements, crystals)` and play its `Turns` back in 3D. The 3D only replays the records and never decides anything.
   - Use the v1 enemy models along `road` tiles (tile = `EnemyTurn.Tile`, interpolated from `FromTile`). HP comes from the records.
   - Towers turn to and fire at `TowerTurn.Target`.
   - On a Missed event, a crystal is taken (`SetCrystals`).
   - Pause, speed and skip controls.
2. **Stage 1 analysis:**
   - Per-tower metrics: busy, idle, utilization, completed, average/maximum queue, switches, left-range releases.
   - Per-enemy WT/TAT/RT.
   - Show **"Missed" as the main score**.
3. **The one change.** Sniper unlocks (Stage 2 `allowedTowers`).
   - The player may switch exactly ONE tower to SJF, or keep all. Validate with `ApplyChange(..., stageIndex: 1)`.
   - Show the Stage 2 hint "heavy processes incoming".
4. **Stage 2.** Run it with the crystals left and the carried completed counts (`RunMission` does both; or `RunStage` with `completedBefore`), then play it back.
5. **Results:**
   - Stars from `MissionResult.Stars`, crystals stolen, per-stage metrics.
   - **"What if?"**: rerun the mission with every other single switch (or none) and list missed/stars for each. It is deterministic, so the results are exact.
   - **Fair comparison line:** averages only cover destroyed enemies, so runs that destroy different sets are not comparable (e.g. all-SJF WT 10.95 > one-switch 9.26 looks like SJF "losing"). Show avg WT/TAT/RT over **only the enemies destroyed in BOTH runs**, with a one-line note explaining why.

### Phase 4 (HUD) - done
- `Assets/Scripts/Campaign/MissionHud.cs` (pure C#) reads turn k of the records: enemies left (total / per type), arriving next, tower cards (name, algorithm, promoted or not, as the 3D tower shows it), the ready-queue panel (Running, Ready in algorithm order, Coming = New before the range, Finished here), hover info (HP left / burst, priority = crystals, state, turns waited so far = WT so far, and how many of them in a ready queue), Gantt cells. The HUD draws only what it returns.
- After testing: no toasts during a stage (the OS hints stay on the analysis screen), tower cards show only name + algorithm badge + promotion status, the top bar shows only the "Mission 1 - Stage N/2" title on the left.
- `KernelSiegeGame.CampaignHud.cs` draws it; `CampaignHudLayout.cs` places it (tested: no overlaps at 1920x1080 and 1280x720, every tower count, Gantt open/folded, queue open/closed, hidden). Keys: H hides the panels, G folds the Gantt; Space / Right / 1-2-3 / A as before. Click a card or a tower to select it (its range shows on the road).
- `KsGui.Icon` draws small anti-aliased icons (star, gem, enemy-type shapes) made once into textures; stars are drawn icons on every screen, crystals are gem icons.

### Main menu - done
- Tuning file `Assets/GameData/Menu/menu.json` (colours, sizes, texts, timings, cards, boot lines, About, background stage, Lab wave, resolutions), checked by `Assets/Scripts/UI/MenuData.cs` (a bad file lists every problem; the old plain menu is the fallback).
- `KernelSiegeGame.Menu.cs` draws it: boot screen (skippable), slanted cards (Trials, Lab, Campaign, locked Mission 2) + Settings / About / Quit, status bar (CPU graph from the replay, uptime, build). `MenuLayout.cs` places it (tested at 1920x1080 and 1280x720), `KsMenuGfx.cs` makes the slanted shapes, glow text and scanlines.
- Right side: the Trials board on Trials hover, an animated Gantt of the Lab wave on Lab hover, and by default the Mission 1 island orbiting while it replays a fixed stage (separate `CampaignMapView`, stage simulated once, no gameplay). Settings "Menu background: Still" shows a slow pan over one render instead.
- `MenuSettings.cs` keeps the settings in PlayerPrefs (`ks.settings.*`); "Default animation" feeds the campaign's Full/Simple start. `MenuSounds` is the sound hook (no sounds yet).
- Fonts: Orbitron + Rajdhani (OFL) in `Assets/Art/Fonts`, credited in `CREDITS.md`. `KernelSiegeArt` also references the URP Unlit shader so player builds include it (the map's `Shader.Find` returned null in a standalone player).
- Screenshots: run a player build with `-ksMenuShots <folder>`.

### Campaign theme (Part A) - done
- One look for every campaign screen, from `Assets/GameData/UI/campaign_ui.json` (colours, sizes, timings and all 190 texts), checked by `Assets/Scripts/UI/CampaignTheme.cs`: a bad file lists every problem; the **projector rule** is enforced (every text >= 14 px at 1280x720 = `minText` 21 on the 1080 canvas, body >= 17.5 px = `body` 27).
- `KsTheme.cs` draws it: cut-corner glass panels (9-sliced distance-field textures), glowing header strips, slanted buttons, Orbitron titles (Orbitron has no middle dot: `KsTheme.Title` draws a small square for "·"), Rajdhani text, stat bars, tags. `KsGui` routes Panel/Button/Chip/Dim/text styles to it only while `KsGui.Theme` is set, which is only inside the campaign's OnGUI, so Trials and the Lab look as before. New icons: Lock, Clock, Tower.
- `ModelIconStudio.cs`: renders the game's own models (enemy types, towers, Crystal Tower) once into transparent textures on layer 29, far below the world. URP refuses camera renders from inside OnGUI, so requests are queued and rendered in LateUpdate; the blurred backdrop (map rendered small, halved twice) goes through the same queue.
- Briefing redesigned (`BriefingLayout.cs`, `KernelSiegeGame.CampaignTheme.cs`): "MISSION 1 · POWER ON" header with the stage timeline (Stage 2 locked, "heavy processes incoming"), enemy cards with model, HP and speed bars, the Crystal Tower with the star rules, "Your CPUs" with model cards (Sniper greyed with a lock), blurred and dimmed map behind. Enter = Deploy.
- Themed: deployment cards (with models), the HUD (top bar, enemy bar with models, tower cards, Gantt, ready queue, PAUSED tag, Boss banner), stage complete, analysis, the one change, results (four tabs), KERNEL PANIC panel.
- Cloud intro fixed: the cloud placement is a pure function (`CampaignMapView.CloudPosition`) and every cloud, its whole size included, is off screen by `timings.cloudClearFraction` (0.8) of the opening, at any aspect from 4:3 to 21:9 (tested).
- HUD layout: enemy bar 270 wide (the map keeps > 85% of the width), queue 520, crystal row 280.
- Tests: `KernelSiegeCampaignThemeTests` (data file and refusals, every `T("key")` in the campaign code exists, Orbitron/Rajdhani character maps read from the font files cover every text, briefing layout and text fit at 1920x1080 and 1280x720, cut corners, intro clouds).
- Screenshots: run a player build with `-ksCampaignShots <folder>` (intro, briefing, deployment, HUD, stage end, analysis, change, results tabs, defeat).

### Mission select (Part B) - done
- Flow: Campaign card → clouds part over the key-art scene → mission select → PLAY MISSION → the camera flies down to the Mission 1 island while clouds close (any key or click skips) → the map's own cloud intro → briefing. Gameplay is unchanged.
- Key-art scene (`MissionSelectScene.cs`, data in `Assets/GameData/UI/mission_select_scene.json`, checked by `MissionSelectSceneData.cs`): built only from our models. A ledge of towers (Sentinel, Sniper, Carousel, T1 and T2) fires bolt streaks and a beam at the glowing spider Boss. Tanks, Carriers, Scouts and Swarm come out of the fog. Behind them: the data-city spires (kept below the islands, `city.top <= 0`), tier-1 towers as giant monuments, floating islands with mission beams, glass fog cards, data motes. It has its own layer (28), camera, lights and post volume. Fog is baked per model (no `RenderSettings.fog`). Idle loops: turret scan, breathing, bobbing, camera drift.
- Player-build lesson again: the glass cards, beams and bolts copy two shipped material assets (`Assets/Art/Materials/KeyArt/KA_Unlit_Alpha.mat`, `KA_Unlit_Additive.mat`, referenced by the art library). Without them the transparent Unlit variant is stripped and every card renders opaque. A self test checks they ship.
- Mission list `Assets/GameData/Missions/campaign_missions.json` (`CampaignCatalog.cs`): Mission 1 "Power On" playable (live thumbnail of its own map), Mission 2 "Kernel Core" locked until a Mission 1 win, then "coming soon", Mission 3 a classified silhouette. The details panel reads stages, enemies and towers from the mission file (Mission 1: Sentinel and Sniper only).
- Best result per mission (stars, fewest crystals lost, wins, plays) saved as JSON in `persistentDataPath/campaign_progress.json` (`CampaignProgress.cs`, written through a temp file; a broken file is ignored). Recorded once per finished run, in `ShowResults`.
- Screen layout `MissionSelectLayout.cs` + the `select` block and 26 texts in `campaign_ui.json`: glass cards left, details right, the middle open for the battle, Back / key hint on a dark glass strip / PLAY MISSION. Keys: arrows (or W/S), Enter, Esc; click a card to select it, double-click to play.
- Tests: `KernelSiegeMissionSelectTests` (mission list and refusals, progress save/load and best rules, scene file and refusals, every scene model exists, fly-down ends above Mission 1's island with the clouds closed, layout and text fit in the real fonts at 1920x1080 and 1280x720, details come from the mission file, Mission 2 status, shipped transparent materials).

## UPGRADE TIERS

**Status: models added, C# not written (plan below).** Branch `Hashad` (not pushed, nothing merged, `master`
untouched). The original models in `Assets/Art/Models/<Towers|Enemies>/` are **tier 1 and were not modified**
(byte-identical to `versions/v1_original`, same `.meta`/GUIDs). The new tiers are **new files** in
`Assets/Art/Models/Tiers/`, byte-identical copies of the saved versions (each checked against the LFS object of
its tag: `art-step2`, `art-step4`, `art-step9`). No image was put into `Assets/`.

**Tier files** (Unity names the imported root after the file, e.g. `Tower_Sentinel_T2`; the FBX root node
inside keeps the old name – no code may rely on the root's name)

| Model | T1 (first) | T2 | T3 |
|---|---|---|---|
| `Tower_Sentinel`, `_Sniper`, `_Finisher`, `_Guardian` | `Towers/Tower_<Name>` (original v1) | `Tiers/Towers/Tower_<Name>_T2` (`step2_cores`; first chosen `step1b_bold`, switched so T2 has a core) | `Tiers/Towers/Tower_<Name>_T3` (`step4_projectiles`) |
| `Tower_Carousel` | `Tiers/Towers/Tower_Carousel_T1` (`step9_carousel`) | `Tiers/Towers/Tower_Carousel_T2` (`step4_projectiles` = step 9b bombardier) | – |
| `Enemy_Swarm`, `_Scout`, `_Carrier`, `_Tank`, `_Boss` | `Enemies/Enemy_<Name>` (original v1) | `Tiers/Enemies/Enemy_<Name>_T2` (`step4_projectiles`) | – |

**Import settings:** `KernelSiegeModelPostprocessor` matches every path that starts with `Assets/Art/Models/`, so
`Tiers/` gets the same first-import settings as the originals (bake axis conversion, file scale 1, imported
normals, no cameras/lights/blend shapes/animation, materials via material description). **No change was
needed** to the postprocessor.
Checked after a Unity batch-mode import (6000.6.11f1): all 15 new `.fbx.meta` files are **identical to the
originals' `.meta` except the GUID** (towers vs the same tower, Carousel vs `Tower_Sentinel`, enemies vs the same
enemy); logic self tests in the same run: `PASS: 411 assertions …`.

**Anchor check** (`blender/tiers.py -- --anchors`; Unity positions, parent in brackets). Every name the C# reads
today exists in every tier: `TurretPivot`, `MuzzlePoint`, `Gyro`, `BarrelSpin` (Finisher), `VisualRoot`,
`HealthBarAnchor`, `LabelAnchor`, `Crystals`, Tank `TurretPivot`/`MuzzlePoint`, Carousel `ThrowArm`,
`Pip_1..5`, `Carousel_Core`. Parents are the same in every tier. **Names that do NOT exist in every tier** (the
saved versions were built before these existed, and tier 1 must not be changed):

| Name | Missing in | Present in | Consequence for code |
|---|---|---|---|
| `Sentinel_Core`, `Sniper_Core`, `Finisher_Core`, `Guardian_Core` | T1 (v1) | T2, T3 | a promotion T1 → T2 or T2 → T3 always finds a core to light up. In T2 (`step2_cores`) the cores' pivots are at their parent's origin (own-centre pivots came in step 9): drive their emission, do not scale them in place |
| `Crystals/Crystal_1..N`, `Crystals/CrystalHalo` (Carrier, Tank, Boss) | enemy T1 (v1: one crystal mesh) | enemy T2 | showing the whole `Crystals` group (today's code) works on both; "exactly `priority` crystals" works only on T2 |

Positions move between tiers (all are read by position at run time, as today):

| Model | `TurretPivot` y T1 / T2 / T3 | `MuzzlePoint` (x, y, z) T1 → T3 | Height T1 / T2 / T3 |
|---|---|---|---|
| Sentinel | 0.80 / 0.80 / 0.80 | (0, 0.99, 1.07) → (0, 1.035, 1.232) | 1.245 / 1.713 / 1.713 |
| Sniper | **1.20 / 1.42 / 1.42** | (0, 1.32, 1.38) → (0, 1.541, 1.705) | 1.555 / 1.739 / 1.739 |
| Finisher | 0.78 (all); `Gyro` 0.56 / 0.60 / 0.60; `BarrelSpin` z 0.38 → 0.462 | (0, 0.98, 1.04) → (0, 1.0, 1.342) | 1.220 / 1.418 / 1.418 |
| Guardian | 0.76 (all) | (0, 1.0, 0.9) → (0, 1.024, 1.023) | 1.500 / 1.805 / 1.805 |
| Carousel | 0.795 (both) | T1 (−0.143, 1.554, −0.132) left hand → T2 (0.24, 1.505, −0.08) right hand | 1.702 / 1.719 |
| Enemies | `VisualRoot` y Swarm 0.30→0.32, Scout 0.32→0.34, others same; `HealthBarAnchor` up 0.04–0.13 in T2 | Tank muzzle z 0.55 → 0.70 | – |

* Tallest tier tower on today's slot (+0.255): **Guardian T2/T3 2.06**, Sniper T2/T3 1.99 – the Guardian crown
  is 0.06 above the 2.0 that `KernelSiegeBoard.Build` frames (`tower + (0.8, 2, 0.8)`); see plan item 7.
* Carousel T1 throws with the robot's other hand than T2 (step 9 → 9b); `ThrowArm`/`MuzzlePoint` are found by
  name, so a swing works on both.

**Preview:** `ArtSource/previews_map/_Tiers.png` – one row per model, T1 → T2 → T3, each cell at the game camera
(`compare_map.py` camera with the M2 axis fix, Trial 1 zoom, 100 % in-game size, never scaled; all tiers of a
row share one camera centre so ground line and height compare).

**Tool:** `blender/tiers.py` (read-only on every FBX; the tier table `ROWS` lives here)
`blender -b --factory-startup --python tiers.py -- --anchors` (name/position report, `<temp>/ks_tiers_raw/anchors.json`),
`… -- --cells` (renders to `<temp>/ks_tiers_raw/`), then `python tiers.py` (writes `_Tiers.png`).

### Implemented: tower promotion T1 → T2 (second commit on `Hashad`)
* `GameRules.UpgradeThreshold = 10`. `Simulation/TowerPromotion.cs` (pure, read-only on replays): `CompletedTimeline(replay,
  towerId)` counts per frame the processes the tower destroyed – each process once, the first frame it is `Destroyed`,
  credited to the tower that fired the kill shot; `Escaped` never counts. `Tier(n)` = 2 from 10 on. A process that
  reached the vault and is destroyed there later still counts (it completed; single-tower modes have no `Escaped`).
* `KernelSiegeArt`: `SentinelT2 … GuardianT2` + `Tower(algorithm, tier)` (falls back to tier 1); `KernelSiegeArt.asset`
  rebuilt. `KernelSiegeGame.OnFrame` derives the tier from the frame index and calls
  `KernelSiegeBoard.SetTowerTier(tier, animate)` before `Show`: the new model takes the old position, root rotation,
  `TurretPivot` rotation and power state (`TowerView.CopyPoseFrom`). Going back (Restart, new **< Back** button /
  Left arrow, which replays silently to the previous frame) swaps back to tier 1 with no animation.
* Animation (only when the tier goes up during normal playback): glow flash ×4 → ×1 in 0.35 s, scale pop
  1 → 0.8 → 1.18 → 1 in 0.6 s, `<Tower>_Core` dark → ×5 → ×1 over 1.3 s (`TowerView`), a `FX_RangeRing` copy in the
  tower colour expanding 0.6 → 3.4 from the pad and fading (0.8 s) with a point-light flash, and the label
  **"PROMOTED: <Tower> Mk II"** rising and fading above the tower for 1.5 s. The queue panel shows
  "Completed n / 10".
* Not wired: KernelSiegeApp.cs / KernelSiegeWorld.cs (untouched), Carousel and tier 3, enemy tiers.
* Lab scenario **"Tower promotion (12 enemies)"**; self tests for counting, threshold, stepping back, campaign
  replays and unchanged metrics.

### C# plan for upgrade tiers (not implemented)

**Rule: upgrades are VISUAL ONLY.** Damage stays exactly 1 per turn, every tower keeps identical stats, and no
scheduler, `GameRules`, `SimulationModels`, `CampaignSimulator`, `ReplayFactory` or `SingleTowerReplay` reads a
tier. The tier is derived **from** the replay frame and only chooses a model, so WT/TAT/RT, throughput and every
Gantt chart stay the same with or without tiers.

1. **Art library** (`KernelSiegeArt.cs`): keep the existing fields as tier 1 (same GUIDs). Add
   `SentinelT2, SentinelT3, SniperT2, …, GuardianT3`, `CarouselT1, CarouselT2` (Carousel waits for Round Robin,
   FINAL item 3) and `SwarmT2 … BossT2`, with their paths in `EditorFill` (`Tiers/Towers/Tower_Sentinel_T2`, …).
   Add `Tower(SchedulingAlgorithm a, int tier)` and `Enemy(EnemyPreset type, int tier)`: return the highest
   existing tier ≤ `tier`, falling back to tier 1 if a field is empty (so a missing model never breaks a run).
   Re-run **Kernel Siege → Rebuild Art Library** after adding the fields.
2. **Tier rules** – a new pure static class, e.g. `Presentation/UpgradeTiers.cs` (no UnityEngine use):
   * `TowerTier(int completed)` = `completed >= 10 ? 3 : completed >= 5 ? 2 : 1` (thresholds as consts
     `TowerT2At = 5`, `TowerT3At = 10`). Carousel: `Min(…, 2)`.
   * `Completed(TurnSnapshot frame, int towerId)` = processes this tower finished up to this frame: an enemy
     with `Status == Destroyed` whose last hit came from `towerId` (single-tower board: every destroyed enemy).
     Escaped processes do not count (they have no completion time). Because it is computed from the frame, not
     accumulated, seeking backwards in the replay lowers the tier again.
   * `EnemyTier(int levelOrWave)`: Trials – `trial.Number` 1–2 → T1, 3–4 → T2; Defense Campaign – wave index
     (0-based) 0–1 → T1, ≥ 2 → T2; Wave Lab – T1 (or a toggle). One table so it is easy to retune.
3. **Tower swap** (`KernelSiegeBoard`): remember `towerAlgorithm`, `towerTier`. In `Show(frame, snap)` compute
   `TowerTier(Completed(frame, …))`; if it differs from `towerTier`, call `SwapTower(newTier, animate: !snap &&
   newTier > towerTier)`: spawn `art.Tower(alg, tier)` at the same anchor and rotation, copy the old
   `TurretPivot.rotation` to the new one (no snap in aim), copy the powered state, `Bind()`, re-apply
   `TintBolts`, destroy the old one. `SetTower` resets the tier to 1. `TowerView` already null-checks
   `Gyro`/`BarrelSpin`; `MuzzlePosition` is read per shot, so projectiles start at the new muzzle.
4. **Upgrade animation** (new `TowerUpgradeFx` on the new tower, ≈ 0.6 s, skipped when `snap`):
   * **Scale pop**: root scale 0.85 → 1.2 → 1.0 (ease-out-back), so the new silhouette visibly "grows in".
   * **Flash**: `TowerView` gets a `float boost = 1` multiplier on its `Glow` emission (`glowColor[i] * power *
     boost`); the fx sets `boost` to 4 and lets it fall to 1 over 0.4 s – this keeps today's idle dimming.
   * **Core lights up**: find `<Tower>_Core` (`TowerView.Find(tower, "Sentinel_Core")`, …; Carousel
     `Carousel_Core`) and drive its own material emission 0 → ×3 → ×1 over 0.6 s. Every tier ≥ 2 has a core.
   * Optional: one expanding `FX_RangeRing` at the base (scale 0.5 → 2, fade out), a short sound.
5. **Enemy tiers**: `KernelSiegeBoard.Build(…, int enemyTier = 1)` spawns `art.Enemy(type, enemyTier)`;
   `KernelSiegeGame.Trials.cs:82` passes `UpgradeTiers.EnemyTier(trial.Number)`, the campaign its wave index,
   the attract/lab views 1. `EnemyView.Bind` works unchanged on both tiers (it finds `VisualRoot`,
   `HealthBarAnchor`, `LabelAnchor`, `Crystals` in both). Enemy tier is fixed for a run (no mid-run swap).
6. **Self-tests** (`KernelSiegeSelfTests`, pure, no Unity objects): `TowerTier` 0/4 → 1, 5/9 → 2, 10/15 → 3;
   `Completed` on a hand-made frame (destroyed vs escaped vs alive); and an invariance check: the same wave
   through every scheduler gives the same metrics as before (the tier code takes no part in the simulation).
7. **Framing**: the tallest tier tower on the slot is 2.06 (Guardian T2/T3, as v2); the `+2` tower bounds in
   `KernelSiegeBoard.Build` miss it by 0.06 – optionally raise them to `+2.1`. The MAP ART worst case (Cluster
   pad + Guardian 2.59) is unchanged.
8. **Unity check after wiring**: swap at turn of the 5th / 10th completion, no pop when scrubbing, turret keeps
   its aim across the swap, Finisher gyro/gatling keep spinning on T2/T3, bolts start at the new muzzle,
   T3 cores light, health bars sit above the taller T2 enemies.

## MAP ART

**Status: finished (tag `art-map-final`), extended by M5/M5b/M6 (tags `art-map-m5`, `art-map-m5b`, `art-map-m6`).** Branch `map-art` (based on `art-final`, not pushed). Art only –
nothing was copied into `Assets/`, no C# was changed, the original/v2 scripts and `exports_v2` were not modified.
Everything is a model in `ArtSource/exports_map/`, a texture in `exports_map/Background/`, the level data
`ArtSource/maps/level1_power_on.json`, and preview images in `ArtSource/previews_map/`.

**Versions and tags** (each step: one commit, a local lightweight tag, a snapshot folder `ArtSource/versions/<name>/`
– git-ignored, re-create with `python versions_map.py save <name> --commit <tag>` – and a column in
`versions/_ChooseSheet.png`; the M5b rings share the v2 ring rows, so old and new rings sit side by side)

| Step | Version folder | Tag | Commit | Content |
|---|---|---|---|---|
| M1 | `map_m1_rocks` | `art-map-m1` | `cdc18b4` | 5 hex-basalt rocks + map tools |
| M1b | `map_m1b_rocks` | `art-map-m1b` | `2da08db` | rock polish: shade variation, branching veins with dots, base shards, natural tilt |
| M2 | `map_m2_road` | `art-map-m2` | `2921158` | road pieces (straight, corners L/R, merges L/R), 3 ground tiles, 3 island-edge cliff pieces; render mapping fix |
| M2b | `map_m2b_road` | `art-map-m2b` | `80e8e41` | less cyan: dimmer road borders (arrows stand out), ground lines/crack and cliff veins only hints; enemy check render |
| M3 | `map_m3_sky` | `art-map-m3` | `99e018c` | data sky: clouds L/M/S, data mote/streak, far island, server spire, `Sky_DataNight.png`; screen-space background placement |
| M3b | `map_m3b_sky` | `art-map-m3b` | `b39e5d8` | soft flat cloud banks, calmer layout (fewer banks, 4 dim streaks), navy `Fog_Vignette.png` over the far background |
| M4 | `map_m4_level1` | `art-map-m4` | `ad10a6b` | Level 1 "Power On": 16 × 10 island, 36-tile road, 7 platform spots, `maps/level1_power_on.json`, 4 renders + size report |
| final | – | `art-map-final` | `c5a1fee` | this section: models + anchors, JSON format, checklist, C# work list |
| M5 | `map_m5_platforms` | `art-map-m5` | `d941241` | wide platforms with a tintable `PadGlow` pad; Level 1 v2 (20 × 12, 46-tile road) with a closer pan camera + overview; `maps/level1_power_on_v2.json` |
| M5b | `map_m5b_rings` | `art-map-m5b` | `6dc3791` | dashed enemy rings (`FX/FX_EnemyRing`, `_Tank`, `_Boss`) so they never look like the tower pads |
| M6 | `map_m6_kernelcore` | `art-map-m6` | (tag) | Level 2 "Kernel Core": `DataVault_Core`, `SpawnPortal_Sealed`, 24 × 16 island, two gates/paths into the core, sealed gate C, 8 spots, `maps/level2_kernel_core.json` |

**All map models** (FBX, 1 unit = 1 Unity unit, front = Unity +Z, node rotations 0, same export settings as v2)

| Folder | Models | Origin / anchors |
|---|---|---|
| `Rocks/` | `Rock_Pillar`, `Rock_Cluster`, `Rock_Mesa` (M1 platforms); `Rock_Broken`, `Rock_Pebbles` (decoration); **M5:** `Platform_Pillar`, `Platform_Cluster`, `Platform_Mesa` | ground; M1 platforms have `SlotAnchor` (Pillar 0.562, Cluster 0.712, Mesa 0.512) = TowerSlot origin; M5 platforms have `BuildAnchor` on the pad (0.56 / 0.78 / 0.51) = tower origin, and the child `PadGlow` |
| `Road/` | `PathTile_Straight`, `PathTile_Corner_L/R`, `PathTile_Merge_L/R` | tile centre, top at 0 (place at `TileY` 0.04); in/out sides below |
| `Ground/` | `GroundTile_A/B/C` (2 × 2), `IslandEdge_Straight`, `IslandEdge_Straight_B`, `IslandEdge_Corner` | ground tile centre, top 0; edges: on the edge line / corner point at ground level |
| `FX/` (M5b) | `FX_EnemyRing`, `FX_EnemyRing_Tank`, `FX_EnemyRing_Boss` – dashed replacements of the v2 rings (same names) | ground centre, flat |
| `Structures/` (M6) | `DataVault_Core` (the v2 vault ×1.5 + plinth, 6 crystal pylons, beacon; 3.3 wide, 3.74 high), `SpawnPortal_Sealed` (SpawnPortal frame, closed door) | ground; core keeps `CoreCrystal`, `CoreRing`, `CrystalSlots/Crystal_01..20`, `CrystalCounterAnchor` (4.0); sealed gate has the child `SealDoor` and `SpawnPoint`, same size/rule as `SpawnPortal` |
| `Background/` | `Cloud_Large/Medium/Small`, `FX_DataMote`, `FX_DataStreak`, `BG_FarIsland`, `BG_ServerSpire`; textures `Sky_DataNight.png`, `Sky_DataNight_Panorama.png`, `Fog_Vignette.png`, `Fog_Vignette_Playback.png` | clouds/mote: centre; streak: head (front = +Z); far island: top centre; spire: foot |

Reused unchanged from `exports_v2/World/`: `SpawnPortal`, `DataVault`, `TowerSlot` (`BuildAnchor` +0.255), plus towers,
enemies and rings for the previews.

**Tools** (all in `ArtSource/blender/`, run from there)
* `build_map_assets.py` – map builder. Imports `build_kernel_siege_assets_v2.py` read-only (`ks.reset_scene`
  palette, `ks.P/E/ring_of`, `ks.finalize`, `ks.export_fbx`, preview renderer; `sys.dont_write_bytecode`
  so no `__pycache__`). Own `mat()` adds map materials to `ks.MATS`. Registry `MAP_ASSETS`
  (name, function, folder). Writes `exports_map/<Rocks|Road|Ground|Background>/`, `previews_map/`,
  `KernelSiege_Map.blend`; prints height, footprint and `SlotAnchor` z per model. A full build re-exports
  every model (only the FBX timestamp changes): `git checkout --` the folders/previews a step did not change
  before committing it.
  `blender -b --factory-startup --python build_map_assets.py [-- --no-render] [-- --only NAME]`
* `compare_map.py` (Blender) – game-camera helpers copied from `compare_v2.py` (unity_forward,
  unity_to_blender, `game_ortho_size`, `game_camera()`), `find(name)` looks in exports_map then
  exports_v2. Modes: `--cells <versions/name>` (map folders; scaled cells get a `.scaled` marker),
  `--rocks-game`, `--platform-demo` (rock + TowerSlot on `SlotAnchor` + tower on `BuildAnchor`,
  prints the tallest point), `--road-top` (road pieces from above at rotation 0), `--road-game` (test layout +
  pieces lineup at the game camera, transparent background). Helpers `place(name, unity_pos, unity_yaw)`,
  `tile_yaw(dir_in)` (the board rule); M3: `background_layout(island, look_at, ortho_size)`, `sky_backdrop()`,
  `--sky-game`. Raw renders → `<temp>/ks_map_raw/`.
* `level_map.py` (Blender, M4) – the Level 1 definition; `-- --json --sizes --game --top --hero --occlusion`.
* `make_sky.py` (Pillow) – `Sky_DataNight*.png`, `Fog_Vignette*.png`.
* `compose_map.py` (Pillow) – builds `previews_map/_GameCamera_Rocks.png`, `_Platform_CloseUp.png`,
  `_GameCamera_Platforms.png`, `_Road_TopDown.png`, `_GameCamera_RoadLayout.png`, `_GameCamera_RoadPieces.png`,
  `_Sky_*.png`, `_Level1_*.png`, `_ContactSheet.png` (`on_sky()` / `stack()` put transparent renders on the sky).
* `versions_map.py` – `save <name> --commit <tag>` (snapshots exports_map + previews_map via
  `versions_v2.save`) and `sheet` (renders v2 + map cells, writes `versions/_ChooseSheet.png`,
  "scaled" label on scaled cells).
* **Axis mapping (fixed in M2, `compare_map.py` only):** Unity (x, y, z) = Blender (x, z, y) for the exported
  models. `compare_v2.py` (not modified) and so all v2 renders and the M1 renders before M2 used Unity +X =
  Blender −X with a mirrored camera: layouts looked right, but **every model appeared mirrored in its own X**.
  Proof: the exported PathTile arrow points to Blender −X, and `KernelSiegeBoard.cs:86` needs it to be Unity
  local −X; Unity's FBX import never mirrors. M2 re-rendered `_GameCamera_Rocks/_Platforms/_Platform_CloseUp`.
  Older choose-sheet cells (all v2 columns, `map_m1*`) are still the mirrored renders (cached, not overwritten).
  A consequence to check in Unity: the Carousel bombardier was called "right-handed" from mirrored renders.
* Useful facts: Blender's 6-sided `cyl` has its **corners** at 30°, 90°…; `column()` turns it by 30°, so
  faces are at 30°, 90°… (`face(i)`). Delete raw renders with `rm -f "${RAW:?}"/*.png` (safe form).

**Rocks** (`exports_map/Rocks/`, origin on the ground, front Unity +Z)

| Model | Top / height | Footprint | Anchor | Use |
|---|---|---|---|---|
| `Rock_Pillar` | 0.562 | 2.00 × 2.09 | `SlotAnchor` z 0.562 | compact platform |
| `Rock_Cluster` | 0.712 | 2.98 × 2.44 | `SlotAnchor` z 0.712 | platform, tallest |
| `Rock_Mesa` | 0.512 (lower step 0.24) | 2.68 × 2.45 | `SlotAnchor` z 0.512 | big platform |
| `Rock_Broken` | 0.798 | 1.17 × 0.77 | – | decoration |
| `Rock_Pebbles` | 0.122 | 0.90 × 0.83 | – | decoration |

`SlotAnchor` = where the existing `TowerSlot` origin goes (its `BuildAnchor` is +0.255 above).
Materials: `KS_Rock_Slate/Slate2/Slate3/SlateTop/SlateDark`, `KS_Glow_Vein` (dim cyan, 1.6),
`KS_Glow_Shard` (dim cyan, 1.3). **Tallest point** tower-on-rock: **2.777** = Cluster + slot + Guardian
(corrected in M4 – M1 said Cluster + Sniper 2.706, comparing only three pairs) → the board framing
(`towerPos + 2.0` in `KernelSiegeBoard.Build`) must grow by about **+0.8**.

**Road pieces** (`exports_map/Road/`, 1 × 1, top at 0, place at `TileY` 0.04 like today; darker than the ground)

| Model | Rotation 0: in → out (Unity local) | Notes |
|---|---|---|
| `PathTile_Straight` | +X → −X | today's PathTile design (arrow = local −X), new darker `KS_Road_Slab/Plate` |
| `PathTile_Corner_L` | +X → −Z | left turn; slab follows the curve (outer tile corner open, ground shows) |
| `PathTile_Corner_R` | +X → +Z | right turn |
| `PathTile_Merge_L` | +X and −Z → −X | main road straight through, branch joins from the left |
| `PathTile_Merge_R` | +X and +Z → −X | branch joins from the right |

* Arrows are directional, so corners and merges come as mirrored L/R pairs (no negative scale needed).
* **Rule for C#**: rotation = `LookRotation(dirIn) * Euler(0, 90, 0)` for every piece (`dirIn` = direction
  travelled into the tile; for a merge, the main road's). Corner: `Cross(dirIn, dirOut).y < 0` → `_L`, `> 0` → `_R`.
  Merge: the branch's travel direction `b` → `Cross(dirIn, -b).y < 0` → `_L` (branch arrives from the left).
* Materials: `KS_Road_Slab`, `KS_Road_Plate`; arrows `KS_Glow_CyanDim` (1.2, as today); borders (M2b)
  `KS_Glow_RoadEdge` (dark teal base, emission 0.36 – clearly below the arrows, does not clip to full cyan).
* **M2b glow budget** – the road is the main cyan element. Ground circuit lines and the crack use
  `KS_Glow_GroundHint` (slate base, emission 0.09), cliff veins and the rim shards `KS_Glow_CliffVein`
  (0.14). The rocks keep `KS_Glow_Vein` / `KS_Glow_Shard` (`vein()`/`shards()` now take a material).
  Check: `_GameCamera_RoadEnemy2x.png` – a Scout with the E1 ring (blue, closest to cyan) still stands out.

**Ground and island edge** (`exports_map/Ground/`)

| Model | Size | Notes |
|---|---|---|
| `GroundTile_A/B/C` | 1.98 × 1.98 × 0.4, top 0 | like today's GroundTile (2 × 2 grid, any 90° turn). A: faint traces; B: hex basalt pavers + trace; C: crack with a dim vein, tiny stones. Materials `KS_Ground_Slate/Slate2/Slate3`, `KS_Glow_GroundTrace` (fainter than the road) |
| `IslandEdge_Straight`, `_Straight_B` | 2 long, hangs to −3.0 | origin = middle of the edge line on the ground surface; rotation 0: island on −Z, cliff faces +Z. Rim columns up to +0.12 |
| `IslandEdge_Corner` | ≈ 1.1 × 1.1, hangs to −3.0 | origin = the island's corner point; rotation 0 = the island's +X/+Z corner |

* Edge rotations: +Z edge 0°, +X edge 90°, −Z edge 180°, −X edge 270°; corners (+X,+Z) 0°, (+X,−Z) 90°,
  (−X,−Z) 180°, (−X,+Z) 270°. Ground tiles centred on even coordinates → island edges at odd coordinates.
* Renders: `_Road_TopDown.png` (entry/exit per piece), `_GameCamera_RoadLayout.png` (test island 10 × 6 with a
  right corner, a merge and a left corner, cliffs, a platform), `_GameCamera_RoadPieces.png`.

**Data sky** (`exports_map/Background/`) – dark and calm, navy → muted teal, no purple

| Model | Size | Origin / notes |
|---|---|---|
| `Cloud_Large`, `Cloud_Medium`, `Cloud_Small` | 11.7 × 6.6 × 0.6, 6.7 × 3.8 × 0.4, 3.1 × 2.4 × 0.3 | centre of the cloud (drift/turn in place). **M3b:** wide flat banks of smooth-shaded overlapping puffs; `KS_Cloud_Bank` (dark navy), `KS_Cloud_BankTop` (barely lighter top), thin `KS_Cloud_BankRim` (teal emission 0.2) on the steep upper sides. (M3's faceted `KS_Cloud_Body/Top/Rim` stay in the palette, unused) |
| `FX_DataMote` | 0.12 | centre; `KS_Glow_Data` (0.85) |
| `FX_DataStreak` | 0.78 long | origin at the head, head = Unity +Z → `LookRotation(drift)`; M3b: dimmer head `KS_Glow_DataStreak` (0.55), tail fades (`KS_Glow_DataTail/Tail2`) |
| `BG_FarIsland` | 5.8 × 4.0, 5 deep | centre of its top surface; `KS_Far_Body/Top`, two tiny `KS_Glow_FarLight` pylons |
| `BG_ServerSpire` | 1.3 wide, 10.5 high | foot; tapering shaft, lit window dots, beacon |
| `Sky_DataNight.png` | 1920 × 1080 | camera background (screen quad): navy top → teal horizon at 78 % height, faint perspective grid below. `Sky_DataNight_Panorama.png` (2048 × 1024, horizon on the middle row) for a Panoramic skybox. Made by `blender/make_sky.py` (Pillow) |
| `Fog_Vignette.png` (M3b) | 1920 × 1080 RGBA | navy fog (5, 8, 18): clear around the screen centre, up to 90 % in the corners and towards the bottom. Draw it over the **far** background only, under the island (see layer order) |

* **What the game camera sees around the island** (today's board zoom, ortho size 7.65 = 70.6 px/unit, M2b test
  island 10 × 6): ≈ 8 units (560 px) free left and right, 3.5 (250 px) above, 2.0 (140 px) below. Looking
  down at 48°, the frame at height −6.5 spans x −20…14, z −11…21: the background is a cloud **floor** seen from
  above, not a horizon. In an orthographic view distance does not shrink things, so "far" elements are made
  far by being **small and dark** (far islands ×0.28–0.42, spires ×0.38–0.55).
* **Placement** (`compare_map.background_layout(island, centre, size)`, reused by M4 and exported to JSON):
  works in screen space – a jittered 3.3-unit grid over the frame + 3 units margin, converted to world
  points at a layer height. Skipped where hidden behind the island; within 2.6 screen units of the island:
  `Cloud_Medium/Small` at y −3.3 (the cliff tips, down to −3.0, fall into them); elsewhere 50 % filled with
  `Cloud_Large/Medium` at −6.5 or −9.5 (gaps show the sky). Far islands at −15 and spire clusters (feet
  at −30) in three screen corners, where the clouds are thinned so they show through. ~20 motes + ~13
  streaks between −1.5 and −6, never over the island, streaks drifting towards +X.
* **M3b layout:** a coarser 5.2-unit grid, 72 % filled, banks turned roughly along the drift direction (+X ±20°) so
  they read as one soft sea; ~12 motes and only 4 dim streaks. Each placement has a group: **near** = the banks
  within 2.2 screen units of the island at y −3.3 (the cliffs fall into them), **far** = everything else.
* **Layer order** (what the renders do, and the suggested Unity set-up): (1) sky backdrop + far group, (2)
  `Fog_Vignette.png` as a screen overlay, (3) the island, board, enemies and the near group on top – e.g. a
  background camera (depth −1) that draws the far layer and the fog quad, and the board camera clearing depth only.
* Renders: `_Sky_Alone.png`, `_Sky_GameCamera_Island.png`, `_Sky_Overview.png` (×2.2 zoom-out without fog:
  the layout reaches past the frame on every side).
* Lighting note: the game's Trilight ambient (`KernelSiegeBoard.cs:55`, sky 0.32/0.38/0.52) lights the
  dark clouds about as much as these renders do; matte dark materials still keep a slight grey sheen
  (metallic workflow, fixed 4 % reflectance). If the sky looks too light in Unity, use navy fog
  (≈ `Camera.backgroundColor`) or a darker ambient for the background – a C# setting, not art.

**Level 1 "Power On"** (Episode 1 "Boot Sequence") – `blender/level_map.py`, data `ArtSource/maps/level1_power_on.json`

* Island 16 × 10 tiles (cells x 0..15, z 0..9; rectangle x −0.5..15.5, z −0.5..9.5), 40 ground tiles (2 × 2),
  30 island-edge pieces. Road **36 tiles** (Straight + 5 corners) winding in three columns along Z:
  gate (1, 8.15) top-left on screen → down column x = 1 → first curve along z = 0 → up column x = 6 → second
  curve along z = 9 → down column x = 11 → short +X run into the vault (13.55, 1) bottom-right on screen.
  Why columns: the camera hides ≈ 0.9 × height of ground towards +Z/−X behind anything tall, so platforms
  between columns have open ground behind them; the last +X run keeps the vault from standing in front of
  the last tiles.
* **7 platform spots** (rock clearance to the road ≥ 0.14): 1 Pillar near the gate; **2 Cluster** inside the first
  curve and **3 Mesa** inside the second curve (each reaches 14 road tiles within 3.5 units: two columns + the
  turn); 4 Pillar between columns 2 and 3; 5, 6 Pillars beside column 3 (4 tiles each); 7 Pillar near the
  vault. Decorations: 2 `Rock_Broken`, 4 `Rock_Pebbles`, never on the road or in front of a platform.
* Preview only: towers Sentinel (1, 7), Finisher (2), Carousel (3), Guardian (4), Sniper (5), spot 6 empty;
  8 enemies (Swarm ×2, Scout ×2, Carrier ×2, Tank, Boss) at `EnemyPosition` lanes with tinted rings.
* Renders: `_Level1_GameCamera.png` (1920 × 1080, `KernelSiegeBoard.Frame` with the Playback focus, bounds =
  island × y −1.0..tallest), `_Level1_TopDown.png` (grid, coordinates, road order 0–35, spots, gate/vault),
  `_Level1_Hero.png` (perspective: first curve in front, column 1 rising to the gate), `_Level1_Occlusion.png`.
* **Size report:** ortho size **12.99** vs **7.65** for today's Trial 1 board → **×1.70 zoomed out** (8.85 if the
  board had the whole screen). At 1920 × 1080: **Scout ≈ 38–41 px** on screen (body 0.58 = 24 px across;
  ≈ 65–69 px today), **Swarm ≈ 29 px** (body 0.50 = 21 px; ≈ 49 px today). Readable but small – see the
  camera zoom/pan item in the C# list. **Tallest point** in the preview 2.622 (spot 4 Pillar + Guardian);
  **worst case 2.777** = Cluster + slot + Guardian (Guardian's crown, 1.81, is the tallest tower – M1's 2.706
  only compared three pairs).
* **Occlusion check** (ray casts from 49 points per road tile and the 3 enemy lanes towards the game camera):
  with the preview towers 34 of 36 tiles fully visible – tile 0 has 2 % (one edge sample) under the spot-1
  Sentinel's barrel, tile 35 6 % (one lane sample) under the vault body; with the **tallest tower on all 7
  platforms** 35 of 36 fully visible, only the same 6 % at the vault mouth. No rock, decoration or platform
  hides the road.
* Fog: `Fog_Vignette_Playback.png` = the M3b fog centred on the Playback focus (where the island sits).

**Unity test checklist** (nothing here was checked in Unity; renders only)
* Check the Carousel bombardier's throwing hand in game; mirror `ThrowArm` if he is left-handed.
* Road arrows point the way enemies walk on every piece (straight, corners, merges).
* With bloom/ACES: arrows still brighter than the road borders; ground lines and cliff veins stay faint.
* Data sky: clouds stay darker than the island, data motes do not look like projectiles or enemy glows.
* Level 1: corners turn the right way with the `dir_in` rule; enemies (≈ 29–41 px) stay readable, with zoom.
* Fog overlay sits under the island (not over it) and lines up with the Playback focus.
* Imported map FBX get the usual `KernelSiegeModelPostprocessor` settings (bake axis conversion).
* M6: two gates and the core read at the closer camera; the sealed gate C does not look like an open portal.
* M5b: the dashed rings stay readable with bloom (dashes do not blur into a solid circle at 60 px).
* M5: `PadGlow` is its own renderer and the tint reaches it (and not the rock); tinted pads stay below the
  road arrows in brightness with bloom.

**M5 – wide platforms and Level 1 v2** (`blender/level_map_v2.py`, data `ArtSource/maps/level1_power_on_v2.json`;
the M4 level and its JSON are kept unchanged)

| Model | Footprint | Pad (hex corner radius / across flats) | Pad top = `BuildAnchor` |
|---|---|---|---|
| `Platform_Pillar` | 2.67 × 2.76 | 1.25 / 2.17 | 0.56 |
| `Platform_Cluster` | 2.81 × 2.86 (+ three lower outer columns) | 1.30 / 2.25 | 0.78 |
| `Platform_Mesa` | 2.98 × 2.62 (low step 0.2 + pillar) | 1.25 / 2.17 | 0.51 |

* Same hex-basalt style as M1 (shaded columns, dim veins, base shards). The pad = dark `KS_Pad_Plate` + darker
  `KS_Pad_Inset` + the separate child **`PadGlow`** (border band, inner ring around the tower base, six corner
  ticks) with **`KS_Glow_Pad`** – neutral white, dim (base 0.2, emission 0.18) for an empty pad. A tower base
  (1.43) leaves ≈ 0.37–0.4 of free pad on every flat side. Towers stand **on the pad** (`BuildAnchor`); no
  `TowerSlot` is needed.
* **Tint** (Unity, `MaterialPropertyBlock` on `PadGlow`): `_BaseColor` = tower colour × 0.5, `_EmissionColor` =
  tower colour × 1.6, tower colours = the v2 glow colours (Sentinel 0, 0.06, 1 · Sniper 0, 1, 0.04 · Finisher
  1, 0.05, 0 · Guardian 1, 0.5, 0 · Carousel 1, 0.92, 0.78 – linear). Renders: `_Pads_Tinted_CloseUp.png`,
  `_Pads_Tinted_GameCamera.png` (all 5 colours with their towers + one empty pad).
* **Level 1 v2:** island 20 × 12 (x −0.5..19.5, z −0.5..11.5), road **46 tiles** in three columns (gate (1, 11.15)
  top-left → x = 1 down → bottom turn → x = 7 up → top turn → x = 13 down → +X run → vault (16.55, 1)).
  7 spots, ≥ 0.51 from the road (M4: 0.14): 1 Pillar near the gate, **2 Cluster** inside the first curve,
  3 Pillar between columns 1–2, **4 Mesa** inside the second curve, 5 Pillar between columns 2–3,
  6 Pillar beside column 3, **7 Cluster** near the vault. Preview: towers on 1–5 and 7 (all 5 types), spot 6 empty,
  8 enemies with rings.
* **Cameras** (Playback focus): **start/closer camera** ortho **6.26** – 65 % of the island inside the focus,
  the rest by panning (`_Level1v2_GameCamera_Close.png`); **overview** = `Frame()` fit, ortho **15.37** – the
  zoom-out limit (`_Level1v2_Overview.png`). For comparison: M4 12.99, today's board 7.65.
* **Sizes at 1920 × 1080:** closer camera **Scout ≈ 79–85 px**, **Swarm ≈ 60–61 px** on screen (bodies 50 / 43 px
  across); overview Scout ≈ 32–34 px, Swarm ≈ 25 px.
* **Tallest point** (no slot any more): preview 2.49 (spot 7 Cluster + Sentinel), worst case **2.59**
  (Cluster pad + Guardian).
* **Occlusion** (`_Level1v2_Occlusion.png`, same ray casts as M4): preview towers – 43 of 46 tiles fully
  visible; tiles 20 and 21 2 % each (one edge sample under the spot-5 Sniper's long barrel), tile 45 6 % (vault
  body); tallest tower on all 7 platforms – 45 of 46, only the 6 % at the vault mouth. No platform or
  decoration hides the road.
* Top-down: `_Level1v2_TopDown.png` (grid, coordinates, road order 0–45, spots, gate/vault).
* JSON v2 (`"format": "kernel-siege-level/2"`): like v1, plus `platforms[].build_anchor_y` (instead of
  slot anchors), `pad_tint`, and `camera.start` / `camera.overview` / `camera.zoom_limits` / `camera.pan_clamp`.

**M5b – dashed enemy rings** (`exports_map/FX/`; the v2 rings in `exports_v2/FX/` are untouched)
* Problem: rings use the Gantt palette, pads the tower colours – e.g. the Boss's yellow ring (E7) looked like
  the Guardian's gold pad. Fix by **style**, not colour: rings are now **thin, round and made of separate
  dashes**, pads stay **thick, solid hexagons**.
* `FX_EnemyRing` (0.26, 8 dashes), `FX_EnemyRing_Tank` (0.90, 18), `FX_EnemyRing_Boss` (1.50, 28); band 0.026,
  0.012 high, origin at the ground centre. Same names, mesh names (`EnemyRing_Mesh`, …) and the same neutral
  `KS_EnemyRing` material as v2, so the tint code planned for v2 works unchanged; the 0.26 ring still fits
  three enemies per tile (0.27 apart).
* Renders: `_Rings_Dashed_Close.png` (Level 1 v2 closer camera; enemies beside towers of the same colour:
  yellow Boss / Guardian, blue Scouts / Sentinels, red Tank + Carrier and orange Swarm / Finisher, green
  Carrier + Swarm / Sniper), `_Rings_Dashed_Zoom.png` (2× on the Boss beside the Guardian).
* Swap: copy `exports_map/FX/FX_EnemyRing*.fbx` over `Assets/Art/Models/FX/` instead of the v2 ones (keep the
  `.meta`), no code change.

**M6 – Level 2 "Kernel Core"** (`blender/level_map_l2.py`, data `ArtSource/maps/level2_kernel_core.json`)
* Island **24 × 16** (x −0.5..23.5, z −0.5..15.5). **`DataVault_Core`** in the centre at (11.5, 7). Two open
  gates on opposite edges, each with its own winding road (column shape, as Level 1) converging on the core:
  **gate A** on the left edge (−0.15, 12) → **path A, 24 tiles** (down x = 2, along z = 2, up x = 7, along z = 7)
  into the core from the left; **gate B** on the right edge (22.95, 2) → **path B, 23 tiles** (up x = 20,
  along z = 12, down x = 15) into the core from the right. Both paths end 2.5 before the core centre.
  **Gate C** (`SpawnPortal_Sealed`) stands closed on the far edge (11.5, 15) for Level 3 (no road yet).
* Gate B is 1.95 (not 1.15) behind its first tile: the camera looks from +X/−Z, so a gate on the right edge
  stands in front of its road; at 1.95 it hides nothing (ray-cast check). The JSON stores each gate position.
* **8 platform spots** (M5 wide pads, ≥ 0.41 from any road): 1 Pillar near gate A, **2 Cluster** inside path A's
  U-turn, 3 Pillar near gate B, **4 Cluster** inside path B's U-turn, **5, 6 Mesa** north of the core (NW/NE),
  7, 8 Pillars south of the core (SW/SE). Preview: towers on 1, 2, 4, 5, 6, 8 (all 5 types), 3 and 7 empty;
  4 enemies per path with dashed rings.
* **Cameras** (Playback focus): closer start camera ortho **7.80** (65 % of the island in the focus; gate A is
  reached by panning) – `_Level2_GameCamera_Close.png`; overview ortho **19.63** (zoom-out limit) –
  `_Level2_Overview.png`. Sizes at 1920 × 1080: close **Scout ≈ 63–68 px, Swarm ≈ 48–49 px**; overview Scout
  ≈ 25–27 px, Swarm ≈ 19 px. Tallest point 3.74 (the core); towers at most 2.59 (Cluster pad + Guardian).
* **Occlusion** (`_Level2_Occlusion.png`, both paths): with the **tallest tower on all 8 platforms no road
  tile is hidden at all** (the core and gate B included); with the preview towers one edge of A7 (2, 6) is
  8 % under the spot-2 Finisher's gatling barrels pointing over the road (enemy lanes clear; turrets turn in
  game). Top-down: `_Level2_TopDown.png` (grid, A0–A23 / B0–B22 in order, gates, core, spots).
* JSON `"format": "kernel-siege-level/3"`: like v2, but `paths[]` (one waypoint list per gate, `ends_at: core`),
  `gates[]` (`id`, `model`, `state` open/sealed, `path`, `position`, `yaw`, `distance_to_first_tile`; gate C:
  `opens: Level 3`, `open_by`, `future_path`), `core` (model, position, height, rule, children), platforms with
  `reach_tiles_within_3_5` per path.

**Level JSON format** (`ArtSource/maps/level1_power_on.json`, `"format": "kernel-siege-level/1"`)

| Key | Content |
|---|---|
| `level` | episode 1 "Boot Sequence", level 1 "Power On", id |
| `coordinates` | x = Unity +X, z = Unity +Z, 1 tile = 1 unit, tile (x, z) centred on world (x, 0, z), yaw = Unity degrees about +Y |
| `grid` | `width` 16, `height` 10, cell ranges, `island_rect` (x −0.5..15.5, z −0.5..9.5) |
| `road` | `length`, `tile_y` 0.04, `placement_rule`, `enemy_lanes`, `waypoints[]`: `i` (0 = gate end), `x`, `z`, `dir_in`, `dir_out`, `piece`, `yaw` |
| `gate`, `vault` | model, position, yaw, the board rule used (gate = first − dir × 1.15; vault = last + dir × 1.55) |
| `platforms[]` | `spot` 1–7, `rock`, `position`, `yaw`, `slot_anchor_y`, `build_anchor_y`, `role`, `reach_tiles_within_3_5` (indicator), `road_clearance` |
| `decorations[]`, `ground[]`, `island_edges[]` | model, position, yaw (decorations also `scale`) |
| `camera` | rotation (48, −32, 0), ortho size 12.99, look-at, position, framing bounds, today's size 7.65 |
| `background` | sky texture, fog overlay, layer order, drift hint, `placed_for` (look-at + size), `items[]`: model, position, yaw, scale, `group` near/far |
| `preview_only` | the towers and enemies of the renders (not level data) |
| `checks` | tallest point (preview 2.622, worst case 2.777), minimum road clearance 0.14 |

**C# work needed (not implemented)**
1. **Build levels from the JSON** (a `LevelLayout` loader, e.g. a `TextAsset`; copy the new FBX into
   `Assets/Art/Models/Map/...` and add `KernelSiegeArt` fields/paths for them):
   * Road: `points` = waypoints, `dirs` from consecutive points; spawn `piece` at (x, `TileY`, z) with `yaw`.
     **Corners need `dir_in`** – today's `LookRotation(dirs[i]) * Euler(0, 90, 0)` uses the direction *out* of
     the tile (fine for straights only). `PathLength` = waypoints − 1; `EnemyPosition` lanes unchanged.
   * Gate and vault from the JSON (same rules as today); ground tiles and island edges from the JSON
     instead of `BuildGround`'s grid; decorations from the JSON instead of the random `Deco_Rocks`/`Deco_Pylon`.
   * Platforms: spawn the rock, the `TowerSlot` on its `SlotAnchor`, a tower on the slot's `BuildAnchor`;
     the player picks 5–6 of the 7 spots (UI + rules). Tower reach per spot needs a real rule (today
     `CampaignSimulator` maps `SlotIndex` to a path centre); the JSON's `reach_tiles_within_3_5` is only a hint.
2. **Camera framing for raised towers:** bounds = island rectangle × y −1.0..tallest point (2.78 worst case)
   instead of path points + `towerPos + 2.0`; `Frame()` itself is unchanged (Level 1: ortho size ≈ 13.0).
3. **Camera zoom and pan** (Level 1 is ×1.70 further out than today's board: Swarm ≈ 29 px, Scout ≈ 38 px):
   mouse wheel → `orthographicSize` between ≈ 0.5 × and 1 × the framed size; drag → move the look-at point in the
   camera's right/up plane; clamp both so the island always covers the Focus rectangle; pause the automatic
   `Frame()` lerp while the player controls the view; a "reset view" key/button. Keep `ScreenPoint` for labels.
4. **Background:** a background camera (depth −1, Background layer) that draws the sky (`Sky_DataNight.png` on a
   screen quad, or the panorama as a skybox), the **far** items and `Fog_Vignette_Playback.png` (unlit, alpha
   blended) on top; the board camera clears depth only and draws the island, the board and the **near**
   clouds. Spawn the items from the JSON (they were placed for the JSON camera; re-run the placement idea if
   the zoom changes a lot). Drift clouds, motes and streaks slowly along +X (≈ 0.05–0.1 units/s, small
   per-item variation), wrap them past the frame + 3 units; streaks face their drift (`LookRotation`).
   If the clouds look too light under the Trilight ambient, add navy fog or a darker background ambient.
5. **Pad tinting (M5):** when a tower is built on a spot, set a `MaterialPropertyBlock` on the platform's
   `PadGlow` renderer (`_BaseColor` = tower colour × 0.5, `_EmissionColor` = tower colour × 1.6, see
   `pad_tint` in the v2 JSON); clear it when the tower is removed (dim neutral = free spot). Optional: pulse it
   while the tower fires, or brighten it on hover/selection. M5 platforms need no `TowerSlot`: the tower goes
   on the platform's `BuildAnchor`.
6. **Pan/zoom for the bigger map (M5):** start at `camera.start` (ortho 6.26 for v2), zoom with the mouse wheel
   between `zoom_limits` (≈ 4.7 … 15.4 = the overview fit), drag to pan in the camera's right/up plane; clamp
   the look-at so the Focus rectangle never shows more than ≈ 2 units beyond the island rectangle (project the
   island corners like `Frame()` and limit the offset per axis); smooth with the existing `Frame()` lerp. The
   background items are placed for the overview, so they cover every pan position.
7. **Multiple paths (M6):** read `paths[]`; each path has its own `points`/`dirs`, tiles and lanes;
   `EnemyPosition(id, tile)` becomes `EnemyPosition(path, id, tile)`; all paths end at the core (`core.position`,
   offset 2.5; the vault crystals/theft logic stays on the core).
8. **Enemies assigned to a gate (M6):** each process/enemy gets a `gate` (e.g. round-robin, by type, or from
   the level/wave data); it spawns at that gate's `SpawnPoint` and walks that gate's path. The schedulers are
   unchanged – only where an enemy appears and walks.
9. **Gates that open mid-level (M6):** a gate with `state: sealed` shows `SpawnPortal_Sealed`; on an event
   (turn number or wave) hide `SealDoor` / swap in `SpawnPortal`, add its path, and start assigning enemies to it
   (Level 3 adds path C from gate C).
10. **Towers target by range (M6):** with several paths, a tower can no longer use one path-index window
   (`CampaignSimulator` maps `SlotIndex` to a path centre). Give every tower a world-space range from its
   platform; an enemy is in range when its world position (on any path) is within it. The JSON
   `reach_tiles_within_3_5` per path is a hint for tuning the range, not the rule.
11. Still open from the v2 FINAL list below: enemy rings, per-tower projectiles, the Carousel / Round Robin
   tower, `FX_Bomb`, the throw-arm swing.

---

## FINAL (tag `art-final`)

**Chosen version: `step4_projectiles` (tag `art-step4`, commit `fd228fa`) for every model.**
`ArtSource/exports_v2/` is the final set: all 28 FBX files are byte-identical to
`versions/step4_projectiles/`. Nothing has been copied into `Assets/` yet.

### Replacements – 19 models (swap by overwriting the `.fbx`, keep the existing `.meta`)

| Folder | Models | Changed in v2? |
|---|---|---|
| `Towers/` | `Tower_Sentinel`, `Tower_Sniper`, `Tower_Finisher`, `Tower_Guardian` | Yes – new bases, silhouettes, colours, `<Tower>_Core` |
| `Enemies/` | `Enemy_Swarm`, `Enemy_Scout`, `Enemy_Carrier`, `Enemy_Tank`, `Enemy_Boss` | Yes – readability, colours, `Crystal_1..N` |
| `World/` | `DataVault`, `SpawnPortal`, `TowerSlot`, `PathTile`, `GroundTile`, `Deco_Rocks`, `Deco_Pylon` | No (re-exported, same design) |
| `Items/` | `Crystal` | No |
| `FX/` | `FX_Bolt`, `FX_RangeRing` | No |

These work with today's code: all names, anchors and pivots the C# uses are kept (only the Sniper's
`TurretPivot` is higher and the Finisher's `Gyro` moved – both are read by position). Swap steps:
"Final swap, step by step" below.

### New – 9 models (copy in as new files; need C# work before they appear in the game)

| Folder | Models |
|---|---|
| `Towers/` | `Tower_Carousel` (Round Robin) |
| `FX/` | `FX_Bomb`, `FX_Bolt_Sentinel`, `FX_Beam_Sniper`, `FX_Tracer_Finisher`, `FX_Shard_Guardian`, `FX_EnemyRing`, `FX_EnemyRing_Tank`, `FX_EnemyRing_Boss` |

### C# work needed to use the new models (not implemented)

1. **Enemy rings tinted per enemy colour**
   * `KernelSiegeArt.cs`: add fields `EnemyRing`, `EnemyRingTank`, `EnemyRingBoss` and their paths in
     `EditorFill` (`FX/FX_EnemyRing`, `FX/FX_EnemyRing_Tank`, `FX/FX_EnemyRing_Boss`); add
     `Ring(EnemyPreset)`: Swarm/Scout/Carrier → `EnemyRing`, Tank → `EnemyRingTank`, Boss → `EnemyRingBoss`.
   * `KernelSiegeBoard.Build`: for each enemy, spawn `art.Ring(EnemyCatalog.Classify(p))`.
     Tint it with `KsColors.Enemy(p.Id)` (the Gantt/table colour) on **both** `_BaseColor` and
     `_EmissionColor` – use a `MaterialPropertyBlock` so no material copies are needed.
   * Keep the ring at the enemy's **ground** position (a sibling of the enemy or a child of the enemy
     root, **not** of `VisualRoot`, which bobs). Show/hide it with the enemy in `KernelSiegeBoard.Show`
     (hidden when NotArrived/Destroyed; it follows the enemy to the vault).
2. **Per-tower projectiles**
   * `KernelSiegeArt.cs`: fields `BoltSentinel`, `BeamSniper`, `TracerFinisher`, `ShardGuardian`,
     `Bomb` (+ paths in `EditorFill`) and `Projectile(SchedulingAlgorithm)`:
     FCFS → `FX_Bolt_Sentinel`, SJF → `FX_Beam_Sniper`, SRTF → `FX_Tracer_Finisher`,
     Priority → `FX_Shard_Guardian`, RoundRobin → `FX_Bomb`; fall back to `Bolt` if a field is empty.
   * `KernelSiegeBoard.Show`: instantiate `art.Projectile(towerAlgorithm)` instead of `art.Bolt`;
     skip the `TintBolts` / `boltMaterials` step for these (their colour is baked in). `BoltFx` stays
     as it is (it already flies any prefab muzzle → target with `LookRotation`).
3. **Carousel tower (needs the Round Robin algorithm – not written yet)**
   * Algorithm: `GameTypes.cs` add `SchedulingAlgorithm.RoundRobin`; `SchedulerEngine` add a
     time-quantum scheduler (FIFO ready queue, run at most *q* turns, then move to the back; define
     and document whether a process arriving on the same turn a quantum expires goes before or after
     the preempted one); `SchedulerFactory`; a quantum setting (default e.g. 2); self-tests with a
     hand-calculated example. `CampaignSimulator` if the Campaign should allow it.
   * Game/UI: `TowerInfo` (name "Carousel", rule text, "Preemptive (quantum q)"), `KsColors.Tower`
     (ivory), `KernelSiegeArt.Tower` (RoundRobin → `Tower_Carousel`), `AllAlgorithms` and all 4-column
     layouts in `KernelSiegeGame.Trials.cs` / `.Lab.cs` (tabs, comparison table, Gantt rows, bar chart,
     CSV), `GAME_MODES.md`. The proposal requires four algorithms; Round Robin is a bonus.
   * Quantum pips: find `Pip_1..Pip_5` (`TowerView.Find`) and light as many as turns left in the
     current quantum. The replay frames do not carry this yet: add it to `TurnSnapshot` (or derive it
     from the Gantt segment) in `SingleTowerReplay`.
4. **`FX_Bomb`**
   * Comes with item 2 (`Projectile(RoundRobin)`). It hits one enemy for exactly 1 damage per turn –
     no splash. Optional cosmetic: a small arc in `BoltFx` for the bomb (height offset on a sine).
5. **Throw-arm swing**
   * `TowerView.Bind`: find `ThrowArm` (child of `TurretPivot`, pivot at the shoulder). On `Fire()`,
     rotate its local X back then forward over ~0.25 s and return (same timing idea as `recoil`).
     `MuzzlePoint` is inside `ThrowArm`, so the projectile starts at the hand if it is spawned after
     the swing (or read `MuzzlePosition` at release).
   * Note: the held bomb is part of `ThrowArm_Mesh`, so it cannot be hidden on its own while the
     thrown bomb flies. If that is wanted, the art needs a small follow-up (split it into a
     `HeldBomb` child).

Optional, no new models needed: pulse `<Tower>_Core` while firing (it already dims when idle);
show exactly `priority` crystals in `EnemyView.Bind` by enabling `Crystals/Crystal_1..priority`.

---

## Handoff summary (read this first)

**Where things are:** branch `art-v2` (not pushed). Every step is a commit + a local lightweight tag
+ a local snapshot folder `ArtSource/versions/<name>/` (git-ignored, re-creatable from the tag with
`python versions_v2.py save <name> --commit <tag>`). Compare them all in
`ArtSource/versions/_ChooseSheet.png` (one row per model, one column per version, game camera, 100 %).
Nothing has been copied into `Assets/`; no C# was changed.

| Version folder | Tag | Commit | What changed |
|---|---|---|---|
| `v1_original` | `art-v1` | `7d3a34d` | The models currently in `Assets/Art/Models` |
| `step1_towers` | `art-step1` | `117fd1d` | Towers: stepped hex base, turret details, thicker barrels |
| `step1b_bold` | `art-step1b` | `ba4002d` | Towers bolder: light upper step + bright seam, one silhouette per tower, hue-safe glows, **Finisher red-orange** (step 3) |
| – | – | `b04def8` | Versioning tools (`versions_v2.py`, choose sheet), `.gitignore` for `versions/` |
| `step2_cores` | `art-step2` | `17f20d3` | `<Tower>_Core` objects + `KS_Glow_Core_<Tower>`; Sniper height 1.739 |
| `step6_enemies` | `art-step6` | `ae7f3fb` | All 5 enemies readable: lighter shells, rim glow, bigger signature parts, `Crystal_1..N` children |
| `step6b_enemies` | `art-step6b` | `86a350b` | Swarm 0.50 wide; enemy accents no longer use tower colours |
| `step9_carousel` | `art-step9` | `bb25c99` | New `Tower_Carousel` (Round Robin) + `FX_Bomb` |
| `step9b_carousel` | `art-step9b` | `2534ca1` | Cute right-handed bombardier (= the launcher), glowing live bombs |
| `step5_enemyring` | `art-step5` | `16cf701` | `FX_EnemyRing` (0.26, tile-safe) |
| `step5b_rings` | `art-step5b` | `1122a72` | `FX_EnemyRing_Tank` (0.90), `FX_EnemyRing_Boss` (1.50) |
| `step4_projectiles` | `art-step4` | `fd228fa` | `FX_Bolt_Sentinel`, `FX_Beam_Sniper`, `FX_Tracer_Finisher`, `FX_Shard_Guardian` |

The latest version (`step4_projectiles` = current `exports_v2`) contains all 28 models.
Not done (only on request): step 7 (vault damage stages), step 8 (hex detail on slot/ground).

**Open questions / risks**
1. **Your per-model choice** of version is still needed to build the final set (see below).
2. **Not checked in Unity.** All checks are Blender renders that copy the game camera (angle, zoom,
   100 % pixels); Unity's bloom and ACES tonemapping will make the glows brighter/softer. A quick
   look in Unity after the swap is recommended.
3. **New models need code** before they appear in the game: Carousel + Round Robin, `FX_Bomb`,
   the enemy rings, the per-tower projectiles, animating cores/pips/`ThrowArm`, showing exactly
   `priority` crystals (see "New objects a programmer can use").
4. Tank/Boss rings overlap when three big enemies share one tile (their bodies already overlap –
   board spacing 0.27).
5. Height in game (model + 0.255 slot): Sniper 1.994, Carousel 1.974 – both ≤ 2.0.

**Final swap, step by step**
1. Tell me which version to use per model (e.g. "towers: step4_projectiles, Enemy_Swarm:
   step6b_enemies, ..."). I copy each chosen FBX from `versions/<version>/<folder>/` into
   `ArtSource/exports_v2/<folder>/`, commit, and re-render `_ChooseSheet.png` for a last check.
   Mixing versions is safe: every FBX carries its own (embedded) materials.
2. In Unity press Stop, then from the project folder:
   `Copy-Item -Path "ArtSource\exports_v2\*" -Destination "Assets\Art\Models" -Recurse -Force`
   (existing `.meta` files are kept → same GUIDs and import settings; new files import fresh with the
   correct settings). Details and "do not" list: see "How to switch the game to v2" below.
3. Unity: wait for the import, run **Kernel Siege → Run Logic Self Tests**, open `SampleScene`, Play.
4. Undo if needed: `git checkout -- Assets/Art/Models` and delete the newly added FBX files + `.meta`.

---

Art v2 is built by `ArtSource/blender/build_kernel_siege_assets_v2.py` (a copy of the original script).
It writes **only** to v2 locations; the original script, `KernelSiege_Assets.blend` and
`Assets/Art/Models/*.fbx` are never modified.

| Output | Location |
|---|---|
| FBX (Unity does not import these) | `ArtSource/exports_v2/<Towers\|Enemies\|World\|Items\|FX>/` |
| Editable Blender file | `ArtSource/KernelSiege_Assets_v2.blend` |
| Preview renders | `ArtSource/previews_v2/` (`<Model>.png`, `_Lineup.png`, `_ContactSheet.png`) |
| Before/after images | `ArtSource/previews_v2/_Compare_<Model>.png`, `_Compare_GameCamera.png`, `_GameCamera.png` |

Rebuild and compare (PowerShell, from `ArtSource\blender`):

```powershell
& "D:\unity\blender.exe" -b --factory-startup --python build_kernel_siege_assets_v2.py
& "D:\unity\blender.exe" -b --factory-startup --python compare_v2.py
python compose_v2.py
```

`compare_v2.py` imports the old FBX (read-only) and the v2 FBX into one scene with the same camera,
light and scale. The game-camera render uses the board camera from `KernelSiegeBoard.cs`
(orthographic, rotation 48°, −32°, zoom computed with the same framing maths for the Trial 1 board
at 1920×1080) and is cropped without scaling, so it shows the models at 100 % in-game size.

## Versions (keep every step, choose per model at the end)

Every step is kept three ways:

| Where | What |
|---|---|
| Git commit + local tag `art-<step>` | The real history (tags: `art-v1`, `art-step1`, `art-step1b`, `art-step2`, ...). Lightweight tags, not pushed. |
| `ArtSource/versions/<name>/` (git-ignored, local) | Full FBX set (`Towers/Enemies/World/Items/FX`) + `previews/` + `cells/` for that version. Never overwritten. |
| `ArtSource/versions/_ChooseSheet.png` | One row per model, one column per version, each cell rendered through the game camera at 100 % size. |

```powershell
python versions_v2.py save step2_cores                    # snapshot the current exports_v2 + previews_v2
python versions_v2.py save step1_towers --commit art-step1  # or rebuild a snapshot from any tag/commit
python versions_v2.py sheet                               # render missing cells, rewrite _ChooseSheet.png
```

`ArtSource/versions/` is in `.gitignore` (no duplicate files in Git LFS). If the folder is lost, every
version can be re-created from its tag with `versions_v2.py save <name> --commit art-<step>`.

## Conventions kept (the game code depends on these)

* File and root names, e.g. `Tower_Sentinel`, `Enemy_Tank`, `DataVault`.
* Child names: `TurretPivot`, `MuzzlePoint`, `Gyro`, `BarrelSpin`, `VisualRoot`, `HealthBarAnchor`,
  `LabelAnchor`, `Crystals`, `CoreCrystal`, `CoreRing`, `CrystalSlots/Crystal_01..20`,
  `CrystalCounterAnchor`, `BuildAnchor`, `PortalField`, `SpawnPoint`.
* Pivots: turret pivot heights are unchanged; every turret is still a separate child that rotates
  about its pivot. Origins on the ground; PathTile/GroundTile top at y = 0.
* 1 Blender unit = 1 Unity unit, front = Unity +Z, all node rotations (0,0,0).
* FBX export settings identical to the original script.
* Material names: anything that should dim when a tower is idle contains `Glow`; the bolt's tintable
  material contains `Cyan`.

## Changes per step

### Step 1 – Towers (Sentinel, Sniper, Finisher, Guardian)
* **Stepped two-level hexagonal base** (shared by all towers): wide hex plinth (corner radius 0.71,
  stays inside the 1.5-wide tower slot) + narrower upper hex step, with the tower's glow seam between
  the steps, panel lines on every plinth face, vent grilles on alternating faces of the upper step,
  corner bolts, buttresses and the central column.
* **Turret tops**: vents, panel lines and small antennas with glowing tips
  (Sentinel 2, Sniper 1, Finisher 2, Guardian 1).
* **Readability at the far isometric camera**: turrets scaled up around their own pivot
  (Sentinel and Finisher ×1.12, Sniper and Guardian ×1.10); barrels thicker
  (Sentinel twin cannons 0.11 → 0.14, Sniper rails 0.035 → 0.05 wide, Finisher gatling barrels
  0.06 → 0.075, Guardian emitter 0.16 → 0.20).
* `TurretPivot` positions are unchanged. `MuzzlePoint` moved with the larger turret
  (it is scaled with the turret, so it is still at the barrel tip).
* No new objects or names in this step.

### Step 1b – Bold readability pass (towers) + Step 3 (Finisher red-orange)
Judged at the in-game camera size (`_Compare_GameCamera.png`), where small details disappear.
* **Base steps readable from the game camera**: the upper hex step is taller (0.22) and uses a new
  lighter material `KS_Hull_Step`; the seam between the steps is thicker (0.06) and uses the new
  bright glow material, so each base shows a coloured ring. Base top is now 0.45 (was 0.32).
  The small base panel lines, vents and bolts were dropped (they did not read at game size).
* **One silhouette per tower**
  * Sentinel (FCFS): wide, boxy armoured block (0.94 × 0.86) with side armour blocks and twin
    cannons spaced wider (±0.21).
  * Sniper (SJF): tall and thin – needle mast with three bright rings, slim body, longer rail.
    **`TurretPivot` raised from 1.2 to 1.42** (it is still the rotation point; the game code reads
    its position, it does not assume a height).
  * Finisher (SRTF): oversized gatling (cluster radius 0.135, barrels 0.095 × 0.8, housing 0.46).
    `Gyro` moved from 0.56 to 0.60 (spins as before).
  * Guardian (Priority): big crown – three tall gold fins with bright tips, a larger crystal and a
    bright halo ring.
* **Brighter, hue-safe glow**: new materials `KS_Glow_<Tower>_Bright` (seams, antenna tips, gyro,
  fin tips, rail core). Glow colours are saturated so high emission does not clip to cyan/yellow/
  white: Sentinel blue, Sniper green, **Finisher red-orange**, Guardian gold/yellow.
  Rule used: weak colour channel × emission strength ≤ about 0.3.
* **Finisher paint** changed to a saturated red-orange (`0.92, 0.12, 0.03`, lower metallic so it
  does not render brown), clearly different from the gold Guardian.
* All `Bright` materials contain `Glow` in the name, so `TowerView` dims them when the tower is idle.
* Turrets still scaled about their pivots (×1.10–1.12); `MuzzlePoint` is at each barrel tip.

### Step 2 – Glowing tower cores (+ Sniper height fix)
* One glowing core per tower, as a **separate child object** with its own material, placed where
  the game camera sees it:

  | Object | Parent | Material | Where |
  |---|---|---|---|
  | `Sentinel_Core` | `TurretPivot` | `KS_Glow_Core_Sentinel` (blue) | glowing panel on top of the housing, in a dark frame |
  | `Sniper_Core` | `Base` | `KS_Glow_Core_Sniper` (green) | fat energy cell in the mast (0.28 × 0.48), caged by the struts |
  | `Finisher_Core` | `TurretPivot` | `KS_Glow_Core_Finisher` (red-orange) | reactor disc on top of the ball turret (replaces the 3 glow slats) |
  | `Guardian_Core` | `TurretPivot` | `KS_Glow_Core_Guardian` (gold) | glowing orb at the foot of the crown, the crystal rises out of it |

  Cores under `TurretPivot` turn with the turret. All core materials contain `Glow`, so the existing
  `TowerView` already dims them when the tower is idle (empty ready queue) – no code change.
  Colours follow the saturation rule (no clipping to cyan/yellow).
* **Sniper height**: antenna shortened to a stub and the scope lowered slightly. Model height
  1.835 → **1.739**; standing on the tower slot (+0.255) its top is **1.994** in the game.
  (Last step's estimate of "about 2.1" for the model was wrong; it was 1.835.)
* The v2 build now prints every model's height and footprint.

### Step 6 – Enemies readable at game size (all five)
* New materials: `KS_Alien_ShellLight` (lighter purple for top surfaces, the dark `KS_Alien_Shell`
  stays on undersides for contrast) and `KS_Glow_EnemyRim` (saturated magenta rim glow).
  Type accents re-tuned so they keep their hue when bright: Swarm yellow, Scout acid green,
  Carrier magenta, Tank orange (v1 clipped to yellow), Boss red.
* Exaggerated signature parts, size still follows HP, small enemies ≤ 0.6 wide:

  | Enemy | Width × length × height | What reads at game size |
  |---|---|---|
  | Swarm (HP 1) | 0.44 × 0.52 × 0.45 (was 0.34 wide) | big pale wings, large yellow eyes, glowing stripes |
  | Scout (HP 2) | 0.58 × 0.79 × 0.50 | big swept wings with glowing leading edges, twin forward guns |
  | Carrier (HP 3–5) | 0.60 × 0.71 × 0.73 | tall raised cargo cradle with 3 large crystals and a magenta halo, rim strips |
  | Tank (HP 6–11) | 0.82 × 1.10 × 0.54 | longer, thicker cannon with a muzzle glow, larger crystal, orange strips |
  | Boss (HP ≥ 12) | 1.45 × 1.69 × 1.60 | lighter body, magenta rim band, glowing knees, larger eyes and crystals |

* **Crystals**: each crystal is now its own child `Crystal_1..Crystal_N` under `Crystals`
  (Carrier 3, Boss 3, Tank 1; Scout/Swarm have no Crystals group, as in v1). Boss/Carrier halo
  rings are a separate `CrystalHalo` mesh inside `Crystals`. `EnemyView` still shows/hides the
  whole group by priority.
* `VisualRoot`, `HealthBarAnchor`, `LabelAnchor`, Tank `TurretPivot`/`MuzzlePoint` kept; health-bar
  anchors moved up so they stay above the taller silhouettes (Swarm 0.66, Scout 0.74,
  Carrier 1.02, Tank 0.92, Boss 1.78).
* `previews_v2/_Compare_*` now holds this step's comparisons (vs `step2_cores`); earlier
  comparisons are in `versions/<step>/previews/`.

### Step 6b – Small enemy fixes
* Swarm widened to 0.50 (bigger wings), still smaller than the Scout (0.58).
* Enemy accents no longer borrow tower colours: **Scout** acid green (≈ Sniper green) → salmon
  **pink** `(1.0, 0.1, 0.2)`; **Tank** orange (≈ Finisher red-orange) → enemy **yellow**
  `(1.0, 0.8, 0.0)` (same family as the Swarm, which is the smallest enemy, the Tank one of the
  largest). Enemy accents are now: Swarm yellow, Scout pink, Carrier magenta, Tank yellow, Boss red.

### Step 9 – Round Robin bomber tower `Tower_Carousel` + `FX_Bomb`
* **Colour**: seam, core, pips and fuse sparks use **warm ivory white** `(1.0, 0.92, 0.78)`.
  Every chromatic hue was already taken (towers: blue, green, red-orange, gold; UI: cyan;
  enemies: purple, magenta, pink, yellow, red; teal and lime are too close to cyan and green).
  No purple anywhere on the tower.
* **Body**: same stepped hex base family (bright ivory seam), an octagonal drum of white panels with
  warm wooden slats and light silver rims. `Carousel_Core` = glowing ivory band around the drum.
  `Pip_1..Pip_5` = five ivory light pips on the front face (time quantum).
* **Turret** (`TurretPivot`, turns to the target): wooden deck, **4 big bombs in a ring** (the
  circular ready queue), a stubby mortar at the front, and a small friendly bombardier robot in
  white/silver armour holding a bomb overhead. Turret scaled ×1.1 about its pivot for readability.
* **`ThrowArm`**: separate child of `TurretPivot`, pivot at the robot's shoulder (no animation in
  the FBX). **`MuzzlePoint`** is inside `ThrowArm`, at the centre of the held bomb, so it follows
  the arm if Unity swings it.
* Size: height **1.702** (1.957 in the game on the slot), base 1.23 wide – inside the slot.
* **`FX_Bomb`** (FX folder): round bomb, 0.30 across, dark gunmetal casing, white metal band,
  silver fuse cap and an ivory glowing spark; origin at the bomb's centre. No explosion/area parts
  (it hits one enemy for 1 damage per turn).
* New materials: `KS_Panel_White`, `KS_Wood_Warm`, `KS_Metal_Silver` (partly metallic so it stays
  bright on the dark board), `KS_Gunmetal`, `KS_Glow_Carousel`, `KS_Glow_Carousel_Bright`,
  `KS_Glow_Core_Carousel`.
* Separate objects (cores, pips, crystals) now have their pivot at their own centre, so Unity can
  pulse or hide one in place (positions unchanged).
* New preview images: `_GameCamera_Towers.png` (all 5 towers at game size),
  `_Showcase_Tower_Carousel.png`, `_Showcase_FX_Bomb.png` (two angles each).
* Not wired into the game: `KernelSiegeArt.cs` has no field for these models yet, and there is no
  Round Robin scheduler in the C# code (by request, models only).

### Step 9b – Carousel polish
* **Bombardier = the launcher**: the stubby mortar is removed. The robot has cute, exaggerated
  proportions: big round head (0.28) with two big glowing ivory eyes and an antenna bulb, chunky
  body (0.30 × 0.22), stubby legs and big feet, a wooden backpack.
* **Right-handed**: `ThrowArm` moved to the robot's right shoulder (still a separate child of
  `TurretPivot`, pivot at the shoulder); thicker arm, bigger hand, bigger held bomb (0.24).
  `MuzzlePoint` is still at the centre of the held bomb.
* The turret is no longer scaled (the robot itself is bigger); height **1.719** (1.974 in game).
* **Live bombs glow**: `FX_Bomb` and the bomb in the robot's hand have a glowing ivory band
  (`KS_Glow_Carousel`) and a brighter fuse spark (new `KS_Glow_Carousel_Spark`, strength 8) on a
  short fuse. The 4 rack bombs keep silver bands so the live bomb stands out.

### Step 5 – `FX_EnemyRing`
* Neutral flat ring (FX folder), **0.26 across** (band 0.036), origin at ground centre, material
  `KS_EnemyRing` = white base + white emission (no baked colour). In Unity tint **both** `_BaseColor`
  and `_EmissionColor` with the enemy's colour (`KsColors.Enemy(id)`).
* Why 0.26: on the board up to 3 enemies stand side by side on one tile **0.27 apart**
  (`KernelSiegeBoard.EnemyPosition`), so any wider ring overlaps its neighbour's ring.
* Result at the game camera (`_GameCamera_EnemyRing.png`): clearly visible under the hovering
  Swarm, Scout and Carrier (their hover pushes the ring into view), and side by side without
  overlap at 3 per tile. **Hidden under the Tank and Boss**, which stand on the ground and are
  0.82 / 1.45 wide.
* Option shown in `_GameCamera_EnemyRing_Options.png`: scale the ring in Unity for the big enemies
  only (Tank ×3.4, Boss ×5.8). Visible, but uniform scaling also thickens the band (heavy on the Boss).
* `compare_v2.py --ring-demo` renders these views (tinted at render time only; the FBX stays white).

### Step 5b – Rings for every enemy (incl. Tank and Boss)
The ring links each enemy on the board to its colour in the Gantt chart and the tables, so every
enemy gets one. All three rings: same thin band (0.036), same neutral `KS_EnemyRing` material
(tint `_BaseColor` + `_EmissionColor` per enemy), origin at ground centre, flat on the ground.

**Which ring goes with which enemy** (type comes from `EnemyCatalog.Classify(process)`):

| Enemy type (HP) | Ring model | Diameter |
|---|---|---|
| Swarm (1) | `FX/FX_EnemyRing` | 0.26 |
| Scout (2) | `FX/FX_EnemyRing` | 0.26 |
| Carrier (3–5) | `FX/FX_EnemyRing` | 0.26 |
| Tank (6–11) | `FX/FX_EnemyRing_Tank` | 0.90 |
| Boss (≥ 12) | `FX/FX_EnemyRing_Boss` | 1.50 |

* At the game camera (`_GameCamera_EnemyRing.png`) every enemy's ring is visible on its own.
  Three-per-tile: the 0.26 rings never overlap; Tank/Boss rings overlap when three big enemies share
  a tile – their bodies already overlap there (board spacing 0.27), so a model cannot avoid it.

### Step 4 – Per-tower projectiles
New FX models (origin at the centre, front = Unity +Z like `FX_Bolt`, so `BoltFx`'s `LookRotation`
aims them muzzle → target). Glow materials `KS_Glow_Proj_<Tower>` in the tower's hue-safe colour.

| Tower | Projectile | Look | Size |
|---|---|---|---|
| Sentinel (FCFS) | `FX/FX_Bolt_Sentinel` | two parallel blue bolts | 0.29 × 0.37 |
| Sniper (SJF) | `FX/FX_Beam_Sniper` | thin green beam segment with a white tip | 0.08 × 1.00 |
| Finisher (SRTF) | `FX/FX_Tracer_Finisher` | red-orange head + tapering tail | 0.10 × 0.39 |
| Guardian (Priority) | `FX/FX_Shard_Guardian` | faceted gold crystal shard + 2 trailing chips | 0.19 × 0.44 |
| Carousel (Round Robin) | `FX/FX_Bomb` (step 9/9b) | gunmetal bomb, glowing band and spark | 0.35 |

* `FX_Bolt` is unchanged (its code was not touched); it stays the generic/tintable bolt.
* `_GameCamera_Projectiles.png`: each projectile in flight 0.8 in front of its tower's real
  `MuzzlePoint`, at the game camera, 100 %. `_Showcase_FX_*.png`: two angles of each.
* The bomb reads at game size mainly by its glowing ivory band and spark (the dark casing blends
  with the board), which is why the band glows.

## How to switch the game to v2 (swap plan)

**Why it is safe:** Unity identifies every model by the GUID in its `.meta` file. The game's model
list (`Assets/Resources/KernelSiegeArt.asset`) refers to those GUIDs, and the `.meta` also stores the
import settings (Bake Axis Conversion, file scale, imported normals). Overwriting only the `.fbx`
bytes keeps the `.meta`, so Unity re-imports the new geometry with the same GUID and the same
settings; nothing else has to change. Brand-new FBX files placed in `Assets/Art/Models/` get the
correct settings on their first import from `KernelSiegeModelPostprocessor`.

**Steps**

1. Commit or stash your work, then in Unity press Stop (you can leave the editor open).
2. Copy the v2 FBX files over the originals (PowerShell, from the project folder):

   ```powershell
   Copy-Item -Path "ArtSource\exports_v2\*" -Destination "Assets\Art\Models" -Recurse -Force
   ```

   This overwrites the existing `.fbx` files and adds the new ones. `exports_v2` contains no
   `.meta` files, so the existing `.meta` files are kept.
3. Click into Unity and wait for the import to finish.
4. Check: **Kernel Siege → Run Logic Self Tests**, then open `Assets/Scenes/SampleScene` and press Play.
   Towers should aim with their barrels and the vault should lose crystals as before.

**Do not**
* delete the `Assets/Art/Models` folder (or a model) and paste the new one — that deletes the `.meta`
  files: the GUIDs change and `KernelSiegeArt.asset` loses its references. If it happens anyway, run
  **Kernel Siege → Rebuild Art Library**.
* copy `.meta` files from anywhere into `Assets/Art/Models`.

**Undo:** `git checkout -- Assets/Art/Models` (and delete any newly added FBX files and their `.meta`).

## New objects a programmer can use after the swap

| Model | New child / material | Already used by the current code? |
|---|---|---|
| all 4 towers | `<Tower>_Core` + `KS_Glow_Core_<Tower>` | Yes: dimmed with the other `Glow` materials when idle. Find it with `TowerView.Find(tower, "Sentinel_Core")` to animate it separately. |
| all 4 towers | `KS_Glow_<Tower>_Bright` (seams, tips), `KS_Hull_Step` | Bright glows dim when idle; nothing else needed. |

| Carrier, Tank, Boss | `Crystals/Crystal_1..N` (one object per crystal), `Crystals/CrystalHalo` | The group is shown/hidden as before. A later code change can show exactly `priority` crystals by enabling `Crystal_1..priority`. |

| `Tower_Carousel` (new) | `TurretPivot/ThrowArm/MuzzlePoint`, `Carousel_Core`, `Pip_1..Pip_5` | No – needs a `KernelSiegeArt` field and a Round Robin scheduler. `TowerView` would still find `TurretPivot`/`MuzzlePoint`; swing `ThrowArm` on fire; switch pips off one per turn of the quantum. |
| `FX_Bomb` (new) | – | No – can replace `FX_Bolt` for the Carousel in `KernelSiegeBoard` (it already flies a prefab from muzzle to target). |

| `FX_EnemyRing`, `FX_EnemyRing_Tank`, `FX_EnemyRing_Boss` (new) | ring mesh, material `KS_EnemyRing` | No – pick the ring by enemy type (table in step 5b), spawn it at the enemy's ground position (not under `VisualRoot`, so it does not bob), tint `_BaseColor` + `_EmissionColor` with `KsColors.Enemy(id)`, hide it when the enemy dies. |

| `FX_Bolt_Sentinel`, `FX_Beam_Sniper`, `FX_Tracer_Finisher`, `FX_Shard_Guardian` (new) | – | No – `KernelSiegeBoard.Show` spawns `art.Bolt` for every shot; pick the projectile by the tower's algorithm instead (table in step 4) and skip the `Cyan` re-tint for these (their colour is already baked). |
