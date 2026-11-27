# Implementation plan and completion gates

1. DONE: input DTO, working FCFS, result/timeline types and Console example. Existing FCFS verified independently of Unity with compiled C# checks: example CT=6/8/16/19, WT=0/5/6/13, averages WT=6/TAT=10.75/RT=6; ties; input order preserved; initial/gap idle; single tick; invalid inputs.
2. CURRENT: structure/Inspector shells + preview-scene generator. All runtime/editor sources passed an independent Unity-reference compiler check. Still inspect the Unity Console after import and test the preview menu in the Editor before next milestone. Preview generator has not been executed by the assistant.
3. Implement shared input validation with field-specific errors (move duplicate FCFS checks into reusable validator after adding tests). Implement SJF, SRTF, Priority against IScheduler. Keep input immutable and checked integer end times. Each new scheduler initially throws NotImplementedException and MUST be implemented before factory comparison is called.
4. Add meaningful EditMode tests with test asmdef and required references; do not put NUnit tests in the runtime assembly. Cases: simultaneous/staggered arrivals, SRTF preemption, idle gaps, ties, convoy, one task, invalid limits and integer overflow. Verify schedules/first responses, not just averages.
5. Lab first playable: build real WaveEditor UI widgets and validation -> run four independent schedules -> tables/Gantt/recommendation. Save/load versioned JSON to persistentDataPath. Show exact per-job metrics.
6. Deterministic replay: expand scheduler intervals into turn snapshots; deep copies. Playback load/play/pause/step/reset/speed; spawn/render/destroy by snapshot. Animation does not calculate time or damage.
7. Trials: level assets, algorithm selection, full path coverage and complete wave, replay/results. Fixed wave stays identical across algorithm runs.
8. Campaign: stable multi-tower allocation/reservation; target lock rules, in-range queues, escape/crystals/budget/win handling; per-tower timeline. Define escaped-process metrics explicitly (see ARCHITECTURE).
9. Replace blockouts with free low-poly assets, add effects/audio and readable HUD; author actual prefabs and wire references. Check no missing components, duplicate listeners or accidental simultaneous mode controllers.
10. Deliver run instructions, results comparison/report, test evidence and recording. Review git diff; include Unity .meta; do not commit Library/Temp/obj/Logs/UserSettings or auto-push without request.

## Proposal sample acceptance table
Algorithm | Avg WT | Avg TAT | Avg RT
FCFS      | 6.00   | 10.75   | 6.00
SJF       | 4.75   | 9.50    | 4.75
SRTF      | 3.50   | 8.25    | 2.25
Priority  | 7.75   | 12.50   | 7.75
SRTF: E1[0,1), E2[1,3), E4[3,6), E1[6,11), E3[11,19).
At t=3 E4 arrives before selection. Priority convention: greater number wins, non-preemptive.

## Team boundaries
Suggested ownership: (1) pure schedulers/metrics/tests; (2) deterministic campaign; (3) world/prefabs/playback; (4) input/UI/Gantt/comparison; (5) flow/save/load/report/integration. Keep separate branches and avoid concurrent editing of the same scene/prefab. These are proposed assignments, not existing team commitments.

