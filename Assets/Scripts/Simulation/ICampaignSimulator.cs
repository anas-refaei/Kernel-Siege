using System.Collections.Generic;
namespace KernelSiege
{
    // Separate from single-CPU schedulers: range, escapes and multiple CPUs change the model.
    public interface ICampaignSimulator
    {
        SimulationReplay Run(IReadOnlyList<ProcessData> wave, IReadOnlyList<TowerRuntimeState> towers,
            int pathTileCount, int targetCrystals);
    }
}
