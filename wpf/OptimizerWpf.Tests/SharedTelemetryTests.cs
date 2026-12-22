using OptimizerWpf.Services;
using OptimizerWpf.Views;

namespace OptimizerWpf.Tests;

public class SharedTelemetryTests
{
    [Theory]
    [InlineData(5999L, 5, 5, 1000L, true)]
    [InlineData(6000L, 5, 5, 1000L, false)]
    [InlineData(5999L, 6, 5, 1000L, false)]
    [InlineData(5999L, 5, 5, 0L, false)]
    public void CounterBackoffDoesNotAdmitWorkersUntilDemandGenerationOrDeadlineChanges(long now, int generation, int failedGeneration, long failedAt, bool expected) =>
        Assert.Equal(expected, SharedTelemetryService.ShouldDeferCounterRetry(now, generation, failedGeneration, failedAt));

    [Theory]
    [InlineData(false, 5, 5, 6000L, 1000L, true)]
    [InlineData(true, 5, 5, 6000L, 1000L, false)]
    [InlineData(true, 5, 6, 6000L, 1000L, true)]
    [InlineData(true, 5, 5, 31000L, 1000L, true)]
    public void FailedCounterCreationCanRenewAfterBackoff(bool hasCounters, int previous, int current, long now, long created, bool expected) =>
        Assert.Equal(expected, SharedTelemetryService.NeedsCounterRenewal(hasCounters, previous, current, now, created));

    [Theory]
    [InlineData(1499L, 0L, 1500L, true)]
    [InlineData(1500L, 0L, 1500L, false)]
    [InlineData(10L, 20L, 1500L, false)]
    [InlineData(9999L, 0L, 10000L, true)]
    [InlineData(10000L, 0L, 10000L, false)]
    public void SharedSnapshotFreshnessIsBounded(long now, long previous, long ttl, bool expected)
        => Assert.Equal(expected, SharedTelemetryService.IsFresh(now, previous, ttl));

    [Theory]
    [InlineData(50L, 100L, 50.0)]
    [InlineData(100L, 100L, 0.0)]
    [InlineData(0L, 100L, 100.0)]
    [InlineData(101L, 100L, -1.0)]
    [InlineData(0L, 0L, -1.0)]
    public void CpuDeltaRejectsInvalidCounters(long idle, long total, double expected)
        => Assert.Equal(expected, PerformanceProfileService.CpuPercent((ulong)idle, (ulong)total));

    [Theory]
    [InlineData(2500L, 1000L, 1.5)]
    [InlineData(3100L, 1000L, 2.1)]
    [InlineData(1000L, 0L, 0.0)]
    [InlineData(1000L, 1000L, 0.0)]
    [InlineData(1000L, 2000L, 0.0)]
    public void NetworkRatesUseActualElapsedWindow(long now, long previous, double expected)
        => Assert.Equal(expected, NetworkTrafficService.ElapsedWindowSeconds(now, previous));

    [Theory]
    [InlineData(1000L, 3000L, 2000L, 1000.0)]
    [InlineData(1000L, 1000L, 2000L, 0.0)]
    [InlineData(1000L, 16000L, 15000L, 1000.0)]
    public void HomeNetworkGraphUsesActualMonotonicInterval(long before, long after, long elapsed, double expected)
        => Assert.Equal(expected, HomeView.NetworkSampleRate(before, after, elapsed, 15000));

    [Theory]
    [InlineData(1000L, 900L, 2000L)]
    [InlineData(1000L, 2000L, 0L)]
    [InlineData(1000L, 2000L, -1L)]
    [InlineData(1000L, 2000L, 15001L)]
    [InlineData(-1L, 1000L, 2000L)]
    public void HomeNetworkGraphRejectsDiscontinuousSamples(long before, long after, long elapsed)
        => Assert.Null(HomeView.NetworkSampleRate(before, after, elapsed, 15000));

    [Fact]
    public void GpuUsageUsesBusiestPhysicalEngine()
    {
        Assert.Equal(70, GpuInfoService.AggregateEngineUsage(new (string, float)[]
        {
            ("pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 40),
            ("pid_2_luid_0x0_0x1_phys_0_eng_0_engtype_3D", 30),
            ("pid_1_luid_0x0_0x1_phys_0_eng_1_engtype_VideoDecode", 50),
            ("pid_3_luid_0x0_0x2_phys_0_eng_0_engtype_3D", 60)
        }));
    }

    [Fact]
    public void GpuUsageRejectsIncompleteOrAmbiguousSamples()
    {
        const string instance = "pid_1_luid_0x0_0x1_phys_0_eng_0_engtype_3D";
        Assert.Null(GpuInfoService.AggregateEngineUsage(new (string, float)[] { (instance, float.NaN) }));
        Assert.Null(GpuInfoService.AggregateEngineUsage(new (string, float)[] { (instance, 50), (instance, 50) }));
        Assert.Null(GpuInfoService.AggregateEngineUsage(new (string, float)[] { ("unknown", 40) }));
        Assert.Equal(0, GpuInfoService.AggregateEngineUsage(new (string, float)[] { (instance, 0) }));
    }

    [Theory]
    [InlineData(1000L, 0L, false)]
    [InlineData(2000L, 1000L, true)]
    [InlineData(3000L, 1000L, true)]
    [InlineData(3001L, 1000L, false)]
    [InlineData(999L, 1000L, false)]
    public void GovernorRequiresContinuousSampleWindow(long now, long previous, bool expected) =>
        Assert.Equal(expected, PerformanceProfileService.ContinuousSampleWindow(now, previous));

    [Fact]
    public void CpuCounterResetAndOverflowAreUnknown()
    {
        Assert.Equal(50.0, PerformanceProfileService.CpuCounterDelta(100, 200, 300, 150, 260, 340));
        Assert.Equal(-1.0, PerformanceProfileService.CpuCounterDelta(100, 200, 300, 99, 260, 340));
        Assert.Equal(-1.0, PerformanceProfileService.CpuCounterDelta(100, 200, 300, 150, 199, 340));
        Assert.Equal(-1.0, PerformanceProfileService.CpuCounterDelta(100, 200, 300, 150, 260, 299));
        Assert.Equal(-1.0, PerformanceProfileService.CpuCounterDelta(0, 0, 0, 0, ulong.MaxValue, 1));
    }

    [Fact]
    public void SettingsWriteLimitUsesUtf8BytesNotCharacterCount()
    {
        Assert.True(AppSettingsService.FitsSettings(new string('a', AppSettingsService.MaxSettingsBytes)));
        Assert.False(AppSettingsService.FitsSettings(new string('a', AppSettingsService.MaxSettingsBytes + 1)));
        Assert.False(AppSettingsService.FitsSettings(new string('α', AppSettingsService.MaxSettingsBytes / 2 + 1)));
    }


    [Fact]
    public void HomeUnloadDetachesTimerHandlersAndAnimationClocks()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views", "HomeView.xaml.cs"));
        Assert.Contains("_refreshTimer.Tick += RefreshTick;", source);
        Assert.Contains("_refreshTimer.Tick -= RefreshTick;", source);
        Assert.Contains("_diskRefreshTimer.Tick += DiskRefreshTick;", source);
        Assert.Contains("_diskRefreshTimer.Tick -= DiskRefreshTick;", source);
        Assert.Contains("ReleaseBarAnimations();", source);
        Assert.Contains("StopBarMotion(bar);", source);
        Assert.Contains("VisualMotion.StopTransition(bar, RangeBase.ValueProperty);", source);
        var motion = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "VisualMotion.cs"));
        Assert.Contains("animatable.BeginAnimation(property, null);", motion);
        Assert.Contains("target.ClearValue(TransitionTokenProperty);", motion);
        Assert.Contains("PerformanceProfileService.Changed -= perfChanged;", source);
        Assert.Contains("_diskMessageSource?.RemoveHook(DiskDeviceHook);", source);
    }

    [Fact]
    public void HomeNativeReadsStayOffDispatcherAndKeepSingleFlight()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views", "HomeView.xaml.cs"));
        foreach (var (method, busy, worker) in new[]
        {
            ("RefreshNetworkGraphAsync", "_networkSampleReading", "NetworkSamples.ReadAsync(0, token)"),
            ("RefreshDiskTopologyIfNeededAsync", "_diskTopologyReading", "DiskTopology.ReadAsync(topology, token)"),
            ("RefreshDiskAsync", "_diskCapacityReading", "DiskCapacity.ReadAsync((topology, driveName), token)")
        })
        {
            var start = source.IndexOf("private async Task " + method + "(", StringComparison.Ordinal);
            Assert.True(start >= 0, method);
            var end = source.IndexOf("\n        private ", start + 1, StringComparison.Ordinal);
            Assert.True(end > start, method);
            var body = source[start..end];
            Assert.Contains("if (" + busy, body.Replace("if (!_diskTopologyDirty || ", "if ("));
            Assert.Contains(busy + " = true;", body);
            Assert.Contains(worker, body);
            Assert.Contains("CanPublishSmartSample", body);
            Assert.Contains("finally", body);
            Assert.Contains(busy + " = false;", body);
        }
        Assert.Contains("private static readonly HomeNativeReadSlot", source);
        Assert.Contains("NetworkService.CheckInternetAsync().WaitAsync(token)", source);
        Assert.Contains("ct: token).WaitAsync(token)", source);
        var owner = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "HomeNativeReadSlot.cs"));
        Assert.Contains("Task.Run(() => _read(key))", owner);
        Assert.Contains("_active is { IsCompleted: false }", owner);
    }

    [Fact]
    public async System.Threading.Tasks.Task RetiredHomeWaiterDoesNotReleaseNativeAdmission()
    {
        using var release = new System.Threading.ManualResetEventSlim();
        using var canceled = new System.Threading.CancellationTokenSource();
        var entered = new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var slot = new HomeNativeReadSlot<int, int>(key =>
        {
            System.Threading.Interlocked.Increment(ref calls);
            entered.TrySetResult(true);
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return key;
        });
        try
        {
            var old = slot.ReadAsync(1, canceled.Token);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var same = slot.ReadAsync(1, default);
            var different = slot.ReadAsync(2, default);
            canceled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => old);
            Assert.False(same.IsCompleted);
            Assert.False(different.IsCompleted);
            Assert.Equal(1, calls);
            release.Set();
            Assert.Equal(1, await same.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(2, await different.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(2, calls);
        }
        finally { release.Set(); }
    }

    [Fact]
    public async System.Threading.Tasks.Task CanceledDifferentTopologyDoesNotQueueNativeWork()
    {
        using var release = new System.Threading.ManualResetEventSlim();
        using var canceled = new System.Threading.CancellationTokenSource();
        var entered = new System.Threading.Tasks.TaskCompletionSource<bool>(System.Threading.Tasks.TaskCreationOptions.RunContinuationsAsynchronously);
        int calls = 0;
        var slot = new HomeNativeReadSlot<int, int>(key =>
        {
            System.Threading.Interlocked.Increment(ref calls);
            entered.TrySetResult(true);
            if (!release.Wait(TimeSpan.FromSeconds(10))) throw new TimeoutException();
            return key;
        });
        try
        {
            var active = slot.ReadAsync(1, default);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var obsolete = slot.ReadAsync(2, canceled.Token);
            canceled.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => obsolete);
            release.Set();
            Assert.Equal(1, await active.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(1, calls);
            Assert.Equal(3, await slot.ReadAsync(3, default).WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(2, calls);
        }
        finally { release.Set(); }
    }


    [Theory]
    [InlineData("StandardDark", false)]
    [InlineData("unknown", false)]
    [InlineData("VistaAurora", true)]
    [InlineData("Gears", true)]
    [InlineData("FluentAcrylic", true)]
    public void StaticBackgroundStylesNeverRequireAnimationTicks(string style, bool animated)
        => Assert.Equal(animated, ThemedBackgroundControl.HasAnimatedDrawing(style));

    [Fact]
    public void EveryAnimatedBackgroundSwitchBranchIsAccountedFor()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views", "ThemedBackgroundControl.cs"));
        var cases = System.Text.RegularExpressions.Regex.Matches(source, "case \"([^\"]+)\": Draw");
        Assert.NotEmpty(cases.Cast<System.Text.RegularExpressions.Match>());
        foreach (System.Text.RegularExpressions.Match match in cases)
            Assert.True(ThemedBackgroundControl.HasAnimatedDrawing(match.Groups[1].Value), match.Groups[1].Value);
    }

    [Fact]
    public void ConnectivityAndShellDispatchHaveOneAdmissionPoint()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf");
        var network = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "Services", "NetworkService.cs"));
        Assert.Contains("return _connectivityTask = Task.Run(CheckInternetCoreAsync);", network);
        Assert.Contains("if (_connectivityTask is { IsCompleted: false }) return _connectivityTask;", network);
        var shell = System.IO.File.ReadAllText(System.IO.Path.Combine(root, "MainWindow.xaml.cs"));
        Assert.Contains("_languagePageRefresh?.Status != DispatcherOperationStatus.Pending", shell);
        Assert.Contains("_navigationAccessibilityRefresh?.Status != DispatcherOperationStatus.Pending", shell);
        Assert.Contains("if (ContentHost.Content is not CompositeTabView) App.NameUnlabelledToggles(ContentHost);", shell);
    }


    [Theory]
    [InlineData(120L, 2000L, 60)]
    [InlineData(60L, 1000L, 60)]
    public void OverlayRateUsesMonotonicElapsedTime(long count, long elapsed, int expected)
        => Assert.Equal(expected, GameOverlayService.Rate(count, elapsed));

    [Theory]
    [InlineData(0L, 1000L)]
    [InlineData(120L, 0L)]
    [InlineData(120L, -1L)]
    [InlineData(long.MaxValue, 1L)]
    public void OverlayRateRejectsUnknownOrOverflow(long count, long elapsed)
        => Assert.Null(GameOverlayService.Rate(count, elapsed));

    [Fact]
    public void WidgetDoesNotBlockDispatcherOnNativeEtwTransitionsOrOpenAnotherCpuCounter()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf");
        string Read(string path) => System.IO.File.ReadAllText(System.IO.Path.Combine(root, path));
        var widget = Read("Views/DesktopWidgetWindow.xaml.cs");
        Assert.DoesNotContain("GameOverlayService.Start(", widget);
        Assert.DoesNotContain("GameOverlayService.Stop()", widget);
        Assert.Contains("GameOverlayService.RequestTarget(null)", widget);
        Assert.Contains("GameOverlayService.RequestTarget(game.Value.Pid)", widget);
        Assert.Contains("GameOverlayService.SamplePresent(game.Value.Pid)", widget);
        var overlay = Read("Services/GameOverlayService.cs");
        Assert.Contains("if (_workerActive) return;", overlay);
        Assert.Contains("if (revision != _requestRevision) continue;", overlay);
        Assert.Contains("if (!Monitor.TryEnter(Lock)) return null;", overlay);
        Assert.Contains("OnEvent(data, targetPid, frames)", overlay);
        Assert.Contains("GameOverlayService.Shutdown()", Read("App.xaml.cs"));
        var popup = Read("Views/TrayPopupWindow.xaml.cs");
        Assert.DoesNotContain("new PerformanceCounter", popup);
        Assert.Contains("PerformanceProfileService.SampleCpu()", popup);
    }


    [Theory]
    [InlineData(2000L, 0L, true)]
    [InlineData(5999L, 1000L, false)]
    [InlineData(6000L, 1000L, true)]
    [InlineData(999L, 1000L, true)]
    public void FailedGpuCounterReconstructionHasBoundedBackoff(long now, long failure, bool expected)
        => Assert.Equal(expected, SharedTelemetryService.CounterRetryDue(now, failure));


    [Fact]
    public void GameAndDriverDiscoveryDoNotStartInDetachedCompositeConstructors()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf");
        string Read(string path) => System.IO.File.ReadAllText(System.IO.Path.Combine(root, path));
        var games = Read("Views/GamesMediaView.xaml.cs");
        Assert.Contains("TweakRowVm.CreateDeferred(GamingTweaksService.GlobalTweaks(),", games);
        Assert.Contains("if (ListGameTweaks.IsVisible || BtnSaveGameProfile.IsVisible)", games);
        Assert.Contains("await TweakRowVm.DetectAllAsync(_gameTweakRows, token)", games);
        Assert.Contains("GameLibraryService.ScanDetailedAsync().WaitAsync(token)", games);
        Assert.Contains("if (_gameScanInFlight) return;", games);
        // The current view owns its snapshot; no scan in detached constructors.
        Assert.Matches(@"Loaded\s*\+=\s*async\s*\(_,\s*_\)\s*=>\s*\{\s*if\s*\(!BtnScanGames\.IsVisible\)\s*return;\s*if\s*\(_gameInventorySnapshot\s*==\s*null\)\s*await ScanGamesAsync\(\);", games);
        Assert.Contains("if (_gameDetectionPending) return;", games);
        var library = Read("Services/GameLibraryService.cs");
        Assert.Contains("if (_activeDetailedScan is { IsCompleted: false }) return _activeDetailedScan;", library);
        Assert.Contains("lock (ScanGate) return EnsureScanLocked();", library);
        var optimization = Read("Views/OptimizationView.xaml.cs");
        Assert.DoesNotContain("SdioService.FindSdio()", optimization);
        Assert.Contains("if (ComboVendor.IsVisible) _ = DiscoverSdioAsync();", optimization);
        Assert.Contains("if (IsLoaded && ComboVendor.IsVisible)", optimization);
        Assert.Contains("if (_discovery is { IsCompleted: false }) return _discovery;", Read("Services/SdioService.cs"));
    }


    [Fact]
    public void HeavyCompositeReadsAndListRebuildsFollowVisibleDemand()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var root = System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Views");
        string Read(string path) => System.IO.File.ReadAllText(System.IO.Path.Combine(root, path));
        var system = Read("SystemView.xaml.cs");
        Assert.Contains("InitFontsSectionAsync(_viewLifetime.Token)", system);
        Assert.Contains("Task.Run(() => System.Windows.Media.Fonts.SystemFontFamilies", system);
        Assert.Contains("DiscoverCloudFoldersAsync(_viewLifetime.Token)", system);
        Assert.Contains("token.IsCancellationRequested || !IsLoaded || !ListInstalledFonts.IsVisible", system);
        var health = Read("HealthView.xaml.cs");
        Assert.Contains("Task.Run(() => HealthCleanupService.DetectBrowsers(), token)", health);
        Assert.Contains("Task.Run(DiskHealthHistoryService.GetAll, token)", health);
        var updates = Read("OptimizationView.xaml.cs");
        Assert.Contains("Interlocked.Exchange(ref refreshQueued, 1)", updates);
        Assert.Contains("if (IsLoaded && ComboVendor.IsVisible) RebuildUnified();", updates);
        Assert.Contains("LoadWhenVisible(TxtPageFileStatus, ShowPageFileStatusAsync)", Read("PowerToolsCards.xaml.cs"));
        var apps = Read("BloatwareView.xaml.cs");
        Assert.True(apps.IndexOf("foreach (var app in BloatwareService.RecommendedApps)", StringComparison.Ordinal) <
            apps.IndexOf("_recommendedView = new ListCollectionView", StringComparison.Ordinal));
    }


    [Fact]
    public void SharedGpuUsesBulkSnapshotsAndRetainsDemandGenerationGuard()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "SharedTelemetryService.cs"));
        Assert.Contains("GpuAdapterService.ReadCategory", source);
        Assert.Contains("GpuInfoService.UsageFromSamples(_previous!, current)", source);
        Assert.Contains("generation != _generation", source);
        Assert.Contains("generation == _generation", source);
        Assert.Contains("RecordCounterFailure(generation, sampledAt)", source);
        Assert.DoesNotContain("PerformanceCounter[]", source);
        Assert.DoesNotContain("CreateUsageCounters(", source);
    }

    [Fact]
    public void SensorReadsRefreshOnlyRequestedHardwareAndRetainFailureIsolation()
    {
        var dir = new System.IO.DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName, "OptimizerWpf", "Views"))) dir = dir.Parent;
        var source = System.IO.File.ReadAllText(System.IO.Path.Combine(dir!.FullName, "OptimizerWpf", "Services", "SensorService.cs"));
        Assert.Contains("Refresh(computer, IsGpuType)", source);
        Assert.Contains("Refresh(computer, t => t == HardwareType.Memory)", source);
        Assert.Contains("Refresh(computer, t => t == HardwareType.Storage)", source);
        Assert.Contains("LastRefresh.Clear()", source);
        Assert.Contains("ForgetFailures(hw)", source);
        Assert.DoesNotContain("RefreshAll(computer)", source);
    }
}

