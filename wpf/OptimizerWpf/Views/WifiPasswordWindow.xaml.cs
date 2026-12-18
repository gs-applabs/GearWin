using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class WifiPasswordWindow : Window
    {
        private void NestedScroll_PreviewMouseWheel(object sender, System.Windows.Input.MouseWheelEventArgs e) => NestedScrollHelper.Forward(sender, e);

        private readonly ObservableCollection<WifiPasswordRow> _rows = new();
        private bool _closed;
        private bool _loadedOnce;

        private readonly ViewLifetime _lifetime;

        public WifiPasswordWindow()
        {
            InitializeComponent();
            _lifetime = new ViewLifetime(this);
            ThemeManager.AttachWindow(this);
            ListWifiProfiles.ItemsSource = _rows;
            Closed += (_, _) =>
            {
                _closed = true;
                ListWifiProfiles.ItemsSource = null;
                _rows.Clear();
            };
            Loaded += (_, _) =>
            {
                if (_closed || _loadedOnce) return;
                _loadedOnce = true;
                _ = ScanAsync();
            };
        }

        private async Task ScanAsync()
        {
            TxtStatus.Text = LanguageService.T("WifiPwd_Scanning");
            using var busy = StatusService.BeginKeyScope("WifiPwd_Scanning");
            try
            {
                var profiles = await WifiPasswordService.GetProfilesAsync(_lifetime.Token);
                if (_closed) { busy.EndKey("Err_Cancelled"); return; }
                _rows.Clear();
                foreach (var p in profiles.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                    _rows.Add(new WifiPasswordRow(p.Name, p.Password));
                TxtStatus.Text = _rows.Count == 0
                    ? LanguageService.T("WifiPwd_NoneFound")
                    : string.Format(LanguageService.T("WifiPwd_FoundFormat"), _rows.Count);
                if (profiles.Count == 0) busy.EndKey("WifiPwd_NoneFound");
                else busy.EndFormat("WifiPwd_FoundFormat", profiles.Count.ToString());
            }
            catch (OperationCanceledException) { busy.EndKey("Err_Cancelled"); }
            catch (Exception)
            {
                if (!_closed) TxtStatus.Text = LanguageService.T("Opt_ScanFailed");
                busy.EndKey("Opt_ScanFailed");
            }
        }

        private void BtnToggleReveal_Click(object sender, RoutedEventArgs e)
        {
            if (sender is System.Windows.Controls.Button { Tag: WifiPasswordRow row } && row.HasPassword) row.IsRevealed = !row.IsRevealed;
        }

        private void BtnCopyPassword_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not System.Windows.Controls.Button { Tag: WifiPasswordRow row } || !row.HasPassword || row.Password is null) return;
            SecureClipboardService.SetSensitiveText(row.Password);
            StatusService.ReportKey("PwdMgr_Copied");
        }

        private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
    }

    public class WifiPasswordRow : INotifyPropertyChanged
    {
        public string Name { get; }
        public string? Password { get; }

        public WifiPasswordRow(string name, string? password)
        {
            Name = name;
            Password = password;
        }

        private bool _isRevealed;
        public bool IsRevealed
        {
            get => _isRevealed;
            set
            {
                _isRevealed = value && HasPassword;
                OnChanged(nameof(IsRevealed));
                OnChanged(nameof(DisplayPassword));
                OnChanged(nameof(ToggleLabel));
            }
        }

        public bool HasPassword => !string.IsNullOrEmpty(Password);
        public string DisplayPassword => !HasPassword
            ? LanguageService.T("WifiPwd_OpenNetwork")
            : (IsRevealed ? Password! : new string('•', 8));

        public string ToggleLabel => IsRevealed ? LanguageService.T("PwdMgr_Hide") : LanguageService.T("PwdMgr_Show");

        public Visibility HasPasswordVisibility => HasPassword ? Visibility.Visible : Visibility.Collapsed;

        public event PropertyChangedEventHandler? PropertyChanged;
        private void OnChanged(string name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
