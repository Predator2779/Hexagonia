#if UNITY_EDITOR || DEVELOPMENT_BUILD
using Unity.Profiling;

namespace Hexagonia.Expedition
{
    /// <summary>Отмечает участки рейса для сравнения их длительности в Unity Profiler.</summary>
    internal static class ExpeditionProfiler
    {
        internal static readonly ProfilerMarker RefreshInterest = new("Hexagonia.RefreshInterest");
        internal static readonly ProfilerMarker ActivateBody = new("Hexagonia.ActivateBody");
        internal static readonly ProfilerMarker PackGeology = new("Hexagonia.PackGeology");
        internal static readonly ProfilerMarker UnpackGeology = new("Hexagonia.UnpackGeology");
        internal static readonly ProfilerMarker PreloadGeology = new("Hexagonia.PreloadGeology");
        internal static readonly ProfilerMarker PumpRegions = new("Hexagonia.PumpRegions");
        internal static readonly ProfilerMarker SelectDeposit = new("Hexagonia.SelectDeposit");
        internal static readonly ProfilerMarker LocalGravity = new("Hexagonia.LocalGravity");
        internal static readonly ProfilerMarker ImmediateSections = new("Hexagonia.ImmediateSections");
        internal static readonly ProfilerMarker PendingSections = new("Hexagonia.PendingSections");
        internal static readonly ProfilerMarker BuildSection = new("Hexagonia.BuildSection");
        internal static readonly ProfilerMarker ApplyCollider = new("Hexagonia.ApplyCollider");
        internal static readonly ProfilerMarker FinishMesh = new("Hexagonia.FinishMesh");
        internal static readonly ProfilerMarker Split = new("Hexagonia.Split");
        internal static readonly ProfilerMarker WrapSector = new("Hexagonia.WrapSector");
        internal static readonly ProfilerMarker ExpeditionStart = new("Hexagonia.ExpeditionStart");
        internal static readonly ProfilerMarker Save = new("Hexagonia.Save");
        internal static readonly ProfilerMarker Restore = new("Hexagonia.Restore");
        internal static readonly ProfilerMarker CampaignSite = new("Hexagonia.CampaignSite");
        internal static readonly ProfilerMarker GenerateGeologyStep = new("Hexagonia.GenerateGeologyStep");
        internal static readonly ProfilerMarker ReplayRegionPlan = new("Hexagonia.ReplayRegionPlan");
        internal static readonly ProfilerMarker PlanRegionStep = new("Hexagonia.PlanRegionStep");
    }
}
#endif
