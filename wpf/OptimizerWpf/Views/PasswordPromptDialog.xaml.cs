using System;
using System.Windows;
using System.Windows.Input;
using OptimizerWpf.Services;

namespace OptimizerWpf.Views
{
    public partial class PasswordPromptDialog : Window
    {
        private readonly Func<string, string?> _validate;
        private readonly bool _confirm;

        public string Value { get; private set; } = "";

        public Func<TimeSpan>? RejectionDelay { get; init; }
        private bool _waiting;

        // validate: επιστρέφει null αν ο κωδικός γίνεται δεκτός, αλλιώς το μήνυμα σφάλματος που θα εμφανιστεί (ο διάλογος μένει ανοιχτός).
        // confirmPrompt != null: δεύτερο πεδίο "επανάληψη κωδικού" (ορισμός νέου κωδικού).
        public PasswordPromptDialog(string title, string prompt, Func<string, string?> validate, string? confirmPrompt = null)
        {
            InitializeComponent();
            ThemeManager.AttachWindow(this);
            Title = title;
            TxtPrompt.Text = prompt;
            _validate = validate;
            _confirm = confirmPrompt != null;
            if (_confirm)
            {
                TxtPrompt2.Text = confirmPrompt;
                TxtPrompt2.Visibility = Visibility.Visible;
                Pwd2.Visibility = Visibility.Visible;
            }
            Loaded += (_, _) => Pwd1.Focus();
        }

        private void Pwd_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            if (!_waiting) BtnOk_Click(sender, e);
        }
        private void BtnCancel_Click(object sender, RoutedEventArgs e) { if (!_waiting) DialogResult = false; }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_waiting) e.Cancel = true;
        }

        private async void BtnOk_Click(object sender, RoutedEventArgs e)
        {
            if (_waiting) return;
            if (_confirm && Pwd1.Password != Pwd2.Password) { Show(LanguageService.T("PwdMgr_PasswordMismatch")); return; }
            var error = _validate(Pwd1.Password);
            if (error != null)
            {
                Show(error);
                Pwd1.Clear();
                Pwd2.Clear();
                if (RejectionDelay?.Invoke() is { } delay && delay > TimeSpan.Zero)
                {
                    var content = (UIElement)Content;
                    _waiting = true;
                    content.IsEnabled = false;
                    try { await System.Threading.Tasks.Task.Delay(delay); }
                    finally { _waiting = false; content.IsEnabled = true; }
                }
                Pwd1.Focus();
                return;
            }
            Value = Pwd1.Password;
            DialogResult = true;
        }

        private void Show(string message) { TxtError.Text = message; TxtError.Visibility = Visibility.Visible; }
    }
}
