#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
public static class KernelSiegeTestMenu
{
    [MenuItem("Kernel Siege/Run Logic Self Tests")]
    public static void Run(){Debug.Log(KernelSiegeSelfTests.Run());}
}
#endif
