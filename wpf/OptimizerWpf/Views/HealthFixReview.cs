using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views;

// Shared UI entry point for both Home skins; no new cleanup or repair engine.
internal static class HealthFixReview
{
    private static readonly SemaphoreSlim Gate = new(1, 1);

    internal static string[] Eligible(HealthResult snapshot) => snapshot.Issues
        .Where(i => i.FixType is "Storage" or "RestorePoint")
        .Select(i => i.FixType).Distinct(StringComparer.Ordinal).ToArray();

    internal static StatusService.Part[] ManualStatusParts(IEnumerable<HealthIssue> issues)
    {
        // All existing catalog translations place the list placeholder last.
        // Retain the localized heading and each issue's immutable catalog parts.
        var parts = new List<StatusService.Part> { StatusService.Part.Format("Home_FixAllManual", "") };
        bool first = true;
        foreach (var issue in issues)
        {
            if (!first) parts.Add(StatusService.Part.Literal(" / "));
            first = false;
            parts.AddRange(issue.TitleStatusParts());
        }
        return parts.ToArray();
    }

    internal static async Task RunAsync(Func<bool> stillVisible)
    {
        if (!await Gate.WaitAsync(0)) return;
        using var activity = StatusService.BeginKeyScope("Home_CalculatingHealthScore");
        try
        {
            var before = await HealthScoreService.ComputeAsync(fresh: true);
            if (!stillVisible()) { activity.EndKey("Err_Cancelled"); return; }
            var approved = Eligible(before);
            var proposed = before.Issues.Where(i => approved.Contains(i.FixType)).Select(i => i.Title);
            var manual = before.Issues.Where(i => !approved.Contains(i.FixType)).Select(i => i.Title);
            string preview = LanguageService.T("Home_FixAllTip") + Environment.NewLine +
                string.Join(Environment.NewLine, proposed.Select(s => "• " + s));
            if (manual.Any()) preview += Environment.NewLine + string.Format(LanguageService.T("Home_FixAllManual"), string.Join(" / ", manual));
            if (approved.Length == 0)
            {
                var message = LanguageService.T("Home_FixAllNothing") + Environment.NewLine + preview;
                activity.EndKey("Home_FixAllNothing");
                ThemedMessageBox.Show(message, LanguageService.T("Home_FixAll"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (ThemedMessageBox.Show(preview, LanguageService.T("Home_FixAll"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes || !stillVisible())
            { activity.EndKey("Err_Cancelled"); return; }
            // Do not authorize a newly discovered category that was not shown in the preview.
            var latest = await HealthScoreService.ComputeAsync(fresh: true);
            if (!stillVisible()) { activity.EndKey("Err_Cancelled"); return; }
            var plan = Eligible(latest).Intersect(approved, StringComparer.Ordinal).ToArray();
            var results = new List<string>();
            var status = new List<StatusService.Part>();
            void AddStatus(params StatusService.Part[] parts)
            {
                if (status.Count > 0) status.Add(StatusService.Part.Literal(Environment.NewLine));
                status.AddRange(parts);
            }
            foreach (var kind in plan)
            {
                // Closing the initiating view revokes authorization for any
                // remaining steps, but does not interrupt an admitted mutation.
                if (!stillVisible())
                {
                    AddStatus(StatusService.Part.Key("Err_Cancelled"));
                    break;
                }
                try
                {
                    if (kind == "Storage")
                    {
                        var freed = await SystemMaintenanceService.QuickCleanAsync();
                        var size = QuickCleanService.FormatSize(freed);
                        results.Add(string.Format(LanguageService.T("Home_FixAllSpace"), size));
                        AddStatus(StatusService.Part.Format("Home_FixAllSpace", size));
                    }
                    else if (kind == "RestorePoint" && await RestoreGuardService.CreateVerifiedPointAsync())
                    {
                        results.Add(LanguageService.T("Home_FixAllRestorePoint"));
                        AddStatus(StatusService.Part.Key("Home_FixAllRestorePoint"));
                    }
                    else
                    {
                        results.Add(LanguageService.T("Adv_Failed") + ": " + string.Join(" / ", latest.Issues.Where(i => i.FixType == kind).Select(i => i.Title)));
                        AddStatus(StatusService.Part.Key("Adv_Failed"));
                    }
                }
                catch (Exception ex)
                {
                    results.Add(LanguageService.T("Adv_Failed") + ": " + UserError.Text(ex));
                    AddStatus(StatusService.Part.Key("Adv_Failed"), StatusService.Part.Literal(": "));
                    status.AddRange(UserError.StatusParts(ex));
                }
            }
            HealthScoreService.Invalidate();
            var after = await HealthScoreService.ComputeAsync(fresh: true);
            results.Insert(0, before.DisplayScore + " → " + after.DisplayScore);
            if (after.Issues.Count > 0)
                results.Add(string.Format(LanguageService.T("Home_FixAllManual"), string.Join(" / ", after.Issues.Select(i => i.Title))));
            if (plan.Length == 0) results.Add(LanguageService.T("Home_FixAllNothing"));
            var report = string.Join(Environment.NewLine, results);
            if (plan.Length == 0) AddStatus(StatusService.Part.Key("Home_FixAllNothing"));
            if (after.Issues.Count > 0)
                AddStatus(ManualStatusParts(after.Issues));
            if (!after.IsComplete) AddStatus(StatusService.Part.Key("Sys_DiagnosticIncomplete"));
            status.Insert(0, StatusService.Part.Literal(before.DisplayScore + " → " + after.DisplayScore + Environment.NewLine));
            activity.EndParts(status);
            if (stillVisible()) ThemedMessageBox.Show(report, LanguageService.T("Home_FixAll"), MessageBoxButton.OK,
                after.IsComplete && after.Issues.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            var message = UserError.Text(ex);
            activity.EndParts(UserError.StatusParts(ex));
            if (stillVisible()) ThemedMessageBox.Show(message, LanguageService.T("Home_FixAll"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { Gate.Release(); }
    }
}
