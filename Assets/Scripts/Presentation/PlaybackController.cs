using System;
using UnityEngine;
namespace KernelSiege
{
    public class PlaybackController : MonoBehaviour
    {
        public SceneBindings Scene;
        [Min(.05f)] public float SecondsPerTurn=.75f;
        public PlaybackState State { get; private set; }
        public int CurrentTurn { get; private set; }
        public int FrameIndex { get; private set; }
        public SimulationReplay Replay { get; private set; }
        public event Action<TurnSnapshot> FrameChanged;
        float elapsed;
        public void Load(SimulationReplay replay){Replay=replay;Reset();}
        public void Reset(){FrameIndex=-1;CurrentTurn=0;elapsed=0;State=PlaybackState.Stopped;Notify(null);}
        public void Play(){if(Replay==null||Replay.Turns.Count==0)return;if(State==PlaybackState.Finished)Reset();State=PlaybackState.Playing;}
        public void Pause(){if(State==PlaybackState.Playing)State=PlaybackState.Paused;}
        public void Step()
        {
            if(Replay==null||FrameIndex+1>=Replay.Turns.Count)return;
            FrameIndex++;var frame=Replay.Turns[FrameIndex];CurrentTurn=frame.Turn;Notify(frame);
            if(FrameIndex==Replay.Turns.Count-1)State=PlaybackState.Finished;else if(State!=PlaybackState.Playing)State=PlaybackState.Paused;
        }
        public void SetSpeed(float turnsPerSecond){SecondsPerTurn=1/Mathf.Clamp(turnsPerSecond,.25f,8);}
        void Notify(TurnSnapshot frame){if(FrameChanged!=null)FrameChanged(frame);}
        void Update()
        {
            if(State!=PlaybackState.Playing)return;elapsed+=Time.deltaTime;
            while(elapsed>=SecondsPerTurn && State==PlaybackState.Playing){elapsed-=SecondsPerTurn;Step();}
        }
    }
}
