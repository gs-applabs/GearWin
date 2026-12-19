using System;
using System.IO;
using System.Linq;
using Xunit;

namespace OptimizerWpf.Tests
{
    // 6.9.5: ο σιωπηλός uninstall έμενε για πάντα σε ένα MsgBox (installer-e2e). Το script του installer δεν πρέπει να ρωτά όταν είναι σιωπηλό.
    public class InstallerScriptTests
    {
        private static string Iss()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            return File.ReadAllText(Path.Combine(dir!.FullName, "installer", "OptimizerWpf.iss"));
        }

        // 6.9.9: το in-app update ξεκινά τον installer ως παιδί του GearWin.exe: το taskkill /T του installer θα τον σκότωνε μαζί με την εφαρμογή
        [Fact]
        public void InstallerNumericMetadataMatchesApplicationFileVersion()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var project = System.Xml.Linq.XDocument.Load(Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "OptimizerWpf.csproj"));
            var fileVersion = project.Descendants("FileVersion").Single().Value;
            var version = project.Descendants("Version").Single().Value;
            var lines = Iss().Split('\n').Select(line => line.Trim()).ToArray();
            Assert.Contains("VersionInfoVersion=" + fileVersion, lines);
            Assert.Contains("VersionInfoProductVersion=" + fileVersion, lines);
            Assert.Contains("#define MyAppVersion \"" + version + "\"", lines);
        }

        [Fact]
        public void SilentSetupClosesTheAppWithoutKillingItsOwnProcessTree()
        {
            var iss = Iss();
            var line = iss.Split((char)10).First(l => l.Contains("taskkill.exe"));
            Assert.DoesNotContain("/T", line.Replace("/F", "").Replace("/IM", ""));
            Assert.Contains("/F", line);
        }

        [Fact]
        public void InAppUpdateKeepsTheInstallerLogAndRelaunches()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            var src = File.ReadAllText(Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "Services", "SelfUpdateService.cs"));
            Assert.Contains("last-update.log", src);
            Assert.Contains("/LOG=", src);
            Assert.Contains("/RELAUNCH=1", src);
            Assert.Contains("/CLOSEAPPLICATIONS", src);
        }

        [Fact]
        public void LocalInstallerUsesSharedPayloadBuildWithoutKillingTheApplication()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var root = dir!.FullName;
            var local = File.ReadAllText(Path.Combine(root, "installer", "build-installer.ps1"));
            var shared = File.ReadAllText(Path.Combine(root, "tools", "build-setup-ci.ps1"));
            Assert.Contains("build-setup-ci.ps1", local);
            Assert.Contains("-LocalCandidate", local);
            Assert.DoesNotContain("Stop-Process", local);
            Assert.DoesNotContain("Stop-Process", shared);
            Assert.Contains("migration/GearWin.Migration.Cli", shared);
            Assert.Contains("New-GearWinReleaseManifest $output $version $commit $run -LocalCandidate", shared);
        }

        [Fact]
        public void RequestedResetMustSucceedBeforeUninstallContinues()
        {
            var iss = Iss();
            var start = iss.IndexOf("function InitializeUninstall", StringComparison.Ordinal);
            var end = iss.IndexOf("function WantsRelaunch", start, StringComparison.Ordinal);
            Assert.True(start >= 0 && end > start);
            var reset = iss[start..end];
            Assert.Contains("if ResetTweaksOnUninstall then", reset);
            Assert.Contains("'--reset-tweaks'", reset);
            Assert.Contains("ewWaitUntilTerminated", reset);
            Assert.Contains("ResetExitCode <> 0", reset);
            Assert.Contains("Result := False", reset);
            Assert.DoesNotContain("RunOnceId: \"ResetTweaks\"", iss);
        }

        [Fact]
        public void SilentUninstallNeverShowsAMessageBox()
        {
            var iss = Iss();
            var start = iss.IndexOf("function InitializeUninstall", StringComparison.Ordinal);
            Assert.True(start >= 0);
            var body = iss.Substring(start, iss.IndexOf("function ShouldResetTweaks", start, StringComparison.Ordinal) - start);
            Assert.Contains("UninstallSilent", body);
            Assert.True(body.IndexOf("UninstallSilent", StringComparison.Ordinal) < body.IndexOf("MsgBox", StringComparison.Ordinal), "the silent check must come before the MsgBox");
        }

        [Fact]
        public void AllInstallerDescriptionsMatchTheSevenTabCatalog()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var installer = Path.Combine(dir!.FullName, "installer");
            var descriptions = System.Text.RegularExpressions.Regex.Matches(Iss(), @"InfoBeforeFile: ""([^""]+)""")
                .Select(match => match.Groups[1].Value).ToArray();
            Assert.Equal(14, descriptions.Distinct(StringComparer.OrdinalIgnoreCase).Count());
            Assert.Equal(14, descriptions.Length);
            foreach (var name in descriptions)
            {
                var body = File.ReadAllText(Path.Combine(installer, name));
                Assert.Equal(7, body.Split('\n').Count(line => line.StartsWith("* ", StringComparison.Ordinal)));
                Assert.Contains("20", body);
                Assert.Contains("5", body);
                Assert.Contains("14", body);
                Assert.Contains("GearWin", body);
                Assert.Contains("Opsis", body);
            }
        }

        [Fact]
        public void UninstallRemovesEveryScheduledTaskTheAppCreatesAndUpgradeRemovesTheOldIntro()
        {
            var iss = Iss();
            foreach (var task in new[] { OptimizerWpf.Services.SystemService.AutostartTaskName,
                         "OptimizerWpf_WeeklyMaintenance", OptimizerWpf.Services.AutoUpdateService.TaskName })
                Assert.Contains($"/Delete /TN \"\"{task}\"\" /F", iss);
            Assert.DoesNotContain("/TN \"\"GearWinDelayed", iss);
            Assert.Contains("Type: files; Name: \"{app}\\Assets\\intro\\intro.webm\"", iss);
        }

        [Fact]
        public void ANormalStartWaitsUntilTheIntroHasEnded()
        {
            var name = @"Local\GearWin.IntroTest." + Guid.NewGuid().ToString("N");
            Assert.True(OptimizerWpf.IntroWindow.WaitWhilePlaying(TimeSpan.FromSeconds(1), name)); // no intro running
            using var started = new System.Threading.ManualResetEventSlim();
            using var finish = new System.Threading.ManualResetEventSlim();
            var intro = new System.Threading.Thread(() =>
            {
                using var held = new System.Threading.Mutex(true, name);
                started.Set();
                finish.Wait();
                held.ReleaseMutex();
            });
            intro.Start();
            started.Wait();
            Assert.False(OptimizerWpf.IntroWindow.WaitWhilePlaying(TimeSpan.FromMilliseconds(200), name));
            finish.Set();
            Assert.True(OptimizerWpf.IntroWindow.WaitWhilePlaying(TimeSpan.FromSeconds(10), name));
            intro.Join();
        }

        [Fact]
        public void EveryStartOfTheElevatedProgramKeepsTheSetupRights()
        {
            // postinstall defaults to the non-elevated user: the program would fail to start with error 740.
            var run = Iss().Split('\n').Where(l => l.StartsWith("Filename: \"{app}\\{#MyAppExeName}\"")).ToArray();
            Assert.NotEmpty(run);
            Assert.All(run.Where(l => l.Contains("postinstall")), l => Assert.Contains("runascurrentuser", l));
            Assert.All(run, l => Assert.DoesNotContain("runasoriginaluser", l));
        }

        [Fact]
        public void WizardArtUsesTransparentPngAtAllFourDpiLevels()
        {
            var iss = Iss();
            Assert.Contains("WizardSmallImageBackColor=none", iss);
            Assert.Contains("WizardSmallImageBackColorDynamicDark=none", iss);
            Assert.Contains("WizardSmallImageFileDynamicDark=", iss);
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            // Small header logos for every DPI level; one centred product image (light and dark) for welcome/finish.
            var art = new[] { 100, 125, 150, 200 }.Select(dpi => Path.Combine("wizard", $"small-{dpi}.png"))
                .Concat(new[] { "wizard-product-light.png", "wizard-product-dark.png" });
            foreach (var name in art)
            {
                Assert.Contains(name, iss);
                var bytes = File.ReadAllBytes(Path.Combine(dir!.FullName, "installer", name));
                Assert.Equal(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, bytes.Take(8).ToArray());
                Assert.True(bytes.Length > 100);
            }
        }

        [Fact]
        public void IntroExitCodeDistinguishesCompletePlaybackAndFallback()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var app = File.ReadAllText(Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "App.xaml.cs"));
            var player = File.ReadAllText(Path.Combine(dir.FullName, "wpf", "OptimizerWpf", "IntroWindow.cs"));
            var opened = player.IndexOf("media.MediaOpened +=", StringComparison.Ordinal);
            var ended = player.IndexOf("media.MediaEnded +=", StringComparison.Ordinal);
            Assert.True(opened >= 0 && ended > opened);
            Assert.DoesNotContain("Outcome = Played", player[opened..ended]);
            Assert.Contains("if (_mediaOpened) Outcome = Played;", player[ended..]);
            Assert.Contains("Outcome = Skipped;", player);
            Assert.Contains("Outcome { get; private set; } = Incomplete;", player);
            Assert.Contains("Shutdown(introWindow.Outcome)", app);
            Assert.Contains("if (!IntroWindow.WaitWhilePlaying", app);
        }

        [Fact]
        public void InstallerAcceptanceChecksTheDownloadedArtifactBeforeExecution()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var workflow = File.ReadAllText(Path.Combine(dir!.FullName, ".github", "workflows", "installer-e2e.yml"));
            var verify = workflow.IndexOf("Verify the exact installer before running it", StringComparison.Ordinal);
            var execute = workflow.IndexOf("run: ./tools/e2e-installer.ps1", StringComparison.Ordinal);
            Assert.True(verify >= 0 && execute > verify);
            Assert.Contains("Get-FileHash -LiteralPath $installer -Algorithm SHA256", workflow[verify..execute]);
            Assert.Contains("throw \"Installer SHA-256 mismatch", workflow[verify..execute]);
            Assert.Contains("$provenance.commit -ne $env:GITHUB_SHA", workflow[verify..execute]);
            Assert.Contains("$provenance.version -ne $versions[0].InnerText", workflow[verify..execute]);
            Assert.Contains("$provenance.bytes -ne (Get-Item -LiteralPath $installer).Length", workflow[verify..execute]);
            Assert.Contains("[string]$provenance.runId -ne $env:GITHUB_RUN_ID", workflow[verify..execute]);
            Assert.Contains("installer/Output/GearWin-Setup.provenance.json", workflow);
            Assert.DoesNotContain("7.1.0-candidate", workflow);
        }

        [Fact]
        public void InstallerAcceptanceRejectsMissingBaselineAndFailedUninstall()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var script = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "e2e-installer.ps1"));
            Assert.Contains("Missing or ambiguous verified upgrade baseline", script);
            Assert.Contains("Published upgrade baseline hash mismatch", script);
            Assert.Contains("Check ($code -eq 0) \"the uninstaller completed successfully", script);
            Assert.Contains("$displayVersion -ceq $expected", script);
            Assert.DoesNotContain("skipUninstallChecks", script);
        }

        [Fact]
        public void E2eVerifiesInstalledIntroPayloadAfterInstallAndSelfUpdate()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var script = File.ReadAllText(Path.Combine(dir!.FullName, "tools", "e2e-installer.ps1"));
            Assert.Contains("foreach ($name in 'intro.mp4', 'poster-clean.png')", script);
            Assert.Contains("Get-FileHash -LiteralPath $master -Algorithm SHA256", script);
            Assert.Contains("Get-FileHash -LiteralPath $actual -Algorithm SHA256", script);
            Assert.Contains("legacy WebM intro is absent", script);
            Assert.Equal(3, script.Split('\n').Count(line => line.Trim() == "Check-IntroPayload"));
            Assert.Contains("foreach ($phase in @('repair','repair-repeat'))", script);
            Assert.Contains("repair without installed identity refused", script);
            Assert.Contains("Check: IsRepairInstall", Iss());
            Assert.Contains("ignoreversion; Check: IsRepairInstall", Iss());
        }

        [Theory]
        [InlineData("greek", "Ένταση ήχου")]
        [InlineData("german", "Lautstärke")]
        [InlineData("french", "Volume")]
        [InlineData("spanish", "Volumen")]
        [InlineData("italian", "Volume")]
        [InlineData("russian", "Громкость")]
        [InlineData("chinese", "音量")]
        [InlineData("japanese", "音量")]
        [InlineData("portuguese", "Volume")]
        [InlineData("korean", "음량")]
        [InlineData("turkish", "Ses düzeyi")]
        [InlineData("arabic", "مستوى الصوت")]
        [InlineData("hindi", "ध्वनि स्तर")]
        [InlineData("english", "Volume")]
        [InlineData("unknown", "Volume")]
        public void IntroVolumeLabelIsLocalized(string language, string expected)
        {
            Assert.Equal(expected, OptimizerWpf.IntroWindow.VolumeLabel(language));
            Assert.NotEqual(OptimizerWpf.IntroWindow.SoundLabel(language, true),
                OptimizerWpf.IntroWindow.SoundLabel(language, false));
        }

        [Fact]
        public void IntroActualWpfControlsSynchronizeMuteAndVolumeWithoutStartingDecoder()
        {
            Exception? failure = null;
            var thread = new System.Threading.Thread(() =>
            {
                OptimizerWpf.IntroWindow? window = null;
                try
                {
                    window = new OptimizerWpf.IntroWindow("greek");
                    var root = Assert.IsType<System.Windows.Controls.Grid>(window.Content);
                    var group = Assert.Single(root.Children.OfType<System.Windows.Controls.StackPanel>());
                    var sound = Assert.Single(group.Children.OfType<System.Windows.Controls.Button>());
                    var volume = Assert.Single(group.Children.OfType<System.Windows.Controls.Slider>());
                    Assert.Equal(System.Windows.Visibility.Collapsed, group.Visibility);
                    Assert.Equal(0d, volume.Minimum);
                    Assert.Equal(100d, volume.Maximum);
                    Assert.Equal(72d, volume.Value, 6);
                    Assert.Equal("Ένταση ήχου", System.Windows.Automation.AutomationProperties.GetName(volume));
                    Assert.Equal("Σίγαση", System.Windows.Automation.AutomationProperties.GetName(sound));
                    void ClickSound() => sound.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                    volume.Value = 35;
                    ClickSound();
                    Assert.Equal("Ενεργοποίηση ήχου", System.Windows.Automation.AutomationProperties.GetName(sound));
                    Assert.Equal(35d, volume.Value);
                    ClickSound();
                    Assert.Equal("Σίγαση", System.Windows.Automation.AutomationProperties.GetName(sound));
                    volume.Value = 0;
                    Assert.Equal("Ενεργοποίηση ήχου", System.Windows.Automation.AutomationProperties.GetName(sound));
                    ClickSound();
                    Assert.Equal(72d, volume.Value, 6);
                    Assert.Equal("Σίγαση", System.Windows.Automation.AutomationProperties.GetName(sound));
                    Assert.Empty(root.Children.OfType<System.Windows.Controls.MediaElement>());
                    Assert.Equal(OptimizerWpf.IntroWindow.Incomplete, window.Outcome);
                }
                catch (Exception ex) { failure = ex; }
                finally
                {
                    try { window?.Close(); }
                    catch (Exception ex) { failure ??= ex; }
                }
            });
            thread.IsBackground = true;
            thread.SetApartmentState(System.Threading.ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(15)), "Intro WPF control fixture timed out.");
            if (failure != null) throw failure;
        }

        [Fact]
        public void IntroAudioControlsStayHiddenUntilPlaybackAndRespectFallback()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var player = File.ReadAllText(Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "IntroWindow.cs"));
            Assert.Contains("Minimum = 0, Maximum = 100", player);
            Assert.Contains("AutomationProperties.SetName(_volume, volumeLabel)", player);
            Assert.Contains("if (_level == 0) { _volume.Value = 72; }", player);
            Assert.Contains("_audioControls.Visibility = Visibility.Collapsed;", player);
            Assert.Contains("_audioControls.Visibility = Visibility.Visible;", player);
            Assert.Contains("if (!SystemParameters.ClientAreaAnimation) { ShowPosterOnly(); return; }", player);
        }

        [Fact]
        public void IntroIsAutomaticInteractiveOnlyAndUsesThePinnedMaster()
        {
            var iss = Iss();
            var intro = iss.Split('\n').Single(line => line.Contains("Parameters: \"--installer-intro"));
            Assert.DoesNotContain("postinstall", intro);
            Assert.Contains("skipifsilent", intro);
            Assert.DoesNotContain("unchecked", intro);
            Assert.Contains("waituntilterminated", intro);
            Assert.DoesNotContain("Description:", intro);
            Assert.DoesNotContain("IntroDescription=", iss);
            Assert.True(iss.IndexOf(intro, StringComparison.Ordinal) < iss.IndexOf("Check: WantsRelaunch", StringComparison.Ordinal));
            Assert.DoesNotContain("nowait", intro);
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir != null && !File.Exists(Path.Combine(dir.FullName, "installer", "OptimizerWpf.iss"))) dir = dir.Parent;
            Assert.NotNull(dir);
            var folder = Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "Assets", "intro");
            using var video = File.OpenRead(Path.Combine(folder, "intro.mp4"));
            Assert.Equal(OptimizerWpf.IntroWindow.VideoSha256,
                Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(video)).ToLowerInvariant());
            Assert.True(File.Exists(Path.Combine(folder, "poster-clean.png")));
            Assert.Equal("Παράλειψη", OptimizerWpf.IntroWindow.SkipLabel("greek"));
            Assert.Equal("Skip", OptimizerWpf.IntroWindow.SkipLabel("unknown"));
            var player = File.ReadAllText(Path.Combine(dir!.FullName, "wpf", "OptimizerWpf", "IntroWindow.cs"));
            Assert.Contains("if (_closed || _posterOnly) return;", player);
            Assert.Contains("if (!_closed && !_posterOnly)", player);
            Assert.Contains("TimeSpan.FromSeconds(5)", player);
            var langs = iss.Split('\n').Where(line => line.StartsWith("Name: ") && line.Contains("MessagesFile:"))
                .Select(line => line.Split('"')[1]);
            var languages = langs.ToArray();
            Assert.Equal(14, languages.Distinct().Count());
            Assert.Contains("turkish", languages);
            foreach (var lang in languages)
                foreach (var key in new[] { "ResetPromptText", "UpdateDetected", "StartWithWindows" })
                    Assert.Contains(lang + "." + key + "=", iss);
            Assert.Equal("Atla", OptimizerWpf.IntroWindow.SkipLabel("turkish"));
        }
    }
}
