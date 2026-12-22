using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace OptimizerWpf.Services;

// Pure preview/selection over the existing Health Check execution policy.
// It cannot schedule or perform work; the current providers remain the owners.
internal enum HealthMaintenanceOperation { Space, Browser, Memory }
internal enum HealthMaintenanceStage { Cleanup, CleanupReadback, Memory, FinalReadback }
internal enum MaintenanceStageState { NotStarted, Running, Returned, Unconfirmed }

// Presentation-only receipt. A returned stage is not proof of improvement.
internal sealed class MaintenanceStageReceipt
{
    internal sealed record Row(HealthMaintenanceStage Stage, MaintenanceStageState State);
    private readonly List<Row> _rows;
    internal MaintenanceStageReceipt(IReadOnlyList<HealthMaintenanceStage> stages) =>
        _rows = stages.Select(stage => new Row(stage, MaintenanceStageState.NotStarted)).ToList();
    internal IReadOnlyList<Row> Snapshot() => _rows.ToArray();
    internal void Start(HealthMaintenanceStage stage)
    {
        int i = _rows.FindIndex(row => row.State == MaintenanceStageState.NotStarted);
        if (i < 0 || _rows[i].Stage != stage || _rows.Take(i).Any(row => row.State != MaintenanceStageState.Returned))
            throw new InvalidOperationException("Maintenance stage does not match the approved order.");
        _rows[i] = _rows[i] with { State = MaintenanceStageState.Running };
    }
    internal void Finish(bool confirmedReturn)
    {
        int i = _rows.FindIndex(row => row.State == MaintenanceStageState.Running);
        if (i >= 0) _rows[i] = _rows[i] with
        { State = confirmedReturn ? MaintenanceStageState.Returned : MaintenanceStageState.Unconfirmed };
    }
    internal static string StageKey(HealthMaintenanceStage stage) => stage switch
    {
        HealthMaintenanceStage.Cleanup => "Core_Cleanup",
        HealthMaintenanceStage.CleanupReadback => "Core_CleanupScan",
        HealthMaintenanceStage.Memory => "Sys_RamTitle",
        _ => "Plan_FinalReadback"
    };
    internal static string StateKey(MaintenanceStageState state) => state switch
    {
        MaintenanceStageState.Running => "HealthCheck_Optimizing",
        MaintenanceStageState.Returned => "Plan_StageReturned",
        MaintenanceStageState.Unconfirmed => "Plan_StageUnconfirmed",
        _ => "Mig_ResultNotStarted"
    };
}

internal sealed class HealthMaintenancePlan
{
    internal sealed record Review(HealthMaintenanceOperation Operation, IReadOnlyDictionary<string, long> Categories);
    internal sealed record Approved(IReadOnlyDictionary<string, long> Categories, bool Space, bool Browser, bool Memory)
    {
        internal bool Files => Categories.Count > 0;
        internal long EstimatedBytes => Categories.Values.Sum();
        internal IReadOnlyList<HealthMaintenanceStage> Stages
        {
            get
            {
                var stages = new List<HealthMaintenanceStage>();
                if (Files) { stages.Add(HealthMaintenanceStage.Cleanup); stages.Add(HealthMaintenanceStage.CleanupReadback); }
                if (Memory) stages.Add(HealthMaintenanceStage.Memory);
                if (stages.Count != 0) stages.Add(HealthMaintenanceStage.FinalReadback);
                return stages.AsReadOnly();
            }
        }
    }

    private readonly IReadOnlyList<Review> _reviews;
    internal IReadOnlyList<Review> Reviews => _reviews;

    private HealthMaintenancePlan(List<Review> reviews) => _reviews = reviews.AsReadOnly();

    internal static HealthMaintenancePlan Build(IReadOnlyList<QuickCleanItem> items, bool space, bool browser, bool memory)
    {
        var reviews = new List<Review>();
        void Add(HealthMaintenanceOperation operation, IReadOnlyDictionary<string, long> categories)
        {
            if (categories.Count > 0 || operation == HealthMaintenanceOperation.Memory)
                reviews.Add(new(operation, new ReadOnlyDictionary<string, long>(new Dictionary<string, long>(categories, StringComparer.Ordinal))));
        }

        if (space) Add(HealthMaintenanceOperation.Space, SystemMaintenanceService.BuildReviewedCleanup(items, true, false));
        if (browser) Add(HealthMaintenanceOperation.Browser, SystemMaintenanceService.BuildReviewedCleanup(items, false, true));
        if (memory) Add(HealthMaintenanceOperation.Memory, new Dictionary<string, long>());
        return new(reviews);
    }

    internal Approved Select(IEnumerable<HealthMaintenanceOperation> consented)
    {
        var accepted = consented.ToHashSet();
        if (accepted.Any(operation => !_reviews.Any(r => r.Operation == operation)))
            throw new InvalidOperationException("Consent does not match the reviewed maintenance plan.");
        var selected = _reviews.Where(r => accepted.Contains(r.Operation)).ToArray();
        var categories = selected.SelectMany(r => r.Categories).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        return new(new ReadOnlyDictionary<string, long>(categories),
            accepted.Contains(HealthMaintenanceOperation.Space), accepted.Contains(HealthMaintenanceOperation.Browser),
            accepted.Contains(HealthMaintenanceOperation.Memory));
    }
}
