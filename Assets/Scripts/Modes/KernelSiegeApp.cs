using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
namespace KernelSiege
{
    // Functional code-only game shell. Model prefabs can be supplied on KernelSiegeWorld later.
    public class KernelSiegeApp : MonoBehaviour
    {
        [Serializable] class InputRow
        {
            public string Id,Arrival,HP,Priority;
            public InputRow(ProcessData p){Id=p.Id.ToString();Arrival=p.ArrivalTime.ToString();HP=p.BurstTime.ToString();Priority=p.Priority.ToString();}
        }
        public GameObject EnemyPrefab;
        public GameObject TowerPrefab;
        public KernelSiegeWorld World { get; private set; }
        public PlaybackController Player { get; private set; }
        readonly List<InputRow> rows=new List<InputRow>();
        readonly Dictionary<SchedulingAlgorithm,SchedulerResult> comparison=new Dictionary<SchedulingAlgorithm,SchedulerResult>();
        readonly List<Camera> previousCameras=new List<Camera>();
        readonly List<Light> previousLights=new List<Light>();
        GameMode mode=GameMode.CustomWaveLab;
        SchedulingAlgorithm algorithm=SchedulingAlgorithm.FCFS;
        ProcessData[] runWave;
        List<TowerRuntimeState> runTowers;
        SchedulerResult selectedResult;
        SimulationReplay replay;
        TurnSnapshot shown;
        JsonWaveStorage storage;
        int preset,enemyPreset;int[] slots={1,2,3,4};int target=12;
        string saveName="my_wave",message="Edit a wave, then Run all algorithms. Click a result to replay it.";
        AudioSource audioSource;AudioClip turnSound;bool soundEnabled;
        bool error,initialized;float speed=2,scale;Vector2 inputScroll,resultScroll;
        GUIStyle title,subtitle,body,small,button,field,heading;int fontBucket=-1;
        readonly string[] algorithms={"FCFS / Sentinel","SJF / Sniper","SRTF / Finisher","Priority / Guardian"};
        readonly string[] slotNames={"Empty","FCFS","SJF","SRTF","Priority"};
        void Awake()
        {
            // Preserve scene camera/light settings and restore on removal.
            foreach(var camera in FindObjectsByType<Camera>())if(camera.enabled){previousCameras.Add(camera);camera.enabled=false;}
            foreach(var light in FindObjectsByType<Light>())if(light.enabled){previousLights.Add(light);light.enabled=false;}
            World=gameObject.AddComponent<KernelSiegeWorld>();World.EnemyPrefab=EnemyPrefab;World.TowerPrefab=TowerPrefab;World.Build();
            Player=gameObject.GetComponent<PlaybackController>();if(Player==null)Player=gameObject.AddComponent<PlaybackController>();
            Player.FrameChanged+=OnFrame;
            storage=new JsonWaveStorage(Path.Combine(Application.persistentDataPath,"Waves"));
            SetRows(WavePresets.Create(0));
            audioSource=gameObject.AddComponent<AudioSource>();audioSource.playOnAwake=false;audioSource.volume=.12f;
            turnSound=AudioClip.Create("TowerShot",2205,1,44100,false);var samples=new float[2205];for(int i=0;i<samples.Length;i++)samples[i]=Mathf.Sin(2*Mathf.PI*520*i/44100f)*(1-i/(float)samples.Length);turnSound.SetData(samples,0);
            initialized=true;
        }
        void OnDestroy()
        {
            if(Player!=null)Player.FrameChanged-=OnFrame;
            if(turnSound!=null)Destroy(turnSound);
            foreach(var camera in previousCameras)if(camera!=null)camera.enabled=true;
            foreach(var light in previousLights)if(light!=null)light.enabled=true;
        }
        void OnFrame(TurnSnapshot frame){shown=frame;if(World!=null)World.Display(frame,Player.SecondsPerTurn);if(soundEnabled&&frame!=null&&frame.Actions.Any(a=>a.TargetProcessId.HasValue)&&audioSource!=null)audioSource.PlayOneShot(turnSound);}
        void SetRows(IEnumerable<ProcessData> wave){rows.Clear();foreach(var p in wave)rows.Add(new InputRow(p));}
        ProcessData[] Parse()
        {
            var wave=new List<ProcessData>();
            for(int i=0;i<rows.Count;i++)
            {
                int id,arrival,hp,priority;var r=rows[i];
                if(!int.TryParse(r.Id,out id)||!int.TryParse(r.Arrival,out arrival)||!int.TryParse(r.HP,out hp)||!int.TryParse(r.Priority,out priority))throw new ArgumentException("Row "+(i+1)+": fill every cell with a whole number.");
                wave.Add(new ProcessData(id,arrival,hp,priority));
            }
            return WaveValidator.CopyAndValidate(wave).ToArray();
        }
        void Act(Action action){try{action();error=false;}catch(Exception ex){message=ex.Message;error=true;Debug.LogWarning("Kernel Siege: "+ex.Message);}}
        void ClearRun(){Player.Reset();replay=null;selectedResult=null;comparison.Clear();shown=null;World.Configure(new ProcessData[0],new List<TowerRuntimeState>());}
        void ChangeMode(GameMode next)
        {
            mode=next;ClearRun();
            if(mode==GameMode.SchedulerTrials){SetRows(WavePresets.Create(preset));message="Trials: choose a fixed wave and algorithm. Full coverage; every enemy completes.";}
            else if(mode==GameMode.CustomWaveLab)message="Lab: edit the wave, run all four algorithms, then compare and replay.";
            else message="Campaign: choose one tower per slot. Equal cost 1; budget 4. Priority = crystals stolen on escape.";
        }
        void Run()
        {
            var wave=Parse();
            if(mode==GameMode.DefenseCampaign)
            {
                var placements=new List<TowerRuntimeState>();
                for(int i=0;i<4;i++)if(slots[i]>0)placements.Add(new TowerRuntimeState{TowerId=i+1,SlotIndex=i,Algorithm=(SchedulingAlgorithm)(slots[i]-1)});
                var candidate=new CampaignSimulator().Run(wave,placements,24,target);
                comparison.Clear();selectedResult=null;runWave=wave;runTowers=placements;replay=candidate;
                World.Configure(runWave,runTowers);Player.Load(replay);Player.SetSpeed(speed);Player.Play();
                message="Campaign ready. Target: "+target+" crystals. Escaped enemies are excluded from completion metrics.";return;
            }
            var candidates=new Dictionary<SchedulingAlgorithm,SchedulerResult>();
            if(mode==GameMode.CustomWaveLab)
                foreach(SchedulingAlgorithm a in Enum.GetValues(typeof(SchedulingAlgorithm)))candidates[a]=SchedulerFactory.Create(a).Run(wave);
            else candidates[algorithm]=SchedulerFactory.Create(algorithm).Run(wave);
            runWave=wave;comparison.Clear();foreach(var pair in candidates)comparison.Add(pair.Key,pair.Value);
            SelectSchedule(algorithm);
            message=mode==GameMode.CustomWaveLab?Recommendation():"Trial ready. Change the algorithm and run the same fixed wave to compare.";
        }
        string Recommendation()
        {
            if(comparison.Count==0)return "";
            double minimum=comparison.Values.Min(r=>r.AverageWaitingTime);
            var names=comparison.Where(x=>Math.Abs(x.Value.AverageWaitingTime-minimum)<.000001).Select(x=>x.Key.ToString()).ToArray();
            return (names.Length>1?"Tied lowest average waiting: ":"Lowest average waiting: ")+string.Join(", ",names)+" ("+minimum.ToString("F2",CultureInfo.InvariantCulture)+").";
        }
        void SelectSchedule(SchedulingAlgorithm choice)
        {
            if(!comparison.ContainsKey(choice))choice=comparison.Keys.First();
            algorithm=choice;selectedResult=comparison[choice];
            replay=ReplayFactory.FromSchedule(runWave,selectedResult,mode);
            runTowers=new List<TowerRuntimeState>{new TowerRuntimeState{TowerId=1,SlotIndex=1,Algorithm=choice}};
            World.Configure(runWave,runTowers);Player.Load(replay);Player.SetSpeed(speed);Player.Play();
        }
        public void ApplyWave(ProcessData[] wave){SetRows(WaveValidator.CopyAndValidate(wave));ClearRun();}
        public void StartSimulation(){Act(Run);}
        public void SetGameMode(GameMode value){ChangeMode(value);}
        public SchedulerResult CurrentResult { get {return selectedResult;} }
        public SimulationReplay CurrentReplay { get {return replay;} }
        void Styles()
        {
            int bucket=Mathf.RoundToInt(scale*100);if(fontBucket==bucket)return;fontBucket=bucket;
            title=new GUIStyle(GUI.skin.label){fontSize=30,fontStyle=FontStyle.Bold};title.normal.textColor=new Color(.3f,.9f,1);
            subtitle=new GUIStyle(GUI.skin.label){fontSize=16,wordWrap=true};
            body=new GUIStyle(GUI.skin.label){fontSize=15,wordWrap=true};
            small=new GUIStyle(GUI.skin.label){fontSize=13,wordWrap=true};
            heading=new GUIStyle(body){fontStyle=FontStyle.Bold};
            button=new GUIStyle(GUI.skin.button){fontSize=15,fixedHeight=32};
            field=new GUIStyle(GUI.skin.textField){fontSize=16,fixedHeight=30};
        }
        bool showResults;
        bool orbiting;

        void HandleBoardCamera(Rect board)
        {
            var input=Event.current;
            bool overBoard=board.Contains(input.mousePosition);
            if(input.type==EventType.MouseDown && input.button==0 && overBoard){orbiting=true;input.Use();}
            else if(input.type==EventType.MouseUp && input.button==0){orbiting=false;}
            else if(input.type==EventType.MouseDrag && input.button==0 && orbiting){World.Orbit(input.delta);input.Use();}
            else if(input.type==EventType.ScrollWheel && overBoard){World.Zoom(input.delta.y);input.Use();}
        }

        void OnGUI()
        {
            if(!initialized)return;
            scale=Mathf.Min(Screen.width/1600f,Screen.height/900f);if(scale<=0)return;
            var old=GUI.matrix;GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,Vector3.one*scale);Styles();
            float width=Screen.width/scale;
            GUI.Box(new Rect(0,0,width,115),GUIContent.none);
            GUI.Label(new Rect(24,12,550,42),"KERNEL SIEGE",title);
            GUI.Label(new Rect(26,56,620,30),"CPU scheduling, brought to the battlefield",subtitle);
            var selected=(GameMode)GUI.SelectionGrid(new Rect(690,22,Mathf.Min(880,width-710),42),(int)mode,new[]{"Scheduler Trials","Custom Wave Lab","Defense Campaign"},3,button);
            if(selected!=mode)ChangeMode(selected);
            GUI.Label(new Rect(690,72,width-710,32),"1 turn = 1 CPU unit  |  1 shot = 1 HP  |  Higher priority number wins",small);
            GUILayout.BeginArea(new Rect(16,128,430,710),GUI.skin.box);InputPanel();GUILayout.EndArea();
            GUI.Label(new Rect(470,126,width-660,28),mode==GameMode.DefenseCampaign?"DEFENSE BOARD  |  finite range, four tower slots":"SCHEDULER VIEW  |  full coverage, no escape",heading);
            if(GUI.Button(new Rect(width-190,130,158,36),showResults?"Back to arena":"Show results",button))showResults=!showResults;
            if(showResults)
            {
                GUI.color=new Color(.045f,.07f,.10f);
                GUI.DrawTexture(new Rect(465,174,width-481,578),Texture2D.whiteTexture);
                GUI.color=Color.white;
                GUILayout.BeginArea(new Rect(465,174,width-481,578),GUI.skin.box);ResultsPanel();GUILayout.EndArea();
            }
            else
            {
                HandleBoardCamera(new Rect(455,170,width-471,582));
                World.DrawLabels(scale);
                GUI.Label(new Rect(475,717,390,25),"Drag to orbit  |  Scroll to zoom",small);
            }
            GUILayout.BeginArea(new Rect(465,763,width-481,72),GUI.skin.box);PlaybackPanel();GUILayout.EndArea();
            GUI.color=error?new Color(1,.55f,.45f):new Color(.6f,1,.85f);
            GUI.Box(new Rect(16,848,width-32,44),message);GUI.color=Color.white;
            if(!string.IsNullOrEmpty(GUI.tooltip))GUI.Label(new Rect(480,820,width-500,25),GUI.tooltip,small);
            GUI.matrix=old;
        }
        void InputPanel()
        {
            GUILayout.Label(mode==GameMode.SchedulerTrials?"FIXED TRIAL WAVE":"WAVE EDITOR",heading);
            GUILayout.BeginHorizontal();
            if(GUILayout.Button("<",button,GUILayout.Width(35)))Act(()=>{preset=(preset+WavePresets.Names.Length-1)%WavePresets.Names.Length;SetRows(WavePresets.Create(preset));ClearRun();});
            GUILayout.Label(WavePresets.Names[preset],body);
            if(GUILayout.Button(">",button,GUILayout.Width(35)))Act(()=>{preset=(preset+1)%WavePresets.Names.Length;SetRows(WavePresets.Create(preset));ClearRun();});
            GUILayout.EndHorizontal();
            GUILayout.Label("ID         Arrival        HP          Priority",small);
            inputScroll=GUILayout.BeginScrollView(inputScroll,GUILayout.Height(mode==GameMode.DefenseCampaign?120:220));
            bool editable=mode!=GameMode.SchedulerTrials;
            for(int i=0;i<rows.Count;i++)
            {
                var r=rows[i];GUILayout.BeginHorizontal();GUI.enabled=editable;
                r.Id=Cell(r.Id,1,int.MaxValue,45);r.Arrival=Cell(r.Arrival,0,int.MaxValue,80);r.HP=Cell(r.HP,1,30,65);r.Priority=Cell(r.Priority,0,3,65);
                if(GUILayout.Button("X",button,GUILayout.Width(32))){rows.RemoveAt(i);GUI.enabled=true;GUILayout.EndHorizontal();break;}
                GUI.enabled=true;GUILayout.EndHorizontal();
            }
            GUILayout.EndScrollView();
            GUI.enabled=editable;
            GUILayout.BeginHorizontal();enemyPreset=GUILayout.SelectionGrid(enemyPreset,new[]{"Scout","Swarm","Carrier","Tank","Boss"},5,GUI.skin.button);GUILayout.EndHorizontal();
            GUI.enabled=editable&&rows.Count<15;
            if(GUILayout.Button("+ Add enemy ("+rows.Count+" / 15)",button))
            {
                int id=1;while(rows.Any(r=>r.Id==id.ToString()))id++;
                rows.Add(new InputRow(WavePresets.Enemy((EnemyPreset)enemyPreset,id,rows.Count)));
            }
            GUI.enabled=true;
            GUILayout.Label("Arrival >= 0   |   HP 1-30   |   Priority 0-3",small);
            if(mode==GameMode.DefenseCampaign)
            {
                GUILayout.Label("BUILD TOWERS  |  cost 1, budget 4",heading);
                for(int i=0;i<4;i++)
                {
                    GUILayout.BeginHorizontal();GUILayout.Label("Slot "+(i+1),GUILayout.Width(48));slots[i]=GUILayout.SelectionGrid(slots[i],slotNames,5,GUI.skin.button);GUILayout.EndHorizontal();
                }
                GUILayout.Label("Victory target: "+target+" / 20 crystals",small);target=Mathf.RoundToInt(GUILayout.HorizontalSlider(target,0,20));
            }
            else
            {
                GUILayout.Label("ALGORITHM TO REPLAY",heading);
                var next=(SchedulingAlgorithm)GUILayout.SelectionGrid((int)algorithm,algorithms,2,button);
                if(next!=algorithm){algorithm=next;if(comparison.ContainsKey(next))Act(()=>SelectSchedule(next));}
            }
            GUI.backgroundColor=new Color(.25f,.85f,.95f);
            if(GUILayout.Button(mode==GameMode.CustomWaveLab?"RUN ALL FOUR ALGORITHMS":"START SIMULATION",button))Act(Run);
            GUI.backgroundColor=Color.white;
            GUILayout.Space(8);GUILayout.Label("SAVE / LOAD WAVE",heading);
            saveName=GUILayout.TextField(saveName,64,field);
            GUILayout.BeginHorizontal();
            GUI.enabled=editable;
            if(GUILayout.Button("Save",button))Act(()=>{storage.Save(saveName,Parse());message="Wave saved: "+saveName;});
            if(GUILayout.Button("Load",button))Act(()=>{SetRows(storage.Load(saveName));ClearRun();message="Wave loaded: "+saveName;});
            GUI.enabled=true;
            if(GUILayout.Button("List",button))Act(()=>{message="Saved waves: "+string.Join(", ",storage.ListNames());});
            GUILayout.EndHorizontal();
            GUILayout.Label("Save a wave, not the playback. Results always recompute from its inputs.",small);
        }
        string Cell(string value,int min,int max,float width)
        {
            int parsed;bool valid=int.TryParse(value,out parsed)&&parsed>=min&&parsed<=max;
            GUI.backgroundColor=valid?Color.white:new Color(1,.35f,.35f);
            string result=GUILayout.TextField(value,10,field,GUILayout.Width(width));GUI.backgroundColor=Color.white;return result;
        }
        void PlaybackPanel()
        {
            GUILayout.BeginHorizontal();GUI.enabled=replay!=null;
            if(GUILayout.Button(Player.State==PlaybackState.Playing?"Pause":"Play",button,GUILayout.Width(80))){if(Player.State==PlaybackState.Playing)Player.Pause();else Player.Play();}
            if(GUILayout.Button("Step",button,GUILayout.Width(70))){Player.Pause();Player.Step();}
            if(GUILayout.Button("Reset",button,GUILayout.Width(70)))Player.Reset();
            GUI.enabled=true;soundEnabled=GUILayout.Toggle(soundEnabled,"Sound",GUILayout.Width(65));GUILayout.Label("Turn "+Player.CurrentTurn+"  |  "+Player.State,body,GUILayout.Width(175));
            GUILayout.Label("Speed "+speed.ToString("F1")+"x",small,GUILayout.Width(90));speed=GUILayout.HorizontalSlider(speed,.25f,8,GUILayout.Width(140));Player.SetSpeed(speed);
            GUILayout.EndHorizontal();
            if(mode==GameMode.DefenseCampaign)
            {
                int crystals=shown==null?20:shown.CrystalsRemaining;
                string outcome=Player.State==PlaybackState.Finished?(replay.Won?"VICTORY":"DEFEAT"):"Defending";
                GUILayout.Label(outcome+"  |  Crystals "+crystals+" / 20  |  Target "+target+"  |  One target per tower per turn",small);
            }
            else GUILayout.Label("Full coverage. Enemy movement is cosmetic; CPU order and metrics come from the integer scheduler.",small);
        }
        void ResultsPanel()
        {
            if(replay==null){GUILayout.Label("Ready when you are",heading);GUILayout.Label("Choose a wave and run a simulation. Scheduling results, Gantt timelines and comparisons appear here.",body);return;}
            resultScroll=GUILayout.BeginScrollView(resultScroll);
            if(mode==GameMode.CustomWaveLab)
            {
                GUILayout.Label("COMPARISON      Average waiting / turnaround / response",heading);
                double wt=comparison.Values.Min(x=>x.AverageWaitingTime),tat=comparison.Values.Min(x=>x.AverageTurnaroundTime),rt=comparison.Values.Min(x=>x.AverageResponseTime);
                foreach(var pair in comparison)
                {
                    GUILayout.BeginHorizontal();
                    if(GUILayout.Button(pair.Key.ToString(),button,GUILayout.Width(115)))Act(()=>SelectSchedule(pair.Key));
                    Metric(pair.Value.AverageWaitingTime,wt);Metric(pair.Value.AverageTurnaroundTime,tat);Metric(pair.Value.AverageResponseTime,rt);
                    GUILayout.EndHorizontal();
                }
                GUILayout.Label(Recommendation()+"  Green = best in that column.",small);
                foreach(var pair in comparison){GUILayout.Label(pair.Key.ToString(),small);DrawGantt(pair.Value.Timeline,830,22);}
            }
            else if(mode==GameMode.DefenseCampaign)
            {
                GUILayout.Label("CAMPAIGN  |  metrics include completed enemies only",heading);
                int frameIndex=Player.FrameIndex;
                if(frameIndex<0){GUILayout.Label("Press Play or Step to inspect turns.",body);}
                else
                {
                    int destroyed=shown.Enemies.Count(x=>x.Status==EnemyStatus.Destroyed),escaped=shown.Enemies.Count(x=>x.Status==EnemyStatus.Escaped);
                    GUILayout.Label("Destroyed: "+destroyed+"  |  Escaped: "+escaped+"  |  Crystals: "+shown.CrystalsRemaining,body);
                    GUILayout.Label("Enemy     HP left     State          CT       TAT       WT       RT",small);
                    var complete=new List<ProcessResult>();
                    foreach(var p in runWave)
                    {
                        var s=shown.Enemies.Find(x=>x.ProcessId==p.Id);if(s==null)continue;
                        if(s.CompletionTime.HasValue && s.FirstShotTime.HasValue)
                        {
                            var r=new ProcessResult(p,s.FirstShotTime.Value,s.CompletionTime.Value);complete.Add(r);MetricRow(r);
                        }
                        else GUILayout.Label("E"+p.Id+"          "+s.RemainingHP+"          "+s.Status+"       CT/TAT/WT: --      RT: "+(s.FirstShotTime.HasValue?(s.FirstShotTime.Value-p.ArrivalTime).ToString():"--"),small);
                    }
                    if(complete.Count>0){var completed=new SchedulerResult(complete,new List<ExecutionSegment>());GUILayout.Label(Averages(completed),body);}
                }
                foreach(var tower in runTowers)
                {
                    GUILayout.Label("Tower "+tower.TowerId+" / "+tower.Algorithm,small);
                    DrawGantt(CampaignTimeline(tower.TowerId),830,24);
                }
            }
            else DrawGantt(selectedResult.Timeline,830,26);
            if(selectedResult!=null)
            {
                GUILayout.Space(8);GUILayout.Label(algorithm+"  |  "+Averages(selectedResult),heading);
                GUILayout.Label("Enemy          CT          TAT          WT          RT",small);
                foreach(var process in selectedResult.Processes)MetricRow(process);
            }
            if(GUILayout.Button("Export results (CSV)",button,GUILayout.Width(220)))Act(Export);
            GUILayout.EndScrollView();
        }
        void Metric(double value,double best)
        {
            var old=GUI.color;if(Math.Abs(value-best)<.000001)GUI.color=new Color(.5f,1,.65f);
            GUILayout.Label(value.ToString("F2",CultureInfo.InvariantCulture),body,GUILayout.Width(150));GUI.color=old;
        }
        void MetricRow(ProcessResult r){GUILayout.Label(string.Format(CultureInfo.InvariantCulture,"E{0,-10} {1,-10} {2,-10} {3,-10} {4}",r.ProcessId,r.CompletionTime,r.TurnaroundTime,r.WaitingTime,r.ResponseTime),small);}
        string Averages(SchedulerResult r){return string.Format(CultureInfo.InvariantCulture,"Avg WT {0:F2}   TAT {1:F2}   RT {2:F2}",r.AverageWaitingTime,r.AverageTurnaroundTime,r.AverageResponseTime);}
        void DrawGantt(IReadOnlyList<ExecutionSegment> timeline,float width,float height)
        {
            Rect box=GUILayoutUtility.GetRect(width,height+19,GUILayout.MaxWidth(width));if(timeline.Count==0)return;
            int total=timeline[timeline.Count-1].EndTime;if(total<=0)return;
            foreach(var s in timeline)
            {
                float left=box.x+(float)((double)s.StartTime/total)*box.width;
                float w=(float)((double)(s.EndTime-s.StartTime)/total)*box.width;
                GUI.color=s.ProcessId.HasValue?KernelSiegeWorld.AlgorithmColor(s.ProcessId.Value%4):Color.gray;
                GUI.DrawTexture(new Rect(left,box.y,Mathf.Max(w-1,1),height),Texture2D.whiteTexture);GUI.color=Color.white;
                string label=s.ProcessId.HasValue?"E"+s.ProcessId.Value:"Idle";
                GUI.Label(new Rect(left+2,box.y,Mathf.Max(w-3,1),height),new GUIContent(w>35?label:"",label+" ["+s.StartTime+", "+s.EndTime+")"),small);
                if(w>55)GUI.Label(new Rect(left,box.y+height,w,18),s.StartTime.ToString(),small);
            }
            GUI.Label(new Rect(box.xMax-65,box.y+height,65,18),total.ToString(),small);
            if(Player.CurrentTurn<=total && replay!=null)
            {float x=box.x+(float)((double)Player.CurrentTurn/total)*box.width;GUI.DrawTexture(new Rect(x,box.y,2,height),Texture2D.whiteTexture);}
        }
        List<ExecutionSegment> CampaignTimeline(int towerId)
        {
            var result=new List<ExecutionSegment>();int previous=0;
            if(replay==null)return result;
            int end=Player.FrameIndex<0?-1:Player.FrameIndex;
            for(int i=0;i<=end;i++)
            {
                var f=replay.Turns[i];if(f.Turn>previous+1)SchedulerEngine.Append(result,null,previous,f.Turn-1);
                var a=f.Actions.Find(x=>x.TowerId==towerId);SchedulerEngine.Append(result,a==null?null:a.TargetProcessId,f.Turn-1,f.Turn);previous=f.Turn;
            }
            return result;
        }
        void Export()
        {
            string folder=Path.Combine(Application.persistentDataPath,"Results");Directory.CreateDirectory(folder);
            var csv=new StringBuilder("Algorithm,Enemy,Arrival,Burst,CT,TAT,WT,RT,State\n");
            if(mode==GameMode.DefenseCampaign)
            {
                var final=replay.Turns[replay.Turns.Count-1];
                foreach(var p in runWave)
                {
                    var s=final.Enemies.Find(x=>x.ProcessId==p.Id);
                    string ct="",tat="",wt="",rt=s.FirstShotTime.HasValue?(s.FirstShotTime.Value-p.ArrivalTime).ToString():"";
                    if(s.CompletionTime.HasValue){ct=s.CompletionTime.Value.ToString();tat=(s.CompletionTime.Value-p.ArrivalTime).ToString();wt=(s.CompletionTime.Value-p.ArrivalTime-p.BurstTime).ToString();}
                    csv.AppendLine("Campaign,E"+p.Id+","+p.ArrivalTime+","+p.BurstTime+","+ct+","+tat+","+wt+","+rt+","+s.Status);
                }
            }
            else foreach(var pair in comparison)foreach(var r in pair.Value.Processes)
                csv.AppendLine(pair.Key+",E"+r.ProcessId+","+r.ArrivalTime+","+r.BurstTime+","+r.CompletionTime+","+r.TurnaroundTime+","+r.WaitingTime+","+r.ResponseTime+",Completed");
            string path=Path.Combine(folder,"results_"+DateTime.Now.ToString("yyyyMMdd_HHmmss_fff")+".csv");File.WriteAllText(path,csv.ToString());message="Results exported: "+path;
        }
    }
}



