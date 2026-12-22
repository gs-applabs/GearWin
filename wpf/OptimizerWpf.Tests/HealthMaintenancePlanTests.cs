using System;
using System.Linq;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public sealed class HealthMaintenancePlanTests
{
    private static QuickCleanItem[] Items() => new[]
    {
        new QuickCleanItem("UserTemp", "Temp", 100, true),
        new QuickCleanItem("ThumbnailCache", "Thumbnails", 50, true),
        new QuickCleanItem("BrowserCache", "Browser", 200, false),
        new QuickCleanItem("RecycleBin", "Bin", 1000, true)
    };

    [Fact]
    public void DeclinedOperationsCannotExpandApprovedCleanup()
    {
        var draft = HealthMaintenancePlan.Build(Items(), true, true, true);
        var plan = draft.Select(new[] { HealthMaintenanceOperation.Browser });
        Assert.False(plan.Space);
        Assert.True(plan.Browser);
        Assert.False(plan.Memory);
        Assert.Equal(200L, plan.EstimatedBytes);
        Assert.Equal("BrowserCache", Assert.Single(plan.Categories).Key);
        Assert.Equal(new[] { HealthMaintenanceStage.Cleanup, HealthMaintenanceStage.CleanupReadback, HealthMaintenanceStage.FinalReadback }, plan.Stages);
    }

    [Fact]
    public void CleanupReadbackPrecedesMemoryAndFinalReadback()
    {
        var items = Items();
        var draft = HealthMaintenancePlan.Build(items, true, true, true);
        items[0] = items[0] with { SizeBytes = 9999 };
        var plan = draft.Select(draft.Reviews.Select(r => r.Operation));
        Assert.Equal(350L, plan.EstimatedBytes);
        Assert.Equal(100L, plan.Categories["UserTemp"]);
        Assert.False(plan.Categories.ContainsKey("RecycleBin"));
        Assert.Equal(new[] { HealthMaintenanceStage.Cleanup, HealthMaintenanceStage.CleanupReadback, HealthMaintenanceStage.Memory, HealthMaintenanceStage.FinalReadback }, plan.Stages);
    }

    [Fact]
    public void UnreviewedConsentAndIncompleteInventoryAreRejected()
    {
        var draft = HealthMaintenancePlan.Build(Items(), true, false, false);
        Assert.Throws<InvalidOperationException>(() => draft.Select(new[] { HealthMaintenanceOperation.Memory }));
        Assert.Throws<System.IO.IOException>(() => HealthMaintenancePlan.Build(Items().Where(i => i.Key != "ThumbnailCache").ToArray(), true, false, false));
        Assert.Empty(draft.Select(Array.Empty<HealthMaintenanceOperation>()).Stages);
    }

    [Fact]
    public void ReceiptKeepsUnattemptedStagesSeparateFromUnconfirmedStage()
    {
        var approved = HealthMaintenancePlan.Build(Items(), true, false, true)
            .Select(new[] { HealthMaintenanceOperation.Space, HealthMaintenanceOperation.Memory });
        var receipt = new MaintenanceStageReceipt(approved.Stages);
        Assert.Throws<InvalidOperationException>(() => receipt.Start(HealthMaintenanceStage.Memory));
        receipt.Start(HealthMaintenanceStage.Cleanup);
        receipt.Finish(true);
        receipt.Start(HealthMaintenanceStage.CleanupReadback);
        receipt.Finish(false);
        Assert.Equal(new[] { MaintenanceStageState.Returned, MaintenanceStageState.Unconfirmed,
            MaintenanceStageState.NotStarted, MaintenanceStageState.NotStarted }, receipt.Snapshot().Select(r => r.State));
        Assert.Throws<InvalidOperationException>(() => receipt.Start(HealthMaintenanceStage.Memory));
    }

    [Fact]
    public void MemoryOnlyDoesNotRequireOrAdmitFileCleanup()
    {
        var plan = HealthMaintenancePlan.Build(Array.Empty<QuickCleanItem>(), false, false, true)
            .Select(new[] { HealthMaintenanceOperation.Memory });
        Assert.False(plan.Files);
        Assert.Empty(plan.Categories);
        Assert.Equal(new[] { HealthMaintenanceStage.Memory, HealthMaintenanceStage.FinalReadback }, plan.Stages);
    }
}
