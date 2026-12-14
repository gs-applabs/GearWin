using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using Microsoft.Win32.SafeHandles;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests;

public class NonAdminJournalAccessTests
{
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool LogonUser(string username, string domain, string password,
        int logonType, int logonProvider, out SafeAccessTokenHandle token);

    [Fact]
    public void ActualStandardUserCannotModifyOrReplaceProtectedOperationJournal()
    {
        var account = Environment.GetEnvironmentVariable("GEARWIN_ACL_FIXTURE_ACCOUNT");
        if (string.IsNullOrEmpty(account))
        {
            Console.WriteLine("Opt-in standard-user fixture: run from hosted candidate security workflow.");
            return;
        }

        Assert.True(OperatingSystem.IsWindows());
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.Equal("github-hosted", Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT"));
        Assert.Matches(@"^gwacl[0-9a-f]{12}$", account);
        var password = Environment.GetEnvironmentVariable("GEARWIN_ACL_FIXTURE_PASSWORD");
        Assert.False(string.IsNullOrEmpty(password));
        using var owner = WindowsIdentity.GetCurrent();
        Assert.True(new WindowsPrincipal(owner).IsInRole(WindowsBuiltInRole.Administrator));

        var path = ProtectedOperationJournal.PathFor("acl-fixture-" + Guid.NewGuid().ToString("N"));
        var moved = path + ".moved";
        var planted = path + ".planted";
        var record = new ViveMutationJournal(Environment.OSVersion.Version.Build,
            "runtime:1234:Disabled", ViveFeatureState.Enabled, 1, 1);
        try
        {
            // Use the actual product journal writer/ACL rather than a synthetic DACL.
            ProtectedOperationJournal.Save(path, record, j => j.IsValid());
            Assert.True(SecureStorage.IsProtectedFile(path));
            // Exercise the existing protected replacement path, including
            // staging readback, before the standard-user tampering attempts.
            ProtectedOperationJournal.Save(path, record, j => j.IsValid(), replace: true);
            Assert.Equal(record, ProtectedOperationJournal.Read<ViveMutationJournal>(path, j => j.IsValid()));
            var original = File.ReadAllText(path);
            bool loggedOn = LogonUser(account, ".", password!, 2, 0, out var token);
            int error = Marshal.GetLastWin32Error();
            using (token)
            {
                Assert.True(loggedOn, "Standard-user LogonUser failed: " + error);
                WindowsIdentity.RunImpersonated(token, () =>
                {
                    using var identity = WindowsIdentity.GetCurrent();
                    Assert.False(new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator));
                    Assert.EndsWith("\\" + account, identity.Name, StringComparison.OrdinalIgnoreCase);
                    Assert.Equal(original, File.ReadAllText(path));
                    Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(path, "fixture overwrite"));
                    Assert.Throws<UnauthorizedAccessException>(() => File.Move(path, moved));
                    Assert.Throws<UnauthorizedAccessException>(() => File.Delete(path));
                    Assert.Throws<UnauthorizedAccessException>(() => File.WriteAllText(planted, "fixture planted"));
                });
            }
            Assert.Equal(original, File.ReadAllText(path));
            Assert.Equal(record, ProtectedOperationJournal.Read<ViveMutationJournal>(path, j => j.IsValid()));
            Assert.True(SecureStorage.IsProtectedFile(path));
            Console.WriteLine("Standard-user fixture: read allowed; overwrite, rename, delete and planting denied; journal intact.");
        }
        finally
        {
            foreach (var file in new[] { path, moved, planted }) if (File.Exists(file)) File.Delete(file);
        }
    }
}
