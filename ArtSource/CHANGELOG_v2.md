# Kernel Siege – Art v2 changelog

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
