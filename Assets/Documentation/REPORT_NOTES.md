# Kernel Siege – notes for the report and the discussion

Operating Systems course project (Zewail City). Unity 6.6 (6000.6.11f1), branch `Hossam`.
Every number below is produced by the game's own pure C# simulation and is checked by the self tests
(**Kernel Siege → Run Logic Self Tests**).

## 1. The idea in one table

| Game | Operating-system concept |
|---|---|
| Tower | CPU running one scheduling algorithm |
| Enemy | Process |
| Spawn turn | Arrival time |
| HP | Burst time (1 turn = 1 time unit, a tower deals exactly 1 damage per turn) |
| Crystals carried (0–3) | Priority (higher number = more urgent) |
| Enemies in a tower's range | That CPU's ready queue |
| Enemy destroyed | Process completed (CT recorded) |
| Enemy reaches the Crystal Tower / Core | Missed deadline (no CT, not in the averages) |
| Enemy hit by several towers | Process migration between CPUs |

Metrics: CT, TAT = CT − arrival, WT = TAT − burst, RT = first service − arrival; per CPU utilization, throughput,
average / maximum queue length, target switches. Ties: earlier arrival, then lower ID.

## 2. The six algorithms

| Tower | Algorithm | Kind |
|---|---|---|
| Sentinel | FCFS | non-preemptive |
| Sniper | SJF (smallest total HP) | non-preemptive |
| Finisher | SRTF (least HP left) | preemptive |
| Guardian | Priority (most crystals) | non-preemptive |
| Carousel | **Round Robin, quantum 2** (bonus, `Scheduling/RoundRobin.cs`) | preemptive (time slice) |
| Warden | **Preemptive Priority** (most crystals, drops its target for a richer one; Mission 3 only) | preemptive |

**Round Robin rules** (stated in the code and tested): FIFO ready queue; the front process runs for
min(quantum, remaining) turns; when its quantum ends, every process that arrived **up to and including that moment
joins the queue first**, then the preempted process goes to the back; alone in the queue it simply keeps running.

**Proposal example** (E1 0/6, E2 1/2, E3 2/8, E4 3/3 = arrival/burst):

| | avg WT | avg TAT | avg RT |
|---|---|---|---|
| FCFS | 6.00 | 10.75 | 6.00 |
| SJF | 4.75 | 9.50 | 4.75 |
| SRTF | **3.50** | **8.25** | 2.25 |
| Priority | 7.75 | 12.50 | 7.75 |
| Round Robin q=2 | 6.75 | 11.50 | **2.00** |

Round Robin Gantt: `0-2 E1 | 2-4 E2 | 4-6 E3 | 6-8 E1 | 8-10 E4 | 10-12 E3 | 12-14 E1 | 14-15 E4 | 15-19 E3`
→ CT E1 14, E2 4, E3 19, E4 15. Discussion point: RR has the **best response time** (every process is served
within (n−1)·q turns) but worse waiting time than SJF/SRTF – the classic fairness vs. efficiency trade-off.

## 3. Game modes

1. **Scheduler Trials** – one tower, a fixed wave, choose the algorithm (now 5 towers). Winners (self-tested):
   Convoy = SJF, SRTF, Round Robin · The Carrier = Priority · Ambush = SRTF, Round Robin · Mixed Wave = SRTF lowest WT.
2. **Custom Wave Lab** – your own processes, all five algorithms side by side (Gantt, metrics, comparison, CSV).
3. **Defense Campaign** – several CPUs on a map, limited range, deadlines. Three missions.
   For a presentation: **Ctrl+U** on the mission select screen opens every mission (demo mode, this session only,
   saved progress unchanged).

## 4. Mission 1 "Power On" (FCFS vs SJF, the convoy effect)

10 crystals, 4 towers on 7 pads, Stage 1 Sentinel only, then ONE tower may switch to Sniper.
Balance over the 35 placements: 3 stars with no switch 0/35, with the best single switch 8/35.
Story: Stage 1 shows the problem (convoy under FCFS) → the one switch to SJF fixes it → the results prove it.
Fair-comparison line: averages only include destroyed enemies, so compare only enemies destroyed in both runs.

Hand-checked scenario (8-tile road, pad 1 FCFS tiles 1–2, pad 2 SJF tiles 4–5): CT 5/4/6, averages
CT 5.00, TAT 4.33, WT 2.33, RT 1.67, E4 missed. Shows the non-preemptive lock, lock release, migration,
the "passed over" range rule and a missed deadline.

## 5. Mission 2 "Kernel Core" (preemption and priority, four waves)

**Map:** two roads (A 24 tiles, B 23 tiles) from two gates into the Core; 8 pads, each covering the 4 nearest road
tiles – so every pad guards ONE road, four pads per road. **5 towers**, 20 crystals.

**New rules (mission file format 2, all tested):**
- Two roads: each enemy walks its own road; a pad only sees its road's tiles.
- The **Finisher (SRTF) is preemptive** in the campaign: it keeps no lock and re-picks every turn, so a weaker enemy
  entering its range takes the CPU at once (a "preempted" event for the one it dropped).
- A missed enemy steals **1 + the crystals it carries** (a Carrier or the Boss: 4) – this is what makes Priority matter.
- Between waves the player may **switch or move up to 2 towers** (a move to a free pad counts as one change).

| Wave | Towers | Workload | Lesson |
|---|---|---|---|
| 1 Boot | Sentinel, Sniper | Tanks on road B, Scout streams on both roads | split the five CPUs between the roads |
| 2 Interrupts | + Finisher | Tanks under fire while fast Swarm drones cut in | preemption |
| 3 Hostage Data | + Guardian | Carriers (3 crystals) hidden among Scouts | priority |
| 4 Kernel Panic | all four | the Boss leads a Tank column, a Carrier opens the other road | everything + re-deployment |

**Balance** (exhaustive search over every 5-pad set × tower type × every legal change of up to 2 towers, run with the
game's own simulator; the claims below are self tests in `KernelSiegeMission2Tests`):
- The best possible run loses **7 crystals** (0, 4, 0, 3 per wave) → 3 stars (stars: 0–8 / 9–13 / 14–19 stolen).
- **Never adapting always loses**: every one of the 1792 legal first deployments, kept for the whole mission, ends in KERNEL PANIC.
- Wave 2: with Finishers 2 crystals are lost; **without a Finisher no placement does better than 4**.
- Wave 3: the Guardian on pad 4 keeps every crystal; Sentinel / Sniper / Finisher on that pad lose 8 / 4 / 8.
- Wave 4: the Guardian on pad 1 meets the Boss first (3 lost); Sentinel or Sniper there 5, Finisher 9
  (the Finisher keeps switching to small enemies while the Boss walks through – preemption has a cost too).
- The best wave-4 deployment needs a **move** (two towers change pads): the roads demand different splits each wave.

## 6. Mission 3 "Overclock" (preemptive priority and Round Robin, three waves)

**Map:** a third, short road C (10 tiles) opens next to A (24) and B (23); 8 pads, **4 towers**, 22 crystals.
Scouts are data couriers here (2 crystals, so a missed Scout steals 3). Up to 2 changes or moves between waves.

| Wave | New tower | Workload | Lesson |
|---|---|---|---|
| 1 Three Gates | Sentinel, Sniper, Guardian | a Tank convoy on A, Carriers on B, couriers racing down C | three roads, four CPUs |
| 2 Priority Inversion | **Warden** (Preemptive Priority) | each Tank grabs a tower, a richer Carrier walks past behind it | priority inversion |
| 3 Overclock | Finisher back + **Carousel** (Round Robin) | a Tank hogs pad 5 while decoys queue behind it | starvation |

New towers are introduced by a "NEW WEAPON UNLOCKED" card (what it does / when to use it / its catch).

**Round Robin in the campaign** (`MissionSimulator`): each Carousel keeps its own FIFO queue; it serves the head
for at most 2 turns, then puts it at the back, behind the arrivals of that quantum; enemies another tower took
this turn are skipped, not moved. Hand test: one Carousel, E1 (HP 3) at t0, E2 (HP 2) at t1 → shots 1,1,2,2,1,
CT E2 4, E1 5 (FCFS: 1,1,1,2,2, CT 3 and 5) - E2 is answered one turn sooner (RT 1 vs 2).

**Balance** (self tests in `KernelSiegeMission3Tests`):
- Best run: **12 stolen** (4, 6, 2) → 3 stars (stars 0–15 / 16–18 / 19–21). Waves 1 and 2 cannot do better than
  4 and 6 (exhaustive), so 12 is the best possible.
- **Never adapting always loses**: all 5670 first deployments kept for the whole mission end in defeat.
- Wave 2 (priority inversion): the **Warden on pad 4 loses 6**; a Guardian, Sentinel or Sniper there loses 14
  (it stays locked on the Tank); no wave-2 placement without a Warden does better than 10.
- Wave 3 (starvation): the **Carousel on pad 5 loses 2**; Warden / Guardian / Sentinel there lose 3 (the last decoy
  starves), Finisher / Sniper lose 6 (they chase decoys and a Carrier gets through); no wave-3 placement without
  a Carousel does better than 3. Honest note: Round Robin's gain here is one crystal - in this model a shot is
  always 1 damage, so sharing the CPU rarely kills more than focusing it; its real strength is response time.

**WAVE INTEL** (all missions): after every wave a panel shows the next wave per road - spawn timeline, HP, speed,
crystals (priority), what each enemy steals, crystals at risk vs. what the Core holds now, and the first turn an
enemy can reach the Core. Facts only, no suggested placement. The map lights the gates in use.
On defeat the Core (Missions 2–3) cracks and shatters like the Crystal Tower of Mission 1.

## 7. Engineering

- Pure, deterministic C# simulation (no Unity) – the 3D only plays the records back.
- All tunable numbers in data files: `Assets/GameData/Missions/*.json`, `Levels/*.json`, `UI/campaign_ui.json`,
  `Animation/campaign_animation.json`, `Menu/menu.json`.
- Self tests (**292,412 assertions**): schedulers vs. the proposal tables, Round Robin (hand example + 400 random
  waves with invariants), Missions 1–3 rules and balance, Preemptive Priority and campaign Round Robin hand tests,
  wave intel, replay, validation, menus and layouts with the real fonts, synthesised audio.
- Sound: the four recorded effects (laser, bomb, crystal, minigun) plus synthesised UI sounds, shots per tower type,
  destroy / steal / promotion / victory / defeat, and two synthesised music loops (menu, battle); volumes in Settings.

## 8. Screenshots for the report

Run a Windows build with `-ksTour <folder>` (Trials and Lab), `-ksMenuShots <folder>`, `-ksCampaignShots <folder>` and `-ksIntelShots <folder>` (wave intel + defeat per mission).
