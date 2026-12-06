using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnapFind
{
    public partial class PluginsTab : System.Windows.Controls.UserControl
    {
        public PluginsTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;
        private void BtnRefreshPlugins_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnRefreshPlugins_Click(sender, e);
        private void BtnImportPlugin_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnImportPlugin_Click(sender, e);
        private void BtnOpenPluginFolder_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnOpenPluginFolder_Click(sender, e);
        private void BtnGetPlugins_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnGetPlugins_Click(sender, e);
        private void BtnCheckPluginUpdate_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnCheckPluginUpdate_Click(sender, e);
        private void BtnPluginReleaseNotes_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnPluginReleaseNotes_Click(sender, e);
        private void PluginsDropZone_DragOver(object sender, System.Windows.DragEventArgs e) => Owner?.PluginsDropZone_DragOver(sender, e);
        private void PluginsDropZone_Drop(object sender, System.Windows.DragEventArgs e) => Owner?.PluginsDropZone_Drop(sender, e);
    }
}
