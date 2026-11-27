[System.Serializable]
public class ProcessData
{
    public int Id;
    public int ArrivalTime;
    public int BurstTime;
    public int Priority;

    public ProcessData(int id, int arrivalTime, int burstTime, int priority)
    {
        Id = id;
        ArrivalTime = arrivalTime;
        BurstTime = burstTime;
        Priority = priority;
    }
}