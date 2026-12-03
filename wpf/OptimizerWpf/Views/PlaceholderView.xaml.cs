using System.Windows.Controls;

namespace OptimizerWpf.Views
{
    public partial class PlaceholderView : UserControl
    {
        public PlaceholderView(string tabName)
        {
            InitializeComponent();
            TxtLabel.Text = string.Format(OptimizerWpf.Services.LanguageService.T("Placeholder_NotAvailable"), tabName);
        }
    }
}
