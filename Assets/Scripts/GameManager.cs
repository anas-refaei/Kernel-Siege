using UnityEngine;
using KernelSiege;

// Existing SampleScene entry point. Final art can be connected here without changing scheduling code.
public class GameManager : MonoBehaviour
{
    public GameObject EnemyPrefab;
    public GameObject TowerPrefab;
    void Start()
    {
        var app=FindAnyObjectByType<KernelSiegeApp>();
        if(app==null)app=gameObject.AddComponent<KernelSiegeApp>();
        if(EnemyPrefab!=null)app.World.EnemyPrefab=EnemyPrefab;
        if(TowerPrefab!=null)app.World.TowerPrefab=TowerPrefab;
    }
}
