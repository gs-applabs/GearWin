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

    internal static async Task RunAsync(Func<bool> stillVisible)
    {
        if (!await Gate.WaitAsync(0)) return;
        using var activity = StatusService.BeginScope(LanguageService.T("Home_CalculatingHealthScore"));
        try
        {
            var before = await HealthScoreService.ComputeAsync(fresh: true);
            if (!stillVisible()) return;
            var approved = Eligible(before);
            var proposed = before.Issues.Where(i => approved.Contains(i.FixType)).Select(i => i.Title);
            var manual = before.Issues.Where(i => !approved.Contains(i.FixType)).Select(i => i.Title);
            string preview = LanguageService.T("Home_FixAllTip") + Environment.NewLine +
                string.Join(Environment.NewLine, proposed.Select(s => "• " + s));
            if (manual.Any()) preview += Environment.NewLine + string.Format(LanguageService.T("Home_FixAllManual"), string.Join(" / ", manual));
            if (approved.Length == 0)
            {
                var message = LanguageService.T("Home_FixAllNothing") + Environment.NewLine + preview;
                activity.End(message);
                ThemedMessageBox.Show(message, LanguageService.T("Home_FixAll"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            if (ThemedMessageBox.Show(preview, LanguageService.T("Home_FixAll"), MessageBoxButton.YesNo,
                    MessageBoxImage.Question) != MessageBoxResult.Yes || !stillVisible()) return;
            // Do not authorize a newly discovered category that was not shown in the preview.
            var latest = await HealthScoreService.ComputeAsync(fresh: true);
            var plan = Eligible(latest).Intersect(approved, StringComparer.Ordinal).ToArray();
            var results = new List<string>();
            foreach (var kind in plan)
            {
                try
                {
                    if (kind == "Storage")
                    {
                        var freed = await SystemMaintenanceService.QuickCleanAsync();
                        results.Add(string.Format(LanguageService.T("Home_FixAllSpace"), QuickCleanService.FormatSize(freed)));
                    }
                    else if (kind == "RestorePoint" && await RestoreGuardService.CreateVerifiedPointAsync())
                        results.Add(LanguageService.T("Home_FixAllRestorePoint"));
                    else results.Add(LanguageService.T("Adv_Failed") + ": " + string.Join(" / ", latest.Issues.Where(i => i.FixType == kind).Select(i => i.Title)));
                }
                catch (Exception ex) { results.Add(LanguageService.T("Adv_Failed") + ": " + UserError.Text(ex)); }
            }
            HealthScoreService.Invalidate();
            var after = await HealthScoreService.ComputeAsync(fresh: true);
            results.Insert(0, before.DisplayScore + " → " + after.DisplayScore);
            if (after.Issues.Count > 0)
                results.Add(string.Format(LanguageService.T("Home_FixAllManual"), string.Join(" / ", after.Issues.Select(i => i.Title))));
            if (plan.Length == 0) results.Add(LanguageService.T("Home_FixAllNothing"));
            var report = string.Join(Environment.NewLine, results);
            activity.End(report);
            if (stillVisible()) ThemedMessageBox.Show(report, LanguageService.T("Home_FixAll"), MessageBoxButton.OK,
                after.IsComplete && after.Issues.Count == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        catch (Exception ex)
        {
            var message = UserError.Text(ex);
            activity.End(message);
            if (stillVisible()) ThemedMessageBox.Show(message, LanguageService.T("Home_FixAll"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally { Gate.Release(); }
    }
}
