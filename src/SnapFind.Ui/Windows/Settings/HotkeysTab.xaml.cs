using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnapFind
{
    public partial class HotkeysTab : System.Windows.Controls.UserControl
    {
        public HotkeysTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;
        private void ControlPanelHotkeyTextBox_LostFocus(object sender, System.Windows.RoutedEventArgs e) => Owner?.ControlPanelHotkeyTextBox_LostFocus(sender, e);
        private void HotkeySlot_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Owner?.HotkeySlot_Click(sender, e);
        private void ControlPanelHotkeyTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e) => Owner?.ControlPanelHotkeyTextBox_PreviewKeyDown(sender, e);
        private void HotkeyTextBox_LostFocus(object sender, System.Windows.RoutedEventArgs e) => Owner?.HotkeyTextBox_LostFocus(sender, e);
        private void HotkeyTextBox_PreviewKeyDown(object sender, System.Windows.Input.KeyEventArgs e) => Owner?.HotkeyTextBox_PreviewKeyDown(sender, e);
        private void BtnResetHotkeys_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnResetHotkeys_Click(sender, e);
        private void BtnResetScreenshotHotkey_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnResetScreenshotHotkey_Click(sender, e);
        private void BtnResetControlPanelHotkey_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.BtnResetControlPanelHotkey_Click(sender, e);
        private void ControlPanelHotkeySlot_Click(object sender, System.Windows.Input.MouseButtonEventArgs e) => Owner?.ControlPanelHotkeySlot_Click(sender, e);
    }
}
