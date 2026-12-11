using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace OptimizerWpf.Services;

// Shell AppsFolder is the authoritative local launchable-app display name.
// Packages with zero or multiple launchable entries deliberately retain the
// package identity rather than picking an unrelated title or image.
internal static class UwpDisplayMetadata
{
    internal sealed record Entry(string AppId, string Title);
    internal sealed record Display(string Title, ImageSource? Icon);
    internal static Entry? Match(string identity, IEnumerable<Entry> entries)
    {
        var family = UwpRemovalReview.Family(identity);
        if (family == null) return null;
        var matches = entries.Where(e => string.Equals(UwpRemovalReview.AppFamily(e.AppId), family, StringComparison.OrdinalIgnoreCase))
            .GroupBy(e => e.AppId, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).Take(2).ToArray();
        return matches.Length == 1 && !string.IsNullOrWhiteSpace(matches[0].Title) ? matches[0] : null;
    }
    // Build the family index once per Shell snapshot, not once per package.
    internal static IReadOnlyDictionary<string, Entry> IndexUnique(IEnumerable<Entry> entries)
    {
        var result = new Dictionary<string, Entry>(StringComparer.OrdinalIgnoreCase);
        var ambiguous = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            var family = UwpRemovalReview.AppFamily(entry.AppId);
            if (family == null || ambiguous.Contains(family)) continue;
            if (!result.TryGetValue(family, out var previous)) result.Add(family, entry);
            else if (!string.Equals(previous.AppId, entry.AppId, StringComparison.OrdinalIgnoreCase))
            {
                result.Remove(family);
                ambiguous.Add(family);
            }
        }
        foreach (var family in result.Where(p => string.IsNullOrWhiteSpace(p.Value.Title)).Select(p => p.Key).ToArray())
            result.Remove(family);
        return result;
    }
    private static readonly SemaphoreSlim ShellGate = new(1, 1);
    internal static async Task<IReadOnlyDictionary<string, Display>> ReadAsync(IReadOnlyList<UwpAppInfo> apps, CancellationToken token)
    {
        await ShellGate.WaitAsync(token).ConfigureAwait(false);
        try
        {
            var completion = new TaskCompletionSource<IReadOnlyDictionary<string, Display>>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() =>
            {
                try { completion.TrySetResult(Read(apps, token)); }
                catch (Exception ex) { completion.TrySetException(ex); }
            }) { IsBackground = true, Name = "GearWin AppsFolder metadata" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            // The gate belongs to actual shell work, not a cancelled UI waiter.
            return await completion.Task.ConfigureAwait(false);
        }
        finally { ShellGate.Release(); }
    }
    private static IReadOnlyDictionary<string, Display> Read(IReadOnlyList<UwpAppInfo> apps, CancellationToken token)
    {
        var result = new Dictionary<string, Display>(StringComparer.OrdinalIgnoreCase);
        object? shell = null, folder = null, items = null;
        try
        {
            token.ThrowIfCancellationRequested();
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type == null) return result;
            shell = Activator.CreateInstance(type);
            if (shell == null) return result;
            folder = ((dynamic)shell).NameSpace("shell:AppsFolder");
            if (folder == null) return result;
            items = ((dynamic)folder).Items();
            if (items == null) return result;
            int count = (int)((dynamic)items).Count;
            if (count < 0 || count > 4096) return result;
            var entries = new List<Entry>();
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                object? item = null;
                try
                {
                    item = ((dynamic)items).Item(i);
                    if (item == null) continue;
                    string? id = ((dynamic)item).ExtendedProperty("System.AppUserModel.ID") as string;
                    string? title = ((dynamic)item).Name as string;
                    if (id != null && title != null && title.Length <= 256 && !title.Any(char.IsControl) &&
                        UwpRemovalReview.IsValidAppUserModelId(id)) entries.Add(new(id, title));
                }
                catch (COMException) { }
                finally { Release(item); }
            }
            var index = IndexUnique(entries);
            foreach (var app in apps.Take(512))
            {
                token.ThrowIfCancellationRequested();
                var family = UwpRemovalReview.Family(app.PackageFullName);
                if (family == null || !index.TryGetValue(family, out var entry)) continue;
                result[app.PackageFullName] = new(entry.Title, AppIconService.GetPackagedAppIcon(entry.AppId));
            }
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("AppsFolder metadata: " + ex.GetType().Name); }
        finally { Release(items); Release(folder); Release(shell); }
        return result;
    }
    private static void Release(object? obj)
    {
        if (obj != null && Marshal.IsComObject(obj))
            try { Marshal.ReleaseComObject(obj); } catch (Exception) { }
    }
}
