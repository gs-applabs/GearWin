using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace OptimizerWpf.Services;

// Pure preview/selection over the existing Health Check execution policy.
// It cannot schedule or perform work; the current providers remain the owners.
internal enum HealthMaintenanceOperation { Space, Browser, Memory }
internal enum HealthMaintenanceStage { Cleanup, CleanupReadback, Memory, FinalReadback }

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
