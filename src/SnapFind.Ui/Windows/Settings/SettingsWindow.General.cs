using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Navigation;
using Microsoft.Win32;
using SnapFind.Plugin.Abstractions;
using Application = System.Windows.Application;
using KeyEventArgs = System.Windows.Input.KeyEventArgs;
using MessageBox = System.Windows.MessageBox;


namespace SnapFind
{
    public partial class SettingsWindow
    {
        // --- Window general events ---

        private void MinimizeButton_Click(object sender, RoutedEventArgs e)
        {
            SystemCommands.MinimizeWindow(this);
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading)
            {
                CancelDownload();
            }
            else
            {
                Close();
            }
        }

        private void Window_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape && !_isDownloading && !_isRecordingScreenshot && !_isRecordingPanel)
            {
                Close();
            }
        }

        protected override void OnClosed(EventArgs e)
        {
            try { CancelAnyActiveHotkeyRecording(); } catch { }
            // 关闭前停止去抖定时器，并落盘尚未保存的改动，避免最后一次修改丢失
            try
            {
                bool pending = _autoSaveDebounce?.IsEnabled == true || _appliedVersion != _dirtyVersion;
                _autoSaveDebounce?.Stop();
                if (pending && !_isInitializing && !_isApplyingSettings && _paddleInstallCts == null)
                {
                    ApplySettingsToConfig();
                    ConfigManager.Save();
                    _appliedVersion = _dirtyVersion;
                }
            }
            catch { }

            base.OnClosed(e);
            try { PluginsItemsHost?.Items.Clear(); } catch { }
            try { PluginHotkeysListPanel?.Children.Clear(); } catch { }
            _pluginReleaseInfo = null;
            _releaseInfo = null;
            OcrHelper.OptimizeMemory();
            OcrHelper.TrimAfterUiRender(350, trimWorkingSet: true);
        }

    }
}
