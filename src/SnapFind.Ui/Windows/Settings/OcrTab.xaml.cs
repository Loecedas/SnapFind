using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnapFind
{
    public partial class OcrTab : System.Windows.Controls.UserControl
    {
        public OcrTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;
        private void PaddleCancelButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PaddleCancelButton_Click(sender, e);
        private void PackActionButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PackActionButton_Click(sender, e);
        private void PaddleInstallButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PaddleInstallButton_Click(sender, e);
        private void BtnOpenModelsDir_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnOpenModelsDir_Click(sender, e);
        private void OcrEngineComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Owner?.OcrEngineComboBox_SelectionChanged(sender, e);
        private void PackRemoveButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PackRemoveButton_Click(sender, e);
        private void RapidModelComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Owner?.RapidModelComboBox_SelectionChanged(sender, e);
        private void PaddleModelComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e) => Owner?.PaddleModelComboBox_SelectionChanged(sender, e);
        private void OcrSmallTierDownload_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.OcrSmallTierDownload_Click(sender, e);
        private void OcrSmallTierCancel_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.OcrSmallTierCancel_Click(sender, e);
        private void PaddleTierDownload_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PaddleTierDownload_Click(sender, e);
        private void PaddleRemoveButton_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.PaddleRemoveButton_Click(sender, e);
    }
}
