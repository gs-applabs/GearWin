using System;
using System.Collections.Generic;
using System.Linq;
using System.Management;
using System.Globalization;
using System.Threading.Tasks;
using System.Threading;
using System.Runtime.InteropServices;

namespace OptimizerWpf.Services
{
    public record WindowsUpdateItem(
        string Title, string? KbArticleId, bool IsDownloaded,
        string UpdateId = "", int Revision = 0, bool IsOptional = false, string Category = "", string? Severity = null)
    {
        // Ίδιο αναγνωριστικό γραμμής με το WMT 6.7 ("UpdateID|Revision").
        public string RowId => $"{UpdateId}|{Revision}";
        public bool? IsSecurityUpdate { get; init; }
    }

    public record WindowsUpdateScanResult(bool Success, IReadOnlyList<WindowsUpdateItem> Updates, int PendingRebootCount, string? Error);

    // Windows Update Agent μέσω του επίσημου COM API (Microsoft.Update.Session) - ίδιος μηχανισμός με το WMT 6.7
    // (reference/WMT-GUI.ps1 ~47407-47600 σάρωση, ~41161-41290 εγκατάσταση):
    //  * κριτήριο "IsInstalled=0 and IsHidden=0" και searcher.Online=true (πριν: ΜΟΝΟ Type='Software', χωρίς ρητό Online)
    //  * ενημερώσεις που ΕΧΟΥΝ ήδη εγκατασταθεί από την τελευταία εκκίνηση και περιμένουν επανεκκίνηση ΔΕΝ μετρούν ως
    //    "διαθέσιμες" (ιστορικό WUA, Operation=1/ResultCode=2) - μετρούνται χωριστά ως PendingRebootCount
    //  * προαιρετικές (BrowseOnly) ενημερώσεις επισημαίνονται ως IsOptional
    //  * οι ενημερώσεις οδηγών (κατηγορία Drivers) αφήνονται στη σάρωση οδηγών (DriverService) για να μην μετριούνται δύο φορές
    // Η σάρωση ΔΕΝ κατεβάζει/εγκαθιστά τίποτα· το InstallAsync το κάνει μόνο όταν ο χρήστης το ζητήσει ρητά.
    public static class WindowsUpdateService
    {
        private static readonly object SecurityEvidenceGate = new();
        private static int? _securityUpdates;
        private static long _securityEvidenceAt;
        internal static int? ReadSecurityUpdateEvidence()
        {
            lock (SecurityEvidenceGate)
                return _securityEvidenceAt != 0 && SharedTelemetryService.IsFresh(Environment.TickCount64, _securityEvidenceAt, 21600000)
                    ? _securityUpdates : null;
        }
        private static void PublishSecurityEvidence(int? count)
        {
            bool changed;
            lock (SecurityEvidenceGate)
            {
                changed = _securityUpdates != count || _securityEvidenceAt == 0 ||
                    !SharedTelemetryService.IsFresh(Environment.TickCount64, _securityEvidenceAt, 21600000);
                _securityUpdates = count;
                _securityEvidenceAt = Environment.TickCount64;
            }
            if (changed) HealthScoreService.Invalidate();
        }

        public static Task<(bool Success, IReadOnlyList<WindowsUpdateItem> Updates, string? Error)> ScanAsync() =>
            ScanDetailedAsync().ContinueWith(t => (t.Result.Success, t.Result.Updates, t.Result.Error));

        public static Task<WindowsUpdateScanResult> ScanDetailedAsync() => ScanCoordinatedAsync(CorePriority.User);
        internal static Task<WindowsUpdateScanResult> ScanCoordinatedAsync(CorePriority priority, System.Threading.CancellationToken ct = default) =>
            GearWinCore.RunAsync(CoreWork.UpdateScan, () => ScanWithinLeaseAsync(ct), priority, ct);

        // Only called by a caller that owns the UpdateScan lease or by the public wrapper.
        internal static Task<WindowsUpdateScanResult> ScanWithinLeaseAsync(CancellationToken ct = default) => ScanCoreAsync(ct, null);

        internal static async Task<(WindowsUpdateScanResult Windows, DriverScanResult Drivers)> ScanCombinedAsync(CorePriority priority, CancellationToken ct)
        {
            return await GearWinCore.RunAsync(CoreWork.UpdateScan, async () =>
            {
                bool? blocked = DriverService.ReadWindowsDriverPolicy();
                var drivers = new List<DriverUpdate>();
                var windows = await ScanCoreAsync(ct, blocked == false ? drivers : null).ConfigureAwait(false);
                return (windows, new DriverScanResult(blocked == true, windows.Success && blocked == false ? drivers.ToArray() : Array.Empty<DriverUpdate>())
                { ScanSucceeded = windows.Success && blocked == false });
            }, priority, ct).ConfigureAwait(false);
        }

        // Only locally acquired WUA interfaces belong to this scope. Release one
        // COM reference per acquisition, in reverse order, never FinalReleaseComObject.
        private sealed class LocalComReferences : IDisposable
        {
            private readonly List<object> _owned = new();
            internal dynamic Own(object value)
            {
                if (Marshal.IsComObject(value)) _owned.Add(value);
                return value;
            }
            public void Dispose()
            {
                for (int i = _owned.Count - 1; i >= 0; i--)
                    ReleaseLocalCom(_owned[i]);
                _owned.Clear();
            }
        }

        private static void ReleaseLocalCom(object? value)
        {
            if (value == null || !Marshal.IsComObject(value)) return;
            try { Marshal.ReleaseComObject(value); }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("WUA local COM release: " + ex.GetType().Name); }
        }

        private static Task<WindowsUpdateScanResult> ScanCoreAsync(CancellationToken ct, List<DriverUpdate>? drivers) => Task.Run(() =>
        {
            try
            {
                var sessionType = Type.GetTypeFromProgID("Microsoft.Update.Session");
                if (sessionType == null) return Fail("Microsoft.Update.Session unavailable");

                using var scope = new LocalComReferences();
                dynamic session = scope.Own(Activator.CreateInstance(sessionType)!);
                dynamic searcher = scope.Own((object)session.CreateUpdateSearcher());
                searcher.Online = true;
                if (!(bool)searcher.Online) return Fail("WUA online search unavailable");
                ct.ThrowIfCancellationRequested();
                dynamic result = scope.Own(SearchReadOnly(searcher, SearchCriteria(drivers != null), ct));
                ct.ThrowIfCancellationRequested();
                int code = (int)result.ResultCode;
                dynamic warningList = scope.Own((object)result.Warnings);
                int warnings = (int)warningList.Count;
                if (!IsCompleteSearch(code, warnings)) return Fail($"Incomplete WUA search (result={code}, warnings={warnings})");

                var completed = SuccessfulInstallIdsSinceBoot(searcher);
                var list = new List<WindowsUpdateItem>();
                var pendingReboot = 0;
                var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                dynamic updates = scope.Own((object)result.Updates);
                int updateCount = (int)updates.Count;
                for (int i = 0; i < updateCount; i++)
                {
                    ct.ThrowIfCancellationRequested();
                    using var rowScope = new LocalComReferences();
                    dynamic update = rowScope.Own((object)updates.Item(i));
                    string title = ((string)update.Title ?? "").Trim();
                    if (title.Length == 0) title = "Windows Update";
                    string updateId = "";
                    int revision = 0;
                    try
                    {
                        dynamic identity = rowScope.Own((object)update.Identity);
                        updateId = ((string)identity.UpdateID).Trim();
                        revision = (int)identity.RevisionNumber;
                    }
                    catch { }
                    if (!TryParseRowId($"{updateId}|{revision}", out _, out _) || !seen.Add($"{updateId}|{revision}")) return Fail("WUA returned an invalid or duplicate update identity");

                    // UpdateType is language-neutral: utSoftware=1, utDriver=2.
                    if ((int)update.Type == 2 && drivers != null)
                    {
                        if (completed.Contains($"{updateId}|{revision}")) continue;
                        drivers.Add(new DriverUpdate(updateId, title, (string?)update.DriverClass,
                            (string?)update.DriverManufacturer, (string?)update.DriverModel,
                            ((DateTime)update.DriverVerDate).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)) { Revision = revision });
                        continue;
                    }
                    if ((int)update.Type != 1) continue;
                    if (completed.Contains($"{updateId}|{revision}")) { pendingReboot++; continue; }
                    var category = CategoryText(update);

                    string? kb = null;
                    try
                    {
                        dynamic articles = rowScope.Own((object)update.KBArticleIDs);
                        if (articles.Count > 0) kb = "KB" + articles.Item(0);
                    }
                    catch { }
                    string? severity = null;
                    try { var s = ((string)update.MsrcSeverity ?? "").Trim(); if (s.Length > 0) severity = s; } catch { }
                    var optional = false;
                    try { if ((bool)update.BrowseOnly) optional = true; } catch { }
                    var downloaded = false;
                    try { downloaded = (bool)update.IsDownloaded; } catch { }

                    list.Add(new WindowsUpdateItem(title, kb, downloaded, updateId, revision, optional, category, severity)
                    { IsSecurityUpdate = ReadSecurityClassification(update) });
                }
                ct.ThrowIfCancellationRequested();
                PublishSecurityEvidence(list.Any(u => !u.IsSecurityUpdate.HasValue) ? null : list.Count(u => u.IsSecurityUpdate == true));
                return new WindowsUpdateScanResult(true, list, pendingReboot, null);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: μπορεί να αποτύχει όταν η υπηρεσία wuauserv είναι απενεργοποιημένη ή διαχειρίζεται από
                // πολιτική (WSUS/Group Policy) - best-effort, ίδια ανοχή με τις υπόλοιπες σαρώσεις.
                return Fail(ex.Message);
            }

            static WindowsUpdateScanResult Fail(string error)
            {
                PublishSecurityEvidence(null);
                return new(false, Array.Empty<WindowsUpdateItem>(), 0, error);
            }
        });

        internal static string SearchCriteria(bool includeDrivers) => includeDrivers
            ? "IsInstalled=0 and IsHidden=0"
            : "IsInstalled=0 and IsHidden=0 and Type='Software'";

        // Native callback interface from wuapi.h. The callback never owns the job,
        // invokes UI, or cleans up COM. The worker retains the core lease until cleanup.
        [ComVisible(true), Guid("88AEE058-D4B0-4725-A2F1-814A67AE964C"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        public interface ISearchCompletedCallback
        {
            void Invoke([MarshalAs(UnmanagedType.Interface)] object searchJob,
                [MarshalAs(UnmanagedType.Interface)] object callbackArgs);
        }

        [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
        public sealed class SearchCompletedCallback : ISearchCompletedCallback
        {
            public void Invoke(object searchJob, object callbackArgs) { }
        }

        private static object SearchReadOnly(dynamic searcher, string criteria, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            var callback = new SearchCompletedCallback();
            dynamic? job = null;
            bool ended = false;
            try
            {
                job = searcher.BeginSearch(criteria, callback, null);
                long started = Environment.TickCount64;
                while (!(bool)job.IsCompleted)
                {
                    if (ct.IsCancellationRequested || Environment.TickCount64 - started >= 180000)
                    {
                        job.RequestAbort();
                        ct.ThrowIfCancellationRequested();
                        throw new TimeoutException("WUA search exceeded its deadline; abort requested.");
                    }
                    Thread.Sleep(150);
                }
                ct.ThrowIfCancellationRequested();
                object result = searcher.EndSearch(job);
                ended = true;
                return result;
            }
            finally
            {
                try
                {
                    if (job != null)
                    {
                        try { if (!ended && !(bool)job.IsCompleted) job.RequestAbort(); }
                        finally
                        {
                            try { job.CleanUp(); }
                            finally { ReleaseLocalCom((object)job); }
                        }
                    }
                }
                finally { GC.KeepAlive(callback); }
            }
        }

        internal static bool IsSecurityCategory(string? id) =>
            Guid.TryParse(id, out var value) && value == new Guid("0fa1201d-4330-4fa8-8ae9-b877473b6441");

        private static bool? ReadSecurityClassification(dynamic update)
        {
            try
            {
                using var scope = new LocalComReferences();
                dynamic categories = scope.Own((object)update.Categories);
                int count = (int)categories.Count;
                if (count < 1 || count > 256) return null;
                for (int i = 0; i < count; i++)
                {
                    using var row = new LocalComReferences();
                    dynamic category = row.Own((object)categories.Item(i));
                    string id = (string)category.CategoryID;
                    if (!Guid.TryParse(id, out _)) return null;
                    if (IsSecurityCategory(id)) return true;
                }
                return false;
            }
            catch { return null; }
        }

        private static string CategoryText(dynamic update)
        {
            var names = new List<string>();
            try
            {
                using var scope = new LocalComReferences();
                dynamic categories = scope.Own((object)update.Categories);
                int count = (int)categories.Count;
                if (count < 0 || count > 256) return "";
                for (var i = 0; i < count; i++)
                {
                    using var row = new LocalComReferences();
                    dynamic category = row.Own((object)categories.Item(i));
                    var n = ((string)category.Name ?? "").Trim();
                    if (n.Length > 0 && !names.Contains(n)) names.Add(n);
                }
            }
            catch { }
            return string.Join(", ", names);
        }

        // Ίδια λογική με το Get-WmtWuSuccessfulInstallIdsSinceBoot: ενημερώσεις που εγκαταστάθηκαν επιτυχώς μετά την τελευταία
        // εκκίνηση συνεχίζουν να εμφανίζονται ως IsInstalled=0 μέχρι την επανεκκίνηση - δεν είναι "νέες διαθέσιμες".
        private static HashSet<string> SuccessfulInstallIdsSinceBoot(dynamic searcher)
        {
            var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                var lastBootUtc = LastBootUtc();
                int total = (int)searcher.GetTotalHistoryCount();
                var take = Math.Min(1000, total);
                if (take <= 0) return ids;
                using var scope = new LocalComReferences();
                dynamic history = scope.Own((object)searcher.QueryHistory(0, take));
                for (var i = 0; i < (int)history.Count; i++)
                {
                    using var row = new LocalComReferences();
                    dynamic entry = row.Own((object)history.Item(i));
                    if (entry == null) continue;
                    DateTime date;
                    try { date = ((DateTime)entry.Date).ToUniversalTime(); } catch { continue; }
                    if (date < lastBootUtc) continue;
                    int operation = -1, resultCode = -1;
                    try { operation = (int)entry.Operation; resultCode = (int)entry.ResultCode; } catch { }
                    if (operation != 1 || resultCode != 2) continue;
                    try
                    {
                        dynamic identity = row.Own((object)entry.UpdateIdentity);
                        ids.Add($"{((string)identity.UpdateID).Trim()}|{(int)identity.RevisionNumber}");
                    }
                    catch { }
                }
            }
            catch { /* το ιστορικό είναι βοηθητικό - αποτυχία δεν πρέπει να χαλάσει την ίδια τη σάρωση */ }
            return ids;
        }

        private static DateTime LastBootUtc()
        {
            try
            {
                using var s = new ManagementObjectSearcher("SELECT LastBootUpTime FROM Win32_OperatingSystem");
                using var rows = s.Get();
                foreach (ManagementObject o in rows)
                    using (o)
                        return ManagementDateTimeConverter.ToDateTime((string)o["LastBootUpTime"]).ToUniversalTime();
            }
            catch { }
            return DateTime.UtcNow - TimeSpan.FromMilliseconds(Environment.TickCount64);
        }

        // Port του Invoke-WmtWindowsUpdateInstall: εύρεση της ενημέρωσης με το ίδιο UpdateID|Revision, αποδοχή EULA, λήψη, εγκατάσταση.
        // ResultCode WUA: 2 = επιτυχία, 3 = επιτυχία με σφάλματα. Εκτελείται ΜΟΝΟ μετά από ρητή επιλογή του χρήστη.
        public static Task<(bool Ok, bool RebootRequired, string? Error)> InstallAsync(string rowId) => InstallCoordinatedAsync(rowId, CorePriority.User);

        internal static Task<(bool Ok, bool RebootRequired, string? Error)> InstallCoordinatedAsync(string rowId, CorePriority priority, CancellationToken ct = default) =>
            GearWinCore.RunAsync(CoreWork.SoftwareChange, () => InstallCoreAsync(rowId, 1, ct), priority, ct);

        // The driver UI supplies the exact scanned revision and handles recovery prerequisites.
        internal static Task<(bool Ok, bool RebootRequired, string? Error)> InstallDriverAsync(string rowId, CancellationToken ct) =>
            GearWinCore.RunAsync(CoreWork.SoftwareChange, () => InstallCoreAsync(rowId, 2, ct), ct: ct);

        internal static bool TryParseRowId(string? rowId, out Guid updateId, out int revision)
        {
            updateId = Guid.Empty;
            revision = 0;
            if (rowId == null || rowId.Length > 48) return false;
            var parts = rowId.Split('|');
            return parts.Length == 2 && Guid.TryParseExact(parts[0], "D", out updateId) &&
                updateId != Guid.Empty && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out revision) && revision > 0;
        }

        internal static bool IsCompleteSearch(int code, int warnings) => code == 2 && warnings == 0;

        internal static bool ExactOperationSuccess(int aggregate, int item, int hresult) =>
            aggregate == 2 && item == 2 && hresult == 0;

        internal static bool MatchesIdentity(Guid requested, int revision, int type, string? actualId, int actualRevision, int actualType) =>
            requested != Guid.Empty && revision > 0 && type is 1 or 2 &&
            Guid.TryParseExact(actualId, "D", out var actual) && actual == requested &&
            actualRevision == revision && actualType == type;

        private static Task<(bool Ok, bool RebootRequired, string? Error)> InstallCoreAsync(string rowId, int updateType, CancellationToken ct) => Task.Run<(bool Ok, bool RebootRequired, string? Error)>(() =>
        {
            try
            {
                if (!TryParseRowId(rowId, out var updateId, out var revision) || updateType is not (1 or 2)) return (false, false, "Invalid update identity");
                ct.ThrowIfCancellationRequested();

                dynamic session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
                dynamic searcher = session.CreateUpdateSearcher();
                try { searcher.Online = true; } catch { }
                string criteria = $"IsInstalled=0 and IsHidden=0 and UpdateID='{updateId:D}' and Type='{(updateType == 1 ? "Software" : "Driver")}'";
                dynamic result = searcher.Search(criteria);
                if (!IsCompleteSearch((int)result.ResultCode, (int)result.Warnings.Count))
                    return (false, false, "Incomplete WUA installation search");

                dynamic? target = null;
                foreach (dynamic u in result.Updates)
                {
                    try
                    {
                        if (MatchesIdentity(updateId, revision, updateType, (string)u.Identity.UpdateID,
                            (int)u.Identity.RevisionNumber, (int)u.Type))
                        {
                            if (target != null) return (false, false, "Ambiguous update identity");
                            target = u;
                        }
                    }
                    catch { }
                }
                if (target == null) return (false, false, "Update no longer available at the selected revision");
                ct.ThrowIfCancellationRequested(); // cancellation before servicing only

                if (!(bool)target.EulaAccepted) target.AcceptEula();
                if (!(bool)target.EulaAccepted) return (false, false, "Update license not accepted");

                dynamic coll = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
                coll.Add(target);

                if (!(bool)target.IsDownloaded)
                {
                    dynamic downloader = session.CreateUpdateDownloader();
                    downloader.Updates = coll;
                    dynamic dres = downloader.Download();
                    int dcode = (int)dres.ResultCode;
                    dynamic item = dres.GetUpdateResult(0);
                    if (!ExactOperationSuccess(dcode, (int)item.ResultCode, (int)item.HResult) || !(bool)target.IsDownloaded)
                        return (false, false, $"Download not verified (code {dcode}, item {(int)item.ResultCode}, 0x{(int)item.HResult:X8})");
                }

                dynamic installer = session.CreateUpdateInstaller();
                installer.Updates = coll;
                try { installer.AllowSourcePrompts = false; } catch { }
                try { installer.ForceQuiet = true; } catch { }
                // Servicing may partially change state even when the outcome is not successful.
                if (updateType == 1) PublishSecurityEvidence(null);
                dynamic ires = installer.Install();
                int code = (int)ires.ResultCode;
                var reboot = false;
                try { reboot = (bool)ires.RebootRequired; } catch { }
                try
                {
                    dynamic item = ires.GetUpdateResult(0);
                    reboot |= (bool)item.RebootRequired;
                    if (ExactOperationSuccess(code, (int)item.ResultCode, (int)item.HResult))
                        return (true, reboot, null); // WUA reports success, not proof of post-reboot activation
                    return (false, reboot, $"Install not verified (code {code}, item {(int)item.ResultCode}, 0x{(int)item.HResult:X8}); recheck Windows Update.");
                }
                catch (Exception ex) { return (false, reboot, "Update result unavailable: " + ex.Message); }
            }
            catch (Exception ex)
            {
                return (false, false, ex.Message);
            }
        });
    }
}
