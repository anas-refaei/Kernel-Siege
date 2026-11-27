namespace KernelSiege
{
    public static class WavePresets
    {
        public static readonly string[] Names={"Proposal example","Convoy","Carrier priority","Ambush / preemption","Mixed wave","Idle arrivals","Equal arrivals"};
        public static ProcessData[] Create(int index)
        {
            switch(index)
            {
                case 1:return new[]{new ProcessData(1,0,20,1),new ProcessData(2,0,2,0),new ProcessData(3,0,1,0)};
                case 2:return new[]{new ProcessData(1,0,5,0),new ProcessData(2,1,4,3),new ProcessData(3,2,2,1)};
                case 3:return new[]{new ProcessData(1,0,12,2),new ProcessData(2,2,2,0),new ProcessData(3,3,1,3)};
                case 4:return new[]{new ProcessData(1,0,3,0),new ProcessData(2,1,5,2),new ProcessData(3,2,8,3),new ProcessData(4,3,2,1),new ProcessData(5,6,12,3)};
                case 5:return new[]{new ProcessData(1,2,2,0),new ProcessData(2,10,3,1)};
                case 6:return new[]{new ProcessData(3,0,3,2),new ProcessData(1,0,3,2),new ProcessData(2,0,3,2)};
                default:return new[]{new ProcessData(1,0,6,1),new ProcessData(2,1,2,0),new ProcessData(3,2,8,3),new ProcessData(4,3,3,2)};
            }
        }
        public static ProcessData Enemy(EnemyPreset preset,int id,int arrival)
        {
            int[] hp={2,1,5,15,30};int[] priority={0,0,3,2,3};
            return new ProcessData(id,arrival,hp[(int)preset],priority[(int)preset]);
        }
    }
}
