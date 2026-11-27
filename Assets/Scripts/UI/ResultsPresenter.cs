using System;
using System.Collections.Generic;
using UnityEngine;
namespace KernelSiege.UI
{
    // Shared comparison service + optional authored-Canvas references.
    public class ResultsPresenter : MonoBehaviour
    {
        public Transform MetricsRowsRoot,GanttRowsRoot,ComparisonRowsRoot;
        public GameObject MetricsRowPrefab,GanttSegmentPrefab,ComparisonRowPrefab;
        public static Dictionary<SchedulingAlgorithm,SchedulerResult> Compare(IEnumerable<ProcessData> input)
        {
            var wave=WaveValidator.CopyAndValidate(input);var results=new Dictionary<SchedulingAlgorithm,SchedulerResult>();
            foreach(SchedulingAlgorithm a in Enum.GetValues(typeof(SchedulingAlgorithm)))results.Add(a,SchedulerFactory.Create(a).Run(wave));
            return results;
        }
    }
}
