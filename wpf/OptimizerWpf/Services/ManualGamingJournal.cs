using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using Microsoft.Win32;

namespace OptimizerWpf.Services;

// Fixed target classes only. Per-executable names are canonical local EXE
// paths, never executable commands or arbitrary registry key paths.
internal enum ManualGamingTarget { GameMode, Hags, DirectX, Gpu, Fullscreen }

internal sealed record ManualGamingSnapshot(ManualGamingTarget Target, string Name,
    TweakValue Original, TweakValue Previous, TweakValue Applied, bool Committed = false, Guid? Revision = null)
{
    internal bool IsValid => ManualGamingJournal.Valid(this);
    // Previous is eligible only while the last write is unconfirmed.
    // Once readback commits, a third party returning to a former value
    // must not acquire GearWin ownership by coincidence.
    internal bool Owns(TweakValue current) => current == Original || current == Applied || (!Committed && current == Previous);
}

internal sealed record ManualGamingReceipt(string Path, ManualGamingSnapshot? Prior, ManualGamingSnapshot Applied);
internal sealed record ManualGamingChange(bool Changed, ManualGamingReceipt? Receipt);

internal static class ManualGamingJournal
{
    internal static bool IsManualTweak(string? id) => id is "GameMode" or "Hags" or "WindowedOpt" or "VrrOptimize";
    private const string GameBar = @"Software\Microsoft\GameBar";
    private const string Graphics = @"SYSTEM\CurrentControlSet\Control\GraphicsDrivers";
    private const string Gpu = @"Software\Microsoft\DirectX\UserGpuPreferences";
    private const string Layers = @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Layers";

    private static bool Machine(ManualGamingTarget target) => target == ManualGamingTarget.Hags;
    private static string Key(ManualGamingTarget target) => target switch
    {
        ManualGamingTarget.GameMode => GameBar,
        ManualGamingTarget.Hags => Graphics,
        ManualGamingTarget.DirectX or ManualGamingTarget.Gpu => Gpu,
        ManualGamingTarget.Fullscreen => Layers,
        _ => throw new ArgumentOutOfRangeException(nameof(target))
    };

    internal static string CanonicalName(ManualGamingTarget target, string name) => target switch
    {
        ManualGamingTarget.GameMode when name == "AutoGameModeEnabled" => name,
        ManualGamingTarget.Hags when name == "HwSchMode" => name,
        ManualGamingTarget.DirectX when name == "DirectXUserGlobalSettings" => name,
        ManualGamingTarget.Gpu or ManualGamingTarget.Fullscreen => GameProfileService.CanonicalExe(name),
        _ => throw new ArgumentException("Unsupported gaming journal target.")
    };

    private static bool ValidValue(ManualGamingTarget target, TweakValue? value) =>
        value is { IsValid: true } && (value.Kind == "missing" ||
            (target is ManualGamingTarget.GameMode or ManualGamingTarget.Hags ? value.Kind == "dword" : value.Kind == "string"));

    internal static bool Valid(ManualGamingSnapshot? snapshot)
    {
        try
        {
            return snapshot != null && snapshot.Name == CanonicalName(snapshot.Target, snapshot.Name) &&
                ValidValue(snapshot.Target, snapshot.Original) && ValidValue(snapshot.Target, snapshot.Previous) &&
                ValidValue(snapshot.Target, snapshot.Applied) && snapshot.Previous != snapshot.Applied &&
                (snapshot.Target switch
                {
                    ManualGamingTarget.GameMode => snapshot.Applied is { Kind: "dword", Data: "0" or "1" },
                    ManualGamingTarget.Hags => snapshot.Applied is { Kind: "dword", Data: "1" or "2" },
                    _ => true
                });
        }
        catch { return false; }
    }

    private static string Hash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Scope(bool machine)
    {
        if (machine) return Path.Combine(SecureStorage.RootDir, "manual-gaming-v1", "machine");
        using var identity = WindowsIdentity.GetCurrent();
        var sid = identity.User?.Value ?? throw new IOException("Unknown registry user.");
        return Path.Combine(SecureStorage.RootDir, "manual-gaming-v1", Hash(sid));
    }

    private static string PathFor(ManualGamingTarget target, string name) =>
        Path.Combine(Scope(Machine(target)), Hash(target.ToString() + ":" + name) + ".json");

    private static TweakValue Current(ManualGamingTarget target, string name)
    {
        using var key = (Machine(target) ? Registry.LocalMachine : Registry.CurrentUser).OpenSubKey(Key(target));
        if (key == null) return TweakValue.Missing;
        var raw = key.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames);
        if (raw == null && !key.GetValueNames().Contains(name, StringComparer.OrdinalIgnoreCase))
            return TweakValue.Missing;
        var value = TweakValue.Capture(raw, key.GetValueKind(name));
        if (!ValidValue(target, value)) throw new IOException("Unsupported gaming setting type.");
        return value;
    }

    private static void Write(ManualGamingTarget target, string name, TweakValue expected, TweakValue desired)
    {
        if (Current(target, name) != expected) throw new IOException("Gaming setting changed externally.");
        if (expected == desired) return;
        var hive = Machine(target) ? Registry.LocalMachine : Registry.CurrentUser;
        using var key = desired == TweakValue.Missing ? hive.OpenSubKey(Key(target), true) : hive.CreateSubKey(Key(target), true);
        if (desired == TweakValue.Missing) key?.DeleteValue(name, false);
        else (key ?? throw new IOException("Cannot open gaming registry key.")).SetValue(name, desired.ToRegistryValue(), desired.RegistryKind);
        key?.Flush();
        if (Current(target, name) != desired) throw new IOException("Gaming setting readback failed.");
    }

    internal static ManualGamingSnapshot Next(ManualGamingTarget target, string name,
        ManualGamingSnapshot? prior, TweakValue current, TweakValue desired)
    {
        name = CanonicalName(target, name);
        if (prior != null && (!prior.IsValid || prior.Target != target || prior.Name != name || !prior.Owns(current)))
            throw new IOException("Gaming setting changed externally; journal retained.");
        var next = new ManualGamingSnapshot(target, name, prior?.Original ?? current, current, desired, Revision: Guid.NewGuid());
        return next.IsValid ? next : throw new InvalidDataException("Invalid gaming checkpoint.");
    }

    private static ManualGamingSnapshot? Read(string path, ManualGamingTarget target, string name) =>
        ProtectedOperationJournal.Read<ManualGamingSnapshot>(path, s => s.IsValid && s.Target == target && s.Name == name);

    // Every manual writer uses the existing power lease. The automatic overlay
    // must unwind first; an active Office/Gaming snapshot owns GameMode.
    internal static ManualGamingChange Change(ManualGamingTarget target, string name, Func<TweakValue, TweakValue> desired)
    {
        name = CanonicalName(target, name);
        using var lease = UltimatePlanJournal.PowerLease();
        if (target is ManualGamingTarget.GameMode or ManualGamingTarget.DirectX)
        {
            if (PowerModeService.HasSavedProfileUnderPowerLease())
                throw new IOException("Restore the active power profile before changing global gaming settings.");
            AutoGameProfileJournal.YieldToManualOwnerUnderPowerLease();
        }
        if (target == ManualGamingTarget.Hags && TweakRegistryJournal.HasJournal(TweakService.PerfRegTweaks.Single()))
            throw new IOException("Restore the legacy HAGS journal before changing this setting.");

        var path = PathFor(target, name);
        var prior = Read(path, target, name);
        var current = Current(target, name);
        if (prior != null && !prior.Owns(current))
            throw new IOException("Gaming setting changed externally; journal retained.");
        var nextValue = desired(current);
        if (!ValidValue(target, nextValue)) throw new InvalidDataException("Invalid gaming setting.");
        if (current == nextValue)
        {
            if (prior != null && current == prior.Original) File.Delete(path);
            return new(false, null);
        }
        var state = Next(target, name, prior, current, nextValue);
        ProtectedOperationJournal.Save(path, state, s => s.IsValid, replace: prior != null);
        // No write admitted if the observation changed during checkpointing.
        if (Current(target, name) != current)
        {
            if (prior == null) File.Delete(path);
            else ProtectedOperationJournal.Save(path, prior, s => s.IsValid, replace: true);
            throw new IOException("Gaming setting changed before write.");
        }
        Write(target, name, current, nextValue);
        if (nextValue == state.Original)
        {
            File.Delete(path);
            return new(true, null); // no surviving revision to authorize session undo
        }
        var committed = state with { Committed = true };
        ProtectedOperationJournal.Save(path, committed, s => s.IsValid, replace: true);
        return new(true, new ManualGamingReceipt(path, prior, committed));
    }

    internal static bool MatchesReceipt(ManualGamingSnapshot? actual, ManualGamingSnapshot expected, TweakValue current) =>
        expected.Committed && expected.Revision.HasValue && expected.Revision != Guid.Empty &&
        actual == expected && current == expected.Applied;

    // Exact raw values and revision, never an inferred GPU enum or boolean.
    // Preflight every receipt before any write. Native failure retains recovery.
    internal static void UndoPerGame(IReadOnlyList<ManualGamingReceipt> receipts)
    {
        if (receipts.Count is < 1 or > 2 || receipts.Select(x => x.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != receipts.Count)
            throw new IOException("Invalid per-game undo receipt.");
        using var lease = UltimatePlanJournal.PowerLease();
        foreach (var receipt in receipts)
        {
            var s = receipt.Applied;
            if (s.Target is not (ManualGamingTarget.Gpu or ManualGamingTarget.Fullscreen) ||
                !string.Equals(PathFor(s.Target, s.Name), receipt.Path, StringComparison.OrdinalIgnoreCase) ||
                !MatchesReceipt(Read(receipt.Path, s.Target, s.Name), s, Current(s.Target, s.Name)))
                throw new IOException("Gaming setting changed after this journal entry.");
        }
        foreach (var receipt in receipts.Reverse())
        {
            var s = receipt.Applied;
            if (!MatchesReceipt(Read(receipt.Path, s.Target, s.Name), s, Current(s.Target, s.Name)))
                throw new IOException("Gaming setting changed before undo.");
            var undo = Next(s.Target, s.Name, s, s.Applied, s.Previous);
            ProtectedOperationJournal.Save(receipt.Path, undo, x => x.IsValid, replace: true);
            Write(s.Target, s.Name, s.Applied, s.Previous);
            if (receipt.Prior == null || s.Previous == s.Original) File.Delete(receipt.Path);
            else ProtectedOperationJournal.Save(receipt.Path, receipt.Prior, x => x.IsValid, replace: true);
        }
    }

    private static string[] Files(bool machine)
    {
        string dir = Scope(machine);
        try { _ = File.GetAttributes(dir); }
        catch (FileNotFoundException) { return Array.Empty<string>(); }
        catch (DirectoryNotFoundException) { return Array.Empty<string>(); }
        if (!SecureStorage.IsDirectoryAdminOnlyWritable(dir)) throw new IOException("Untrusted gaming journal directory.");
        return Directory.GetFiles(dir, "*.json");
    }

    internal static bool HasPending => Files(false).Length != 0 || Files(true).Length != 0;

    internal static void RestoreAll()
    {
        using var lease = UltimatePlanJournal.PowerLease();
        var failures = new List<Exception>();
        foreach (bool machine in new[] { false, true })
        {
            string[] paths;
            try { paths = Files(machine); }
            catch (Exception ex) { failures.Add(ex); continue; }
            foreach (var path in paths)
            {
                try
                {
                    var state = ProtectedOperationJournal.Read<ManualGamingSnapshot>(path, s => s.IsValid &&
                        Machine(s.Target) == machine && string.Equals(PathFor(s.Target, s.Name), path, StringComparison.OrdinalIgnoreCase));
                    if (state == null) continue;
                    if ((state.Target is ManualGamingTarget.GameMode or ManualGamingTarget.DirectX) &&
                        (AutoGameProfileJournal.HasPending || PowerModeService.HasSavedProfileUnderPowerLease()))
                        throw new IOException("A newer gaming or power layer still owns the setting.");
                    var current = Current(state.Target, state.Name);
                    if (!state.Owns(current)) throw new IOException("Gaming setting changed externally; journal retained.");
                    Write(state.Target, state.Name, current, state.Original);
                    File.Delete(path);
                }
                catch (Exception ex) { failures.Add(ex); }
            }
        }
        if (failures.Count != 0) throw new AggregateException("Manual gaming recovery incomplete.", failures);
    }

    internal static TweakValue Text(string? value) => value == null ? TweakValue.Missing : new("string", value);
    internal static TweakValue Dword(int value) => new("dword", value.ToString(System.Globalization.CultureInfo.InvariantCulture));
}
