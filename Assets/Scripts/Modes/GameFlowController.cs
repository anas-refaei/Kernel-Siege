using UnityEngine;
namespace KernelSiege
{
    public class GameFlowController : MonoBehaviour
    {
        public GameMode SelectedMode;
        public LevelDefinition SelectedLevel;
        public SceneBindings Scene;
        public PlaybackController Playback;
        public UI.ScreenRouter Screens;
        KernelSiegeApp App { get { return FindAnyObjectByType<KernelSiegeApp>(); } }
        public void OpenTrials(){SelectedMode=GameMode.SchedulerTrials;OpenMode();}
        public void OpenLab(){SelectedMode=GameMode.CustomWaveLab;OpenMode();}
        public void OpenCampaign(){SelectedMode=GameMode.DefenseCampaign;OpenMode();}
        void OpenMode(){if(App!=null)App.SetGameMode(SelectedMode);}
        public void Run(){if(App!=null)App.StartSimulation();}
        public void Pause(){if(Playback!=null)Playback.Pause();}
        public void Play(){if(Playback!=null)Playback.Play();}
        public void Step(){if(Playback!=null){Playback.Pause();Playback.Step();}}
        public void Restart(){if(Playback!=null)Playback.Reset();}
    }
}

