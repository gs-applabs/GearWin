using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using Microsoft.Win32;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

// Opt-in, disposable Windows runner only. Real typed registry values and the
// existing protected product journal; no actual Windows tuning keys touched.
public class NativeGroupRecoveryTests
{
    public sealed record FixturePlan(string Id);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DurableParentAndTypedMemberJournalsSurviveRecoveryFault(bool externalConflict)
    {
        if (Environment.GetEnvironmentVariable("GEARWIN_NATIVE_GROUP_RECOVERY") != "1")
        {
            Console.WriteLine("Native recovery fixture not enabled; deterministic recovery tests remain separate.");
            return;
        }

        Assert.True(OperatingSystem.IsWindows());
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        using var identity = WindowsIdentity.GetCurrent();
        Assert.True(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator));
        string id = Guid.NewGuid().ToString("N");
        string keyPath = @"Software\GearWinRecoveryFixture-" + id;
        string parent = ProtectedOperationJournal.PathFor("group-fixture-" + id);
        var plan = new FixturePlan(id);
        bool Valid(FixturePlan value) => value.Id == id;
        var group = new[]
        {
            new RegTweak("", "", RegistryHive.CurrentUser, keyPath, "A", 1, RegistryValueKind.DWord, "fixture-" + id + "-a"),
            new RegTweak("", "", RegistryHive.CurrentUser, keyPath, "B", "new", RegistryValueKind.String, "fixture-" + id + "-b"),
            new RegTweak("", "", RegistryHive.CurrentUser, keyPath, "C", 1, RegistryValueKind.DWord, "fixture-" + id + "-c")
        };
        string Journal(RegTweak t) => Path.Combine(SecureStorage.RootDir, "registry-tweaks-v1",
            TweakRegistryJournal.Identity(t.Hive, t.Path, t.Name, identity.User!.Value) + ".json");
        bool Owned(RegTweak t) => TweakRegistryJournal.Preflight(t, true);
        object? Value(string name)
        {
            using var k = Registry.CurrentUser.OpenSubKey(keyPath);
            return k?.GetValue(name);
        }
        void SetB(string value)
        {
            using var k = Registry.CurrentUser.OpenSubKey(keyPath, writable: true)!;
            k.SetValue("B", value, RegistryValueKind.String);
            k.Flush();
        }
        void Complete() => File.Delete(parent);
        try
        {
            Assert.Null(Registry.CurrentUser.OpenSubKey(keyPath));
            using (var k = Registry.CurrentUser.CreateSubKey(keyPath))
            {
                k.SetValue("A", 17, RegistryValueKind.DWord);
                k.SetValue("B", "", RegistryValueKind.String);
                k.Flush();
            }
            ProtectedOperationJournal.Save(parent, plan, Valid);
            GroupedRegistryTweaks.Change(group, "fixture-" + id, false);
            Assert.All(group, t => Assert.True(SecureStorage.IsProtectedFile(Journal(t))));
            Assert.Equal(plan, ProtectedOperationJournal.Read<FixturePlan>(parent, Valid));
            if (externalConflict)
            {
                SetB("external");
                Assert.Throws<InvalidOperationException>(() =>
                    GroupedRegistryTweaks.RestorePlan(group, Owned, TweakRegistryJournal.Restore, Complete));
                Assert.Equal(1, Value("A"));
                Assert.Equal("external", Value("B"));
                Assert.Equal(1, Value("C"));
                Assert.All(group, t => Assert.True(File.Exists(Journal(t))));
                SetB("new"); // restore the fixture's applied state for explicit retry
            }
            else
            {
                Assert.Throws<AggregateException>(() => GroupedRegistryTweaks.RestorePlan(group, Owned, t =>
                {
                    if (t.Name == "B") throw new IOException("Injected interruption before member restore");
                    TweakRegistryJournal.Restore(t);
                }, Complete));
                Assert.Equal(17, Value("A"));
                Assert.Equal("new", Value("B"));
                Assert.Null(Value("C"));
                Assert.False(File.Exists(Journal(group[0])));
                Assert.True(File.Exists(Journal(group[1])));
                Assert.False(File.Exists(Journal(group[2])));
            }
            // Re-read durable state rather than using any in-memory undo closure.
            Assert.Equal(plan, ProtectedOperationJournal.Read<FixturePlan>(parent, Valid));
            GroupedRegistryTweaks.RestorePlan(group, Owned, TweakRegistryJournal.Restore, Complete);
            Assert.Equal(17, Value("A"));
            Assert.Equal("", Value("B"));
            Assert.Null(Value("C"));
            using (var k = Registry.CurrentUser.OpenSubKey(keyPath)!)
            {
                Assert.Equal(RegistryValueKind.DWord, k.GetValueKind("A"));
                Assert.Equal(RegistryValueKind.String, k.GetValueKind("B"));
                Assert.DoesNotContain("C", k.GetValueNames());
            }
            Assert.All(group, t => Assert.False(File.Exists(Journal(t))));
            Assert.False(File.Exists(parent));
            Console.WriteLine("Native group recovery: typed original values, explicit absence, durable parent and member cleanup verified; externalConflict=" + externalConflict);
        }
        finally
        {
            // Only unique synthetic fixture paths; never touch actual tuning keys.
            Registry.CurrentUser.DeleteSubKeyTree(keyPath, throwOnMissingSubKey: false);
            foreach (var t in group) File.Delete(Journal(t));
            File.Delete(parent);
        }
    }
}
