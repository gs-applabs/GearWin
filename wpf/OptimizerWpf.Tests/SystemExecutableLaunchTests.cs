using System;
using System.IO;
using OptimizerWpf.Services;

namespace OptimizerWpf.Tests
{
    public class SystemExecutableLaunchTests
    {
        private static readonly string Local = Path.Combine(Path.GetTempPath(), "alias-root");

        [Fact]
        public void AliasIsAcceptedOnlyAsAReparsePointAtItsFixedPath()
        {
            var expected = Path.Combine(Local, "Microsoft", "WindowsApps", "winget.exe");
            Assert.Equal(expected, SystemExecutables.AppExecutionAlias(Local, "winget.exe", _ => FileAttributes.ReparsePoint));
            Assert.Null(SystemExecutables.AppExecutionAlias(Local, "winget.exe", _ => FileAttributes.Normal));
            Assert.Null(SystemExecutables.AppExecutionAlias(Local, "winget.exe", _ => throw new FileNotFoundException()));
            Assert.Null(SystemExecutables.AppExecutionAlias("relative", "winget.exe", _ => FileAttributes.ReparsePoint));
        }

        [Fact]
        public void ElevatedCodeNeverStartsWingetOrDismByBareName()
        {
            var services = Path.Combine(RepoRoot(), "wpf", "OptimizerWpf", "Services");
            foreach (var file in Directory.GetFiles(services, "*.cs"))
            {
                var source = File.ReadAllText(file);
                Assert.DoesNotContain("SuccessAsync(\"winget.exe\"", source);
                Assert.DoesNotContain("SuccessAsync(\"dism.exe\"", source);
                Assert.DoesNotContain("Start(\"winget", source);
            }
        }

        private static string RepoRoot()
        {
            var folder = new DirectoryInfo(AppContext.BaseDirectory);
            while (folder != null && !File.Exists(Path.Combine(folder.FullName, "ROADMAP.md"))) folder = folder.Parent;
            return folder!.FullName;
        }
    }
}
