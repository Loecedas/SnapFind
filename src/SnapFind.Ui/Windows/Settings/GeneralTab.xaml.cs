using System.Windows;
using System.Windows.Controls;

namespace SnapFind
{
    /// <summary>设置页「通用」Tab。事件转发给 SettingsWindow，保存/加载逻辑仍集中在窗口。</summary>
    public partial class GeneralTab : System.Windows.Controls.UserControl
    {
        public GeneralTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;

        private void LanguageComboBox_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            Owner?.LanguageComboBox_SelectionChanged(sender, e);
        }

        private void AutoStartCheckBox_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Owner?.AutoStartCheckBox_Click(sender, e);
        }

        private void AutoCheckUpdateCheckBox_Click(object sender, System.Windows.RoutedEventArgs e)
        {
            Owner?.AutoCheckUpdateCheckBox_Click(sender, e);
        }
    }
}
