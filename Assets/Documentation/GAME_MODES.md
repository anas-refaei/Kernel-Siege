# Kernel Siege – Game Modes 1 and 2 (implemented)

Entry point: `Assets/Scenes/SampleScene.unity` → `GameManager` → `KernelSiegeGame` (main menu).
No audio is used.

## Shared rules (single tower = one CPU)

* 1 turn = 1 CPU time unit, the tower deals exactly 1 HP per turn, so **HP = burst time**.
* Crystals carried = **priority 0–3, higher number = more urgent**. Priority scheduling is non-preemptive.
* Ties: earlier arrival, then lower enemy ID.
* Enemy type comes from HP (used for the 3D model and speed):
  HP 1 Swarm, HP 2 Scout, HP 3–5 Carrier, HP 6–11 Tank, HP ≥ 12 Boss.
  **Small enemies (HP 1–2) move 2 tiles per turn**, all others 1.
* **Vault rule** (the cost of waiting): an enemy whose turnaround time (CT − arrival) is longer than its walk
  to the vault (`ceil(path / speed)` turns) reaches the vault, steals **1 + its crystals** once, then waits
  at the vault until the tower destroys it. Every enemy is still completed, so CT/TAT/WT/RT stay exact.
  Code: `Scripts/Simulation/VaultRules.cs`.

The scheduling numbers always come from `SchedulerEngine` (pure C#). `SingleTowerReplay` expands the exact
schedule into one frame per turn; the 3D board (`KernelSiegeBoard`) only plays those frames back.

## Mode 1 – Scheduler Trials (`Scripts/Trials/TrialCatalog.cs`)

| Trial | Wave (id, arrival, HP, crystals) | Path | Goal | Winners (checked by self-tests) |
|---|---|---|---|---|
| 1 Convoy | (1,0,8,1) Tank + Scouts (2,0,2,0) (3,0,1,0) (4,0,2,0) (5,0,1,0) | 14 | keep 18 | SJF, SRTF |
| 2 The Carrier | Scouts (1,0,2,0) (2,0,2,0) (3,0,2,0) (4,1,1,0), Carrier (5,3,4,3), Scout (6,3,2,0) | 7 | keep 17 | Priority |
| 3 Ambush | Tank (1,0,8,1), drone (2,3,1,2) | 10 | keep 18 | SRTF |
| 4 Mixed Wave | proposal worked example | 16 | predict lowest avg WT | SRTF (3.50) |

Flow: trial list → briefing + choose tower → 3D playback (ready queue, live Gantt, preemption/vault events)
→ results (Gantt, CT/TAT/WT/RT table, averages, crystals, "why?" debrief, your attempts).

## Mode 2 – Custom Wave Lab (`Scripts/Modes/KernelSiegeGame.Lab.cs`)

* Wave editor: add/edit/delete up to 15 enemies (IDs E1.. assigned automatically), enemy presets, random wave,
  7 built-in test scenarios from the proposal, save/load (JSON in `Application.persistentDataPath/Waves`).
* Validation: whole numbers only, arrival 0–9999, HP 1–30, crystals 0–3, 1–15 enemies; invalid cells turn red
  and the run button stays disabled.
* Runs FCFS, SJF, SRTF and Priority on the same wave: per-algorithm Gantt + metrics, then a comparison
  (execution order, avg WT/TAT/RT, crystals lost, best highlighted, avg WT bar chart, recommendation by lowest
  average WT), CSV export to `Application.persistentDataPath/Results`. Each algorithm can be watched in 3D.

## Screenshots for the report

Run a Windows build with `KernelSiege.exe -ksTour <folder>`: it walks through every screen and saves PNGs.
