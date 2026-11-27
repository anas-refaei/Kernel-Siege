using UnityEngine;
namespace KernelSiege
{
    // Inspector wiring only. The scheduling engine must never reference this component.
    public class SceneBindings : MonoBehaviour
    {
        public Transform PathRoot;
        public Transform SpawnPoint;
        public Transform VaultPoint;
        public Transform TowerSlotsRoot;
        public Transform EnemiesRoot;
        public Transform TowersRoot;
        public Transform EffectsRoot;
        public GameObject EnemyPrefab;
        public GameObject TowerPrefab;
        public Transform[] PathTiles;
    }
}
