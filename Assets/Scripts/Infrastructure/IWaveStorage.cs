namespace KernelSiege
{
    public interface IWaveStorage
    {
        void Save(string name, ProcessData[] processes);
        ProcessData[] Load(string name);
        // Future implementation: versioned JSON in Application.persistentDataPath.
        // Revalidate loaded data before starting any simulation.
    }
}
