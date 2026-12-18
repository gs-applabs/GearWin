using System;
using System.IO;
using System.Runtime.InteropServices;

namespace OptimizerWpf.Services;

internal sealed record PowerIndexSpec(string Id, Guid Subgroup, Guid Setting, bool Both, uint Maximum)
{
    internal static PowerIndexSpec Threshold { get; } = new("PowerSaverThreshold",
        new("de830923-a562-41af-a086-e3a2c6bad2da"), new("e69653ca-cf7f-4f05-aa73-cb833fa90ad4"), false, 100);
    internal static PowerIndexSpec Usb { get; } = new("PowerThrottling",
        new("2a737441-1930-4402-8d77-b2bebba308a3"), new("48e6b7a6-50f5-4782-a5d4-53bb8f07e226"), true, 1);
    internal static PowerIndexSpec Pcie { get; } = new("PowerPerfBoost",
        new("501a4d13-42af-4429-9fd1-a8218c268e20"), new("ee12f906-d277-404b-b6da-e5fa1a576df5"), true, 2);

    internal bool Accepts(PowerIndices value) => value.Dc <= Maximum &&
        (Both ? value.Ac.HasValue && value.Ac.Value <= Maximum : !value.Ac.HasValue);
    internal PowerIndices Target => new(Both ? 0u : (uint?)null, 0u);
}

internal sealed record PowerIndices(uint? Ac, uint Dc);

internal sealed record PowerIndexSnapshot(string Id, Guid Scheme, uint? OriginalAc, uint OriginalDc, int? Attempted = null)
{
    internal PowerIndices Original => new(OriginalAc, OriginalDc);
    internal bool IsValid(PowerIndexSpec spec, Guid scheme) => scheme != Guid.Empty &&
        Scheme == scheme && Id == spec.Id && spec.Accepts(Original) && Original != spec.Target &&
        (Attempted == null || Attempted >= 0 && Attempted <= (spec.Both ? 2 : 1));

    internal int Admitted(PowerIndexSpec spec) => Attempted ?? (spec.Both ? 2 : 1);

    // Partial application/rollback is recoverable, but external values are not overwritten.
    internal bool CanChange(PowerIndexSpec spec, Guid scheme, PowerIndices current) =>
        IsValid(spec, scheme) && spec.Accepts(current) &&
        (current.Ac == OriginalAc || (spec.Both && Admitted(spec) >= 1 && current.Ac == spec.Target.Ac)) &&
        (current.Dc == OriginalDc || (Admitted(spec) >= (spec.Both ? 2 : 1) && current.Dc == spec.Target.Dc));
}

internal static class PowerIndexJournal
{
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerReadDCValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, out uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteACValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerWriteDCValueIndex(IntPtr root, ref Guid scheme, ref Guid subgroup, ref Guid setting, uint value);
    [DllImport("powrprof.dll")]
    private static extern uint PowerSetActiveScheme(IntPtr root, ref Guid scheme);

    private static uint ReadOne(PowerIndexSpec spec, Guid scheme, bool ac)
    {
        Guid subgroup = spec.Subgroup, setting = spec.Setting;
        uint value;
        uint rc = ac ? PowerReadACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value)
                     : PowerReadDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, out value);
        if (rc != 0 || value > spec.Maximum) throw new IOException("Unsupported or unreadable power setting: " + spec.Id);
        return value;
    }

    private static PowerIndices Read(PowerIndexSpec spec, Guid scheme) =>
        new(spec.Both ? ReadOne(spec, scheme, true) : (uint?)null, ReadOne(spec, scheme, false));

    private static void AssertActive(Guid scheme)
    {
        if (PowerModeService.GetPlan() != scheme) throw new IOException("Active power plan changed; journal retained.");
    }

    private static void WriteOne(PowerIndexSpec spec, Guid scheme, bool ac, uint expected, uint target,
        Guid? expectedActive = null)
    {
        AssertActive(expectedActive ?? scheme);
        if (ReadOne(spec, scheme, ac) != expected) throw new IOException("Power setting changed externally.");
        if (expected == target) return;
        Guid subgroup = spec.Subgroup, setting = spec.Setting;
        uint rc = ac ? PowerWriteACValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, target)
                     : PowerWriteDCValueIndex(IntPtr.Zero, ref scheme, ref subgroup, ref setting, target);
        if (rc != 0 || ReadOne(spec, scheme, ac) != target)
            throw new IOException("Power setting write not verified; journal retained.");
    }

    private static void Write(PowerIndexSpec spec, Guid scheme, PowerIndices current, PowerIndices target,
        Action<int, bool, uint>? admit = null, Guid? expectedActive = null)
    {
        var active = expectedActive ?? scheme;
        AssertActive(active);
        if (spec.Both)
        {
            admit?.Invoke(1, true, current.Ac!.Value);
            WriteOne(spec, scheme, true, current.Ac!.Value, target.Ac!.Value, active);
        }
        admit?.Invoke(spec.Both ? 2 : 1, false, current.Dc);
        WriteOne(spec, scheme, false, current.Dc, target.Dc, active);
        AssertActive(active);
        // Only reapply a scheme that was already active. For an inactive
        // scheme the explicit GUID identifies its persisted indices; never
        // select that scheme as a side effect of recovery.
        if (active == scheme && PowerSetActiveScheme(IntPtr.Zero, ref scheme) != 0)
            throw new IOException("Power settings not activated; journal retained.");
        AssertActive(active);
        if (Read(spec, scheme) != target) throw new IOException("Power settings readback failed.");
    }

    internal static bool? IsOn(PowerIndexSpec spec)
    {
        try
        {
            var scheme = PowerModeService.GetPlan();
            var value = Read(spec, scheme);
            AssertActive(scheme);
            return value == spec.Target;
        }
        catch { return null; }
    }

    private static string PathFor(PowerIndexSpec spec, Guid scheme) =>
        ProtectedOperationJournal.PathFor("power-" + spec.Id + "-" + scheme.ToString("N"));

    internal static bool HasJournal(PowerIndexSpec spec, Guid scheme) =>
        ProtectedOperationJournal.Read<PowerIndexSnapshot>(PathFor(spec, scheme), s => s.IsValid(spec, scheme)) != null;

    private static PowerIndexSpec[] KnownSpecs => new[] { PowerIndexSpec.Threshold, PowerIndexSpec.Usb, PowerIndexSpec.Pcie };

    internal static bool TryParseJournalName(string name, out PowerIndexSpec? spec, out Guid scheme)
    {
        spec = null;
        scheme = Guid.Empty;
        foreach (var candidate in KnownSpecs)
        {
            string prefix = "power-" + candidate.Id + "-";
            if (!name.StartsWith(prefix, StringComparison.Ordinal) || !name.EndsWith(".json", StringComparison.Ordinal))
                continue;
            var id = name[prefix.Length..^5];
            if (!Guid.TryParseExact(id, "N", out var parsed) || parsed == Guid.Empty || parsed.ToString("N") != id)
                return false;
            spec = candidate;
            scheme = parsed;
            return true;
        }
        return false;
    }

    private static string[] JournalFiles()
    {
        var root = Path.GetDirectoryName(PathFor(PowerIndexSpec.Threshold, Guid.Empty))!;
        try { _ = File.GetAttributes(root); }
        catch (FileNotFoundException) { return Array.Empty<string>(); }
        catch (DirectoryNotFoundException) { return Array.Empty<string>(); }
        if (!SecureStorage.IsDirectoryAdminOnlyWritable(root))
            throw new IOException("Untrusted power journal directory.");
        return Directory.GetFiles(root, "power-*.json");
    }

    internal static bool HasAnyJournal() => JournalFiles().Length != 0;

    // Restore only admitted original indices of each saved scheme. Inactive
    // schemes are written by GUID without changing the selected power plan.
    // Unknown/corrupt journals stay unresolved, and independent units continue.
    internal static void RestoreAllOwned()
    {
        using var lease = UltimatePlanJournal.PowerLease();
        var paths = JournalFiles();
        var failures = new System.Collections.Generic.List<Exception>();
        foreach (var path in paths)
        {
            try
            {
                if (!TryParseJournalName(Path.GetFileName(path), out var spec, out var scheme) || spec == null)
                    throw new IOException("Unknown power index journal.");
                var snapshot = ProtectedOperationJournal.Read<PowerIndexSnapshot>(path, s => s.IsValid(spec, scheme));
                if (snapshot == null) continue;
                var active = PowerModeService.GetPlan();
                var current = Read(spec, scheme);
                if (!snapshot.CanChange(spec, scheme, current))
                    throw new IOException("Power setting changed externally; journal retained.");
                Write(spec, scheme, current, snapshot.Original, expectedActive: active);
                File.Delete(path);
            }
            catch (Exception ex) { failures.Add(ex); }
        }
        if (failures.Count != 0) throw new AggregateException("Power index recovery incomplete.", failures);
    }

    internal static void Change(PowerIndexSpec spec, bool enable, Guid? expectedScheme = null)
    {
        using var lease = UltimatePlanJournal.PowerLease();
        var scheme = PowerModeService.GetPlan();
        if (expectedScheme.HasValue && scheme != expectedScheme.Value)
            throw new IOException("Active power plan changed before recovery.");
        var path = PathFor(spec, scheme);
        bool Validate(PowerIndexSnapshot state) => state.IsValid(spec, scheme);
        var snapshot = ProtectedOperationJournal.Read<PowerIndexSnapshot>(path, Validate);
        var current = Read(spec, scheme);
        bool created = snapshot == null;
        if (snapshot == null)
        {
            if (!enable) throw new IOException("No verified original power setting on this plan.");
            if (current == spec.Target) return;
            snapshot = new PowerIndexSnapshot(spec.Id, scheme, current.Ac, current.Dc, Attempted: 0);
            ProtectedOperationJournal.Save(path, snapshot, Validate);
        }
        if (!snapshot.CanChange(spec, scheme, current))
            throw new IOException("Power setting changed externally; journal retained.");
        if (!enable)
        {
            Write(spec, scheme, current, snapshot.Original);
            File.Delete(path);
            return;
        }
        // Recheck the full observation after creating the snapshot. No native
        // write has happened yet; only a newly created journal may be removed.
        AssertActive(scheme);
        if (Read(spec, scheme) != current)
        {
            if (created) File.Delete(path);
            throw new IOException("Power setting changed during backup.");
        }
        var state = snapshot;
        var beforeCall = snapshot;
        bool checkpointUncertain = false;
        void Admit(int prefix, bool ac, uint expected)
        {
            if (state.Admitted(spec) >= prefix) return;
            AssertActive(scheme);
            if (ReadOne(spec, scheme, ac) != expected)
                throw new IOException("Power setting changed before admission.");
            checkpointUncertain = true;
            bool accepted = PowerModeService.TryAdmitStep(prefix, count =>
            {
                state = state with { Attempted = count };
                ProtectedOperationJournal.Save(path, state, Validate, replace: true);
            }, () =>
            {
                AssertActive(scheme);
                return ReadOne(spec, scheme, ac) == expected;
            });
            checkpointUncertain = false;
            if (!accepted) throw new IOException("Power setting changed after checkpoint; unwritten member excluded.");
        }
        ApplyWithRollback(() => Write(spec, scheme, current, spec.Target, Admit), () =>
        {
            if (checkpointUncertain)
                throw new IOException("Power index checkpoint uncertain; journal retained.");
            AssertActive(scheme);
            var observed = Read(spec, scheme);
            if (!state.CanChange(spec, scheme, observed))
                throw new IOException("Power setting changed externally; journal retained.");
            Write(spec, scheme, observed, current);
            if (created && current == state.Original) File.Delete(path);
            else if (state != beforeCall)
                ProtectedOperationJournal.Save(path, beforeCall, Validate, replace: true);
        });
    }

    internal static void ApplyWithRollback(Action apply, Action rollback)
    {
        try { apply(); }
        catch (Exception failure)
        {
            try { rollback(); }
            catch (Exception recovery)
            {
                throw new AggregateException("Power index activation and rollback failed; review retained journal.", failure, recovery);
            }
            throw;
        }
    }
}
