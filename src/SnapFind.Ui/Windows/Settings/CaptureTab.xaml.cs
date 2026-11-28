using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnapFind
{
    public partial class CaptureTab : System.Windows.Controls.UserControl
    {
        public CaptureTab()
        {
            InitializeComponent();
        }

        private SettingsWindow? Owner => Window.GetWindow(this) as SettingsWindow;
        private void AutoCopyCheckBox_Click(object sender, System.Windows.RoutedEventArgs e) => Owner?.AutoCopyCheckBox_Click(sender, e);
    }
}
