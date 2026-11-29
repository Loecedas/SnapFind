using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;

namespace SnapFind
{
    /// <summary>
    /// 设置窗口底部状态栏（自动保存反馈 / 错误 toast）相关的状态方法。
    /// 从 SettingsWindow.xaml.cs 拆出来：那个文件已经接近 1500 行的结构上限。
    /// </summary>
    public partial class SettingsWindow
    {        private void ShowStatusDefault()
        {
            if (TipSaveConfigPromptText == null) return;
            TipSaveConfigPromptText.Text = Localization.TipAutoSaveDefault;
            TipSaveConfigPromptText.Foreground = TryFindResource("TextSecondary") as System.Windows.Media.Brush
                ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(100, 116, 139));
        }

        private void ShowSavedStatus()
        {
            if (TipSaveConfigPromptText == null) return;
            int currentVersion = ++_saveFeedbackVersion;
            TipSaveConfigPromptText.Text = Localization.TipSavedTransient;
            TipSaveConfigPromptText.Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(16, 185, 129));
            _ = Task.Run(async () =>
            {
                await Task.Delay(1500);
                Dispatcher.Invoke(() =>
                {
                    if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished && _saveFeedbackVersion == currentVersion)
                    {
                        ShowStatusDefault();
                    }
                });
            });
        }

        /// <summary>错误提示按 toast 行为处理：显示几秒后自动恢复成默认提示，不长期占着底栏。</summary>
        private void ShowStatusError(string message)
        {
            if (TipSaveConfigPromptText == null) return;
            int currentVersion = ++_saveFeedbackVersion;
            TipSaveConfigPromptText.Text = message;
            TipSaveConfigPromptText.Foreground = (TryFindResource("ThemeDanger") as System.Windows.Media.Brush)
                ?? new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(185, 28, 28));

            _ = Task.Run(async () =>
            {
                await Task.Delay(6000);
                Dispatcher.Invoke(() =>
                {
                    if (!Dispatcher.HasShutdownStarted && !Dispatcher.HasShutdownFinished && _saveFeedbackVersion == currentVersion)
                    {
                        ShowStatusDefault();
                    }
                });
            });
        }

    }
}
