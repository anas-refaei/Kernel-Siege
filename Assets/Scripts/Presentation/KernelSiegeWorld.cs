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
        float cameraYaw=-33f, cameraPitch=28f, cameraZoom=1f;
        readonly Dictionary<int,GameObject> enemies=new Dictionary<int,GameObject>();
        readonly Dictionary<int,GameObject> towers=new Dictionary<int,GameObject>();
        sealed class Projectile
        {
            public GameObject Model;
            public Vector3 Origin;
            public Vector3 Target;
            public float Elapsed;
            public float Duration;
        }

        const float ShotDuration=.22f;
        readonly Dictionary<int,Projectile> shots=new Dictionary<int,Projectile>();
        readonly List<Material> materials=new List<Material>();
        Transform generated; Material ground,path,vault,armor,trim; readonly Material[] accents=new Material[4];
        public static Color AlgorithmColor(int a){return new[]{new Color(.2f,.85f,1),new Color(.5f,1,.5f),new Color(1,.7f,.2f),new Color(.9f,.4f,1)}[a%4];}
        public void Build()
        {
            generated=new GameObject("GeneratedBoard").transform;generated.SetParent(transform,false);
            ground=MakeMaterial(new Color(.025f,.055f,.09f));path=MakeMaterial(new Color(.08f,.19f,.25f));vault=MakeMaterial(new Color(.15f,.9f,.9f));
            armor=MakeMaterial(new Color(.19f,.25f,.33f));trim=MakeMaterial(new Color(.55f,.69f,.76f));
            for(int a=0;a<4;a++)accents[a]=MakeMaterial(AlgorithmColor(a));
            Make("Ground",PrimitiveType.Cube,new Vector3(11.5f,-.4f,0),new Vector3(30,.4f,12),ground);
            for(int i=0;i<24;i++)Make("PathTile_"+i,PrimitiveType.Cube,new Vector3(i,-.08f,0),new Vector3(.93f,.16f,1.8f),path);
            Make("SpawnGate",PrimitiveType.Cube,new Vector3(-1,.8f,0),new Vector3(.3f,1.6f,2.5f),accents[0]);
            Make("Vault plinth",PrimitiveType.Cube,new Vector3(24,.24f,0),new Vector3(3.1f,.48f,3.1f),armor);
            Make("DataVault",PrimitiveType.Cube,new Vector3(24,1.2f,0),new Vector3(2f,2f,2f),vault);
            foreach(int side in new[]{-1,1})
            {
                Make("Vault support",PrimitiveType.Cube,new Vector3(24,1.4f,side*1.1f),new Vector3(2.2f,2.8f,.28f),trim);
                for(int x=0;x<=24;x+=4)
                    Make("Lane marker",PrimitiveType.Cube,new Vector3(x,.07f,side*1.15f),new Vector3(.38f,.14f,.22f),vault);
            }
            var cam=new GameObject("BoardCamera");cam.transform.SetParent(generated);WorldCamera=cam.AddComponent<Camera>();
            WorldCamera.clearFlags=CameraClearFlags.SolidColor;WorldCamera.backgroundColor=new Color(.035f,.065f,.10f);
            WorldCamera.orthographic=false;WorldCamera.fieldOfView=48f;
            WorldCamera.depth=10;
            var light=new GameObject("BoardLight");light.transform.SetParent(generated);var l=light.AddComponent<Light>();l.type=LightType.Directional;l.intensity=1.4f;light.transform.rotation=Quaternion.Euler(45,-25,0);
            Resize();
        }
        public void Resize()
        {
            if(WorldCamera==null)return;
            float scale=Mathf.Min(Screen.width/1600f,Screen.height/900f);
            if(scale<=0)return;
            float left=455f*scale/Screen.width;
            WorldCamera.rect=new Rect(left,1-752f*scale/Screen.height,1-left-16f*scale/Screen.width,624f*scale/Screen.height);
            float aspect=WorldCamera.pixelWidth/(float)Mathf.Max(1,WorldCamera.pixelHeight);
            WorldCamera.aspect=aspect;
            float distance=Mathf.Max(23f,36f/Mathf.Max(.5f,aspect))*cameraZoom;
            var focus=new Vector3(11.5f,.4f,0);
            var rotation=Quaternion.Euler(cameraPitch,cameraYaw,0);
            WorldCamera.transform.SetPositionAndRotation(focus-rotation*Vector3.forward*distance,rotation);
        }
        public void Orbit(Vector2 delta)
        {
            cameraYaw+=delta.x*.4f;
            cameraPitch=Mathf.Clamp(cameraPitch-delta.y*.35f,9f,72f);
            Resize();
        }

        public void Zoom(float scroll)
        {
            cameraZoom=Mathf.Clamp(cameraZoom+scroll*.055f,.48f,1.8f);
            Resize();
        }

        Material MakeMaterial(Color color)
        {
            var shader=Shader.Find("Universal Render Pipeline/Lit");if(shader==null)shader=Shader.Find("Standard");
            var material=new Material(shader);material.color=color;materials.Add(material);return material;
        }
        GameObject Make(string name,PrimitiveType type,Vector3 position,Vector3 scale,Material material,Transform parent=null)
        {
            var go=GameObject.CreatePrimitive(type);go.name=name;go.transform.SetParent(parent==null?generated:parent,false);go.transform.localPosition=position;go.transform.localScale=scale;
            var renderer=go.GetComponent<Renderer>();if(renderer!=null)renderer.sharedMaterial=material;
            var collider=go.GetComponent<Collider>();if(collider!=null)Destroy(collider);return go;
        }
        GameObject CreateEnemy(Material accent)
        {
            var root=new GameObject("Drone");
            root.transform.SetParent(generated,false);
            var view=root.AddComponent<EnemyView>();
            view.VisualRoot=root.transform;
            Make("Chassis",PrimitiveType.Cube,new Vector3(0,.04f,0),new Vector3(1.3f,.62f,.9f),armor,root.transform);
            Make("Reactor",PrimitiveType.Sphere,new Vector3(0,.39f,0),new Vector3(.7f,.5f,.62f),accent,root.transform);
            Make("Visor",PrimitiveType.Cube,new Vector3(.67f,.15f,0),new Vector3(.08f,.22f,.62f),accent,root.transform);
            foreach(int side in new[]{-1,1})
            {
                Make("Tread",PrimitiveType.Cube,new Vector3(0,-.28f,side*.52f),new Vector3(1.48f,.48f,.28f),ground,root.transform);
                Make("Side plate",PrimitiveType.Cube,new Vector3(0,-.18f,side*.67f),new Vector3(.94f,.16f,.05f),trim,root.transform);
            }
            return root;
        }

        GameObject CreateTower(Material accent)
        {
            var root=new GameObject("Defense tower");
            root.transform.SetParent(generated,false);
            var view=root.AddComponent<TowerView>();
            Make("Foundation",PrimitiveType.Cube,new Vector3(0,-.6f,0),new Vector3(2.35f,.4f,2.35f),armor,root.transform);
            Make("Pedestal",PrimitiveType.Cylinder,Vector3.zero,new Vector3(1.56f,.54f,1.56f),trim,root.transform);
            Make("Power ring",PrimitiveType.Cylinder,new Vector3(0,.52f,0),new Vector3(1.75f,.09f,1.75f),accent,root.transform);
            var pivot=new GameObject("Turret pivot").transform;
            pivot.SetParent(root.transform,false);
            pivot.localPosition=new Vector3(0,.88f,0);
            view.TurretPivot=pivot;
            Make("Turret housing",PrimitiveType.Cube,Vector3.zero,new Vector3(1.42f,.69f,1.28f),armor,pivot);
            Make("Barrel",PrimitiveType.Cube,new Vector3(0,.03f,1.04f),new Vector3(.49f,.39f,1.42f),trim,pivot);
            Make("Muzzle",PrimitiveType.Cube,new Vector3(0,.03f,1.78f),new Vector3(.58f,.47f,.18f),accent,pivot);
            view.MuzzlePoint=new GameObject("Shot origin").transform;
            view.MuzzlePoint.SetParent(pivot,false);
            view.MuzzlePoint.localPosition=new Vector3(0,.03f,1.89f);
            return root;
        }

        public void Configure(IReadOnlyList<ProcessData> wave,IReadOnlyList<TowerRuntimeState> placements)
        {
            foreach(var e in enemies.Values)Destroy(e);enemies.Clear();
            foreach(var tower in towers.Values)Destroy(tower);towers.Clear();
            foreach(var shot in shots.Values)Destroy(shot.Model);shots.Clear();
            foreach(var p in wave)
            {
                var e=EnemyPrefab!=null?Instantiate(EnemyPrefab,generated):CreateEnemy(accents[p.Priority]);
                e.name="E"+p.Id;var view=e.GetComponent<EnemyView>();if(view==null)e.AddComponent<EnemyView>();
                enemies.Add(p.Id,e);e.SetActive(false);
            }
            foreach(var p in placements)
            {
                var tower=TowerPrefab!=null?Instantiate(TowerPrefab,generated):CreateTower(accents[(int)p.Algorithm]);
                tower.name="Tower_"+p.TowerId;tower.transform.localPosition=new Vector3(Mathf.Round((p.SlotIndex+1)*23/5f),.8f,p.SlotIndex%2==0?3:-3);
                var view=tower.GetComponent<TowerView>();if(view==null)view=tower.AddComponent<TowerView>();
                if(view.TurretPivot==null){var pivot=Make("Turret",PrimitiveType.Cube,tower.transform.localPosition+Vector3.up,new Vector3(.5f,.4f,1.3f),accents[(int)p.Algorithm]);pivot.transform.SetParent(tower.transform,true);view.TurretPivot=pivot.transform;}
                towers.Add(p.TowerId,tower);
                var shot=Make("Shot_"+p.TowerId,PrimitiveType.Sphere,Vector3.zero,new Vector3(.24f,.24f,.58f),accents[(int)p.Algorithm]);
                shot.SetActive(false);
                shots.Add(p.TowerId,new Projectile{Model=shot});
            }
        }
        public void Display(TurnSnapshot snapshot,float secondsPerTurn)
        {
            foreach(var e in enemies.Values)e.SetActive(false);
            if(snapshot==null)
            {
                foreach(var shot in shots.Values)shot.Model.SetActive(false);
                return;
            }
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
                GameObject tower,enemy;
                if(!towers.TryGetValue(action.TowerId,out tower)||!enemies.TryGetValue(action.TargetProcessId.Value,out enemy))continue;
                var state=snapshot.Enemies.Find(x=>x.ProcessId==action.TargetProcessId.Value);
                Vector3 target=state==null?enemy.transform.position:new Vector3(state.PathTile,.8f,(state.ProcessId%3-1)*.45f);
                var view=tower.GetComponent<TowerView>();view.AimAt(target);
                if(shots.TryGetValue(action.TowerId,out var shot))
                {
                    shot.Origin=view.MuzzlePoint!=null?view.MuzzlePoint.position:tower.transform.position+Vector3.up;
                    shot.Target=target;
                    shot.Elapsed=0;
                    shot.Duration=Mathf.Min(ShotDuration,secondsPerTurn);
                    Vector3 direction=target-shot.Origin;
                    Quaternion rotation=direction.sqrMagnitude>0.001f?Quaternion.LookRotation(direction):Quaternion.identity;
                    shot.Model.transform.SetPositionAndRotation(shot.Origin,rotation);
                    shot.Model.SetActive(true);
                }
            }
        }
        void Update()
        {
            Resize();
            foreach(var shot in shots.Values)
            {
                if(!shot.Model.activeSelf)continue;
                shot.Elapsed+=Time.deltaTime;
                if(shot.Elapsed>=shot.Duration){shot.Model.SetActive(false);continue;}
                shot.Model.transform.position=Vector3.Lerp(shot.Origin,shot.Target,shot.Elapsed/shot.Duration);
            }
        }
        public void DrawLabels(float guiScale)
        {
            if(WorldCamera==null)return;
            foreach(var e in enemies.Values)if(e.activeSelf)
            {
                var point=WorldCamera.WorldToScreenPoint(e.transform.position+Vector3.up*1.05f);if(point.z<=0 || !WorldCamera.pixelRect.Contains(new Vector2(point.x,point.y)))continue;
                var view=e.GetComponent<EnemyView>();GUI.Label(new Rect(point.x/guiScale-35,(Screen.height-point.y)/guiScale-15,90,30),"E"+view.ProcessId+"  HP "+view.RemainingHP);
            }
        }
        void OnDestroy(){foreach(var material in materials)if(material!=null)Destroy(material);}
    }
}

