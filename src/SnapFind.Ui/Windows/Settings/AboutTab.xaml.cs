using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnapFind
{
    public partial class AboutTab : System.Windows.Controls.UserControl
    {
        public AboutTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;
        private void AboutLinkGithub_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.AboutLinkGithub_Click(sender, e);
        private void AboutCheckUpdateButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.AboutCheckUpdateButton_Click(sender, e);
        private void BtnCopyModelsDir_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnCopyModelsDir_Click(sender, e);
        private void UpdateSourceCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Owner?.UpdateSourceCombo_SelectionChanged(sender, e);
        private void IgnoreButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.IgnoreButton_Click(sender, e);
        private void AboutLinkIssues_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.AboutLinkIssues_Click(sender, e);
        private void DownloadButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.DownloadButton_Click(sender, e);
        private void BtnCopyDiag_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnCopyDiag_Click(sender, e);
        private void BtnClearLog_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnClearLog_Click(sender, e);
        private void BtnOpenReleaseNotes_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnOpenReleaseNotes_Click(sender, e);
        private void BtnOpenModelDir_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnOpenModelDir_Click(sender, e);
        private void BtnCopyConfigPath_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnCopyConfigPath_Click(sender, e);
        private void AboutLinkWebsite_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.AboutLinkWebsite_Click(sender, e);
        private void BtnOpenConfigDir_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnOpenConfigDir_Click(sender, e);
    }
}
