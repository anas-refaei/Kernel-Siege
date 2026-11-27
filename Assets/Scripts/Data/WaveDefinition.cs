using UnityEngine;
namespace KernelSiege
{
    [CreateAssetMenu(menuName = "Kernel Siege/Wave", fileName = "Wave")]
    public class WaveDefinition : ScriptableObject
    {
        public ProcessData[] Processes = new ProcessData[0];
        public ProcessData[] CopyProcesses()
        {
            var copy = new ProcessData[Processes.Length];
            for (int i = 0; i < copy.Length; i++)
            {
                var p = Processes[i];
                copy[i] = p == null ? null : new ProcessData(p.Id, p.ArrivalTime, p.BurstTime, p.Priority);
            }
            return copy;
        }
    }
}
