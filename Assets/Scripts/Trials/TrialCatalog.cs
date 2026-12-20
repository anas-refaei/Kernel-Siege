using System;
using System.Collections.Generic;
using System.Linq;
namespace KernelSiege
{
    // Mode 1 - Scheduler Trials: one tower slot, range covers the whole path, fixed wave.
    // Only the algorithm changes, so every attempt is a fair experiment.
    public sealed class TrialDefinition
    {
        public int Number;
        public string Title;
        public string Lesson;          // one line shown on the card
        public string Briefing;        // shown before the attempt
        public string Debrief;         // shown after the attempt (why the result happened)
        public ProcessData[] Wave;
        public int PathLength;
        public int TargetCrystals;     // keep at least this many crystals to win
        public bool PredictionTrial;   // Trial 4: win by predicting the lowest average waiting time
    }

    public sealed class TrialAttempt
    {
        public TrialDefinition Trial;
        public SchedulingAlgorithm Algorithm;
        public SchedulerResult Result;
        public VaultReport Vault;
        public bool Won;
        public SchedulingAlgorithm[] BestByWaitingTime;   // used by the prediction trial
    }

    public static class TrialCatalog
    {
        public static readonly TrialDefinition[] All =
        {
            new TrialDefinition
            {
                Number = 1, Title = "Convoy",
                Lesson = "A slow Tank leads a pack of fast Scouts.",
                Briefing = "A Tank (8 HP) and four Scouts arrive on the same turn, with the Tank first in line. " +
                           "Scouts are fast: they reach the vault after 7 turns, the Tank after 14. " +
                           "Every Scout that reaches the vault steals 1 crystal; the Tank would steal 2.",
                Debrief = "FCFS (and Priority, because the Tank carries a crystal) locks onto the Tank for 8 turns while every Scout " +
                          "slips into the vault: the convoy effect. SJF and SRTF clear the short jobs first and still finish the Tank in time. " +
                          "Round Robin (Carousel) also wins: after 2 turns on the Tank it moves on, so every Scout gets a turn before it escapes.",
                Wave = new[] { new ProcessData(1, 0, 8, 1), new ProcessData(2, 0, 2, 0), new ProcessData(3, 0, 1, 0), new ProcessData(4, 0, 2, 0), new ProcessData(5, 0, 1, 0) },
                PathLength = 14, TargetCrystals = 18
            },
            new TrialDefinition
            {
                Number = 2, Title = "The Carrier",
                Lesson = "Many Scouts and one Carrier holding 3 crystals.",
                Briefing = "Scouts keep the tower busy, then a Carrier (4 HP, 3 crystals) arrives at turn 3. " +
                           "If the Carrier reaches the vault it steals 1 + 3 = 4 crystals. Scouts steal 1 each.",
                Debrief = "Only Priority (Guardian) serves the Carrier as soon as it arrives. FCFS makes it wait behind earlier Scouts, " +
                          "SJF and SRTF postpone it because its job is longer, so it reaches the vault and steals 4 crystals.",
                Wave = new[] { new ProcessData(1, 0, 2, 0), new ProcessData(2, 0, 2, 0), new ProcessData(3, 0, 2, 0), new ProcessData(4, 1, 1, 0), new ProcessData(5, 3, 4, 3), new ProcessData(6, 3, 2, 0) },
                PathLength = 7, TargetCrystals = 17
            },
            new TrialDefinition
            {
                Number = 3, Title = "Ambush",
                Lesson = "A weak enemy appears in the middle of an attack.",
                Briefing = "A Tank (8 HP) is already under fire when a tiny Swarm drone carrying 2 crystals appears at turn 3. " +
                           "It is fast and needs only 1 hit, but if it reaches the vault it steals 3 crystals.",
                Debrief = "Non-preemptive towers (FCFS, SJF, Priority) stay locked on the Tank, so the drone reaches the vault. " +
                          "SRTF preempts: at turn 3 the drone has 1 HP left versus the Tank's 5, so the Finisher switches, kills it, then returns to the Tank. " +
                          "Round Robin preempts too: the Tank's 2-turn quantum ends, the drone gets its turn and dies before reaching the vault.",
                Wave = new[] { new ProcessData(1, 0, 8, 1), new ProcessData(2, 3, 1, 2) },
                PathLength = 10, TargetCrystals = 18
            },
            new TrialDefinition
            {
                Number = 4, Title = "Mixed Wave",
                Lesson = "Predict the algorithm with the lowest average waiting time.",
                Briefing = "This is the worked example from our proposal. Build the tower you PREDICT will give the lowest " +
                           "average waiting time. After the run, all five algorithms (the four from the proposal plus Round Robin) are revealed side by side.",
                Debrief = "SRTF gives the lowest average waiting time (3.50): it preempts E1 at turn 1 for the shorter E2 and always runs the job " +
                          "closest to finishing. SRTF is provably optimal for average waiting time on one CPU.",
                Wave = new[] { new ProcessData(1, 0, 6, 1), new ProcessData(2, 1, 2, 0), new ProcessData(3, 2, 8, 3), new ProcessData(4, 3, 3, 2) },
                PathLength = 16, TargetCrystals = 0, PredictionTrial = true
            },
        };

        public static TrialAttempt Run(TrialDefinition trial, SchedulingAlgorithm algorithm)
        {
            var result = SchedulerFactory.Create(algorithm).Run(trial.Wave);
            var vault = VaultRules.Evaluate(trial.Wave, result, trial.PathLength);
            var attempt = new TrialAttempt { Trial = trial, Algorithm = algorithm, Result = result, Vault = vault };
            if (trial.PredictionTrial)
            {
                var all = new Dictionary<SchedulingAlgorithm, double>();
                foreach (SchedulingAlgorithm a in Enum.GetValues(typeof(SchedulingAlgorithm)))
                    all[a] = SchedulerFactory.Create(a).Run(trial.Wave).AverageWaitingTime;
                double best = all.Values.Min();
                attempt.BestByWaitingTime = all.Where(x => Math.Abs(x.Value - best) < 1e-9).Select(x => x.Key).ToArray();
                attempt.Won = attempt.BestByWaitingTime.Contains(algorithm);
            }
            else attempt.Won = vault.CrystalsRemaining >= trial.TargetCrystals;
            return attempt;
        }
    }
}
