using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege
{
    // Replace prefabs in the Inspector when final art is available. Logic remains in pure simulators.
    public class KernelSiegeWorld : MonoBehaviour
    {
        public GameObject EnemyPrefab;
        public GameObject TowerPrefab;
        public Camera WorldCamera { get; private set; }
        readonly Dictionary<int,GameObject> enemies=new Dictionary<int,GameObject>();
        readonly Dictionary<int,GameObject> towers=new Dictionary<int,GameObject>();
        readonly Dictionary<int,LineRenderer> beams=new Dictionary<int,LineRenderer>();
        readonly List<Material> materials=new List<Material>();
        Transform generated; Material ground,path,vault; readonly Material[] accents=new Material[4];
        public static Color AlgorithmColor(int a){return new[]{new Color(.2f,.85f,1),new Color(.5f,1,.5f),new Color(1,.7f,.2f),new Color(.9f,.4f,1)}[a%4];}
        public void Build()
        {
            generated=new GameObject("GeneratedBoard").transform;generated.SetParent(transform,false);
            ground=MakeMaterial(new Color(.025f,.055f,.09f));path=MakeMaterial(new Color(.08f,.19f,.25f));vault=MakeMaterial(new Color(.15f,.9f,.9f));
            for(int a=0;a<4;a++)accents[a]=MakeMaterial(AlgorithmColor(a));
            Make("Ground",PrimitiveType.Cube,new Vector3(11.5f,-.4f,0),new Vector3(30,.4f,12),ground);
            for(int i=0;i<24;i++)Make("PathTile_"+i,PrimitiveType.Cube,new Vector3(i,-.08f,0),new Vector3(.93f,.16f,1.8f),path);
            Make("SpawnGate",PrimitiveType.Cube,new Vector3(-1,.8f,0),new Vector3(.3f,1.6f,2.5f),accents[0]);
            Make("DataVault",PrimitiveType.Cube,new Vector3(24,1,0),new Vector3(1.6f,2,2),vault);
            var cam=new GameObject("BoardCamera");cam.transform.SetParent(generated);WorldCamera=cam.AddComponent<Camera>();
            WorldCamera.clearFlags=CameraClearFlags.SolidColor;WorldCamera.backgroundColor=new Color(.035f,.065f,.10f);
            WorldCamera.orthographic=true;WorldCamera.orthographicSize=8.7f;
            cam.transform.position=new Vector3(11.5f,22,-14);cam.transform.LookAt(new Vector3(11.5f,0,0));WorldCamera.depth=10;
            var light=new GameObject("BoardLight");light.transform.SetParent(generated);var l=light.AddComponent<Light>();l.type=LightType.Directional;l.intensity=1.4f;light.transform.rotation=Quaternion.Euler(45,-25,0);
            Resize();
        }
        public void Resize(){if(WorldCamera!=null)WorldCamera.rect=new Rect(.29f,.50f,.695f,.35f);}
        Material MakeMaterial(Color color)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)shader=Shader.Find("Standard");
            var material=new Material(shader);material.color=color;materials.Add(material);return material;
        }
        GameObject Make(string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(generated,false);go.transform.localPosition=position;go.transform.localScale=scale;
            var renderer=go.GetComponent<Renderer>();if(renderer!=null)renderer.sharedMaterial=material;
            var collider=go.GetComponent<Collider>();if(collider!=null)Destroy(collider);return go;
        }
        public void Configure(IReadOnlyList<ProcessData> wave,IReadOnlyList<TowerRuntimeState> placements)
        {
            foreach(var e in enemies.Values)Destroy(e);enemies.Clear();
            foreach(var tower in towers.Values)Destroy(tower);towers.Clear();
            foreach(var beam in beams.Values)Destroy(beam.gameObject);beams.Clear();
            foreach(var p in wave)
            {
                var e=EnemyPrefab!=null?Instantiate(EnemyPrefab,generated):Make("E"+p.Id,PrimitiveType.Capsule,Vector3.zero,new Vector3(.55f,.5f,.55f),accents[p.Priority]);
                e.name="E"+p.Id;var view=e.GetComponent<EnemyView>();if(view==null)e.AddComponent<EnemyView>();
                enemies.Add(p.Id,e);e.SetActive(false);
            }
            foreach(var p in placements)
            {
                var tower=TowerPrefab!=null?Instantiate(TowerPrefab,generated):Make("Tower_"+p.TowerId,PrimitiveType.Cylinder,Vector3.zero,new Vector3(.9f,1,.9f),accents[(int)p.Algorithm]);
                tower.name="Tower_"+p.TowerId;tower.transform.localPosition=new Vector3(Mathf.Round((p.SlotIndex+1)*23/5f),.8f,p.SlotIndex%2==0?3:-3);
                var view=tower.GetComponent<TowerView>();if(view==null)view=tower.AddComponent<TowerView>();
                if(view.TurretPivot==null){var pivot=Make("Turret",PrimitiveType.Cube,tower.transform.localPosition+Vector3.up,new Vector3(.5f,.4f,1.3f),accents[(int)p.Algorithm]);pivot.transform.SetParent(tower.transform,true);view.TurretPivot=pivot.transform;}
                towers.Add(p.TowerId,tower);
                var beamObject=new GameObject("Shot_"+p.TowerId);beamObject.transform.SetParent(generated);var line=beamObject.AddComponent<LineRenderer>();
                line.sharedMaterial=accents[(int)p.Algorithm];line.positionCount=2;line.startWidth=.07f;line.endWidth=.025f;line.enabled=false;beams.Add(p.TowerId,line);
            }
        }
        public void Display(TurnSnapshot snapshot)
        {
            foreach(var e in enemies.Values)e.SetActive(false);foreach(var b in beams.Values)b.enabled=false;
            if(snapshot==null)return;
            foreach(var s in snapshot.Enemies)
            {
                if(s.Status==EnemyStatus.NotArrived || s.Status==EnemyStatus.Destroyed || s.Status==EnemyStatus.Escaped)continue;
                GameObject e;if(!enemies.TryGetValue(s.ProcessId,out e))continue;e.SetActive(true);
                var destination=new Vector3(s.PathTile,.65f,(s.ProcessId%3-1)*.45f);
                var view=e.GetComponent<EnemyView>();view.SetState(s.ProcessId,s.RemainingHP,destination);
            }
            foreach(var action in snapshot.Actions)
            {
                if(!action.TargetProcessId.HasValue)continue;
                GameObject tower,enemy;LineRenderer beam;
                if(!towers.TryGetValue(action.TowerId,out tower)||!enemies.TryGetValue(action.TargetProcessId.Value,out enemy))continue;
                var state=snapshot.Enemies.Find(x=>x.ProcessId==action.TargetProcessId.Value);
                Vector3 target=state==null?enemy.transform.position:new Vector3(state.PathTile,.8f,(state.ProcessId%3-1)*.45f);
                tower.GetComponent<TowerView>().AimAt(target);
                if(beams.TryGetValue(action.TowerId,out beam)){beam.enabled=true;beam.SetPosition(0,tower.transform.position+Vector3.up);beam.SetPosition(1,target);}
            }
        }
        void Update(){Resize();}
        public void DrawLabels(float guiScale)
        {
            if(WorldCamera==null)return;
            foreach(var e in enemies.Values)if(e.activeSelf)
            {
                var point=WorldCamera.WorldToScreenPoint(e.transform.position+Vector3.up*1.3f);if(point.z<=0)continue;
                var view=e.GetComponent<EnemyView>();GUI.Label(new Rect(point.x/guiScale-35,(Screen.height-point.y)/guiScale-15,90,30),"E"+view.ProcessId+"  HP "+view.RemainingHP);
            }
        }
        void OnDestroy(){foreach(var material in materials)if(material!=null)Destroy(material);}
    }
}

