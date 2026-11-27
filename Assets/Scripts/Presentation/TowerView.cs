using UnityEngine;
namespace KernelSiege
{
    public class TowerView : MonoBehaviour
    {
        public Transform TurretPivot;
        public Transform MuzzlePoint;
        public Transform RangeIndicator;
        public TowerDefinition Definition;
        Vector3 target;bool hasTarget;
        public void AimAt(Vector3 position){target=position;hasTarget=true;}
        void Update()
        {
            if(!hasTarget || TurretPivot==null)return;
            Vector3 direction=target-TurretPivot.position;direction.y=0;
            if(direction.sqrMagnitude>.001f)TurretPivot.rotation=Quaternion.Slerp(TurretPivot.rotation,Quaternion.LookRotation(direction),1-Mathf.Exp(-12*Time.deltaTime));
        }
    }
}
