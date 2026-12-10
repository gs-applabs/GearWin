using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace OptimizerWpf.Services
{
    // ΝΕΟ - roadmap "WSL2 manager". GUI wrapper γύρω από το ΕΝΣΩΜΑΤΩΜΕΝΟ wsl.exe - λίστα/εκκίνηση/
    // τερματισμός/προεπιλογή/κατάργηση διανομών, ίδιο πνεύμα με το BackupService (wbadmin wrapper):
    // κανένα δικό μας VM/container engine, μόνο GUI πάνω από το επίσημο εργαλείο των Windows.
    // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: το wsl.exe εκτυπώνει UTF-16LE στο redirected stdout (γνωστό quirk,
    // ΟΧΙ UTF-8 σαν τα περισσότερα CLI εργαλεία εδώ) - StandardOutputEncoding=Encoding.Unicode είναι
    // ΑΠΑΡΑΙΤΗΤΟ, διαφορετικά η έξοδος είναι άχρηστα ελληνικά/κινέζικα σκουπίδια χαρακτήρων.
    public static class WslService
    {
        public record WslDistro(string Name, string State, string Version, bool IsDefault);

        public static async Task<bool> IsAvailableAsync()
        {
            var (_, exitCode, started) = await RunAsync(new[] { "--status" });
            return started && exitCode == 0;
        }

        public static async Task<IReadOnlyList<WslDistro>?> ListDistrosAsync()
        {
            var (output, exitCode, started) = await RunAsync(new[] { "-l", "-v" });
            return started && exitCode == 0 ? ParseDistros(output) : null;
        }

        internal static IReadOnlyList<WslDistro> ParseDistros(string output)
        {
            var list = new List<WslDistro>();

            foreach (var rawLine in output.Split('\n'))
            {
                var line = rawLine.TrimEnd('\r');
                if (string.IsNullOrWhiteSpace(line)) continue;
                if (line.TrimStart().StartsWith("NAME", StringComparison.OrdinalIgnoreCase)) continue;

                var isDefault = line.TrimStart().StartsWith("*");
                var clean = line.TrimStart('*', ' ');
                var parts = Regex.Split(clean.Trim(), @"\s{2,}");
                if (parts.Length != 3 || (parts[2].Trim() != "1" && parts[2].Trim() != "2")) continue;
                list.Add(new WslDistro(parts[0].Trim(), parts[1].Trim(), parts[2].Trim(), isDefault));
            }
            return list;
        }

        // Ανοίγει ΠΡΑΓΜΑΤΙΚΟ interactive τερματικό της διανομής (UseShellExecute=true, χωρίς
        // redirect) - το "start" ενός WSL distro δεν είναι background service call, είναι ζωντανό
        // κέλυφος όπου ο χρήστης θα δουλέψει.
        public static bool OpenShell(string name)
        {
            try
            {
                var start = new ProcessStartInfo(SystemExecutables.System32("wsl.exe")) { UseShellExecute = true };
                start.ArgumentList.Add("-d");
                start.ArgumentList.Add(name);
                using var process = Process.Start(start);
                return process != null;
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException)
            { return false; }
        }

        public static Task<bool> SetDefaultAsync(string name) => RunSimpleAsync(new[] { "--set-default", name });
        public static Task<bool> TerminateAsync(string name) => RunSimpleAsync(new[] { "--terminate", name });
        public static Task<bool> ShutdownAllAsync() => RunSimpleAsync(new[] { "--shutdown" });
        public static Task<bool> UpdateAsync() => RunSimpleAsync(new[] { "--update" });

        // Destructive; caller must request explicit confirmation. Never kill a running mutation.
        public static Task<bool> UnregisterAsync(string name) => RunSimpleAsync(new[] { "--unregister", name });

        private static async Task<bool> RunSimpleAsync(string[] args)
        {
            try
            {
                return await GearWinCore.RunAsync(CoreWork.SoftwareChange, async () =>
                {
                    var (_, exitCode, started) = await RunAsync(args, mutation: true).ConfigureAwait(false);
                    return started && exitCode == 0;
                }).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is OperationCanceledException or TimeoutException or IOException or InvalidOperationException)
            {
                Trace.TraceWarning("WSL operation not confirmed: " + ex.GetType().Name);
                return false;
            }
        }

        private static async Task<(string Output, int ExitCode, bool Started)> RunAsync(string[] arguments, bool mutation = false)
        {
            var psi = new ProcessStartInfo
            {
                FileName = SystemExecutables.System32("wsl.exe"),
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.Unicode,
            };
            foreach (var argument in arguments) psi.ArgumentList.Add(argument);
            try
            {
                using var process = Process.Start(psi);
                if (process == null) return ("", -1, false);
                var output = mutation
                    ? await BoundedProcessOutput.ReadToolMutationAsync(process, 256 * 1024).ConfigureAwait(false)
                    : await BoundedProcessOutput.ReadToolAsync(process, TimeSpan.FromSeconds(15), 256 * 1024).ConfigureAwait(false);
                return output == null ? ("", -1, true) : (output, 0, true);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or InvalidOperationException)
            {
                Trace.TraceWarning("WSL process not confirmed: " + ex.GetType().Name);
                return ("", -1, false);
            }
        }
    }
}
