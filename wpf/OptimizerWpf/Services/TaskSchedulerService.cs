using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Security.Principal;
using System.Text;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // 6.1.0 - ΚΟΙΝΗ υποδομή Task Scheduler (XML) για: εκκίνηση με τα Windows, καθυστέρηση εκκίνησης
    // προγραμμάτων, εβδομαδιαία συντήρηση.
    //
    // ΓΙΑΤΙ ΟΧΙ registry Run key / schtasks CLI ορίσματα: (1) το app.manifest ζητά
    // requireAdministrator - τα Windows ΔΕΝ εκκινούν σιωπηλά στην είσοδο προγράμματα που απαιτούν
    // elevation από Run key (παραλείπονται χωρίς κανένα μήνυμα) - ΑΥΤΟ ήταν το "δεν λειτουργεί η
    // εκκίνηση με τα Windows". Μια εργασία με RunLevel=HighestAvailable ξεκινά elevated χωρίς UAC
    // prompt. (2) Οι εργασίες που φτιάχνει το `schtasks /Create` με ορίσματα έχουν ΠΡΟΕΠΙΛΟΓΗ
    // "ξεκίνα μόνο με ρεύμα" + "σταμάτα με μπαταρία" - σε laptop δεν θα έτρεχαν ποτέ στην μπαταρία.
    // Το XML ορίζει ρητά DisallowStartIfOnBatteries=false, StopIfGoingOnBatteries=false.
    public static class TaskSchedulerService
    {
        private const string Ns = "http://schemas.microsoft.com/windows/2004/02/mit/task";

        public static string BuildLogonTaskXml(string exePath, string arguments, int delaySeconds, string userId, string description, bool elevated = true)
        {
            var delay = delaySeconds > 0 ? $"<Delay>PT{delaySeconds}S</Delay>" : "";
            return Wrap(
                $"<LogonTrigger><Enabled>true</Enabled><UserId>{Esc(userId)}</UserId>{delay}</LogonTrigger>",
                exePath, arguments, userId, description, elevated);
        }

        // Εβδομαδιαία, Κυριακή στις 03:00 (ίδια ώρα με την προηγούμενη υλοποίηση).
        public static string BuildWeeklyTaskXml(string exePath, string arguments, string userId, string description) =>
            Wrap(
                "<CalendarTrigger><StartBoundary>2026-01-04T03:00:00</StartBoundary><Enabled>true</Enabled>" +
                "<ScheduleByWeek><DaysOfWeek><Sunday /></DaysOfWeek><WeeksInterval>1</WeeksInterval></ScheduleByWeek></CalendarTrigger>",
                exePath, arguments, userId, description);

        // Καθημερινά στις 03:30 (προγραμματισμένες ενημερώσεις εφαρμογών, βλ. AutoUpdateService).
        public static string BuildDailyTaskXml(string exePath, string arguments, string userId, string description) =>
            Wrap(
                "<CalendarTrigger><StartBoundary>2026-01-01T03:30:00</StartBoundary><Enabled>true</Enabled>" +
                "<ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger>",
                exePath, arguments, userId, description);

        private static string Wrap(string trigger, string exePath, string arguments, string userId, string description, bool elevated = true) =>
            $@"<?xml version=""1.0"" encoding=""UTF-16""?>
<Task version=""1.4"" xmlns=""{Ns}"">
  <RegistrationInfo><Description>{Esc(description)}</Description></RegistrationInfo>
  <Triggers>{trigger}</Triggers>
  <Principals>
    <Principal id=""Author"">
      <UserId>{Esc(userId)}</UserId>
      <LogonType>InteractiveToken</LogonType>
      <RunLevel>{(elevated ? "HighestAvailable" : "LeastPrivilege")}</RunLevel>
    </Principal>
  </Principals>
  <Settings>
    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
    <AllowHardTerminate>true</AllowHardTerminate>
    <StartWhenAvailable>true</StartWhenAvailable>
    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>
    <AllowStartOnDemand>true</AllowStartOnDemand>
    <Enabled>true</Enabled>
    <Hidden>false</Hidden>
    <WakeToRun>false</WakeToRun>
    <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
    <Priority>7</Priority>
  </Settings>
  <Actions Context=""Author"">
    <Exec><Command>{Esc(exePath)}</Command>{(string.IsNullOrWhiteSpace(arguments) ? "" : $"<Arguments>{Esc(arguments)}</Arguments>")}</Exec>
  </Actions>
</Task>";

        private static string Esc(string s) => SecurityElement.Escape(s) ?? "";

        // Χωρίζει μια γραμμή εντολής εκκίνησης ("C:\a b\x.exe" -min  |  C:\x.exe /s) σε exe + ορίσματα.
        public static (string Exe, string Args) SplitCommand(string command)
        {
            command = (command ?? "").Trim();
            if (command.Length == 0) return ("", "");
            if (command[0] == '"')
            {
                var end = command.IndexOf('"', 1);
                if (end > 0) return (command[1..end], command[(end + 1)..].Trim());
            }
            var idx = command.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (idx > 0)
            {
                var exeEnd = idx + 4;
                return (command[..exeEnd], command[exeEnd..].Trim());
            }
            var sp = command.IndexOf(' ');
            return sp < 0 ? (command, "") : (command[..sp], command[(sp + 1)..].Trim());
        }

        public static string CurrentUserId()
        {
            try { return WindowsIdentity.GetCurrent().Name; } catch { return Environment.UserName; }
        }

        public static async Task<bool> CreateAsync(string taskName, string xml, bool replace = true)
        {
            // ΑΣΦΑΛΕΙΑ: το XML ορίζει εντολή που τρέχει με Highest privileges - ΟΧΙ από %TEMP% (αντικαταστάσιμο πριν το διαβάσει το schtasks).
            string? tmp = null;
            try
            {
                tmp = SecureStorage.NewPrivateTempFile("task", ".xml");
                using (var stream = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(stream, Encoding.Unicode, 4096, leaveOpen: true)) writer.Write(xml);
                    stream.Flush(flushToDisk: true);
                }
                bool created = replace
                    ? await RunAsync("/Create", "/TN", taskName, "/XML", tmp, "/F")
                    : await RunAsync("/Create", "/TN", taskName, "/XML", tmp);
                if (!created) return false;
                // Exit zero alone is not evidence that the registered action
                // is the requested action. Read back the exact task XML.
                return await VerifyRegistrationAsync(taskName, xml);
            }
            catch (Exception ex) { Trace.TraceError(ex.Message); return false; }
            finally
            {
                if (tmp != null)
                {
                    try { File.Delete(tmp); Directory.Delete(Path.GetDirectoryName(tmp)!); } catch { }
                }
            }
        }

        public static Task<bool> DeleteAsync(string taskName) => RunAsync("/Delete", "/TN", taskName, "/F");

        public static async Task<bool> ExistsAsync(string taskName) =>
            (await RecoveryMetadataProbe.TaskQueryAsync(taskName, xml: false).ConfigureAwait(false)).Success;

        // Query only: no task creation, replacement, execution or deletion.
        internal static async Task<bool> VerifyRegistrationAsync(string taskName, string expected)
        {
            try
            {
                var (success, actual) = await RecoveryMetadataProbe.TaskQueryAsync(taskName, xml: true).ConfigureAwait(false);
                return success && RegistrationMatches(expected, actual);
            }
            catch { return false; }
        }

        internal static async Task<bool> VerifyDelayedRegistrationAsync(string taskName, string expected)
        {
            try
            {
                var (success, actual) = await RecoveryMetadataProbe.TaskQueryAsync(taskName, xml: true).ConfigureAwait(false);
                return success && DelayedRegistrationMatches(expected, actual);
            }
            catch { return false; }
        }

        // Windows leaves elements that hold their schema default out of an exported task, so a
        // missing element means that default. A repeated element is never accepted.
        private static readonly System.Collections.Generic.Dictionary<string, string> TaskDefaults = new(StringComparer.Ordinal)
        {
            ["Enabled"] = "true",
            ["RunLevel"] = "LeastPrivilege",
            ["MultipleInstancesPolicy"] = "IgnoreNew",
            ["DisallowStartIfOnBatteries"] = "true",
            ["StopIfGoingOnBatteries"] = "true",
            ["StartWhenAvailable"] = "false",
            ["RunOnlyIfNetworkAvailable"] = "false",
            ["WakeToRun"] = "false",
            ["ExecutionTimeLimit"] = "PT72H"
        };

        private static string? Effective(System.Xml.Linq.XElement? parent, string name)
        {
            var nodes = parent?.Elements((System.Xml.Linq.XNamespace)Ns + name).ToArray();
            if (nodes == null || nodes.Length > 1) return null;
            return nodes.Length == 1 ? nodes[0].Value : TaskDefaults.GetValueOrDefault(name);
        }

        internal static bool DelayedRegistrationMatches(string expected, string actual)
        {
            try
            {
                if (!ActionsMatch(expected, actual)) return false;
                System.Xml.Linq.XNamespace ns = Ns;
                var e = ReadTask(expected);
                var a = ReadTask(actual);
                if (e?.Name != ns + "Task" || a?.Name != ns + "Task") return false;
                System.Xml.Linq.XElement? One(System.Xml.Linq.XElement? root, string name)
                {
                    var nodes = root?.Elements(ns + name).ToArray();
                    return nodes?.Length == 1 ? nodes[0] : null;
                }
                System.Xml.Linq.XElement? SingleChild(System.Xml.Linq.XElement? root, string parent, string child)
                {
                    var p = One(root, parent);
                    return p?.Elements().Count() == 1 ? One(p, child) : null;
                }
                string? Value(System.Xml.Linq.XElement? root, string key) => One(root, key)?.Value;
                string? Sid(string? value)
                {
                    if (string.IsNullOrWhiteSpace(value)) return null;
                    try { return new SecurityIdentifier(value).Value; } catch { }
                    try { return ((SecurityIdentifier)new NTAccount(value).Translate(typeof(SecurityIdentifier))).Value; } catch { return null; }
                }
                var et = SingleChild(e, "Triggers", "LogonTrigger");
                var at = SingleChild(a, "Triggers", "LogonTrigger");
                var ep = SingleChild(e, "Principals", "Principal");
                var ap = SingleChild(a, "Principals", "Principal");
                if (et == null || at == null || ep == null || ap == null) return false;
                if (at.Elements().Any(x => x.Name != ns + "Enabled" && x.Name != ns + "UserId" && x.Name != ns + "Delay") ||
                    Effective(at, "Enabled") != "true" || Effective(et, "Enabled") != "true") return false;
                var expectedSid = Sid(Value(ep, "UserId"));
                if (expectedSid == null || expectedSid != Sid(Value(ap, "UserId")) ||
                    expectedSid != Sid(Value(et, "UserId")) || expectedSid != Sid(Value(at, "UserId"))) return false;
                var expectedDelay = System.Xml.XmlConvert.ToTimeSpan(Value(et, "Delay") ?? "");
                if (expectedDelay.TotalSeconds is < 5 or > 3600 ||
                    expectedDelay != System.Xml.XmlConvert.ToTimeSpan(Value(at, "Delay") ?? "")) return false;
                if (Effective(ep, "RunLevel") != "LeastPrivilege" || Effective(ap, "RunLevel") != "LeastPrivilege" ||
                    Value(ap, "LogonType") != "InteractiveToken" || Value(ep, "LogonType") != "InteractiveToken" ||
                    (string?)One(a, "Actions")?.Attribute("Context") != (string?)ap.Attribute("id")) return false;
                var description = Value(One(e, "RegistrationInfo"), "Description");
                if (description == null || !description.StartsWith("GearWin - delayed startup: ", StringComparison.Ordinal) ||
                    description != Value(One(a, "RegistrationInfo"), "Description")) return false;
                foreach (var key in new[] { "MultipleInstancesPolicy", "DisallowStartIfOnBatteries",
                    "StopIfGoingOnBatteries", "StartWhenAvailable", "RunOnlyIfNetworkAvailable",
                    "Enabled", "WakeToRun", "ExecutionTimeLimit" })
                {
                    var wanted = Effective(One(e, "Settings"), key);
                    if (wanted == null || wanted != Effective(One(a, "Settings"), key)) return false;
                }
                return true;
            }
            catch { return false; }
        }

        internal static bool RegistrationMatches(string expected, string actual) =>
            ActionsMatch(expected, actual) &&
            (!IsWeeklyTask(expected) || WeeklyPolicyMatches(expected, actual));

        internal static bool ActionsMatch(string expected, string actual)
        {
            try
            {
                static (string Command, string Arguments)? ReadAction(string text)
                {
                    using var reader = System.Xml.XmlReader.Create(new StringReader(text),
                        new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                            XmlResolver = null, MaxCharactersInDocument = 256 * 1024 });
                    var root = System.Xml.Linq.XDocument.Load(reader).Root;
                    System.Xml.Linq.XNamespace ns = Ns;
                    if (root?.Name != ns + "Task") return null;
                    var actions = root.Elements(ns + "Actions").ToArray();
                    if (actions.Length != 1) return null;
                    var entries = actions[0].Elements().ToArray();
                    if (entries.Length != 1 || entries[0].Name != ns + "Exec") return null;
                    var command = entries[0].Elements(ns + "Command").ToArray();
                    var args = entries[0].Elements(ns + "Arguments").ToArray();
                    if (command.Length != 1 || args.Length > 1 || string.IsNullOrWhiteSpace(command[0].Value)) return null;
                    if (entries[0].Elements(ns + "WorkingDirectory").Any(e => !string.IsNullOrWhiteSpace(e.Value))) return null;
                    return (command[0].Value, args.Length == 0 ? "" : args[0].Value);
                }
                var e = ReadAction(expected);
                var a = ReadAction(actual);
                return e.HasValue && a.HasValue &&
                    string.Equals(e.Value.Command, a.Value.Command, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(e.Value.Arguments, a.Value.Arguments, StringComparison.Ordinal);
            }
            catch { return false; }
        }

        private static System.Xml.Linq.XElement? ReadTask(string xml)
        {
            using var reader = System.Xml.XmlReader.Create(new StringReader(xml),
                new System.Xml.XmlReaderSettings { DtdProcessing = System.Xml.DtdProcessing.Prohibit,
                    XmlResolver = null, MaxCharactersInDocument = 256 * 1024 });
            return System.Xml.Linq.XDocument.Load(reader).Root;
        }

        private static bool IsWeeklyTask(string xml)
        {
            System.Xml.Linq.XNamespace ns = Ns;
            return ReadTask(xml)?.Element(ns + "Triggers")?.Element(ns + "CalendarTrigger")?.Element(ns + "ScheduleByWeek") != null;
        }

        internal static bool WeeklyPolicyMatches(string expected, string actual)
        {
            try
            {
                System.Xml.Linq.XNamespace ns = Ns;
                var e = ReadTask(expected);
                var a = ReadTask(actual);
                if (e?.Name != ns + "Task" || a?.Name != ns + "Task") return false;
                string? Value(System.Xml.Linq.XElement? root, params string[] path)
                {
                    foreach (var name in path)
                    {
                        var nodes = root?.Elements(ns + name).ToArray();
                        if (nodes?.Length != 1) return null;
                        root = nodes[0];
                    }
                    return root?.Value;
                }
                bool OneChild(System.Xml.Linq.XElement? root, string parent, string child)
                {
                    var p = root?.Elements(ns + parent).ToArray();
                    return p?.Length == 1 && p[0].Elements().Count() == 1 && p[0].Element(ns + child) != null;
                }
                if (!OneChild(e, "Triggers", "CalendarTrigger") || !OneChild(a, "Triggers", "CalendarTrigger") ||
                    !OneChild(e, "Principals", "Principal") || !OneChild(a, "Principals", "Principal")) return false;
                var et = e.Element(ns + "Triggers")!.Element(ns + "CalendarTrigger")!;
                var at = a.Element(ns + "Triggers")!.Element(ns + "CalendarTrigger")!;
                if (et.Elements().Any(x => x.Name != ns + "StartBoundary" && x.Name != ns + "Enabled" && x.Name != ns + "ScheduleByWeek") ||
                    at.Elements().Any(x => x.Name != ns + "StartBoundary" && x.Name != ns + "Enabled" && x.Name != ns + "ScheduleByWeek")) return false;
                if (!OneChild(et.Element(ns + "ScheduleByWeek"), "DaysOfWeek", "Sunday") ||
                    !OneChild(at.Element(ns + "ScheduleByWeek"), "DaysOfWeek", "Sunday") ||
                    Value(et, "ScheduleByWeek", "WeeksInterval") != "1" ||
                    Value(at, "ScheduleByWeek", "WeeksInterval") != "1" ||
                    Value(et, "StartBoundary") != Value(at, "StartBoundary") ||
                    Effective(at, "Enabled") != "true") return false;
                var ep = e.Element(ns + "Principals")!.Element(ns + "Principal")!;
                var ap = a.Element(ns + "Principals")!.Element(ns + "Principal")!;
                string? NormalizeUser(string? user)
                {
                    if (string.IsNullOrWhiteSpace(user)) return null;
                    try { return new SecurityIdentifier(user).Value; } catch { }
                    try { return ((SecurityIdentifier)new NTAccount(user).Translate(typeof(SecurityIdentifier))).Value; } catch { return user; }
                }
                var eu = NormalizeUser(Value(ep, "UserId"));
                var au = NormalizeUser(Value(ap, "UserId"));
                if (eu == null || !string.Equals(eu, au, StringComparison.OrdinalIgnoreCase) ||
                    Value(ap, "LogonType") != "InteractiveToken" || Effective(ap, "RunLevel") != "HighestAvailable" ||
                    (string?)a.Element(ns + "Actions")?.Attribute("Context") != (string?)ap.Attribute("id")) return false;
                foreach (var key in new[] { "MultipleInstancesPolicy", "DisallowStartIfOnBatteries",
                    "StopIfGoingOnBatteries", "StartWhenAvailable", "RunOnlyIfNetworkAvailable",
                    "Enabled", "WakeToRun", "ExecutionTimeLimit" })
                {
                    var wanted = Effective(e.Element(ns + "Settings"), key);
                    if (wanted == null || e.Elements(ns + "Settings").Count() != 1 || a.Elements(ns + "Settings").Count() != 1 ||
                        Effective(a.Element(ns + "Settings"), key) != wanted) return false;
                }
                return true;
            }
            catch { return false; }
        }

        private static async Task<bool> RunAsync(params string[] args) => (await RunCoreAsync(args)).Success;

        // Mutation-specific client: never reuse read-only metadata cancellation semantics
        // for registration/deletion. A timed-out client does not prove rollback.
        private static async Task<(bool Success, string Output, bool Exceeded)> RunCoreAsync(string[] args)
        {
            try
            {
                var psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe")) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
                foreach (var a in args) psi.ArgumentList.Add(a);
                using var p = Process.Start(psi);
                if (p == null) return (false, "", false);
                using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(30));
                var o = BoundedProcessOutput.ReadAsync(p.StandardOutput, 256 * 1024, timeout.Token);
                var e = BoundedProcessOutput.ReadAsync(p.StandardError, BoundedProcessOutput.ErrorChars, timeout.Token);
                var pipes = Task.WhenAll(o, e);
                try
                {
                    await p.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    await pipes.WaitAsync(timeout.Token).ConfigureAwait(false);
                    timeout.Token.ThrowIfCancellationRequested();
                    var output = await o;
                    var error = await e;
                    return (p.ExitCode == 0, output.Text, output.Exceeded || error.Exceeded);
                }
                catch (OperationCanceledException)
                {
                    // This terminates the CLI client, not the registered task.
                    // Scheduler service mutation may still have occurred.
                    try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch { }
                    return (false, "", false);
                }
                finally
                {
                    _ = pipes.ContinueWith(task => { _ = task.Exception; }, System.Threading.CancellationToken.None,
                        TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
                }
            }
            catch { return (false, "", false); }
        }
    }
}
