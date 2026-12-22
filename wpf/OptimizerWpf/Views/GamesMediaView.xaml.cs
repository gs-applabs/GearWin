using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    // Γραμμή λίστας παιχνιδιών (έτοιμη για binding).
    public sealed record GameContentAction(string Kind, string Label, GameEntry Entry);
    public sealed record WorkshopRowVm(GameEntry Entry, string Id, string Summary, string OpenLabel);
    public sealed record RegisteredModRow(string Package, string Details, string Status);
    public sealed record ProviderHubRow(string Provider, string Label, bool Available, string Hint);
    public sealed record DlcDepotRowVm(GameEntry Entry, string AppId, string Summary, string OpenLabel);

    public sealed record GameDetailRow(string Label, string Value);

    public class GameRowVm : System.ComponentModel.INotifyPropertyChanged
    {
        public GameRowVm(GameEntry entry, bool favorite = false)
        {
            Entry = entry;
            IsFavorite = favorite;
            var organization = GameOrganizationService.Get(entry, AppSettingsService.Current.GameOrganizations);
            CategoryDraft = organization.Category;
            SeriesDraft = organization.Series;
            CollectionDraft = organization.Collection;
            OrganizationSummary = string.Join(" · ", new[] { organization.Category, organization.Series, organization.Collection }.Where(v => v.Length > 0));
            var size = entry.SizeBytes > 0 ? QuickCleanService.FormatSize(entry.SizeBytes) : "";
            var played = entry.LastPlayed is DateTime d
                ? string.Format(LanguageService.T("Games_LastPlayed"), d.ToString("d"))
                : "";
            Details = string.Join("  ·  ", new[] { size, played, entry.InstallDir }.Where(s => !string.IsNullOrEmpty(s)));
            DlcPage.Reset(entry.Metadata?.DlcDepots, item => new DlcDepotRowVm(Entry, item.AppId,
                $"Depot {item.DepotId} · {Size(item.Bytes)} · Manifest {item.ManifestId ?? Unknown}", GameContentCatalog.T("DlcPage")));
            WorkshopPage.Reset(entry.WorkshopItems, item => new WorkshopRowVm(Entry, item.Id,
                string.Join(" · ", new[] { Size(item.Bytes), item.ManifestId ?? Unknown, item.Updated?.ToString("g") ?? Unknown }), GameContentCatalog.T("ModPage")));
        }

        public GameEntry Entry { get; }
        public string ProviderChoice => $"{Entry.Launcher} · {Entry.Id} · {Entry.InstallDir}";
        public string InstallLabel => GameContentCatalog.Detail(15);
        public bool CanRequestInstall => GameLibraryService.SteamInstallTarget(Entry) != null;
        public string ProviderLibraryLabel => Entry.Launcher switch
        {
            "Epic" => GameContentCatalog.Detail(16),
            "Xbox" => GameContentCatalog.T("StoreLibrary"),
            _ => GameContentCatalog.F("OpenLauncher", Entry.Launcher)
        };
        public bool CanOpenProviderLibrary => GameLibraryService.ProviderLibraryTarget(Entry) != null;
        public IReadOnlyList<GameContentAction> ContentActions
        {
            get
            {
                var labels = new (string Kind, string Label)[]
                {
                    ("library", GameContentCatalog.T("SteamLibrary")),
                    ("downloads", GameContentCatalog.T("SteamDownloads")),
                    ("dlc", GameContentCatalog.T("DlcCatalog")),
                    ("mods", "Steam Workshop"),
                    ("dlc-help", GameContentCatalog.T("DlcHelp")),
                    ("store-updates", GameContentCatalog.T("StoreUpdates")),
                    ("provider-dlc-help", GameContentCatalog.T("AddonsHelp")),
                    ("provider-install-help", Entry.Launcher == "GOG" ? (GameContentCatalog.T("GogLibrary")) : (GameContentCatalog.T("InstallHelp"))),
                    ("provider-remove-help", GameContentCatalog.T("RemoveHelp")),
                    ("help", GameContentCatalog.T("ProviderHelp"))
                };
                return labels.Where(a => GameLibraryService.ContentManagementTarget(Entry, a.Kind) != null)
                    .Select(a => new GameContentAction(a.Kind, a.Label, Entry)).ToArray();
            }
        }
        public bool HasContentActions => ContentActions.Count > 0;
        public string ContentActionsTitle => GameContentCatalog.T("ContentTitle");
        public string ContentActionsHint => GameContentCatalog.T("ContentHint");
        public string ModHostLabel => GameContentCatalog.T("ModHostLabel");
        public string ModHostHint => GameContentCatalog.T("ModHostHint");
        public string ModRegistryTitle => GameContentCatalog.T("RegistryTitle");
        public string ModRegistryButton => GameContentCatalog.T("RegistryButton");
        public string ModRegistryHint => GameContentCatalog.T("RegistryHint");
        public GameDetailPage<RegisteredModRow> RegistryPage { get; } = new();
        public GameDetailPage<string> PreviewPage { get; } = new();
        public GameDetailPage<DlcDepotRowVm> DlcPage { get; } = new();
        public GameDetailPage<WorkshopRowVm> WorkshopPage { get; } = new();
        private string _registrySummary = "";
        private bool _registryBusy;
        public IReadOnlyList<RegisteredModRow> RegisteredMods => RegistryPage.Rows;
        public string RegistrySummary => _registrySummary;
        public Visibility RegistryProgress => _registryBusy ? Visibility.Visible : Visibility.Collapsed;
        internal void SetRegistryState(bool busy, string? summary = null, bool clear = false)
        {
            _registryBusy = busy;
            if (summary != null) _registrySummary = summary;
            if (clear) RegistryPage.Clear();
            PropertyChanged?.Invoke(this, new(nameof(RegistryProgress)));
            PropertyChanged?.Invoke(this, new(nameof(RegistrySummary)));
            PropertyChanged?.Invoke(this, new(nameof(RegisteredMods)));
        }
        internal void SetRegistryResult(ModRegistryCatalog.Result result)
        {
            RegistryPage.Reset(result.Rows, x => new RegisteredModRow(x.Package,
                $"{x.Files:N0} · {Size(x.Bytes)} · {x.ReceiptId}" + (x.DeclaredVersion is { } v
                    ? $" · {(GameContentCatalog.T("DeclaredVersion"))}: {v.PackageId} {v.Version}" : ""),
                x.Duplicate ? (GameContentCatalog.T("Collision"))
                    : (GameContentCatalog.T("Unverified"))));
            string partial = result.Partial ? (" · " + GameContentCatalog.T("Partial")) : "";
            SetRegistryState(false, GameContentCatalog.F("RegistrySummary", result.Rows.Count, result.Rows.Count(x => x.Duplicate), result.Rejected, result.OtherGame) + partial);
        }
        public string ModPreviewLabel => GameContentCatalog.T("PreviewLabel");
        public string ModPreviewHint => GameContentCatalog.T("PreviewHint");
        private string _modPreview = "";
        private bool _modPreviewBusy;
        public string ModPreview => _modPreview;
        public Visibility ModPreviewProgress => _modPreviewBusy ? Visibility.Visible : Visibility.Collapsed;
        internal void SetModPreview(bool busy, string? text = null)
        {
            _modPreviewBusy = busy;
            if (text != null) _modPreview = text;
            if (busy) PreviewPage.Clear();
            PropertyChanged?.Invoke(this, new(nameof(ModPreview)));
            PropertyChanged?.Invoke(this, new(nameof(ModPreviewProgress)));
        }
        internal void SetModPreviewResult(ModPackagePreflight.Result result)
        {
            var summary = GameContentCatalog.F("PreviewSummary", result.Files.Count, Size(result.Bytes), result.Conflicts, result.Blocked);
            PreviewPage.Reset(result.Files, file =>
            {
                string state = file.State switch
                {
                    ModPackagePreflight.TargetState.New => GameContentCatalog.T("New"),
                    ModPackagePreflight.TargetState.ExistingFile => GameContentCatalog.T("Existing"),
                    _ => GameContentCatalog.T("Blocked")
                };
                return $"[{state}] {file.RelativePath}";
            });
            SetModPreview(false, summary);
        }
        public bool ShowDlcInventory => Entry.Launcher == "Steam";
        public string DlcTitle => GameContentCatalog.T("DlcTitle");
        public string DlcSummary
        {
            get
            {
                if (Entry.Metadata?.DlcDepots is not { } rows)
                    return GameContentCatalog.T("DlcUnavailable");
                var count = rows.Select(x => x.AppId).Distinct(StringComparer.Ordinal).Count();
                return GameContentCatalog.F("DlcSummary", count, rows.Count);
            }
        }
        public IReadOnlyList<DlcDepotRowVm> DlcRows => DlcPage.Rows;
        public bool ShowWorkshopInventory => Entry.Launcher == "Steam";
        public string WorkshopTitle => GameContentCatalog.T("WorkshopTitle");
        public string WorkshopSummary
        {
            get
            {
                if (Entry.WorkshopItems is not { } items)
                    return GameContentCatalog.T("WorkshopUnavailable");
                return GameContentCatalog.F("WorkshopSummary", items.Count);
            }
        }
        public IReadOnlyList<WorkshopRowVm> WorkshopRows => WorkshopPage.Rows;
        public string Details { get; }
        public string ToolsTitle => GameContentCatalog.Detail(0);
        public string MeasureLabel => GameContentCatalog.Detail(7);
        private static string Unknown => LanguageService.T("Sys_NotAvailable");
        private static string Size(long? bytes) => bytes is >= 0 ? QuickCleanService.FormatSize(bytes.Value) : Unknown;
        public IReadOnlyList<GameDetailRow> MetadataRows
        {
            get
            {
                var m = Entry.Metadata;
                var rows = new List<GameDetailRow>
                {
                    new(GameContentCatalog.Detail(11), Size(Entry.SizeBytes > 0 ? Entry.SizeBytes : null)),
                    new(LanguageService.T("Opt_CurrentVersion").Trim().TrimEnd(':'), m?.Version ?? Unknown),
                    new(GameContentCatalog.Detail(1), m?.BuildId ?? Unknown),
                    new(GameContentCatalog.Detail(2), m?.TargetBuildId ?? Unknown),
                    new(GameContentCatalog.Detail(12), m?.UpdateKnown == true ? LanguageService.T("Games_UpdatePending") :
                        m?.UpdateKnown == false ? GameContentCatalog.Detail(10) : Unknown),
                    new(GameContentCatalog.Detail(3), Size(m?.DownloadBytes)),
                    new(GameContentCatalog.Detail(4), Size(m?.DownloadedBytes)),
                    new(GameContentCatalog.Detail(5), m?.InstalledDepots?.ToString("N0") ?? Unknown),
                    new(GameContentCatalog.Detail(13), m?.PlaytimeMinutes is long minutes ? $"{minutes / 60.0:0.#} h" : Unknown),
                    new(GameContentCatalog.Detail(14), m?.DlcDepotAppIds ?? Unknown),
                    new(LanguageService.T("Games_Folder"), string.IsNullOrWhiteSpace(Entry.InstallDir) ? Unknown : Entry.InstallDir),
                    new(GameContentCatalog.Detail(6), m?.Source ?? Unknown)
                };
                if (m?.LastUpdated is DateTime updated)
                    rows.Add(new(string.Format(LanguageService.T("Home_UpdatedAt"), "").Trim().TrimEnd(':'), updated.ToString("g")));
                if (Entry.LastPlayed is DateTime played)
                    rows.Add(new(string.Format(LanguageService.T("Games_LastPlayed"), "").Trim().TrimEnd(':'), played.ToString("g")));
                return rows;
            }
        }
        public Visibility DownloadVisibility => Entry.Metadata is { DownloadBytes: > 0, DownloadedBytes: >= 0 } m &&
            m.DownloadedBytes <= m.DownloadBytes ? Visibility.Visible : Visibility.Collapsed;
        public double DownloadPercent => DownloadVisibility == Visibility.Visible
            ? 100.0 * Entry.Metadata!.DownloadedBytes!.Value / Entry.Metadata.DownloadBytes!.Value : 0;
        public string DownloadPercentText => $"{DownloadPercent:0.#}%";
        private string _inventorySummary = "";
        private bool _inventoryBusy;
        public string InventorySummary => _inventorySummary;
        public Visibility InventoryProgress => _inventoryBusy ? Visibility.Visible : Visibility.Collapsed;
        internal void SetInventoryState(bool busy, string? summary = null)
        {
            _inventoryBusy = busy;
            if (summary != null) _inventorySummary = summary;
            PropertyChanged?.Invoke(this, new(nameof(InventorySummary)));
            PropertyChanged?.Invoke(this, new(nameof(InventoryProgress)));
        }
        internal void SetInventoryResult(GameLibraryService.GameInventory result)
        {
            var prefix = result.Complete ? "" : "≥ ";
            SetInventoryState(false, $"{LanguageService.T("Drill_Files")}: {prefix}{result.Files:N0} · {GameContentCatalog.Detail(8)}: {prefix}{Size(result.Bytes)}" +
                (result.Complete ? "" : " · " + GameContentCatalog.Detail(9)));
        }
        public string CategoryDraft { get; set; }
        public string SeriesDraft { get; set; }
        public string CollectionDraft { get; set; }
        public string OrganizationSummary { get; }
        public bool IsFavorite { get; }
        public string CoverActionLabel => LanguageService.T("Games_Cover");
        public bool HasCustomCover => GameLibraryService.FavoriteKey(Entry) is string key &&
            AppSettingsService.Current.GameCoverPaths?.ContainsKey(key) == true;
        public bool CanFavorite => GameLibraryService.FavoriteKey(Entry) != null;
        private ImageSource? _cover;
        public ImageSource? Cover
        {
            get => _cover;
            set
            {
                _cover = value;
                PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Cover)));
            }
        }
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public bool UpdatePending => Entry.UpdatePending;
        public bool CanLaunch => !string.IsNullOrEmpty(Entry.LaunchTarget);
        public bool CanVerify => GameLibraryService.SteamRecordedAction(Entry, "verify") != null;
        public bool CanUninstall => GameLibraryService.SteamRecordedAction(Entry, "uninstall") != null;
    }

    public sealed class GameProviderGroupVm : System.ComponentModel.INotifyPropertyChanged
    {
        public IReadOnlyList<GameRowVm> Choices { get; }
        public Visibility ProviderVisibility => Choices.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
        private GameRowVm _selected;
        public GameRowVm Selected
        {
            get => _selected;
            set
            {
                if (value == null || !Choices.Contains(value) || ReferenceEquals(value, _selected)) return;
                _selected.Cover = null;
                _selected = value;
                PropertyChanged?.Invoke(this, new(nameof(Selected)));
                SelectionChanged?.Invoke(this);
            }
        }
        internal event Action<GameProviderGroupVm>? SelectionChanged;
        public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        public GameProviderGroupVm(IReadOnlyList<GameRowVm> choices, GameEntry? preferred = null)
        {
            Choices = choices;
            _selected = choices.FirstOrDefault(c => preferred != null && c.Entry.Launcher == preferred.Launcher &&
                c.Entry.Id == preferred.Id && string.Equals(c.Entry.InstallDir, preferred.InstallDir, StringComparison.OrdinalIgnoreCase)) ?? choices[0];
        }
    }

    public class CodecRowVm
    {
        public CodecRowVm(MediaExtension ext, bool? installed)
        {
            Extension = ext;
            Name = ext.DisplayName;
            Missing = installed == false;
            Status = LanguageService.T(installed == true ? "Media_CodecInstalled" :
                installed == false ? "Media_CodecMissing" : "Sec_Unknown");
            StatusBrush = installed == true ? new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)) : new SolidColorBrush(Color.FromRgb(0x9E, 0x9E, 0x9E));
            StatusBrush.Freeze();
        }

        // ΔΙΟΡΘΩΣΗ (GEARWIN.MD: third-party codecs, π.χ. K-Lite) - βλ. ThirdPartyCodecService. Πάντα
        // "εγκατεστημένο" (η ίδια η ανίχνευση σημαίνει ότι βρέθηκε) - δεν υπάρχει "Get" κουμπί γι' αυτά.
        public CodecRowVm(ThirdPartyCodec codec)
        {
            Extension = null;
            Name = codec.Name;
            Missing = false;
            Status = LanguageService.T("Media_CodecInstalled");
            StatusBrush = new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50));
        }

        public MediaExtension? Extension { get; }
        public string Name { get; }
        public bool Missing { get; }
        public string Status { get; }
        public Brush StatusBrush { get; }
    }

    // GEARWIN.MD (6.3.5, ρητό αίτημα χρήστη: "Παιχνιδια & Πολυμεσα μια καρτελα") - συγχώνευση των
    // πρώην GamesView + MultimediaView code-behind σε ΜΙΑ partial class. Καμία αλλαγή λογικής -
    // ΟΛΕΣ οι μέθοδοι/πεδία μεταφέρθηκαν αυτούσια από τα δύο πρώην αρχεία.
    public partial class GamesMediaView : UserControl
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        // ── Παιχνίδια ──────────────────────────────────────────────────────────────────────

        // Στατικό cache: η αλλαγή καρτέλας δημιουργεί νέο GamesMediaView - δεν ξανασαρώνουμε τους δίσκους κάθε φορά.
        private static GameLibraryService.LibraryScan? s_gamesCache;
        private IReadOnlyList<GameEntry> _allGames = Array.Empty<GameEntry>();
        private IReadOnlyList<string> _incompleteProviders = Array.Empty<string>();
        private bool _gamesLoading = true;
        private int _libraryPage;
        private IReadOnlyList<GameProviderGroupVm> _visibleGroups = Array.Empty<GameProviderGroupVm>();
        private CancellationTokenSource? _coverLoad;
        private CancellationTokenSource? _inventoryLoad;
        private static readonly SemaphoreSlim CoverGate = new(1, 1);

        // ── Πολυμέσα ───────────────────────────────────────────────────────────────────────

        // Κρατά τη λίστα ζωντανή (όχι μόνο ItemsSource) ώστε η Εφαρμογή Προφίλ Παιχνιδιού να μπορεί
        // να αλλάξει IsOn + να καλέσει OnAction/OffAction στα ΙΔΙΑ TweakRowVm που βλέπει ο χρήστης.
        private List<TweakRowVm> _gameTweakRows = new();

        private readonly ViewLifetime _lifetime;
        private bool _gameDetectionPending;
        private bool _gameScanInFlight;
        private GameLibraryService.LibraryScan? _gameInventorySnapshot;
        private bool _gameScanFailed;
        private bool _gameExportInFlight;

        private void RefreshGameExportAvailability() => BtnExportGameInventory.IsEnabled =
            GameLibraryExport.CanExport(_gameInventorySnapshot, _gameInventorySnapshot, _gameScanInFlight, _gameExportInFlight);

        public GamesMediaView()
        {
            InitializeComponent();
            _lifetime = new ViewLifetime(this);

            UpdateSaveRecoveryLabel();
            // Games init
            CmbLauncher.Items.Add(new ComboBoxItem { Content = LanguageService.T("Games_FilterAll"), Tag = "" });
            foreach (var l in new[] { "Steam", "Epic", "GOG", "EA", "Ubisoft", "Xbox" })
                CmbLauncher.Items.Add(new ComboBoxItem { Content = l, Tag = l });
            CmbLauncher.SelectedIndex = 0;
            foreach (var (sort, key) in new[] {
                (GameLibraryService.LibrarySort.Name, "Visual_GameSortName"),
                (GameLibraryService.LibrarySort.LastPlayed, "Visual_GameSortPlayed"),
                (GameLibraryService.LibrarySort.ReportedSize, "Visual_GameSortSize"),
                (GameLibraryService.LibrarySort.UpdatePending, "Visual_GameSortUpdates") })
                CmbGameSort.Items.Add(new ComboBoxItem { Content = LanguageService.T(key), Tag = sort });
            CmbGameSort.SelectedIndex = 0;
            RefreshProviderHub();
            ChkGameGrid.IsChecked = AppSettingsService.Current.GameLibraryGrid;
            ApplyLibraryLayout();
            CmbGpuPref.SelectedIndex = 0;
            _gameTweakRows = TweakRowVm.CreateDeferred(GamingTweaksService.GlobalTweaks(), "Gaming", startDetection: false);
            ListGameTweaks.ItemsSource = _gameTweakRows;
            _gamesLoading = false;
            ShowDriverFreshnessHint();
            RefreshLibraryEmptyState();
            RenderProviderCounts(null);

            if (s_gamesCache is { } cached)
            {
                _gameInventorySnapshot = cached;
                _allGames = cached.Games; _incompleteProviders = cached.IncompleteProviders;
                RefreshGameExportAvailability();
                ApplyFilter();
            }
            Loaded += async (_, _) =>
            {
                if (!BtnScanGames.IsVisible) return;
                if (_gameInventorySnapshot == null) await ScanGamesAsync();
                else if (ListGames.IsVisible) ApplyFilter();
            };

            Loaded += async (_, _) =>
            {
                // Composite navigation removes other sections before Loaded.
                if (ListGameTweaks.IsVisible || BtnSaveGameProfile.IsVisible)
                {
                    var token = _lifetime.Token;
                    _gameDetectionPending = true;
                    ListGameTweaks.IsEnabled = false;
                    BtnSaveGameProfile.IsEnabled = false;
                    BtnChooseExe.IsEnabled = false;
                    try { await TweakRowVm.DetectAllAsync(_gameTweakRows, token); }
                    finally
                    {
                        if (!token.IsCancellationRequested)
                        {
                            _gameDetectionPending = false;
                            ListGameTweaks.IsEnabled = true;
                            BtnChooseExe.IsEnabled = true;
                            BtnSaveGameProfile.IsEnabled = !string.IsNullOrEmpty(TxtGameExe.Text);
                        }
                    }
                }
            };
            Loaded += async (_, _) =>
            {
                if (ListDisplays.IsVisible || ListCodecs.IsVisible)
                {
                    try { await LoadMediaAsync(); }
                    catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Media inventory: " + ex.GetType().Name); }
                }
            };
            Loaded += (_, _) =>
            {
                LanguageService.Changed -= OnSaveRecoveryLanguageChanged;
                LanguageService.Changed += OnSaveRecoveryLanguageChanged;
                UpdateSaveRecoveryLabel();
            };
            Unloaded += (_, _) =>
            {
                LanguageService.Changed -= OnSaveRecoveryLanguageChanged;
                _saveRecoveryCancellation?.Cancel();
                _coverLoad?.Cancel();
                _inventoryLoad?.Cancel();
            };
        }

        // ── Παιχνίδια: Βιβλιοθήκη ─────────────────────────────────────────────────────────

        private async System.Threading.Tasks.Task ScanGamesAsync()
        {
            if (_gameScanInFlight) return;
            _gameScanInFlight = true;
            var previousCache = s_gamesCache;
            var token = _lifetime.Token;
            BtnScanGames.IsEnabled = false;
            BtnExportGameInventory.IsEnabled = false;
            BarGameLibraryScan.IsIndeterminate = true;
            BarGameLibraryScan.Visibility = Visibility.Visible;
            TxtGamesSummary.Text = LanguageService.T("Games_Scanning");
            RenderProviderCounts(null);
            RefreshLibraryEmptyState();
            using var busy = StatusService.BeginKeyScope("Games_Scanning");
            try
            {
                var scan = await GameLibraryService.ScanDetailedAsync().WaitAsync(token);
                token.ThrowIfCancellationRequested();
                s_gamesCache = scan;
                _gameInventorySnapshot = scan;
                _gameScanFailed = false;
                _allGames = scan.Games;
                _incompleteProviders = scan.IncompleteProviders;
                ApplyFilter(scanResolved: true);
                busy.EndKey(scan.Complete ? "Adv_Completed" : "Adv_OpNotConfirmed");
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                busy.EndKey("Err_Cancelled");
            }
            catch (Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (!token.IsCancellationRequested)
                {
                    if (ReferenceEquals(s_gamesCache, previousCache) || ReferenceEquals(s_gamesCache, _gameInventorySnapshot)) s_gamesCache = null;
                    _gameInventorySnapshot = null;
                    _gameScanFailed = true;
                    _allGames = Array.Empty<GameEntry>();
                    _incompleteProviders = Array.Empty<string>();
                    ApplyFilter(scanResolved: true);
                    TxtGamesSummary.Text = UserError.Text(ex);
                }
            }
            finally
            {
                _gameScanInFlight = false;
                BtnScanGames.IsEnabled = true;
                RefreshGameExportAvailability();
                BarGameLibraryScan.IsIndeterminate = false;
                BarGameLibraryScan.Visibility = Visibility.Collapsed;
                RenderProviderCounts(_gameInventorySnapshot);
                RefreshLibraryEmptyState();
            }
        }

        private async void BtnScanGames_Click(object sender, RoutedEventArgs e) => await ScanGamesAsync();

        private async void BtnExportGameInventory_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button || _gameInventorySnapshot is not { } snapshot ||
                !GameLibraryExport.CanExport(_gameInventorySnapshot, snapshot, _gameScanInFlight, _gameExportInFlight)) return;
            var picker = new Microsoft.Win32.SaveFileDialog
            {
                FileName = "GearWin-Game-Inventory-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".json", Filter = "JSON (*.json)|*.json",
                DefaultExt = ".json", AddExtension = true, OverwritePrompt = true
            };
            if (picker.ShowDialog() != true || !IsLoaded ||
                !GameLibraryExport.CanExport(_gameInventorySnapshot, snapshot, _gameScanInFlight, _gameExportInFlight)) return;
            var games = snapshot.Games.ToArray();
            var incomplete = snapshot.IncompleteProviders.ToArray();
            IReadOnlyDictionary<string, GameOrganization>? organizations = null;
            var configured = AppSettingsService.Current.GameOrganizations;
            if (configured is { Count: > 0 and <= GameOrganizationService.Limit } &&
                ThemedMessageBox.Show(LanguageService.T("Games_ExportOrganizationConsent"),
                    LanguageService.T("Games_ExportInventory"), MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
                organizations = new Dictionary<string, GameOrganization>(configured, StringComparer.Ordinal);
            if (!IsLoaded || !GameLibraryExport.CanExport(_gameInventorySnapshot, snapshot, _gameScanInFlight, _gameExportInFlight)) return;
            var ct = _lifetime.Token;
            using var busy = StatusService.BeginKeyScope("Games_ExportInventory");
            _gameExportInFlight = true;
            RefreshGameExportAvailability();
            try
            {
                await Task.Run(() => GameLibraryExport.Save(picker.FileName, games, incomplete, ct, organizations), ct);
                busy.EndKey("Games_InventoryExported");
                if (IsLoaded) ThemedMessageBox.Show(LanguageService.T("Games_InventoryExported"), "GearWin", MessageBoxButton.OK, MessageBoxImage.Information);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { busy.EndKey("Err_Cancelled"); }
            catch (Exception ex)
            {
                busy.EndParts(UserError.StatusParts(ex));
                if (IsLoaded) ThemedMessageBox.Show(UserError.Text(ex), "GearWin", MessageBoxButton.OK, MessageBoxImage.Error);
            }
            finally
            {
                _gameExportInFlight = false;
                RefreshGameExportAvailability();
            }
        }

        private void Filter_Changed(object sender, SelectionChangedEventArgs e) { if (!_gamesLoading) { _libraryPage = 0; ApplyFilter(); } }
        private void Filter_TextChanged(object sender, TextChangedEventArgs e) { if (!_gamesLoading) { _libraryPage = 0; ApplyFilter(); } }
        private void FavoriteFilter_Click(object sender, RoutedEventArgs e) { if (!_gamesLoading) { _libraryPage = 0; ApplyFilter(); } }
        private void GameDetailPrevious_Click(object sender, RoutedEventArgs e)
        { if (sender is Button { Tag: IGameDetailPage page }) page.Move(-1); }
        private void GameDetailNext_Click(object sender, RoutedEventArgs e)
        { if (sender is Button { Tag: IGameDetailPage page }) page.Move(1); }
        internal static (string Key, bool Reset) LibraryEmptyState(bool scanning, bool failed, bool observed, int all, int shown, bool partial)
        {
            if (shown > 0) return ("", false);
            if (scanning) return ("Games_Scanning", false);
            if (failed) return ("Adv_OpNotConfirmed", false);
            if (!observed) return ("Games_LocalLibraryHint", false);
            if (all > 0) return ("Games_NoFilterMatches", true);
            return (partial ? "Adv_OpNotConfirmed" : "Games_NoGames", false);
        }

        private sealed record ProviderCountTile(string Provider, string CountText, string Marker, string Hint)
        {
            public string Accessible => Provider + " · " + CountText + " · " + Hint;
        }

        private void RenderProviderCounts(GameLibraryService.LibraryScan? snapshot)
        {
            LibraryProviderCounts.ItemsSource = GameLibraryService.ProviderCounts(snapshot).Select(row =>
            {
                string count = row.Records is int n ? (row.Partial ? "≥ " : "") + n.ToString("N0") : "—";
                string marker = row.Records == null ? LanguageService.T("Sec_Unknown") :
                    row.Partial ? LanguageService.T("Games_ProviderPartial") : "";
                string hint = row.Records == null ? LanguageService.T("Sec_Unknown") :
                    row.Partial ? string.Format(LanguageService.T("Visual_GameScanPartial"), row.Provider) :
                    LanguageService.T("Games_ProviderInventory");
                return new ProviderCountTile(row.Provider, count, marker, hint);
            }).ToArray();
        }

        private void ProviderCount_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string provider }) return;
            var item = CmbLauncher.Items.OfType<ComboBoxItem>().FirstOrDefault(row => Equals(row.Tag, provider));
            if (item != null) CmbLauncher.SelectedItem = item;
        }

        private void RefreshLibraryEmptyState()
        {
            if (LibraryEmptyPanel == null) return;
            var state = LibraryEmptyState(_gameScanInFlight, _gameScanFailed, _gameInventorySnapshot != null,
                _allGames.Count, _visibleGroups.Count, _incompleteProviders.Count != 0);
            LibraryEmptyPanel.Visibility = state.Key.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            TxtLibraryEmpty.Text = state.Key.Length == 0 ? "" : LanguageService.T(state.Key);
            BtnResetGameFilters.Visibility = state.Reset ? Visibility.Visible : Visibility.Collapsed;
        }

        private void ResetGameFilters_Click(object sender, RoutedEventArgs e)
        {
            _gamesLoading = true;
            try
            {
                CmbLauncher.SelectedIndex = 0;
                TxtGameSearch.Clear();
                TxtGameOrganizationFilter.Clear();
                ChkFavoriteGames.IsChecked = false;
                ChkPendingGames.IsChecked = false;
            }
            finally { _gamesLoading = false; }
            _libraryPage = 0;
            ApplyFilter();
        }

        private void ApplyLibraryLayout()
        {
            bool grid = ChkGameGrid.IsChecked == true;
            ListGames.Tag = grid ? "True" : "False";
            ListGames.ItemsPanel = (ItemsPanelTemplate)Resources[grid ? "GameGridPanel" : "GameListPanel"];
        }

        private void GameGrid_Click(object sender, RoutedEventArgs e)
        {
            if (_gamesLoading) return;
            var settings = AppSettingsService.Current;
            bool previous = settings.GameLibraryGrid;
            settings.GameLibraryGrid = ChkGameGrid.IsChecked == true;
            if (!AppSettingsService.TrySave())
            {
                settings.GameLibraryGrid = previous;
                ChkGameGrid.IsChecked = previous;
                TxtGamesSummary.Text = LanguageService.T("Adv_Failed");
            }
            ApplyLibraryLayout();
        }

        private async void GameCover_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } button ||
                GameLibraryService.FavoriteKey(row.Entry) is not string key) return;
            var dlg = new Microsoft.Win32.OpenFileDialog
            {
                Title = LanguageService.T("Games_Cover"), Filter = "JPEG / PNG (*.jpg;*.jpeg;*.png)|*.jpg;*.jpeg;*.png",
                CheckFileExists = true, Multiselect = false
            };
            if (dlg.ShowDialog() != true) return;
            var path = dlg.FileName;
            var token = _lifetime.Token;
            button.IsEnabled = false;
            try
            {
                await CoverGate.WaitAsync(token);
                ImageSource? image;
                try { image = await System.Threading.Tasks.Task.Run(() => DecodeCover(path), token); }
                finally { CoverGate.Release(); }
                if (token.IsCancellationRequested || !IsLoaded) return;
                if (image == null) { TxtGamesSummary.Text = LanguageService.T("Adv_Failed"); return; }
                var settings = AppSettingsService.Current;
                var previous = settings.GameCoverPaths;
                var next = (previous ?? new Dictionary<string, string>()).Take(GameLibraryService.FavoriteLimit)
                    .ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
                if (!next.ContainsKey(key) && next.Count >= GameLibraryService.FavoriteLimit)
                { TxtGamesSummary.Text = LanguageService.T("Adv_Failed"); return; }
                next[key] = path;
                settings.GameCoverPaths = next;
                if (!AppSettingsService.TrySave())
                {
                    settings.GameCoverPaths = previous;
                    TxtGamesSummary.Text = LanguageService.T("Adv_Failed");
                    return;
                }
                ApplyFilter();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!token.IsCancellationRequested) TxtGamesSummary.Text = UserError.Text(ex); }
            finally { button.IsEnabled = true; }
        }

        private void GameCoverReset_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } ||
                GameLibraryService.FavoriteKey(row.Entry) is not string key) return;
            var settings = AppSettingsService.Current;
            var previous = settings.GameCoverPaths;
            if (previous == null || !previous.ContainsKey(key)) return;
            var next = new Dictionary<string, string>(previous, StringComparer.Ordinal);
            next.Remove(key);
            settings.GameCoverPaths = next;
            if (!AppSettingsService.TrySave())
            { settings.GameCoverPaths = previous; TxtGamesSummary.Text = LanguageService.T("Adv_Failed"); return; }
            ApplyFilter();
        }

        private void GamePrev_Click(object sender, RoutedEventArgs e) { if (_libraryPage > 0) { _libraryPage--; ApplyFilter(); } }
        private void GameNext_Click(object sender, RoutedEventArgs e) { _libraryPage++; ApplyFilter(); }

        private void GameFavorite_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not CheckBox { Tag: GameRowVm row } check ||
                GameLibraryService.FavoriteKey(row.Entry) is not string key) return;
            var settings = AppSettingsService.Current;
            var previous = settings.FavoriteGameKeys;
            var next = (previous ?? new List<string>()).Take(GameLibraryService.FavoriteLimit)
                .Where(k => k != key).Distinct(StringComparer.Ordinal).ToList();
            if (check.IsChecked == true)
            {
                if (next.Count >= GameLibraryService.FavoriteLimit)
                {
                    check.IsChecked = row.IsFavorite;
                    TxtGamesSummary.Text = LanguageService.T("Adv_Failed");
                    return;
                }
                next.Add(key);
            }
            settings.FavoriteGameKeys = next;
            if (!AppSettingsService.TrySave())
            {
                settings.FavoriteGameKeys = previous;
                check.IsChecked = row.IsFavorite;
                TxtGamesSummary.Text = LanguageService.T("Adv_Failed");
                return;
            }
            ApplyFilter();
        }

        private void SaveGameOrganization_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } || _gameScanInFlight ||
                !_visibleGroups.Any(group => ReferenceEquals(group.Selected, row))) return;
            var settings = AppSettingsService.Current;
            var previous = settings.GameOrganizations;
            if (!GameOrganizationService.TryUpdate(previous, row.Entry,
                    new GameOrganization(row.CategoryDraft, row.SeriesDraft, row.CollectionDraft), out var next))
            { TxtGamesSummary.Text = LanguageService.T("Adv_Failed"); return; }
            settings.GameOrganizations = next;
            if (!AppSettingsService.TrySave())
            { settings.GameOrganizations = previous; TxtGamesSummary.Text = LanguageService.T("Adv_Failed"); return; }
            ApplyFilter();
        }

        private void ApplyFilter(bool scanResolved = false)
        {
            _inventoryLoad?.Cancel();
            var launcher = (CmbLauncher.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            var term = TxtGameSearch.Text.Trim();
            var favorites = new HashSet<string>((AppSettingsService.Current.FavoriteGameKeys ?? new List<string>())
                .Take(GameLibraryService.FavoriteLimit), StringComparer.Ordinal);
            var sort = (CmbGameSort.SelectedItem as ComboBoxItem)?.Tag is GameLibraryService.LibrarySort mode
                ? mode : GameLibraryService.LibrarySort.Name;
            var organizationTerm = TxtGameOrganizationFilter.Text.Trim();
            var organizationSettings = AppSettingsService.Current.GameOrganizations;
            var matching = _allGames.Where(entry => GameOrganizationService.Matches(entry, organizationSettings, organizationTerm));
            var filtered = GameLibraryService.FilterLibrary(matching, favorites, launcher, term,
                ChkFavoriteGames.IsChecked == true, ChkPendingGames.IsChecked == true, sort);
            var groups = GameLibraryService.GroupProviderChoices(filtered);
            int pages = Math.Max(1, (groups.Count + GameLibraryService.LibraryPageSize - 1) / GameLibraryService.LibraryPageSize);
            _libraryPage = Math.Clamp(_libraryPage, 0, pages - 1);
            var prior = _visibleGroups.Select(g => g.Selected.Entry).ToArray();
            foreach (var old in _visibleGroups) old.SelectionChanged -= ProviderSelectionChanged;
            _visibleGroups = groups.Skip(_libraryPage * GameLibraryService.LibraryPageSize)
                .Take(GameLibraryService.LibraryPageSize)
                .Select(g => new GameProviderGroupVm(g.Select(entry => new GameRowVm(entry,
                    GameLibraryService.FavoriteKey(entry) is string key && favorites.Contains(key))).ToArray(),
                    prior.FirstOrDefault(p => string.Equals(p.Name.Trim(), g[0].Name.Trim(), StringComparison.CurrentCultureIgnoreCase)))).ToArray();
            foreach (var group in _visibleGroups) group.SelectionChanged += ProviderSelectionChanged;
            ListGames.ItemsSource = _visibleGroups;
            BtnGamePrev.IsEnabled = _libraryPage > 0;
            BtnGameNext.IsEnabled = _libraryPage + 1 < pages;
            TxtGamePage.Text = $"{_libraryPage + 1} / {pages}";
            var size = GameLibraryService.SummarizeSize(filtered);
            TxtGamesSummary.Text = _gameScanInFlight && !scanResolved ? LanguageService.T("Games_Scanning") :
                _gameScanFailed ? LanguageService.T("Adv_OpNotConfirmed") :
                _gameInventorySnapshot == null ? LanguageService.T("Games_Scanning") :
                _allGames.Count == 0 && _incompleteProviders.Count == 0
                ? LanguageService.T("Games_NoGames")
                : string.Format(LanguageService.T("Visual_GameEvidenceSummary"), filtered.Count, groups.Count,
                    (size.Overflow ? "≥ " : "") + QuickCleanService.FormatSize(size.ReportedBytes), size.UnknownCount,
                    filtered.Count(g => g.UpdatePending));
            if ((!_gameScanInFlight || scanResolved) && _incompleteProviders.Count != 0)
                TxtGamesSummary.Text += "\n" + string.Format(LanguageService.T("Visual_GameScanPartial"), string.Join(", ", _incompleteProviders));
            if (!_gameScanInFlight || scanResolved) RenderProviderCounts(_gameInventorySnapshot);
            RefreshLibraryEmptyState();
            _coverLoad?.Cancel();
            if (IsLoaded && ListGames.IsVisible) LoadCoversAsync(_visibleGroups.Select(g => g.Selected).ToArray());
        }

        private void ProviderSelectionChanged(GameProviderGroupVm group)
        {
            if (!_visibleGroups.Contains(group)) return;
            _inventoryLoad?.Cancel();
            _coverLoad?.Cancel();
            if (IsLoaded && ListGames.IsVisible) LoadCoversAsync(_visibleGroups.Select(g => g.Selected).ToArray());
        }

        // Decode only the visible page, on a single shared worker; no persistent
        // cache, network requests or retained full-size images. Cancel on filter/unload.
        private async void LoadCoversAsync(IReadOnlyList<GameRowVm> rows)
        {
            var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _coverLoad = load;
            BarGameCoverProgress.Maximum = Math.Max(1, rows.Count);
            BarGameCoverProgress.Value = 0;
            BarGameCoverProgress.Visibility = rows.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            var token = load.Token;
            bool entered = false;
            try
            {
                await System.Threading.Tasks.Task.Delay(150, token);
                await CoverGate.WaitAsync(token);
                entered = true;
                var custom = (AppSettingsService.Current.GameCoverPaths ?? new Dictionary<string, string>())
                    .Take(GameLibraryService.FavoriteLimit).ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
                var root = await System.Threading.Tasks.Task.Run(GameLibraryService.SteamRoot, token);
                foreach (var row in rows)
                {
                    token.ThrowIfCancellationRequested();
                    var cover = await System.Threading.Tasks.Task.Run(() =>
                    {
                        if (GameLibraryService.FavoriteKey(row.Entry) is string key && custom.TryGetValue(key, out var path))
                        {
                            var chosen = DecodeCover(path);
                            if (chosen != null) return chosen;
                        }
                        var automatic = DecodeCover(GameLibraryService.FindLocalSteamCover(root, row.Entry));
                        if (automatic != null) return automatic;
                        foreach (var candidate in GameLibraryService.LocalCoverCandidates(row.Entry))
                        {
                            token.ThrowIfCancellationRequested();
                            automatic = DecodeCover(candidate);
                            if (automatic != null) return automatic;
                        }
                        return null;
                    }, token);
                    if (token.IsCancellationRequested || !ReferenceEquals(_coverLoad, load) || !IsLoaded) return;
                    row.Cover = cover;
                    BarGameCoverProgress.Value++;
                }
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { System.Diagnostics.Trace.TraceWarning("Game cover: " + ex.GetType().Name); }
            finally
            {
                if (entered) CoverGate.Release();
                if (ReferenceEquals(_coverLoad, load))
                {
                    _coverLoad = null;
                    BarGameCoverProgress.Visibility = Visibility.Collapsed;
                }
                load.Dispose();
            }
        }

        internal static ImageSource? DecodeCover(string? path)
        {
            if (!GameLibraryService.IsCoverPath(path)) return null;
            try
            {
                if (!MaintenancePaths.IsOrdinaryLocalPath(path!)) return null;
                using var input = new FileStream(path!, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (input.Length is <= 0 or > 8 * 1024 * 1024) return null;
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(input,
                    System.Windows.Media.Imaging.BitmapCreateOptions.DelayCreation,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnDemand);
                if (decoder is not (System.Windows.Media.Imaging.JpegBitmapDecoder or System.Windows.Media.Imaging.PngBitmapDecoder))
                    return null;
                if (decoder.Frames.Count != 1) return null;
                var frame = decoder.Frames[0];
                if (frame.PixelWidth is <= 0 or > 4096 || frame.PixelHeight is <= 0 or > 4096 ||
                    (long)frame.PixelWidth * frame.PixelHeight > 8_000_000) return null;
                input.Position = 0;
                var image = new System.Windows.Media.Imaging.BitmapImage();
                image.BeginInit();
                image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                // Retain genuine local image detail for the 190x254 DIP
                // cover at high DPI. Never enlarge a small source at decode.
                if (frame.PixelWidth >= frame.PixelHeight) image.DecodePixelWidth = Math.Min(512, frame.PixelWidth);
                else image.DecodePixelHeight = Math.Min(768, frame.PixelHeight);
                image.StreamSource = input;
                image.EndInit();
                image.Freeze();
                return image;
            }
            catch { return null; }
        }

        private static void OpenUri(string target)
        {
            if (OptimizerWpf.Services.ShellLauncher.Open(target))
                StatusService.ReportKey("Visual_GameHandoff");
            else
            {
                StatusService.ReportKey("Shell_OpenFailed");
                ThemedMessageBox.Show(LanguageService.T("Shell_OpenFailed") + "\n" + target, "GearWin", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnLaunchGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } || row.Entry.LaunchTarget is not { } target) return;
            // Revalidate Steam identity and local registry-derived targets at click time.
            if (row.Entry.Launcher == "Steam")
            {
                if (GameLibraryService.SteamRecordedAction(row.Entry, "play") is not string safeTarget)
                {
                    StatusService.ReportKey("Adv_OpNotConfirmed");
                    return;
                }
                target = safeTarget;
            }
            else if (row.Entry.Launcher is "GOG" or "Ubisoft")
            {
                var verified = GameLibraryService.ParseRegistryGame(row.Entry.Launcher, row.Entry.Id,
                    row.Entry.InstallDir, row.Entry.Name, target, row.Entry.Metadata?.Version,
                    p => MaintenancePaths.IsOrdinaryLocalPath(p) && Directory.Exists(p),
                    p => MaintenancePaths.IsOrdinaryLocalPath(p) && File.Exists(p));
                if (verified?.LaunchTarget is not string safeTarget)
                {
                    ThemedMessageBox.Show(GameContentCatalog.T("LaunchUnavailable"), "GearWin", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                target = safeTarget;
            }
            OpenUri(target);
        }

        private async void GameMeasureFiles_Click(object sender, RoutedEventArgs e)
        {
            if (_inventoryLoad != null || sender is not Button { Tag: GameRowVm row } button) return;
            using var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _inventoryLoad = load;
            button.IsEnabled = false;
            row.SetInventoryState(true, LanguageService.T("Health_ScanInProgress"));
            try
            {
                var result = await System.Threading.Tasks.Task.Run(() => GameLibraryService.MeasureGameInventory(row.Entry, load.Token), load.Token);
                if (!load.IsCancellationRequested && IsLoaded) row.SetInventoryResult(result);
            }
            catch (OperationCanceledException) { row.SetInventoryState(false, LanguageService.T("Cancel")); }
            catch (Exception ex) { row.SetInventoryState(false, UserError.Text(ex)); }
            finally
            {
                row.SetInventoryState(false);
                button.IsEnabled = true;
                if (ReferenceEquals(_inventoryLoad, load)) _inventoryLoad = null;
            }
        }

        private void BtnGameFolder_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row }) return;
            if (GameLibraryService.CanOpenGameFolder(row.Entry)) OpenUri(row.Entry.InstallDir);
            else StatusService.ReportKey("Drill_FolderUnavailable");
        }

        private void BtnVerifyGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: GameRowVm row } &&
                GameLibraryService.SteamRecordedAction(row.Entry, "verify") is string uri) OpenUri(uri);
        }

        private void BtnOpenModHost_Click(object sender, RoutedEventArgs e)
        {
            if (!ModHostAccess.Open())
                ThemedMessageBox.Show(GameContentCatalog.T("HostUnavailable"),
                    "GearWin", MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private async void BtnModRegistry_Click(object sender, RoutedEventArgs e)
        {
            if (_inventoryLoad != null || sender is not Button { Tag: GameRowVm row } button) return;
            var dialog = new Microsoft.Win32.OpenFolderDialog { Multiselect = false };
            if (dialog.ShowDialog() != true || _inventoryLoad != null || _lifetime.Token.IsCancellationRequested) return;
            using var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _inventoryLoad = load;
            button.IsEnabled = false;
            row.SetRegistryState(true, LanguageService.T("Health_ScanInProgress"), clear: true);
            try
            {
                var result = await System.Threading.Tasks.Task.Run(
                    () => ModRegistryCatalog.ReadCatalog(row.Entry, dialog.FolderName, load.Token), load.Token);
                if (!load.IsCancellationRequested && IsLoaded) row.SetRegistryResult(result);
            }
            catch (OperationCanceledException) { row.SetRegistryState(false, LanguageService.T("Cancel")); }
            catch (Exception ex) { row.SetRegistryState(false, UserError.Text(ex)); }
            finally
            {
                row.SetRegistryState(false);
                button.IsEnabled = true;
                if (ReferenceEquals(_inventoryLoad, load)) _inventoryLoad = null;
            }
        }

        private async void BtnModPreview_Click(object sender, RoutedEventArgs e)
        {
            if (_inventoryLoad != null || sender is not Button { Tag: GameRowVm row } button) return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true, Multiselect = false
            };
            if (dialog.ShowDialog() != true || _inventoryLoad != null || _lifetime.Token.IsCancellationRequested) return;
            using var load = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
            _inventoryLoad = load;
            button.IsEnabled = false;
            row.SetModPreview(true, LanguageService.T("Health_ScanInProgress"));
            try
            {
                var result = await System.Threading.Tasks.Task.Run(
                    () => ModPackagePreflight.InspectPackage(row.Entry, dialog.FileName, load.Token), load.Token);
                if (!load.IsCancellationRequested && IsLoaded) row.SetModPreviewResult(result);
            }
            catch (OperationCanceledException) { row.SetModPreview(false, LanguageService.T("Cancel")); }
            catch (Exception ex) { row.SetModPreview(false, UserError.Text(ex)); }
            finally
            {
                row.SetModPreview(false);
                button.IsEnabled = true;
                if (ReferenceEquals(_inventoryLoad, load)) _inventoryLoad = null;
            }
        }

        private void BtnDlcDepot_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: DlcDepotRowVm row } &&
                GameLibraryService.DlcStoreTarget(row.Entry, row.AppId) is string target)
                OpenUri(target);
        }

        private void BtnWorkshopItem_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: WorkshopRowVm row } &&
                GameLibraryService.WorkshopItemTarget(row.Entry, row.Id) is string target)
                OpenUri(target);
        }

        private void BtnContentManagement_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: GameContentAction action } &&
                GameLibraryService.ContentManagementTarget(action.Entry, action.Kind) is string target)
                OpenUri(target);
        }

        private void RefreshProviderHub()
        {
            TxtProviderHubTitle.Text = GameContentCatalog.T("HubTitle");
            TxtProviderHubHint.Text = GameContentCatalog.T("HubHint");
            ProviderHubItems.ItemsSource = new[] { "Steam", "Epic", "EA", "GOG", "Ubisoft", "Xbox" }.Select(provider =>
            {
                bool available = GameLibraryService.ProviderHubTarget(provider) != null;
                string label = provider switch { "Epic" => "Epic Games", "EA" => "EA app",
                    "GOG" => "GOG Galaxy", "Ubisoft" => "Ubisoft Connect", "Xbox" => "Microsoft Store / Xbox", _ => provider };
                return new ProviderHubRow(provider, label, available, available
                    ? (GameContentCatalog.T("OpenService"))
                    : (GameContentCatalog.T("DefaultMissing")));
            }).ToArray();
        }

        private void BtnProviderHub_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: string provider }) return;
            if (GameLibraryService.ProviderHubTarget(provider) is string target) OpenUri(target);
            else
            {
                RefreshProviderHub();
                ThemedMessageBox.Show(GameContentCatalog.T("LauncherMissing"), "GearWin", MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void BtnProviderLibrary_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: GameRowVm row } &&
                GameLibraryService.ProviderLibraryTarget(row.Entry) is string uri) OpenUri(uri);
        }

        private void BtnInstallGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } ||
                GameLibraryService.SteamInstallTarget(row.Entry) is not string uri) return;
            if (ThemedMessageBox.Show($"{row.InstallLabel}\n{row.Entry.Name} · {row.Entry.Launcher}",
                "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            OpenUri(uri);
        }

        private void BtnUninstallGame_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { Tag: GameRowVm row } ||
                GameLibraryService.SteamRecordedAction(row.Entry, "uninstall") is not string uri) return;
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Games_UninstallConfirm"), $"{row.Entry.Name} · {row.Entry.Launcher}"), "GearWin",
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            OpenUri(uri); // το Steam ζητά το δικό του επιβεβαιωτικό παράθυρο
        }

        // ── Παιχνίδια: Ρυθμίσεις ανά παιχνίδι ────────────────────────────────────────────

        private void BtnChooseExe_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Executable (*.exe)|*.exe", CheckFileExists = true };
            if (dlg.ShowDialog() != true) return;
            TxtGameExe.Text = dlg.FileName;
            var pref = GamingTweaksService.GetGpuPreference(dlg.FileName) ?? GpuPreference.Auto;
            CmbGpuPref.SelectedIndex = (int)pref;
            ChkDisableFso.IsChecked = GamingTweaksService.GetFullscreenOptimizationsDisabled(dlg.FileName);
            BtnApplyGameSettings.IsEnabled = true;
            BtnSaveGameProfile.IsEnabled = !_gameDetectionPending;
            BtnLoadGameProfile.IsEnabled = GameProfileService.HasProfile(dlg.FileName);
            TxtGameSettingsStatus.Text = !BtnLoadGameProfile.IsEnabled && GameProfileService.HasLegacyProfile(dlg.FileName)
                ? LanguageService.T("Game_LegacyProfile") : "";
        }

        // ── Παιχνίδια: Προφίλ ανά παιχνίδι (REQ-590-06) ──────────────────────────────────

        private void BtnOpenOptimizationTab_Click(object sender, RoutedEventArgs e) => TrayIconService.OpenTab("Optimization#0");

        private void BtnSaveGameProfile_Click(object sender, RoutedEventArgs e)
        {
            if (_gameDetectionPending) return;
            var exe = TxtGameExe.Text;
            if (string.IsNullOrEmpty(exe)) return;
            var data = new GameProfileData
            {
                GpuPreference = (GpuPreference)CmbGpuPref.SelectedIndex,
                DisableFullscreenOptimizations = ChkDisableFso.IsChecked == true,
                GlobalTweaks = _gameTweakRows.Where(r => r.Tweak.Id != null && r.HasKnownState).ToDictionary(r => r.Tweak.Id!, r => r.IsOn),
            };
            using var activity = StatusService.BeginKeyScope("Games_ProfileSave");
            var ok = GameProfileService.Save(exe, data);
            var resultKey = ok ? "Games_ProfileSaved" : "Autostart_Failed";
            activity.EndKey(resultKey);
            TxtGameSettingsStatus.Text = LanguageService.T(resultKey);
            if (ok)
            {
                BtnLoadGameProfile.IsEnabled = true;
                TxtGameSettingsStatus.Text += LanguageService.T("Game_AutoProfileScope");
            }
        }

        private async void BtnLoadGameProfile_Click(object sender, RoutedEventArgs e)
        {
            if (_gameDetectionPending) return;
            var exe = TxtGameExe.Text;
            if (string.IsNullOrEmpty(exe)) return;
            using var activity = StatusService.BeginKeyScope("Games_ProfileLoad");
            var data = GameProfileService.Load(exe);
            if (data == null) { activity.EndKey("Games_ProfileNotFound"); TxtGameSettingsStatus.Text = LanguageService.T("Games_ProfileNotFound"); return; }

            string State(bool on) => LanguageService.T(on ? "Sys_Enabled" : "Sys_Disabled");
            bool perGame = false, global = false;
            if (data.GpuPreference.HasValue || data.DisableFullscreenOptimizations.HasValue)
            {
                var preview = new System.Text.StringBuilder(LanguageService.T("Game_ProfilePerGameReview")).AppendLine().AppendLine(exe);
                if (data.GpuPreference is { } gpuChoice)
                    preview.AppendLine("GPU: " + ((int)gpuChoice < CmbGpuPref.Items.Count ? CmbGpuPref.Items[(int)gpuChoice]?.ToString() : gpuChoice.ToString()));
                if (data.DisableFullscreenOptimizations is { } fsoChoice)
                    preview.AppendLine(LanguageService.T("Games_DisableFso") + ": " + State(fsoChoice));
                perGame = ThemedMessageBox.Show(preview.ToString(), LanguageService.T("DryRun_Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes;
            }
            if (data.GlobalTweaks.Count > 0)
            {
                var preview = new System.Text.StringBuilder(LanguageService.T("Game_ProfileGlobalReview")).AppendLine();
                foreach (var row in _gameTweakRows)
                    if (row.Tweak.Id != null && data.GlobalTweaks.TryGetValue(row.Tweak.Id, out var value))
                        preview.AppendLine(row.Tweak.Label + ": " + State(value));
                global = ThemedMessageBox.Show(preview.ToString(), LanguageService.T("DryRun_Title"),
                    MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;
            }
            if (!perGame && !global)
            {
                activity.EndKey("Health_ToolCancelled");
                TxtGameSettingsStatus.Text = LanguageService.T("Health_ToolCancelled");
                return;
            }
            data = GameProfileService.ReviewedSelection(data, perGame, global);
            if (data.GpuPreference is { } gpu) CmbGpuPref.SelectedIndex = (int)gpu;
            if (data.DisableFullscreenOptimizations is { } fso) ChkDisableFso.IsChecked = fso;
            BtnLoadGameProfile.IsEnabled = false;
            BtnChooseExe.IsEnabled = false;
            BtnApplyGameSettings.IsEnabled = false;
            BtnSaveGameProfile.IsEnabled = false;
            int failed = 0;
            try
            {
                if (data.GpuPreference.HasValue || data.DisableFullscreenOptimizations.HasValue)
                {
                    var result = await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                        GamingTweaksService.ApplyReviewedPerGame(exe, data.GpuPreference, data.DisableFullscreenOptimizations)));
                    failed += result.Failed;
                    if (result.Changed > 0)
                    {
                        string label = $"{Path.GetFileName(exe)}: GPU/FSO";
                        if (result.CanUndo)
                            ChangeJournalService.Record(label, (Func<System.Threading.Tasks.Task>)(() =>
                                GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                                    ManualGamingJournal.UndoPerGame(result.Receipts)))));
                        else ChangeJournalService.Record(label, (Action?)null);
                    }
                }
                foreach (var row in _gameTweakRows)
                {
                    if (row.Tweak.Id == null || !data.GlobalTweaks.TryGetValue(row.Tweak.Id, out var wantOn)) continue;
                    if (row.HasKnownState && wantOn == row.IsOn) continue;
                    try { await row.ApplyRequestedAsync(wantOn); }
                    catch (Exception ex) { failed++; System.Diagnostics.Trace.TraceWarning("Game profile: " + ex.Message); }
                }
            }
            catch (Exception ex) { failed++; System.Diagnostics.Trace.TraceWarning("Game profile: " + ex.Message); }
            finally
            {
                BtnLoadGameProfile.IsEnabled = true;
                BtnChooseExe.IsEnabled = true;
                BtnApplyGameSettings.IsEnabled = true;
                BtnSaveGameProfile.IsEnabled = !_gameDetectionPending;
            }
            if (failed == 0) activity.EndKey("Games_ProfileApplied");
            else activity.EndFormat("Game_ProfilePartial", failed.ToString());
            if (IsLoaded) TxtGameSettingsStatus.Text = failed == 0 ? LanguageService.T("Games_ProfileApplied") :
                string.Format(LanguageService.T("Game_ProfilePartial"), failed);
        }

        // ── Παιχνίδια: GPU driver freshness hint ─────────────────────────────────────────

        // Διαβάζει ΜΟΝΟ το ήδη υπάρχον cache της σάρωσης οδηγών κατασκευαστή (καρτέλα Βελτιστοποίηση) -
        // ποτέ δεν ξεκινά τη δική της (αργή, δικτυακή) σάρωση μόνο για να δείξει αυτό το hint.
        private void ShowDriverFreshnessHint()
        {
            TxtDriverHint.Text = "";
            var vendor = OptimizationView.CachedVendorScan;
            if (vendor == null) return;
            foreach (var a in vendor.Amd)
                if (!string.IsNullOrEmpty(a.InstalledVersion) && !a.InstalledVersion.Equals(a.LatestVersion, StringComparison.OrdinalIgnoreCase))
                { TxtDriverHint.Text = string.Format(LanguageService.T("Games_DriverStale"), a.GpuName, a.InstalledVersion, a.LatestVersion); return; }
            foreach (var n in vendor.Nvidia)
                if (!string.IsNullOrEmpty(n.InstalledVersion) && !n.InstalledVersion.Equals(n.LatestVersion, StringComparison.OrdinalIgnoreCase))
                { TxtDriverHint.Text = string.Format(LanguageService.T("Games_DriverStale"), n.GpuName, n.InstalledVersion, n.LatestVersion); return; }
        }

        // ── Παιχνίδια: Cache launcher ─────────────────────────────────────────────────────

        private async void BtnCleanLauncherCache_Click(object sender, RoutedEventArgs e)
        {
            BtnCleanLauncherCache.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Games_LauncherCacheClean");
            try
            {
                var freed = await QuickCleanService.CleanAsync(new[] { "LauncherCache" });
                ImpactTrackingService.RecordBytesFreed(freed);
                var size = QuickCleanService.FormatSize(freed);
                activity.EndFormat("Games_LauncherCacheDone", size);
                if (IsLoaded) TxtShaderStatus.Text = string.Format(LanguageService.T("Games_LauncherCacheDone"), size);
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtShaderStatus.Text = UserError.Text(ex); }
            finally { BtnCleanLauncherCache.IsEnabled = true; }
        }

        // ── Παιχνίδια: Αντίγραφο ασφαλείας αποθηκεύσεων ──────────────────────────────────

        private System.Threading.CancellationTokenSource? _saveRecoveryCancellation;

        private void OnSaveRecoveryLanguageChanged()
        {
            if (Dispatcher.HasShutdownStarted || Dispatcher.HasShutdownFinished) return;
            if (Dispatcher.CheckAccess()) { if (IsLoaded) UpdateSaveRecoveryLabel(); }
            else Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded) UpdateSaveRecoveryLabel(); }));
        }

        private void UpdateSaveRecoveryLabel() =>
            BtnRecoverSaves.Content = _saveRecoveryCancellation != null ? LanguageService.T("Cancel") :
                TransferLocalization.T(TransferText.GameSaves);

        private async void BtnRecoverSaves_Click(object sender, RoutedEventArgs e)
        {
            if (_saveRecoveryCancellation != null) { _saveRecoveryCancellation.Cancel(); return; }
            if (!BtnBackupSaves.IsEnabled) return;
            var archive = new Microsoft.Win32.OpenFileDialog { Filter = "ZIP (*.zip)|*.zip", CheckFileExists = true };
            if (archive.ShowDialog() != true) return;
            using var folder = new System.Windows.Forms.FolderBrowserDialog { ShowNewFolderButton = true };
            if (folder.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
            if (ThemedMessageBox.Show(LanguageService.T("Game_RecoveryConfirm"),
                    "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            using var cancellation = new System.Threading.CancellationTokenSource();
            _saveRecoveryCancellation = cancellation;
            BtnBackupSaves.IsEnabled = false;
            UpdateSaveRecoveryLabel();
            try
            {
                TxtSaveBackupStatus.Text = LanguageService.T("Game_Recovering");
                GearWin.Migration.TransferCopyResult result = default!;
                await StatusService.RunOwnedAsync("Core_Backup", async () =>
                {
                    result = await GearWinCore.RunAsync(CoreWork.Backup, () => System.Threading.Tasks.Task.Run(() =>
                        GearWin.Migration.ArchiveRecovery.ExtractToNewFolder(archive.FileName, folder.SelectedPath, cancellation.Token), cancellation.Token), ct: cancellation.Token);
                    return result.Complete;
                });
                if (IsLoaded)
                    TxtSaveBackupStatus.Text = (result.Complete ? "✓ " : "⚠ ") + MigrationMessage.Text(result.Message) + " " + result.OutputDirectory;
                if (IsLoaded && result.Complete && result.OutputDirectory is { } extracted)
                    await OfferMissingSavesAsync(extracted, cancellation.Token);
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
            {
                if (IsLoaded) TxtSaveBackupStatus.Text = LanguageService.T("Cancel");
            }
            catch (Exception ex) { if (IsLoaded) TxtSaveBackupStatus.Text = UserError.Text(ex); }
            finally
            {
                _saveRecoveryCancellation = null;
                BtnBackupSaves.IsEnabled = true;
                UpdateSaveRecoveryLabel();
            }
        }

        private async System.Threading.Tasks.Task OfferMissingSavesAsync(string extracted, System.Threading.CancellationToken ct)
        {
            var plan = await System.Threading.Tasks.Task.Run(
                () => GameSaveReturn.Plan(extracted, GameSaveBackupService.KnownSaveFolders()), ct);
            if (!IsLoaded) return;
            if (plan.Missing.Count == 0)
            {
                TxtSaveBackupStatus.Text += Environment.NewLine + string.Format(LanguageService.T("Save_ReturnNothing"), plan.Different);
                return;
            }
            if (ThemedMessageBox.Show(string.Format(LanguageService.T("Save_ReturnAsk"), plan.Missing.Count, plan.Different),
                    "GearWin", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            var (copied, failed) = await GearWinCore.RunAsync(CoreWork.Backup,
                () => System.Threading.Tasks.Task.Run(() => GameSaveReturn.CopyMissing(plan)), ct: ct);
            if (IsLoaded) TxtSaveBackupStatus.Text += Environment.NewLine + string.Format(LanguageService.T("Save_ReturnDone"), copied, failed);
        }

        private async void BtnBackupSaves_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Zip|*.zip", FileName = $"GearWin-GameSaves-{DateTime.Now:yyyyMMdd}.zip",
            };
            if (dlg.ShowDialog() != true) return;

            BtnBackupSaves.IsEnabled = false;
            BtnRecoverSaves.IsEnabled = false;
            TxtSaveBackupStatus.Text = LanguageService.T("Games_SaveBackupRunning");
            using var activity = StatusService.BeginKeyScope("Games_SaveBackupRunning");
            try
            {
                var ok = await GameSaveBackupService.BackupAsync(dlg.FileName);
                if (ok) activity.EndFormat("Games_SaveBackupDone", dlg.FileName);
                else activity.EndKey("Games_SaveBackupFailed");
                if (IsLoaded) TxtSaveBackupStatus.Text = ok ? string.Format(LanguageService.T("Games_SaveBackupDone"), dlg.FileName) : LanguageService.T("Games_SaveBackupFailed");
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtSaveBackupStatus.Text = UserError.Text(ex); }
            finally { BtnBackupSaves.IsEnabled = true; BtnRecoverSaves.IsEnabled = true; }
        }

        private async void BtnApplyGameSettings_Click(object sender, RoutedEventArgs e)
        {
            var exe = TxtGameExe.Text;
            if (string.IsNullOrEmpty(exe)) { TxtGameSettingsStatus.Text = LanguageService.T("Games_SelectGameFirst"); return; }
            if (sender is not Button button) return;
            var pref = (GpuPreference)CmbGpuPref.SelectedIndex;
            bool disabled = ChkDisableFso.IsChecked == true;
            button.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Core_TweakChange");
            try
            {
                var result = await GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                    GamingTweaksService.ApplyPerGame(exe, pref, disabled)));
                string key = result.CanUndo ? "Games_Applied" : "Adv_Completed";
                if (result.Failed == 0) activity.EndKey(key);
                else activity.EndFormat("Game_ProfilePartial", result.Failed.ToString());
                if (IsLoaded) TxtGameSettingsStatus.Text = result.Failed == 0 ? LanguageService.T(key) :
                    string.Format(LanguageService.T("Game_ProfilePartial"), result.Failed);
                if (result.Changed > 0)
                {
                    string label = $"{Path.GetFileName(exe)}: GPU/FSO";
                    if (result.CanUndo)
                        ChangeJournalService.Record(label, (Func<System.Threading.Tasks.Task>)(() =>
                            GearWinCore.RunAsync(CoreWork.TweakChange, () => System.Threading.Tasks.Task.Run(() =>
                                ManualGamingJournal.UndoPerGame(result.Receipts)))));
                    else ChangeJournalService.Record(label, (Action?)null);
                }
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtGameSettingsStatus.Text = UserError.Text(ex); }
            finally { button.IsEnabled = true; }
        }

        // ── Παιχνίδια: Καθολικά tweaks / shader cache ───────────────────────────────────

        private async void ToggleGameTweak_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not ToggleButton { Tag: TweakRowVm row } button) return;
            button.IsEnabled = false;
            using var activity = StatusService.BeginPartsScope(StatusService.Part.Key("Core_TweakChange"), StatusService.Part.Literal(": " + row.Tweak.Label));
            try { await row.ApplyRequestedAsync(row.IsOn); activity.EndKey("Adv_Completed"); }
            catch (Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                try { row.IsOn = await System.Threading.Tasks.Task.Run(() => row.Tweak.DetectState?.Invoke()) ?? !row.IsOn; }
                catch { row.IsOn = !row.IsOn; }
                ThemedMessageBox.Show(LanguageService.T("Net_ChangeFailed") + "\n" + UserError.Text(ex), LanguageService.T("Net_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
            }
            finally { button.IsEnabled = true; }
        }

        private async void BtnCleanShader_Click(object sender, RoutedEventArgs e)
        {
            BtnCleanShader.IsEnabled = false;
            using var activity = StatusService.BeginKeyScope("Games_ShaderClean");
            try
            {
                var freed = await QuickCleanService.CleanAsync(new[] { "ShaderCache" });
                ImpactTrackingService.RecordBytesFreed(freed);
                var size = QuickCleanService.FormatSize(freed);
                activity.EndFormat("Games_ShaderDone", size);
                if (IsLoaded) TxtShaderStatus.Text = string.Format(LanguageService.T("Games_ShaderDone"), size);
            }
            catch (Exception ex) { activity.EndParts(UserError.StatusParts(ex)); if (IsLoaded) TxtShaderStatus.Text = UserError.Text(ex); }
            finally { BtnCleanShader.IsEnabled = true; }
        }

        // ── Πολυμέσα ──────────────────────────────────────────────────────────────────────

        private async System.Threading.Tasks.Task LoadMediaAsync()
        {
            // A native read already running finishes; leaving the view stops the ones after it.
            var token = _lifetime.Token;
            var displays = await System.Threading.Tasks.Task.Run(DisplayInfoService.GetDisplays);
            if (token.IsCancellationRequested) return;
            ListDisplays.ItemsSource = displays.Select(d =>
                $"{d.Name}{(d.IsPrimary ? " (" + LanguageService.T("Media_Primary") + ")" : "")} — {d.Width}×{d.Height} @ {d.RefreshHz} Hz, {d.BitsPerPixel}-bit").ToList();
            TxtDisplayHint.Text = displays.Any(d => DisplayInfoService.LooksLikeHighRefreshAtSixty(d.RefreshHz))
                ? LanguageService.T("Media_RefreshHint") : "";
            // Πρόταση χρήστη: "HDR hint" - ευρετική σαν το από πάνω (BitsPerPixel>=30 => η οθόνη
            // ΑΝΑΦΕΡΕΙ βάθος χρώματος που υποστηρίζει HDR), όχι απόδειξη ότι το HDR είναι ενεργό.
            TxtHdrHint.Text = displays.Any(d => d.BitsPerPixel >= 30) ? LanguageService.T("Media_HdrHint") : "";

            var audio = await System.Threading.Tasks.Task.Run(AudioDeviceService.GetEndpoints);
            if (token.IsCancellationRequested) return;
            string Line(AudioEndpoint a) => $"{(a.IsActive ? "●" : "○")} {a.Name}{(a.IsActive ? "" : "  (" + LanguageService.T("Media_Inactive") + ")")}";
            ListPlayback.ItemsSource = audio.Where(a => a.IsPlayback).Select(Line).ToList();
            ListRecording.ItemsSource = audio.Where(a => !a.IsPlayback).Select(Line).ToList();

            await LoadAccessAsync();
            if (token.IsCancellationRequested) return;

            var codecs = await System.Threading.Tasks.Task.Run(MediaCodecService.Check);
            var thirdParty = await System.Threading.Tasks.Task.Run(ThirdPartyCodecService.Check);
            if (token.IsCancellationRequested) return;
            ListCodecs.ItemsSource = codecs.Select(c => new CodecRowVm(c.Extension, c.Installed))
                .Concat(thirdParty.Select(c => new CodecRowVm(c)))
                .ToList();

        }

        private async System.Threading.Tasks.Task LoadAccessAsync()
        {
            var (cam, mic) = await System.Threading.Tasks.Task.Run(() => (PrivacyAccessService.Read("webcam"), PrivacyAccessService.Read("microphone")));
            ListCameraAccess.ItemsSource = FormatAccess(cam);
            ListMicAccess.ItemsSource = FormatAccess(mic);
        }

        private static List<string> FormatAccess(IReadOnlyList<DeviceAccessEntry> entries)
        {
            if (entries.Count == 0) return new() { LanguageService.T("Media_NoAccessRecords") };
            return entries.Take(8).Select(e =>
            {
                var when = e.InUseNow ? LanguageService.T("Media_InUseNow")
                    : e.LastStop is DateTime stop ? string.Format(LanguageService.T("Media_LastUsed"), stop.ToString("g")) : "";
                return $"{(e.InUseNow ? "🔴" : "•")} {e.App} — {when}{(e.Allowed ? "" : "  [" + LanguageService.T("Media_Blocked") + "]")}";
            }).ToList();
        }

        private static void Open(string target)
        {
            OptimizerWpf.Services.ShellLauncher.Open(target);
        }

        private void BtnOpenDisplay_Click(object sender, RoutedEventArgs e) => Open("ms-settings:display-advanced");
        private void BtnOpenSound_Click(object sender, RoutedEventArgs e) => Open("ms-settings:sound");
        private void BtnOpenMixer_Click(object sender, RoutedEventArgs e) => Open("ms-settings:apps-volume");
        private void BtnOpenCameraPrivacy_Click(object sender, RoutedEventArgs e) => Open("ms-settings:privacy-webcam");
        private void BtnOpenMicPrivacy_Click(object sender, RoutedEventArgs e) => Open("ms-settings:privacy-microphone");
        private async void BtnRefreshAccess_Click(object sender, RoutedEventArgs e) => await LoadAccessAsync();

        // Πρόταση χρήστη: "ζωντανή δοκιμή μικροφώνου/κάμερας" - ανοίγει τα ΗΔΗ υπάρχοντα πραγματικά
        // εργαλεία δοκιμής των Windows αντί να χτίσουμε δική μας λήψη ήχου/εικόνας (μη επαληθεύσιμο
        // χωρίς πραγματική κάμερα/μικρόφωνο σε αυτό το περιβάλλον ανάπτυξης).
        private void BtnTestCamera_Click(object sender, RoutedEventArgs e) => Open("microsoft.windows.camera:");

        private void BtnTestMic_Click(object sender, RoutedEventArgs e)
        {
            try { Process.Start(new ProcessStartInfo(OptimizerWpf.Services.SystemExecutables.System32("control.exe"), "mmsys.cpl,,1") { UseShellExecute = true }); }
            catch { }
        }

        private void BtnGetCodec_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button { Tag: CodecRowVm { Extension: { } ext } }) Open(MediaCodecService.StoreSearchUri(ext));
        }

        // Πρόταση χρήστη: "one-click codec pack install" - η επίσημη σελίδα λήψης (όχι winget, δεν
        // υπάρχει επιβεβαιωμένο σταθερό package id γι' αυτό το πακέτο ώστε να το μαντέψουμε με σιγουριά).
        private void BtnGetCodecPack_Click(object sender, RoutedEventArgs e) => Open("https://www.codecguide.com/download_kl.htm");

        // ── Πολυμέσα: η μετατροπή αρχείων μεταφέρθηκε (6.7.0) ──────────
        // Βίντεο/εικόνα → Opsis Media Player Pro, ήχος → Waveframe. Το κουμπί ανοίγει το παράθυρο «Η οικογένεια Opsis».
        private void BtnOpenFamily_Click(object sender, RoutedEventArgs e)
        {
            if (Window.GetWindow(this) is MainWindow main) StartupGuideCoordinator.ShowSuite(main);
        }
    }
}
