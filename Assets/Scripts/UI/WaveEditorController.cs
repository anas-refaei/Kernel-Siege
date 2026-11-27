using System;
using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege.UI
{
    public class WaveEditorController : MonoBehaviour
    {
        public Transform TaskRowsRoot;
        public GameObject TaskRowPrefab;
        public WaveDefinition InitialWave;
        readonly List<ProcessData> tasks=new List<ProcessData>();
        public event Action Changed;
        void Awake(){if(InitialWave!=null)SetWave(InitialWave.CopyProcesses());}
        public ProcessData[] GetValidatedWave(){return WaveValidator.CopyAndValidate(tasks).ToArray();}
        public void SetWave(IEnumerable<ProcessData> input){var copy=WaveValidator.CopyAndValidate(input);tasks.Clear();tasks.AddRange(copy);Notify();}
        public void Add(ProcessData process){var copy=new List<ProcessData>(tasks);copy.Add(process);SetWave(copy);}
        public void Replace(int id,ProcessData process){var copy=new List<ProcessData>(tasks);int index=copy.FindIndex(p=>p.Id==id);if(index<0)throw new ArgumentException("Enemy does not exist.");copy[index]=process;SetWave(copy);}
        public void Remove(int id){tasks.RemoveAll(p=>p.Id==id);Notify();}
        public void ApplyPreset(int index){SetWave(WavePresets.Create(index));}
        public void Submit(){var app=FindAnyObjectByType<KernelSiegeApp>();if(app!=null)app.ApplyWave(GetValidatedWave());}
        void Notify(){if(Changed!=null)Changed();}
    }
}

