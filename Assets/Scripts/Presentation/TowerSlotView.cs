using UnityEngine;
namespace KernelSiege
{
    public class TowerSlotView : MonoBehaviour
    {
        public int SlotIndex;
        public Transform BuildAnchor;
        // Future placement UI requests a build; campaign state validates budget and occupancy.
    }
}
