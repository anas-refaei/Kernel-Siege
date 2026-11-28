using UnityEngine;
using KernelSiege;

// SampleScene entry point: starts the Kernel Siege game (main menu -> Mode 1 Trials / Mode 2 Wave Lab).
// The 3D models are loaded from Assets/Resources/KernelSiegeArt.asset (built automatically from Assets/Art/Models).
public class GameManager : MonoBehaviour
{
    // Legacy prototype fields, kept so the existing scene stays valid. KernelSiegeGame does not use them.
    public GameObject EnemyPrefab;
    public GameObject TowerPrefab;

    void Start()
    {
        if (FindAnyObjectByType<KernelSiegeGame>() == null) gameObject.AddComponent<KernelSiegeGame>();
    }
}
