using System;
using System.Windows;
using System.Windows.Controls;

namespace SnapFind
{
    /// <summary>
    /// 「OCR 与语言」页的引擎/档位区块逻辑（Rapid 与 Paddle 各一块，互斥显隐）。
    /// 从 SettingsWindow.Ocr.cs 拆出：那个文件已接近 1500 行上限。
    /// </summary>
    public partial class SettingsWindow
    {
        /// <summary>档位在该引擎下是否已落盘可用（Rapid 看随包/已下载文件，Paddle 看运行库里的该档模型）。</summary>
        private static bool IsTierInstalled(string tag, bool paddleSelected)
        {
            return paddleSelected
                ? PaddleRuntimeManager.IsInstalledFor(tag)
                : OcrHelper.IsRapidTierAvailable(tag);
        }

        /// <summary>刷新两个引擎各自的档位下拉（缺失档位加后缀，不置灰）。</summary>
        private void ApplyOcrModelAvailability(bool paddleSelected)
        {
            bool pluginSelected = ((OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "")
                .StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);

            string missingSuffix = Localization.IsEnglish ? "not downloaded" : "未下载";
            FillModelCombo(OcrTab?.RapidModelComboBox, paddle: false, pluginSelected, missingSuffix);
            FillModelCombo(OcrTab?.PaddleModelComboBox, paddle: true, pluginSelected, missingSuffix);

            RefreshEnginePanels(paddleSelected);
        }

        private void FillModelCombo(System.Windows.Controls.ComboBox? combo, bool paddle, bool pluginSelected, string missingSuffix)
        {
            if (combo == null) return;

            combo.IsEnabled = !pluginSelected;
            combo.ToolTip = Localization.OcrModelSizeHint;

            foreach (ComboBoxItem item in combo.Items)
            {
                string tag = NormalizeOcrModelTag(item.Tag?.ToString());
                bool installed = IsTierInstalled(tag, paddle);

                item.IsEnabled = true;
                item.Content = BuildTierLabel(tag, installed ? null : missingSuffix);
                item.ToolTip = installed
                    ? Localization.OcrModelSizeHint
                    : (Localization.IsEnglish
                        ? "Not downloaded yet - use the download row below."
                        : "尚未下载，用下方那一行下载。");

                if (installed)
                {
                    item.ClearValue(ForegroundProperty);
                    item.ClearValue(OpacityProperty);
                }
                else
                {
                    item.Foreground = TryFindResource("TextMuted") as System.Windows.Media.Brush;
                    item.Opacity = 0.7;
                }
            }
        }

        /// <summary>按引擎显示各自的区块，并清掉离开方的瞬时状态（进度/路径）。</summary>
        private void RefreshEnginePanels(bool? paddleSelected = null)
        {
            bool paddle = paddleSelected ?? string.Equals(
                (OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
                "PaddleOCR", StringComparison.OrdinalIgnoreCase);
            bool pluginSelected = ((OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "")
                .StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);

            // 插件引擎不适用档位设置：两块都收起
            bool showRapid = !paddle && !pluginSelected;            bool showPaddle = paddle && !pluginSelected;

            if (OcrTab?.PanelRapidModel != null)
            {
                OcrTab.PanelRapidModel.Visibility = showRapid ? Visibility.Visible : Visibility.Collapsed;
            }
            if (OcrTab?.PaddleOptionsPanel != null)
            {
                OcrTab.PaddleOptionsPanel.Visibility = showPaddle ? Visibility.Visible : Visibility.Collapsed;
            }

            if (showRapid) RefreshRapidPanelUi();
            else ResetRapidPanel();

            if (showPaddle) UpdatePaddleRuntimeUi();
            else ResetPaddlePanel();
        }

        /// <summary>Rapid 区块：档位就绪与否决定“状态 + 下载”行是否出现。</summary>
        private void RefreshRapidPanelUi()
        {
            if (OcrTab?.RapidModelActionRow == null) return;

            string model = GetSelectedOcrModel();
            bool installed = IsTierInstalled(model, paddleSelected: false);
            bool downloadable = RapidTierInstaller.IsDownloadable(model);
            long sizeMb = string.Equals(model, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase) ? 6 : 28;

            OcrTab.RapidModelActionRow.Visibility = installed ? Visibility.Collapsed : Visibility.Visible;

            if (OcrTab.RapidStatusTitleText != null)
            {
                OcrTab.RapidStatusTitleText.Text = Localization.ModelTierMissingTitle(model);
            }
            if (OcrTab.RapidStatusHintText != null)
            {
                // 无下载清单的档位（或 tiny 本体缺失）不给点不了的按钮，改为提示重装
                OcrTab.RapidStatusHintText.Text = downloadable
                    ? Localization.ModelTierMissingHint(sizeMb)
                    : Localization.OcrModelNotFoundHint;
            }
            bool downloading = _rapidSmallCts != null;
            if (OcrTab.OcrSmallTierDownloadButton != null)
            {
                OcrTab.OcrSmallTierDownloadButton.Visibility = (downloadable && !downloading) ? Visibility.Visible : Visibility.Collapsed;
                OcrTab.OcrSmallTierDownloadButton.IsEnabled = downloadable && !downloading;
            }
            if (OcrTab.OcrSmallTierCancelButton != null)
            {
                OcrTab.OcrSmallTierCancelButton.Visibility = downloading ? Visibility.Visible : Visibility.Collapsed;
            }
            if (OcrTab.OcrSmallTierDownloadText != null)
            {
                OcrTab.OcrSmallTierDownloadText.Text = Localization.BtnDownloadSize(sizeMb);
            }
            if (OcrTab.OcrSmallTierProgressText != null && !downloading)
            {
                OcrTab.OcrSmallTierProgressText.Visibility = Visibility.Collapsed;
            }

            // 选 small 但文件不在时，Rapid 实际按 tiny 运行
            if (OcrTab.TipOcrModelSizeText != null)
            {
                OcrTab.TipOcrModelSizeText.Text = !installed
                    ? (Localization.IsEnglish ? "small isn't downloaded; tiny is used for now." : "small 尚未下载，当前按 tiny 运行。")
                    : Localization.OcrModelSizeHint;
            }
        }

        /// <summary>离开 Rapid 时清掉它的文案与瞬时状态。</summary>
        private void ResetRapidPanel()
        {
            if (OcrTab == null) return;

            if (OcrTab.OcrSmallTierProgressText != null)
            {
                OcrTab.OcrSmallTierProgressText.Visibility = Visibility.Collapsed;
                OcrTab.OcrSmallTierProgressText.Text = string.Empty;
            }
            if (OcrTab.OcrSmallTierDownloadButton != null)
            {
                OcrTab.OcrSmallTierDownloadButton.IsEnabled = true;
            }
            if (OcrTab.OcrSmallTierCancelButton != null)
            {
                OcrTab.OcrSmallTierCancelButton.Visibility = Visibility.Collapsed;
            }
            if (OcrTab.RapidModelActionRow != null)
            {
                OcrTab.RapidModelActionRow.Visibility = Visibility.Collapsed;
            }
            if (OcrTab.RapidStatusTitleText != null) OcrTab.RapidStatusTitleText.Text = string.Empty;
            if (OcrTab.RapidStatusHintText != null) OcrTab.RapidStatusHintText.Text = string.Empty;
            if (OcrTab.TipOcrModelSizeText != null) OcrTab.TipOcrModelSizeText.Text = string.Empty;
        }

        /// <summary>离开 Paddle 时清掉运行库侧的状态（进度、路径、按钮）。</summary>
        private void ResetPaddlePanel()
        {
            if (OcrTab == null) return;

            if (OcrTab.PaddleInstallProgressText != null)
            {
                OcrTab.PaddleInstallProgressText.Visibility = Visibility.Collapsed;
                OcrTab.PaddleInstallProgressText.Text = string.Empty;
            }
            if (OcrTab.PaddleDownloadProgressBar != null)
            {
                OcrTab.PaddleDownloadProgressBar.Visibility = Visibility.Collapsed;
                OcrTab.PaddleDownloadProgressBar.Value = 0;
            }
            if (OcrTab.PaddleInstallButton != null) OcrTab.PaddleInstallButton.IsEnabled = _paddleInstallCts == null;
            if (OcrTab.PaddleCancelButton != null) OcrTab.PaddleCancelButton.Visibility = Visibility.Collapsed;
            if (OcrTab.PaddleRemoveButton != null) OcrTab.PaddleRemoveButton.Visibility = Visibility.Collapsed;
            if (OcrTab.PaddleDownloadSourceComboBox != null)
            {
                OcrTab.PaddleDownloadSourceComboBox.IsEnabled = _paddleInstallCts == null;
            }
            if (OcrTab.PaddleStatusTitleText != null) OcrTab.PaddleStatusTitleText.Text = string.Empty;
            if (OcrTab.PaddleStatusText != null) OcrTab.PaddleStatusText.Text = string.Empty;
            if (OcrTab.TipPaddleModelText != null) OcrTab.TipPaddleModelText.Text = string.Empty;
        }

        internal void RapidModelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            // 选到未下载的档位不静默回退：同区块的状态行会变成该档位，点一下就能装。
            UpdateOcrModelDisplay();
            MarkDirty();
        }

        internal void PaddleModelComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;
            UpdateOcrModelDisplay();
            MarkDirty();
        }
    }
}
