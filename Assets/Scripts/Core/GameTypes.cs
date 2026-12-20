namespace KernelSiege
{
    public enum GameMode { SchedulerTrials, CustomWaveLab, DefenseCampaign }
    public enum SchedulingAlgorithm { FCFS, SJF, SRTF, Priority, RoundRobin, PriorityPreemptive }
    public enum EnemyPreset { Scout, Swarm, Carrier, Tank, Boss }
    public enum EnemyStatus { NotArrived, Ready, Executing, Destroyed, Escaped }
    public enum PlaybackState { Stopped, Playing, Paused, Finished }
}
