using UnityEngine;
namespace KernelSiege
{
    public class EnemyView : MonoBehaviour
    {
        public Transform VisualRoot;
        public Transform HealthBarAnchor;
        public Transform LabelAnchor;
        public int ProcessId { get; private set; }
        public int RemainingHP { get; private set; }
        Vector3 target; bool initialized;
        public void SetState(int id,int hp,Vector3 position)
        {
            ProcessId=id;RemainingHP=hp;target=position;
            if(!initialized){transform.localPosition=target;initialized=true;}
        }
        void Update(){if(initialized)transform.localPosition=Vector3.Lerp(transform.localPosition,target,1-Mathf.Exp(-15*Time.deltaTime));}
    }
}
