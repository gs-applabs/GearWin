using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class ViveToolWindow : Window
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private readonly ObservableCollection<ViveFeatureRow> _rows = new();
        private readonly ObservableCollection<ViveCandidateRow> _candidateRows = new();
        private bool _busy;
        private bool _closed;
        private bool _recoveryBlocked;
        private string? _displayedFingerprint;
        private System.Threading.CancellationTokenSource? _manualRefresh;
        private readonly System.Threading.CancellationTokenSource _windowLifetime = new();

        private bool TryBegin()
        {
            if (_busy || _closed) return false;
            RefreshBuildIdentity();
            _busy = true;
            ListFeatures.IsEnabled = false;
            BtnRefreshAll.IsEnabled = BtnResearchRefresh.IsEnabled = BtnCustomEnable.IsEnabled = BtnCustomDisable.IsEnabled = BtnRecoverPending.IsEnabled = false;
            return true;
        }

        private void EndOperation()
        {
            _busy = false;
            if (_closed) { _windowLifetime.Dispose(); return; }
            RefreshBuildIdentity();
            RefreshRecoveryState();
            BtnRefreshAll.IsEnabled = BtnResearchRefresh.IsEnabled = true;
        }

        protected override void OnClosed(System.EventArgs e)
        {
            _closed = true;
            _windowLifetime.Cancel();
            // A read already inside the CLI is bounded; do not terminate a mutation.
            if (!_busy) _windowLifetime.Dispose();
            base.OnClosed(e);
        }

        private void ReportFailure(System.Exception ex)
        {
            if (_closed) return;
            InvalidateAllRows();
            InvalidateResearchRows();
            if (ex is System.OperationCanceledException)
            {
                TxtStatus.Text = LanguageService.T("Err_Cancelled");
                return;
            }
            System.Diagnostics.Trace.TraceWarning("ViVeTool operation failed: " + ex.GetType().Name);
            TxtStatus.Text = LanguageService.T("Vive_ExecFailedShortMsg");
        }

        public ViveToolWindow()
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            ListFeatures.ItemsSource = _rows;
            foreach (var candidate in ViveCandidateCatalog.All)
                _candidateRows.Add(new ViveCandidateRow(candidate));
            ListCandidates.ItemsSource = _candidateRows;
            CandidateExpander.Header = LanguageService.T("Health_WinREStatusUnknown") + " · " + ViveCandidateCatalog.All.Count + " · " + ViveCandidateCatalog.Observed;
            foreach (var f in ViveToolService.CuratedFeatures)
                _rows.Add(new ViveFeatureRow { Feature = f, StateText = LanguageService.T("Vive_StateUnknownPress") });

            // ΣΗΜΕΙΩΣΗ ΕΙΛΙΚΡΙΝΕΙΑΣ: δεν υπάρχει "επιβεβαιωμένο σε build X" ισχυρισμός εδώ (σε αντίθεση
            // με τη screenshot αναφορά της 2.8.2) - η λίστα IDs βασίζεται σε δημόσια τεκμηρίωση, όχι σε
            // επαλήθευση πάνω σε συγκεκριμένο build από τον ίδιο τον προγραμματιστή αυτού του port.
            RefreshBuildIdentity();
            RefreshRecoveryState();
            Activated += (_, _) => { if (!_busy && !_closed) RefreshBuildIdentity(); };
            Loaded += InitialRefresh;
        }

        private string? RefreshBuildIdentity()
        {
            var fingerprint = ViveToolService.ReadBuildFingerprint();
            var label = ViveCompatibilityEngine.BuildLabel(fingerprint, System.Environment.OSVersion.Version.Build);
            if (label == null) fingerprint = null;
            if (fingerprint == null || !string.Equals(_displayedFingerprint, fingerprint, System.StringComparison.Ordinal))
            {
                InvalidateAllRows();
                InvalidateResearchRows();
            }
            _displayedFingerprint = fingerprint;
            TxtBuildInfo.Text = $"Windows Build: {label ?? LanguageService.T("Dash_Unknown")}{LanguageService.T("Vive_BuildInfoSuffix")}";
            return fingerprint;
        }

        private void RefreshRecoveryState()
        {
            ViveMutationJournal? journal = null;
            bool readable = true;
            try { journal = ViveToolService.ReadPendingRecovery(); }
            catch (System.Exception ex)
            {
                readable = false;
                System.Diagnostics.Trace.TraceWarning("ViVeTool journal unavailable: " + ex.GetType().Name);
            }
            _recoveryBlocked = !readable || journal != null;
            ListFeatures.IsEnabled = BtnCustomEnable.IsEnabled = BtnCustomDisable.IsEnabled = !_busy && !_recoveryBlocked;
            BtnRecoverPending.Visibility = _recoveryBlocked ? Visibility.Visible : Visibility.Collapsed;
            BtnRecoverPending.IsEnabled = !_busy && readable && journal != null && (journal.Attempted > 0 || journal.CheckpointVersion == 1) &&
                ViveToolService.CanRecoverCurrentBuild(journal);
            TxtRecoveryJournal.Visibility = _recoveryBlocked ? Visibility.Visible : Visibility.Collapsed;
            TxtRecoveryJournal.Text = _recoveryBlocked
                ? LanguageService.T("Health_RestoreFailed") + System.Environment.NewLine +
                    ProtectedOperationJournal.PathFor("vivetool-user-transaction")
                : "";
        }

        private async void BtnRecoverPending_Click(object sender, RoutedEventArgs e)
        {
            if (!TryBegin()) return;
            try
            {
                var reviewed = ViveToolService.ReadPendingRecovery();
                if (reviewed == null || (reviewed.Attempted == 0 && reviewed.CheckpointVersion != 1) ||
                    !ViveToolService.CanRecoverCurrentBuild(reviewed)) return;
                var preview = string.Join(System.Environment.NewLine, reviewed.Plan.Split('\n').Take(reviewed.Attempted));
                if (!ConfirmFeatureChange(LanguageService.T("Health_RestoreBackup") + System.Environment.NewLine + preview)) return;
                using var activity = StatusService.BeginKeyScope("Health_RestoreBackup");
                var outcome = await ViveToolService.RecoverPendingAsync(reviewed);
                var key = outcome == ViveMutationOutcome.RolledBack ? "Health_RestoreDone" : "Health_RestoreFailed";
                activity.EndKey(key);
                if (_closed) return;
                InvalidateAllRows();
                InvalidateResearchRows();
                TxtStatus.Text = LanguageService.T(key);
                ThemedMessageBox.Show(LanguageService.T(key), LanguageService.T("Health_RestoreBackup"),
                    MessageBoxButton.OK, outcome == ViveMutationOutcome.RolledBack ? MessageBoxImage.Information : MessageBoxImage.Warning);
            }
            catch (System.Exception ex) { ReportFailure(ex); }
            finally { EndOperation(); }
        }

        private void InitialRefresh(object sender, RoutedEventArgs e)
        {
            Loaded -= InitialRefresh;
            BtnRefresh_Click(sender, e);
        }

        private async void BtnRefresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync(false);
        private async void BtnResearchRefresh_Click(object sender, RoutedEventArgs e) => await RefreshAsync(true);

        private async System.Threading.Tasks.Task RefreshAsync(bool research)
        {
            if (!TryBegin()) return;
            try
            {
                TxtStatus.Text = LanguageService.T("Vive_DownloadCheckInProgress");
                using var refresh = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token);
                _manualRefresh = refresh;
                BtnCancelRefresh.IsEnabled = true;
                using var activity = StatusService.BeginKeyScope("Vive_CheckingFeatureState");
                var progress = new System.Progress<(int Completed, int Total)>(value =>
                {
                    if (_closed || !ReferenceEquals(_manualRefresh, refresh) || refresh.IsCancellationRequested) return;
                    string Render() => $"{LanguageService.T("Vive_CheckingFeatureState")} {value.Completed}/{value.Total}";
                    activity.UpdateParts(StatusService.Part.Key("Vive_CheckingFeatureState"), StatusService.Part.Literal($" {value.Completed}/{value.Total}"));
                    TxtStatus.Text = Render();
                });
                string completion;
                try
                {
                    completion = research
                        ? await RefreshResearchRowsAsync(refresh.Token, progress)
                        : await RefreshRowsAsync(refresh.Token, progress);
                    refresh.Token.ThrowIfCancellationRequested();
                }
                catch (System.OperationCanceledException)
                {
                    activity.EndKey("Err_Cancelled");
                    throw;
                }
                catch (System.Exception)
                {
                    activity.EndKey("Vive_ExecFailedShortMsg");
                    throw;
                }
                finally { _manualRefresh = null; BtnCancelRefresh.IsEnabled = false; }
                activity.EndKey(completion);
                if (_closed) return;
                TxtStatus.Text = LanguageService.T(completion);
            }
            catch (System.Exception ex) { ReportFailure(ex); }
            finally { EndOperation(); }
        }

        private void BtnCancelRefresh_Click(object sender, RoutedEventArgs e)
        {
            BtnCancelRefresh.IsEnabled = false;
            _manualRefresh?.Cancel();
        }

        // The user store can have no override even when Windows configures the feature.
        private static string UserStateLabel(ViveFeatureState state) =>
            state == ViveFeatureState.NotFound ? LanguageService.T("Report_None") : StateLabel(state);

        private static string StateLabel(ViveFeatureState state) => state switch
        {
            ViveFeatureState.Enabled => LanguageService.T("Health_WinREStatusEnabled"),
            ViveFeatureState.Disabled => LanguageService.T("Health_WinREStatusDisabled"),
            ViveFeatureState.NotFound => LanguageService.T("Vive_StateNotFoundInBuild"),
            ViveFeatureState.Mixed => LanguageService.T("Health_WinREStatusUnknown") + " · Mixed",
            ViveFeatureState.Default => LanguageService.T("Health_WinREStatusUnknown") + " · Default (0)",
            _ => LanguageService.T("Health_WinREStatusUnknown"),
        };

        private async System.Threading.Tasks.Task<string> RefreshRowsAsync(System.Threading.CancellationToken token = default,
            System.IProgress<(int Completed, int Total)>? progress = null)
        {
            var fingerprint = RefreshBuildIdentity();
            foreach (var row in _rows)
            {
                row.StateText = LanguageService.T("Vive_Checking");
                row.ObservationText = "";
            }
            // Bound admission of new CLI reads; an already-started command retains
            // its existing process timeout. Never abort a feature mutation.
            using var refresh = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token, token);
            refresh.CancelAfter(System.TimeSpan.FromMinutes(3));
            var observations = await ViveToolService.ObserveConfigurationsForBuildAsync(
                _rows.SelectMany(r => r.Feature.Ids), fingerprint, refresh.Token, progress);
            refresh.Token.ThrowIfCancellationRequested();
            var completion = ViveToolService.ObservationCompletionKey(observations);
            if (_closed) return completion;
            var currentFingerprint = RefreshBuildIdentity();
            if (fingerprint == null || !string.Equals(fingerprint, currentFingerprint, System.StringComparison.Ordinal))
                return "Check_Incomplete";
            var runtime = observations.ToDictionary(x => x.Key, x => x.Value.Runtime);
            foreach (var row in _rows)
            {
                var state = ViveToolService.GroupObservation(row.Feature.Ids, runtime);
                row.State = state;
                row.IsOn = state == ViveFeatureState.Enabled;
                row.StateText = StateLabel(state);
                row.ObservationText = FormatObservations(row.Feature.Ids, observations);
            }
            return completion;
        }

        // Same readback formatter and bounded service for research and curated IDs.
        private static string FormatObservations(System.Collections.Generic.IEnumerable<string> ids,
            System.Collections.Generic.IReadOnlyDictionary<string, ViveConfigurationObservation> observations) =>
            string.Join(System.Environment.NewLine, ids.Distinct().Select(id =>
            {
                var value = observations.TryGetValue(id, out var item) ? item : ViveConfigurationObservation.Unknown;
                return id + " · Runtime: " + StateLabel(value.Runtime) +
                    " · Boot: " + StateLabel(value.Boot) +
                    System.Environment.NewLine + "User / Runtime: " + UserStateLabel(value.RuntimeUser) +
                    " · User / Boot: " + UserStateLabel(value.BootUser) +
                    (value.StoreMismatch ? " · Runtime ≠ Boot" : "");
            }));

        private void InvalidateResearchRows()
        {
            foreach (var row in _candidateRows) row.ObservationText = LanguageService.T("Vive_StateUnknownPress");
        }

        private async System.Threading.Tasks.Task<string> RefreshResearchRowsAsync(System.Threading.CancellationToken token,
            System.IProgress<(int Completed, int Total)> progress)
        {
            var fingerprint = RefreshBuildIdentity();
            foreach (var row in _candidateRows) row.ObservationText = LanguageService.T("Vive_Checking");
            using var refresh = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(_windowLifetime.Token, token);
            refresh.CancelAfter(System.TimeSpan.FromMinutes(3));
            var observations = await ViveToolService.ObserveConfigurationsForBuildAsync(
                _candidateRows.SelectMany(row => row.Candidate.Ids), fingerprint, refresh.Token, progress);
            refresh.Token.ThrowIfCancellationRequested();
            var completion = ViveToolService.ObservationCompletionKey(observations);
            if (_closed) return completion;
            var currentFingerprint = RefreshBuildIdentity();
            if (fingerprint == null || !string.Equals(fingerprint, currentFingerprint, System.StringComparison.Ordinal))
                return "Check_Incomplete";
            foreach (var row in _candidateRows) row.ObservationText = FormatObservations(row.Candidate.Ids, observations);
            return completion;
        }

        // Port του Win11-style toggle (ρητό αίτημα χρήστη: "δεν έχουν το κουμπί των win11") - ένας
        // διακόπτης ανά χαρακτηριστικό αντί για ζεύγος κουμπιών Ενεργοποίηση/Απενεργοποίηση.
        private void InvalidateAllRows()
        {
            foreach (var row in _rows)
            {
                row.State = ViveFeatureState.Unknown;
                row.IsOn = false;
                row.StateText = LanguageService.T("Vive_StateUnknownPress");
                row.ObservationText = "";
            }
        }

        private string ChangeLabel(string label, System.Collections.Generic.IEnumerable<string> ids)
        {
            var values = ids.ToArray();
            var related = _rows.Where(r => r.Feature.Ids.Intersect(values).Any()).Select(r => r.Feature.Title);
            return label + " [" + string.Join(", ", values) + "]\n" + string.Join("\n", related.Distinct());
        }

        private async void FeatureToggle_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Win11ToggleSwitch toggle || toggle.Tag is not ViveFeatureRow row) return;
            if (_recoveryBlocked) { row.IsOn = row.State == ViveFeatureState.Enabled; return; }
            var enable = toggle.IsChecked;
            if (!TryBegin()) { row.IsOn = row.State == ViveFeatureState.Enabled; return; }
            try
            {
                if (!ConfirmFeatureChange(ChangeLabel(row.Feature.Title, row.Feature.Ids)))
                {
                    row.IsOn = row.State == ViveFeatureState.Enabled;
                    return;
                }
                using var activity = StatusService.BeginPartsScope(StatusService.Part.Key(enable ? "Adv_FeatureEnable" : "Adv_FeatureDisable"),
                    StatusService.Part.Literal(": "), row.Feature.TitleKey is string titleKey ? StatusService.Part.Key(titleKey) : StatusService.Part.Literal(row.Feature.Title), StatusService.Part.Literal("..."));
                var outcome = await RunOwnedMutationAsync(row.Feature.Ids, enable, activity);
                if (_closed) return;
                InvalidateAllRows();
                InvalidateResearchRows();
                if (outcome != ViveMutationOutcome.Applied)
                {
                    ShowMutationFailure(outcome);
                    return;
                }
                await RefreshRowsAsync();
                if (_closed) return;
                // Overlapping feature groups may have changed; require a fresh read before claiming state.
                row.StateText += LanguageService.T("Vive_RestartNeededSuffix");
                await OfferRestartAsync(row.Feature.Title);
            }
            catch (System.Exception ex)
            {
                ReportFailure(ex);
            }
            finally { EndOperation(); }
        }

        private async void BtnCustomEnable_Click(object sender, RoutedEventArgs e) => await CustomToggleAsync(enable: true);
        private async void BtnCustomDisable_Click(object sender, RoutedEventArgs e) => await CustomToggleAsync(enable: false);

        private static bool ConfirmFeatureChange(string feature) =>
            ThemedMessageBox.Show(string.Format(LanguageService.T("Confirm_HiddenFeature"), feature), LanguageService.T("Adv_WarningTitle"),
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

        private async System.Threading.Tasks.Task CustomToggleAsync(bool enable)
        {
            // ΔΙΟΡΘΩΣΗ (εξονυχιστικός έλεγχος εντόπισε): δεχόταν οποιοδήποτε μη-κενό κείμενο - port της
            // επικύρωσης του ps1 original (~17609/17618, regex ^\d{4,10}$) πριν σταλεί στο ViVeTool.
            if (_recoveryBlocked) return;
            var id = TxtCustomId.Text.Trim();
            if (!ViveToolService.ValidId(id))
            {
                ThemedMessageBox.Show(LanguageService.T("Vive_InvalidIdMsg"), LanguageService.T("Vive_InvalidIdTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (!TryBegin()) return;
            try
            {
                if (!ConfirmFeatureChange(ChangeLabel(id, new[] { id }))) return;
                using var activity = StatusService.BeginPartsScope(StatusService.Part.Key(enable ? "Adv_FeatureEnable" : "Adv_FeatureDisable"),
                    StatusService.Part.Key("Vive_CustomIdSuffix"), StatusService.Part.Literal(id), StatusService.Part.Literal("..."));
                var outcome = await RunOwnedMutationAsync(new[] { id }, enable, activity);
                if (_closed) return;
                InvalidateAllRows();
                InvalidateResearchRows();
                if (outcome != ViveMutationOutcome.Applied)
                {
                    ShowMutationFailure(outcome);
                    return;
                }
                await RefreshRowsAsync();
                if (_closed) return;
                await OfferRestartAsync($"Feature ID {id}");
            }
            catch (System.Exception ex) { ReportFailure(ex); }
            finally { EndOperation(); }
        }

        private static async System.Threading.Tasks.Task<ViveMutationOutcome> RunOwnedMutationAsync(
            System.Collections.Generic.IEnumerable<string> ids, bool enable, StatusService.Scope activity)
        {
            // Complete the owning scope before any window-lifetime or refresh
            // decision; closing the dialog cannot erase a committed outcome.
            try
            {
                var outcome = await ViveToolService.ChangeWithResultAsync(ids, enable);
                activity.EndParts(ViveToolService.MutationStatusParts(outcome));
                return outcome;
            }
            catch (System.Exception ex)
            {
                activity.EndParts(UserError.StatusParts(ex));
                throw;
            }
        }

        private static void ShowMutationFailure(ViveMutationOutcome outcome)
        {
            // Reuse the existing translated generic restoration and failure
            // catalog entries; the journal path is an invariant diagnostic.
            string message = LanguageService.T("Vive_ExecFailedShortMsg");
            if (outcome == ViveMutationOutcome.RolledBack)
                message += System.Environment.NewLine + LanguageService.T("Health_RestoreDone");
            else if (outcome == ViveMutationOutcome.RecoveryRequired)
                message += System.Environment.NewLine + LanguageService.T("Health_RestoreFailed") +
                    System.Environment.NewLine + ProtectedOperationJournal.PathFor("vivetool-user-transaction");
            ThemedMessageBox.Show(message, LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Error);
        }

        private async System.Threading.Tasks.Task OfferRestartAsync(string label)
        {
            if (_closed) return;
            var restart = ThemedMessageBox.Show(
                $"{LanguageService.T("Vive_RestartOfferPrefix")}{label}{LanguageService.T("Vive_RestartOfferSuffix")}",
                LanguageService.T("Vive_RestartTitle"), MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (!_closed && restart == MessageBoxResult.Yes && !await OptimizerWpf.Services.BoundedProcessOutput.SucceedsAsync(
                    OptimizerWpf.Services.BoundedProcessOutput.Hidden(OptimizerWpf.Services.SystemExecutables.System32("shutdown.exe"), "/r /t 5")) && !_closed)
                ThemedMessageBox.Show(LanguageService.T("Vive_ExecFailedMsg"), LanguageService.T("Adv_ErrorTitle"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }

    internal sealed class ViveCandidateRow : INotifyPropertyChanged
    {
        public ViveCandidate Candidate { get; }
        public string Title => Candidate.Title;
        public string IdText => Candidate.IdText;
        public string Evidence => Candidate.Evidence;
        private string _observationText = LanguageService.T("Vive_StateUnknownPress");
        public string ObservationText
        {
            get => _observationText;
            set { _observationText = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ObservationText))); }
        }
        internal ViveCandidateRow(ViveCandidate candidate) => Candidate = candidate;
        public event PropertyChangedEventHandler? PropertyChanged;
    }

    public class ViveFeatureRow : INotifyPropertyChanged
    {
        public ViveFeature Feature { get; init; } = null!;
        public ViveFeatureState State { get; set; } = ViveFeatureState.Unknown;

        private string _stateText = "";
        public string StateText
        {
            get => _stateText;
            set { _stateText = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(StateText))); }
        }

        private string _observationText = "";
        public string ObservationText
        {
            get => _observationText;
            set { _observationText = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ObservationText))); }
        }

        private bool _isOn;
        public bool IsOn
        {
            get => _isOn;
            set { _isOn = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsOn))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
    }
}
