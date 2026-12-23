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
        // === Paddle 运行库动作文案（权威源为 Localization；新增属性由 copy 代理提供，这里集中引用便于统一改名）===
        private static string PaddleActionDownloadText => Localization.BtnDownloadRuntime;
        private static string PaddleActionDownloadModelText => Localization.BtnDownloadModel;
        private static string PaddleActionRepairText => Localization.BtnRepairRuntime;
        private static string PaddleActionRedownloadText => Localization.BtnRedownloadRuntime;
        private static string PaddlePromptWithSource(string sourceName) => Localization.PaddleDownloadPromptWithSource(sourceName);

        /// <summary>运行库三态：目录不存在/为空=未安装；目录有内容但当前模型文件缺失=不完整；IsInstalledFor=已就绪。</summary>
        private enum PaddleRuntimeState { NotInstalled, Incomplete, Ready }

        private static PaddleRuntimeState GetPaddleRuntimeState(string model)
        {
            try
            {
                if (PaddleRuntimeManager.IsInstalledFor(model)) return PaddleRuntimeState.Ready;
                string dir = PaddleRuntimeManager.RuntimeDirectory;
                if (Directory.Exists(dir) && Directory.GetFileSystemEntries(dir).Length > 0)
                {
                    return PaddleRuntimeState.Incomplete;
                }
            }
            catch { }
            return PaddleRuntimeState.NotInstalled;
        }

        /// <summary>按钮与确认按钮共用：未安装=下载、不完整=修复、已就绪=重新下载。</summary>
        private static string GetPaddleActionLabel(PaddleRuntimeState state)
        {
            return state switch
            {
                PaddleRuntimeState.Ready => PaddleActionRedownloadText,
                PaddleRuntimeState.Incomplete => PaddleActionDownloadModelText,
                _ => PaddleActionDownloadText
            };
        }

        /// <summary>
        /// Paddle 区块：「识别模型」下方那段运行库状态 + 动作。
        /// 标题跟随所选档位，状态来自真实磁盘探测，按钮按三态（未装/不完整/就绪）切换。
        /// 只在 Paddle 区块可见时调用（由 <see cref="RefreshEnginePanels"/> 保证）。
        /// </summary>
        private System.Threading.CancellationTokenSource? _rapidSmallCts;

        private void UpdatePaddleRuntimeUi()
        {
            if (OcrTab?.PaddleStatusText == null || OcrTab.PaddleInstallButton == null) return;

            string model = GetSelectedOcrModel();
            PaddleRuntimeState state = GetPaddleRuntimeState(model);
            bool installed = state == PaddleRuntimeState.Ready;

            if (OcrTab.PaddleStatusTitleText != null)
            {
                OcrTab.PaddleStatusTitleText.Text = Localization.ModelTierTitle(model);
            }
            OcrTab.PaddleStatusText.Text = PaddleRuntimeManager.GetStatusText(model, Localization.IsEnglish);
            if (OcrTab.TipPaddleModelText != null) OcrTab.TipPaddleModelText.Text = Localization.OcrModelSizeHint;
            // 动作按钮文案跟随真实磁盘状态，不再固定「下载或修复」
            OcrTab.PaddleInstallButton.Content = GetPaddleActionLabel(state);
            PaddleRemoveButton.Visibility = installed ? Visibility.Visible : Visibility.Collapsed;
            PaddleCancelButton.Visibility = _paddleInstallCts == null ? Visibility.Collapsed : Visibility.Visible;
            PaddleInstallButton.IsEnabled = _paddleInstallCts == null;
            PaddleDownloadSourceComboBox.IsEnabled = _paddleInstallCts == null;
            // 下载中不允许切引擎：切走后进度与「取消」都无处展示，用户会以为卡住了
            if (OcrEngineComboBox != null) OcrEngineComboBox.IsEnabled = _paddleInstallCts == null;
        }

        /// <summary>
        /// 确认弹窗内的下载源选择器：Tag 与设置页 PaddleDownloadSourceComboBox 完全一致（auto/official/huawei），
        /// 让用户在确认前就能改源，而不是只能先在设置页改。
        /// </summary>
        private sealed class PaddleSourcePicker
        {
            public required FrameworkElement Content { get; init; }
            public required System.Windows.Controls.ComboBox Combo { get; init; }
            public required System.Windows.Controls.CheckBox Remember { get; init; }
            public string SelectedSource => (Combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            public bool RememberChoice => Remember.IsChecked == true;
        }

        /// <summary>弹窗里的下载源：默认只读展示，点“更改”展开选择；可选记住本次选择。</summary>
        private PaddleSourcePicker BuildPaddleSourcePicker(string initialSource)
        {
            var label = new TextBlock
            {
                Text = Localization.LabelPaddleSource,
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var current = new TextBlock
            {
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0)
            };
            var change = new System.Windows.Controls.Button
            {
                Content = Localization.BtnChangeSource,
                Height = 24,
                Padding = new Thickness(10, 0, 10, 0),
                FontSize = 11.5,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = System.Windows.Input.Cursors.Hand
            };
            if (TryFindResource("ModernButton") is Style changeStyle) change.Style = changeStyle;

            var combo = new System.Windows.Controls.ComboBox
            {
                Height = 32,
                MinWidth = 220,
                FontSize = 12.5,
                Padding = new Thickness(10, 0, 10, 0),
                Margin = new Thickness(0, 8, 0, 0),
                HorizontalAlignment = System.Windows.HorizontalAlignment.Left,
                Visibility = Visibility.Collapsed,
                Background = System.Windows.Media.Brushes.White,
                BorderBrush = TryFindResource("BorderMedium") as System.Windows.Media.Brush,
                Foreground = TryFindResource("TextMain") as System.Windows.Media.Brush
            };
            if (TryFindResource("ThemeComboBoxTemplate") is System.Windows.Controls.ControlTemplate comboTheme)
            {
                combo.Template = comboTheme;
            }
            if (TryFindResource(typeof(System.Windows.Controls.ComboBoxItem)) is Style comboItemStyle)
            {
                combo.ItemContainerStyle = comboItemStyle;
            }
            combo.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceAuto, Tag = "auto" });
            combo.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceOfficial, Tag = "official" });
            combo.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceHuawei, Tag = "huawei" });

            string normalized = ConfigManager.NormalizePaddleDownloadSource(initialSource);
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), normalized, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    break;
                }
            }
            if (combo.SelectedItem == null) combo.SelectedIndex = 0;

            current.Text = PaddleRuntimeManager.GetSourceName(normalized, Localization.IsEnglish);

            change.Click += (_, _) =>
            {
                combo.Visibility = combo.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
            };
            combo.SelectionChanged += (_, _) =>
            {
                string tag = (combo.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
                current.Text = PaddleRuntimeManager.GetSourceName(
                    ConfigManager.NormalizePaddleDownloadSource(tag), Localization.IsEnglish);
            };

            var sourceRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                Margin = new Thickness(0, 0, 0, 0)
            };
            sourceRow.Children.Add(label);
            sourceRow.Children.Add(current);
            sourceRow.Children.Add(change);

            var remember = new System.Windows.Controls.CheckBox
            {
                Content = Localization.RememberDownloadSource,
                IsChecked = true,
                FontSize = 12,
                Margin = new Thickness(0, 10, 0, 0)
            };
            remember.Style = System.Windows.Application.Current?.TryFindResource("FluentCheckBoxStyle") as System.Windows.Style;

            var panel = new StackPanel();
            panel.Children.Add(sourceRow);
            panel.Children.Add(combo);
            panel.Children.Add(remember);
            return new PaddleSourcePicker { Content = panel, Combo = combo, Remember = remember };
        }

        private static readonly (string Id, string Glyph, string NameZh, string NameEn, string CoverageZh, string CoverageEn)[] ScriptPackDisplay =
        {
            ("cyrillic", "А", "西里尔语系", "Cyrillic", "俄语、乌克兰语、保加利亚语等", "Russian, Ukrainian, Bulgarian and more"),
            ("arabic", "ع", "阿拉伯语系", "Arabic", "阿拉伯语、波斯语等从右向左文本", "Arabic, Persian and other RTL scripts"),
            ("korean", "한", "韩语", "Korean", "韩文与常见混排文本", "Hangul and common mixed text"),
            ("devanagari", "अ", "天城文语系", "Devanagari", "印地语、马拉地语、尼泊尔语等", "Hindi, Marathi, Nepali and more"),
            ("th", "ก", "泰语", "Thai", "泰文与拉丁字母混排", "Thai with Latin mixed text"),
            ("el", "Ω", "希腊语", "Greek", "现代希腊文与常见符号", "Modern Greek and common symbols"),
            ("latin", "A", "拉丁语系增强", "Extended Latin", "西欧、北欧与中欧语言", "Western, Nordic and Central European languages"),
            ("eslav", "Я", "东斯拉夫语系", "East Slavic", "俄语、乌克兰语、白俄罗斯语等的专项模型", "Russian, Ukrainian, Belarusian and more"),
            ("ta", "அ", "泰米尔语", "Tamil", "泰米尔文（南印度、斯里兰卡）", "Tamil script (South India, Sri Lanka)"),
            ("te", "అ", "泰卢固语", "Telugu", "泰卢固文（印度安得拉邦）", "Telugu script (Andhra Pradesh, India)"),
        };

        private sealed class ScriptPackRow
        {
            public string Id { get; init; } = "";
            public ModelPackEngine Engine { get; init; }
            public string Glyph { get; init; } = "";
            public string Name { get; init; } = "";
            public string Coverage { get; init; } = "";
            public string StatusText { get; init; } = "";
            public string SizeText { get; init; } = "";
            public string MissingText { get; init; } = "";
            public bool Ready { get; init; }
            public string ActionText { get; init; } = "";
            public bool CanAct { get; init; }
            public bool CanRemove { get; init; }
            public double Progress { get; init; }
            public bool IsIndeterminate { get; init; }

            /// <summary>
            /// 有真实缺失原因时才显示错误行。
            /// 之前绑定的是 Ready==False，而"没装"的行 MissingText 是空字符串，
            /// TextBlock 变 Visible 但内容为空，仍占掉一整行 16px ——
            /// 于是文字块比图标高 16px，垂直居中后图标看起来"偏低"，行也偏高。
            /// </summary>
            public bool HasMissing => !string.IsNullOrEmpty(MissingText);
        }

        private static string FormatSize(long bytes)
        {
            if (bytes <= 0) return "—";
            double mb = bytes / 1024.0 / 1024.0;
            return mb >= 1 ? $"{mb:F1} MB" : $"{bytes / 1024.0:F0} KB";
        }

        // ==================== 语系模型存储位置 ====================
        // ModelPacks 是存储根的唯一权威（默认=程序目录，不可写时回退或用户自选）。
        // 若其 API 签名后续有调整，只需改下面两个适配方法。

        /// <summary>当前引擎的有效存储根；ModelPacks 不可用时回落到程序目录默认位置。</summary>
        private static string GetPackStorageRoot(ModelPackEngine engine)
        {
            try
            {
                string root = ModelPacks.GetStorageRoot(engine);
                if (!string.IsNullOrWhiteSpace(root)) return root;
            }
            catch { }
            return GetDefaultPackStorageRoot(engine);
        }

        /// <summary>程序目录内的默认根，用于判断当前是否在使用回退/自定义路径。</summary>
        private static string GetDefaultPackStorageRoot(ModelPackEngine engine)
        {
            try
            {
                return ModelPacks.GetProgramPackDirectory(engine);
            }
            catch
            {
                return engine == ModelPackEngine.Paddle
                    ? OcrHelper.GetPaddleInferenceDirectory()
                    : OcrHelper.GetRapidModelsDirectory();
            }
        }

        private static bool TrySetPackStorageRoot(string path, out string error)
        {
            try
            {
                return ModelPacks.TrySetStorageRoot(path, out error);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>程序目录内的语系包目录是否可写（真实探测，按引擎缓存一次）。</summary>
        private bool IsProgramDirectoryWritable(ModelPackEngine engine)
        {
            if (_programRootWritable.TryGetValue(engine, out bool cached)) return cached;

            bool writable;
            try
            {
                string programRoot = GetDefaultPackStorageRoot(engine);
                // 只探测已存在的程序目录，避免为了探测反而创建空模型目录
                writable = Directory.Exists(programRoot) && ModelPacks.IsWritable(programRoot);
            }
            catch
            {
                writable = false;
            }

            _programRootWritable[engine] = writable;
            return writable;
        }

        /// <summary>刷新「模型存储位置」行与回退提示（路径截断由 XAML 的 TextTrimming 负责）。</summary>
        private void UpdatePackStorageUi(ModelPackEngine engine)
        {
            string root = GetPackStorageRoot(engine);

            if (PackStorageNoticeText == null) return;
            bool usingOtherRoot = !string.Equals(
                SafeFullPath(root), SafeFullPath(GetDefaultPackStorageRoot(engine)), StringComparison.OrdinalIgnoreCase);
            bool showNotice = usingOtherRoot && !IsProgramDirectoryWritable(engine);
            PackStorageNoticeText.Text = showNotice ? Localization.PackStorageFallbackNotice(root) : string.Empty;
            PackStorageNoticeText.Visibility = showNotice ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string SafeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            }
            catch
            {
                return path ?? string.Empty;
            }
        }

        private ModelPackEngine GetSelectedPackEngine()
        {
            bool paddleSelected = string.Equals(
                (OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString(),
                "PaddleOCR", StringComparison.OrdinalIgnoreCase);
            return paddleSelected ? ModelPackEngine.Paddle : ModelPackEngine.Rapid;
        }

        /// <summary>
        /// 目录选择器的初始目录：默认取当前生效根；若当前根是 ModelPacks 自动拼接的 rapid/paddle 叶子目录，
        /// 则回退到其父目录，避免把叶子目录再选一次生成 rapid\rapid 嵌套。
        /// </summary>
        private static string GetPackStoragePickDirectory(ModelPackEngine engine)
        {
            string root = GetPackStorageRoot(engine);
            try
            {
                string trimmed = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string leaf = Path.GetFileName(trimmed);
                if (string.Equals(leaf, "rapid", StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(leaf, "paddle", StringComparison.OrdinalIgnoreCase))
                {
                    string? parent = Path.GetDirectoryName(trimmed);
                    if (!string.IsNullOrWhiteSpace(parent) && Directory.Exists(parent)) return parent!;
                }
            }
            catch { }
            return root;
        }

        /// <summary>让用户选择新的语系模型存储根；成功返回 true。取消或不可写返回 false（已提示原因）。</summary>
        private bool TryPickPackStorageRoot(ModelPackEngine engine)
        {
            if (_packStoragePickerOpen) return false;
            _packStoragePickerOpen = true;
            try
            {
                var dialog = new OpenFolderDialog
                {
                    Title = Localization.ChooseFolderTitle,
                    InitialDirectory = GetPackStoragePickDirectory(engine),
                    Multiselect = false
                };
                if (dialog.ShowDialog(this) != true) return false; // 取消：什么都不改
                string chosen = dialog.FolderName;
                if (string.IsNullOrWhiteSpace(chosen)) return false;

                if (!TrySetPackStorageRoot(chosen, out string error))
                {
                    ModernDialog.Show(Localization.PackStorageNotWritable, Localization.TitleError,
                        MessageBoxButton.OK, MessageBoxImage.Error, owner: this,
                        details: string.IsNullOrWhiteSpace(error) ? null : error);
                    return false;
                }

                _programRootWritable.Clear(); // 目录变了，重新探测程序目录可写性
                ModelPacks.ResetStorageRootCache();
                return true;
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "pick pack storage root failed", ex); } catch { }
                ModernDialog.Show(Localization.PackStorageNotWritable, Localization.TitleError,
                    MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
                return false;
            }
            finally
            {
                _packStoragePickerOpen = false;
            }
        }

        /// <summary>「更改」按钮：显式选择模型存储目录（取消不改任何东西）。</summary>
        private void BtnChangePackStorage_Click(object sender, RoutedEventArgs e)
        {
            ModelPackEngine engine = GetSelectedPackEngine();
            if (!TryPickPackStorageRoot(engine)) return;

            ShowSavedStatus();
            RefreshOcrCapabilityUi();
        }

        /// <summary>XAML 里的按钮不写 Click，统一在代码里挂（幂等，重复调用不会重复订阅）。</summary>
        private void AttachPackStorageControls()
        {
            if (BtnChangePackStorage == null) return;
            BtnChangePackStorage.Click -= BtnChangePackStorage_Click;
            BtnChangePackStorage.Click += BtnChangePackStorage_Click;
        }

        /// <summary>写入失败时先说明原因再让用户选目录；选择成功即刷新 UI 并返回 true。</summary>
        private bool PromptPackStorageAndPick(ModelPackEngine engine)
        {
            MessageBoxResult proceed = ModernDialog.Show(
                Localization.PackStorageChoosePrompt,
                Localization.ChooseFolderTitle,
                MessageBoxButton.OKCancel,
                MessageBoxImage.Warning,
                owner: this,
                confirmLabel: Localization.ChooseFolderTitle,
                cancelLabel: Localization.BtnCancel);
            if (proceed != MessageBoxResult.OK) return false;

            bool picked = TryPickPackStorageRoot(engine);
            if (picked) RefreshOcrCapabilityUi();
            return picked;
        }

        /// <summary>
        /// 内置包判定：文件位于程序目录默认根、且程序目录不可写时视为随安装包发布，不可删除；
        /// 下载到回退/自定义目录的包一律可删除。
        /// </summary>
        /// <summary>内置包判定：由 ModelPacks 统一判断（程序目录内置/离线包），避免两处规则漂移。</summary>
        private bool IsBundledPack(ModelPackEngine engine, string id)
        {
            try
            {
                return ModelPacks.IsBundled(engine, id);
            }
            catch
            {
                return false;
            }
        }

        /// <summary>区分磁盘写入失败（需换目录）与网络失败（保持原提示，不弹目录选择）。</summary>
        private static bool IsPackStorageWriteFailure(Exception ex)
        {
            if (ex is UnauthorizedAccessException) return true;
            if (ex is System.Security.SecurityException) return true;
            if (ex is DirectoryNotFoundException) return true;
            if (ex is PathTooLongException) return true;
            if (ex is IOException)
            {
                if (ex.InnerException is System.Net.Http.HttpRequestException) return false;
                if (ex.InnerException is System.Net.Sockets.SocketException) return false;
                return true;
            }
            return false;
        }

        internal async void PackActionButton_Click(object sender, RoutedEventArgs e)
        {
            await RunPackOperationAsync(sender, install: true);
        }

        internal async void PackRemoveButton_Click(object sender, RoutedEventArgs e)
        {
            await RunPackOperationAsync(sender, install: false);
        }

        private async Task RunPackOperationAsync(object sender, bool install)
        {
            if ((sender as System.Windows.Controls.Button)?.Tag?.ToString() is not string id || string.IsNullOrEmpty(id)) return;

            ModelPackEngine engine = GetSelectedPackEngine();
            var progress = new Progress<double>(_ => Dispatcher.BeginInvoke(new Action(RefreshOcrCapabilityUi)));

            try
            {
                if (install)
                {
                    try
                    {
                        await ModelPacks.InstallAsync(engine, id, progress, CancellationToken.None);
                    }
                    catch (Exception ex) when (IsPackStorageWriteFailure(ex))
                    {
                        // 目录不可写/权限或磁盘拒绝：说明原因 → 选择新存储位置 → 自动重试一次
                        try { DiagLog.Error("OCR", "pack install write failure", ex); } catch { }
                        if (!PromptPackStorageAndPick(engine))
                        {
                            ModernDialog.Show(Localization.PackStorageNotWritable, Localization.TitleError,
                                MessageBoxButton.OK, MessageBoxImage.Error, owner: this);
                            return;
                        }

                        try
                        {
                            await ModelPacks.InstallAsync(engine, id, progress, CancellationToken.None);
                            ShowSavedStatus();
                        }
                        catch (Exception retryEx)
                        {
                            try { DiagLog.Error("OCR", "pack install retry failed", retryEx); } catch { }
                            if (IsPackStorageWriteFailure(retryEx))
                            {
                                // 换了目录仍写不进去：不再循环弹目录选择
                                ModernDialog.Show(Localization.PackStorageRetryFailed, Localization.TitleError,
                                    MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: retryEx.Message);
                            }
                            else
                            {
                                // 换目录后遇到的是网络等其它失败：沿用原错误提示
                                ShowStatusError(Localization.PackDownloadFailed);
                            }
                        }
                        return;
                    }
                }
                else
                {
                    if (IsBundledPack(engine, id))
                    {
                        ModernDialog.Show(Localization.PackBundledReadOnly, Localization.TitleInfo,
                            MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                        return;
                    }

                    MessageBoxResult confirm = ModernDialog.Show(
                        Localization.PackRemove + (Localization.IsEnglish ? "?" : "？"),
                        Localization.TitleInfo,
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question,
                        owner: this);
                    if (confirm != MessageBoxResult.Yes) return;
                    await ModelPacks.RemoveAsync(engine, id);
                }
                ShowSavedStatus();
            }
            catch (UnauthorizedAccessException ex)
            {
                try { DiagLog.Error("OCR", "pack remove denied", ex); } catch { }
                if (install)
                {
                    ShowStatusError(Localization.PackDownloadFailed);
                }
                else
                {
                    ModernDialog.Show(Localization.PackBundledReadOnly, Localization.TitleInfo,
                        MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                }
            }
            catch (InvalidOperationException ex) when (!install)
            {
                // ModelPacks 对内置包抛出明确拒绝：直接展示“内置不可删除”
                try { DiagLog.Error("OCR", "pack remove rejected", ex); } catch { }
                ModernDialog.Show(Localization.PackBundledReadOnly, Localization.TitleInfo,
                    MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
            }
            catch (Exception ex)
            {
                try { DiagLog.Error("OCR", "pack operation failed", ex); } catch { }
                ShowStatusError(Localization.PackDownloadFailed);
            }
            finally
            {
                RefreshOcrCapabilityUi();
            }
        }

        private void EnsurePaddleSourceItems()
        {
            if (PaddleDownloadSourceComboBox == null || PaddleDownloadSourceComboBox.Items.Count > 0) return;
            PaddleDownloadSourceComboBox.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceAuto, Tag = "auto" });
            PaddleDownloadSourceComboBox.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceOfficial, Tag = "official" });
            PaddleDownloadSourceComboBox.Items.Add(new ComboBoxItem { Content = Localization.PaddleSourceHuawei, Tag = "huawei" });
        }

        /// <summary>按真实磁盘状态刷新 OCR 页：基础模型、语系包、下载源与模型规格可用性。</summary>
        private void RefreshOcrCapabilityUi()
        {
            // 引擎判定与「模型规格」下拉可用性必须和磁盘探测解耦：探测抛异常时也要保证引擎=PaddleOCR 即可选模型
            bool paddleSelected = string.Equals(
                (OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString(), "PaddleOCR", StringComparison.OrdinalIgnoreCase);
            ApplyOcrModelAvailability(paddleSelected);

            try
            {
                if (PaddleDownloadSourceComboBox != null && PaddleDownloadSourceComboBox.Items.Count == 3)
                {
                    foreach (ComboBoxItem item in PaddleDownloadSourceComboBox.Items)
                    {
                        string tag = item.Tag?.ToString() ?? "";
                        item.Content = tag switch
                        {
                            "official" => Localization.PaddleSourceOfficial,
                            "huawei" => Localization.PaddleSourceHuawei,
                            _ => Localization.PaddleSourceAuto
                        };
                    }
                }

                // 传入当前选中的引擎：设置页切了引擎但还未保存时，卡片必须按“用户看到的引擎”说话
                string selectedEngine = paddleSelected ? "PaddleOCR" : "RapidOCR";
                OcrHelper.BaseModelStatus baseInfo = OcrHelper.GetBaseModelStatus(selectedEngine);
                if (BasePackageTitleText != null && !string.IsNullOrWhiteSpace(baseInfo.Title))
                {
                    // Paddle 的 Title 就是配置标识（PP-OCRv6_tiny），直接显示显得像日志；
                    // 换成可读档位名，Rapid 保持原有的 det+rec 描述。
                    BasePackageTitleText.Text = paddleSelected
                        ? Localization.BaseModelPaddleTitle(
                            string.Equals(GetSelectedOcrModel(), "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase) ? "tiny" : "small")
                        : baseInfo.Title;
                }
                if (BasePackageMetaText != null)
                {
                    if (baseInfo.Source == OcrHelper.ModelPackSource.RuntimeMissing)
                    {
                        // 与下方那行动作文案用同一个来源（PaddleRuntimeManager.GetStatusText），
                        // 否则会出现卡片说“尚未下载”、动作行说“不完整 · 需要修复”的自相矛盾。
                        BasePackageMetaText.Text = PaddleRuntimeManager.GetStatusText(GetSelectedOcrModel(), Localization.IsEnglish);
                    }
                    else
                    {
                        string sizePart = baseInfo.Bytes > 0 ? FormatSize(baseInfo.Bytes) : "—";
                        string sourcePart = baseInfo.Source switch
                        {
                            OcrHelper.ModelPackSource.Bundled =>
                                (Localization.IsEnglish ? "bundled" : "随包内置"),
                            OcrHelper.ModelPackSource.Runtime =>
                                (Localization.IsEnglish ? "downloaded runtime" : "已下载运行库"),
                            _ => ""
                        };
                        // 只显示"体积 + 来源"。字典字数对用户没有决策价值，
                        // 而且中英混排后这一行太长，窄窗口会直接顶到卡片边上。
                        // 体积拿不到时不输出裸露的破折号（“— · 随包内置”读起来像字段坏了）。
                        BasePackageMetaText.Text = sizePart == "—"
                            ? sourcePart
                            : (string.IsNullOrEmpty(sourcePart) ? sizePart : sizePart + " · " + sourcePart);
                    }
                }

                var packEngine = paddleSelected ? ModelPackEngine.Paddle : ModelPackEngine.Rapid;
                // 存储位置行 + 回退提示：路径变化后这里会连同下方列表/摘要一起刷新
                UpdatePackStorageUi(packEngine);
                IReadOnlyList<ModelPackInfo> packs = ModelPacks.GetPacks(packEngine);
                var rows = new List<ScriptPackRow>();
                int installed = 0;
                foreach (ModelPackInfo pack in packs)
                {
                    if (pack.Installed) installed++;
                    var meta = ScriptPackDisplay.FirstOrDefault(x => x.Id == pack.Id);
                    bool runtimeMissing = packEngine == ModelPackEngine.Paddle && !OcrHelper.IsPaddleRuntimeAvailable();
                    ModelPackState packState = ModelPacks.GetState(packEngine, pack.Id);
                    string statusText = pack.Busy
                        ? (pack.Activity == ModelPackActivity.Removing ? Localization.PackRemoving : Localization.PackInstalling)
                        : pack.Installed
                            ? (pack.Bundled ? Localization.BasePackageTag : Localization.PackInstalled)
                            : runtimeMissing
                                ? Localization.PackRequiresRuntime
                                : packState == ModelPackState.Corrupt
                                    ? Localization.PackCorrupt
                                    : string.IsNullOrEmpty(pack.Error) ? Localization.PackMissing : Localization.PackDownloadFailed;
                    rows.Add(new ScriptPackRow
                    {
                        Id = pack.Id,
                        Engine = packEngine,
                        Glyph = string.IsNullOrEmpty(meta.Glyph) ? pack.Id : meta.Glyph,
                        Name = Localization.IsEnglish ? pack.NameEn : pack.NameZh,
                        Coverage = Localization.IsEnglish ? pack.CoverageEn : pack.CoverageZh,
                        StatusText = statusText,
                        SizeText = FormatSize(pack.Bytes),
                        MissingText = string.IsNullOrEmpty(pack.Error) ? "" : pack.Error,
                        Ready = pack.Installed,
                        ActionText = packState == ModelPackState.Corrupt ? Localization.PackReinstall : Localization.PackInstall,
                        CanAct = !pack.Installed && !pack.Busy && !runtimeMissing,
                        CanRemove = pack.Installed && !pack.Busy && !pack.Bundled,
                        Progress = pack.Progress,
                        IsIndeterminate = pack.Busy && pack.Progress <= 0
                    });
                }
                if (OcrScriptPacksHost != null) OcrScriptPacksHost.ItemsSource = rows;

                if (LangPacksSummaryText != null)
                {
                    long installedBytes = ModelPacks.GetInstalledBytes(packEngine);
                    LangPacksSummaryText.Text = Localization.PackSpaceUsage(
                        $"{installed}/{packs.Count}",
                        installedBytes > 0 ? FormatSize(installedBytes) : "0 MB");
                }
                if (LangPacksDescText != null)
                {
                    string desc = paddleSelected ? Localization.ScriptModelsDescPaddle : Localization.ScriptModelsDesc;
                    LangPacksDescText.Text = desc;
                }
                if (OcrTab?.PackSourceNoteText != null) OcrTab.PackSourceNoteText.Text = Localization.PackSourceNote;

                if (TipPpOcrEngineText != null && !paddleSelected)
                {
                    bool pluginSelected = ((OcrEngineComboBox?.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "")
                        .StartsWith("plugin:", StringComparison.OrdinalIgnoreCase);
                    TipPpOcrEngineText.Text = pluginSelected
                        ? Localization.PluginOcrEngineTip
                        : (Localization.IsEnglish
                            ? "Built-in engine, works offline; the model tier applies to both OCR engines."
                            : "内置引擎，开箱即用；模型规格对两个引擎同时生效。");
                }
                if (TipPaddleSourceText != null) TipPaddleSourceText.Text = Localization.LabelPaddleSourceDesc;
            }
            catch { }
        }

        internal void BtnOpenModelsDir_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string? dir = OcrHelper.GetDiagnosticSnapshot()?.ModelsDir;
                if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
                {
                    dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "libs", "rapid", "rapid_models");
                }
                if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                Process.Start(new ProcessStartInfo { FileName = dir, UseShellExecute = true });
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.MsgOpenFolderFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, details: ex.Message);
            }
        }

        internal void OcrEngineComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_isInitializing) return;

            string engineTag = (OcrEngineComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "";
            if (!_suppressOcrEngineConsent && engineTag.StartsWith("plugin:", StringComparison.OrdinalIgnoreCase))
            {
                MessageBoxResult result = ModernDialog.Show(
                    Localization.PluginOcrConsent,
                    Localization.PluginOcrConsentTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning,
                    owner: this,
                    confirmLabel: Localization.BtnContinue,
                    cancelLabel: Localization.BtnCancel);

                if (result != MessageBoxResult.Yes)
                {
                    RestoreOcrEngineSelectionFromConfig();
                    return;
                }
            }

            // 仅更新界面展示，实际引擎切换与运行时安装由“保存”按钮统一处理
            UpdateOcrModelDisplay();
            MarkDirty();
        }

        /// <summary>把已启用插件提供的 OCR 引擎加入下拉框（需要 manifest 声明 screenshot 权限）。</summary>
        private void EnsurePluginOcrEngineItems()
        {
            if (OcrEngineComboBox == null) return;

            bool previousSuppress = _suppressOcrEngineConsent;
            _suppressOcrEngineConsent = true;
            try
            {
                for (int i = OcrEngineComboBox.Items.Count - 1; i >= 0; i--)
                {
                    if (OcrEngineComboBox.Items[i] is ComboBoxItem item &&
                        (item.Tag?.ToString() ?? "").StartsWith("plugin:", StringComparison.OrdinalIgnoreCase))
                    {
                        OcrEngineComboBox.Items.RemoveAt(i);
                    }
                }

                foreach (var entry in PluginManager.GetOcrEngineProviders())
                {
                    string name;
                    try { name = entry.Provider.DisplayName; } catch { name = entry.ProviderId; }

                    OcrEngineComboBox.Items.Add(new ComboBoxItem
                    {
                        Content = entry.PluginName + " - " + name,
                        Tag = $"plugin:{entry.PluginId}:{entry.ProviderId}"
                    });
                }
            }
            finally
            {
                _suppressOcrEngineConsent = previousSuppress;
            }
        }

        /// <summary>下载 RapidOCR 的 small 档（默认只随包 tiny）。</summary>
        internal void OcrSmallTierCancel_Click(object sender, RoutedEventArgs e)
        {
            _rapidSmallCts?.Cancel();
        }

        internal async void OcrSmallTierDownload_Click(object sender, RoutedEventArgs e)
        {
            if (_rapidSmallCts != null) return;
            var button = OcrTab?.OcrSmallTierDownloadButton;
            var cancelButton = OcrTab?.OcrSmallTierCancelButton;
            var progressText = OcrTab?.OcrSmallTierProgressText;
            if (button == null) return;

            _rapidSmallCts = new System.Threading.CancellationTokenSource();
            button.Visibility = Visibility.Collapsed;
            button.IsEnabled = false;
            if (cancelButton != null)
            {
                cancelButton.IsEnabled = true;
                cancelButton.Visibility = Visibility.Visible;
            }
            if (OcrEngineComboBox != null) OcrEngineComboBox.IsEnabled = false;
            if (progressText != null)
            {
                if (TryFindResource("BrandBlue") is System.Windows.Media.Brush brandBrush)
                {
                    progressText.Foreground = brandBrush;
                }
                progressText.Visibility = Visibility.Visible;
                progressText.Text = Localization.IsEnglish ? "Downloading…" : "正在下载…";
            }

            try
            {
                var progress = new Progress<double>(p =>
                {
                    if (progressText != null)
                    {
                        progressText.Text = Localization.IsEnglish ? $"Downloading… {p:P0}" : $"正在下载… {p:P0}";
                    }
                });

                await RapidTierInstaller.InstallAsync("PP-OCRv6_small", progress, _rapidSmallCts.Token);

                if (progressText != null)
                {
                    progressText.Text = Localization.IsEnglish ? "Installed" : "已安装";
                }

                // 装好后刷新可用性（small 项变为可选），并让引擎按新档位重载。
                OcrHelper.StartInitialize();
            }
            catch (OperationCanceledException)
            {
                if (progressText != null)
                {
                    progressText.Text = Localization.IsEnglish ? "Cancelled" : "已取消";
                }
            }
            catch (Exception ex)
            {
                if (progressText != null)
                {
                    progressText.Text = Localization.IsEnglish ? "Download failed" : "下载失败";
                }
                try { DiagLog.Error("OcrTier", ex.Message, ex); } catch { }
                if (IsVisible)
                {
                    ModernDialog.Show(
                        Localization.IsEnglish ? "Failed to download the model." : "模型下载失败。",
                        Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
                }
            }
            finally
            {
                _rapidSmallCts.Dispose();
                _rapidSmallCts = null;
                if (progressText != null && TryFindResource("TextSecondary") is System.Windows.Media.Brush secBrush)
                {
                    progressText.Foreground = secBrush;
                }
                if (cancelButton != null) cancelButton.Visibility = Visibility.Collapsed;
                if (OcrEngineComboBox != null) OcrEngineComboBox.IsEnabled = true;
                if (IsLoaded) RefreshOcrCapabilityUi();
            }
        }

        private static void SelectComboItemByTag(System.Windows.Controls.ComboBox combo, string tag)
        {
            foreach (ComboBoxItem item in combo.Items)
            {
                if (string.Equals(item.Tag?.ToString(), tag, StringComparison.OrdinalIgnoreCase))
                {
                    combo.SelectedItem = item;
                    return;
                }
            }
        }

        private async Task<bool> EnsurePaddleRuntimeAsync(string model, string source, bool prompt)
        {
            _paddleInstallCancelled = false;
            if (PaddleRuntimeManager.IsInstalledFor(model)) return true;
            // 已有下载在跑时不要再开一路（否则会覆盖 _paddleInstallCts）
            if (_paddleInstallCts != null) return false;

            string resolvedSource = ConfigManager.NormalizePaddleDownloadSource(source);
            if (prompt)
            {
                PaddleRuntimeState actionState = GetPaddleRuntimeState(model);
                PaddleSourcePicker picker = BuildPaddleSourcePicker(resolvedSource);
                // 运行库已装、只是缺这个模型时，文案应说"下载所选模型"，而不是"修复运行库"
                bool modelOnly = actionState == PaddleRuntimeState.Incomplete;
                MessageBoxResult result = ModernDialog.Show(
                    modelOnly ? Localization.PaddleModelOnlyPrompt : Localization.PaddleInstallPrompt,
                    modelOnly ? Localization.PaddleModelOnlyTitle : Localization.PaddleInstallTitle,
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question,
                    owner: this,
                    confirmLabel: GetPaddleActionLabel(actionState),
                    cancelLabel: Localization.BtnCancel,
                    customContent: picker.Content);
                if (result != MessageBoxResult.Yes)
                {
                    // 用户在下载提示里选择「取消」：与中断下载同义，不应再提示保存失败
                    _paddleInstallCancelled = true;
                    return false;
                }

                // 下载源用于本次下载；只有勾选“记住此选择”才写回配置
                resolvedSource = ConfigManager.NormalizePaddleDownloadSource(picker.SelectedSource);
                if (picker.RememberChoice)
                {
                    ConfigManager.Current.PaddleDownloadSource = resolvedSource;
                    ConfigManager.Save();
                    SelectComboItemByTag(PaddleDownloadSourceComboBox, resolvedSource);
                    UpdatePaddleRuntimeUi();
                }
            }

            source = resolvedSource;

            _paddleInstallCts = new CancellationTokenSource();
            UpdatePaddleRuntimeUi();
            PaddleDownloadProgressBar.Visibility = Visibility.Visible;
            PaddleInstallProgressText.Visibility = Visibility.Visible;
            PaddleInstallProgressText.Text = PaddleRuntimeManager.GetSourceName(source, Localization.IsEnglish);

            var progress = new Progress<PaddleInstallProgress>(item =>
            {
                if (!string.IsNullOrEmpty(item.Message)) PaddleInstallProgressText.Text = item.Message;
                if (item.Percent.HasValue)
                {
                    PaddleDownloadProgressBar.Value = item.Percent.Value;
                    PaddleInstallProgressText.Text = Localization.UpdateProgressPercent((int)item.Percent.Value);
                }
            });

            try
            {
                await OcrHelper.WaitForInferenceIdleAsync();
                await OcrHelper.UnloadPaddleAsync();
                await PaddleRuntimeManager.InstallAsync(source, model, progress, _paddleInstallCts.Token);
                // 安装成功后立即刷新能力 UI（含模型规格下拉可用性与各模型安装状态），而不是只刷新状态行
                UpdateOcrModelDisplay();
                ModernDialog.Show(Localization.PaddleReady, Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                return true;
            }
            catch (OperationCanceledException)
            {
                _paddleInstallCancelled = true;
                ModernDialog.Show(Localization.PaddleDownloadCancelled, Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
                return false;
            }
            catch (Exception ex)
            {
                ModernDialog.Show(Localization.PaddleDownloadFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
                return false;
            }
            finally
            {
                _paddleInstallCts.Dispose();
                _paddleInstallCts = null;
                PaddleDownloadProgressBar.Visibility = Visibility.Collapsed;
                PaddleInstallProgressText.Visibility = Visibility.Collapsed;
                PaddleDownloadProgressBar.Value = 0;
                UpdateOcrModelDisplay();
            }
        }

        internal async void PaddleTierDownload_Click(object sender, RoutedEventArgs e)
        {
            string tier = GetSelectedOcrModel();
            string source = (PaddleDownloadSourceComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            if (!await EnsurePaddleRuntimeAsync(tier, source, prompt: false))
            {
                ShowStatusError(Localization.MsgSettingsSaveFailed);
                return;
            }
            RefreshOcrCapabilityUi();
        }
        internal async void PaddleInstallButton_Click(object sender, RoutedEventArgs e)
        {
            string model = GetSelectedOcrModel();
            string source = (PaddleDownloadSourceComboBox.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "auto";
            // 不再弹“下载源/确认”弹窗：用户在档位里选好后点这个按钮就是明确的下载意图，
            // 直接走配置里的下载源，进度显示在行内；失败才弹错误。
            if (await EnsurePaddleRuntimeAsync(model, source, prompt: false))
            {
                // 安装成功后立刻把「PaddleOCR + 所选模型」落盘，避免重开设置又退回 RapidOCR
                MarkDirty();
            }
            else
            {
                RestoreOcrEngineSelectionFromConfig();
                if (!_paddleInstallCancelled) ShowStatusError(Localization.MsgSettingsSaveFailed);
            }
        }

        internal async void PaddleRemoveButton_Click(object sender, RoutedEventArgs e)
        {
            MessageBoxResult result = ModernDialog.Show(
                Localization.PaddleRemovePrompt,
                Localization.PaddleRemoveTitle,
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning,
                owner: this,
                confirmLabel: Localization.BtnRemovePaddle,
                cancelLabel: Localization.BtnCancel);
            if (result != MessageBoxResult.Yes) return;

            try
            {
                await OcrHelper.WaitForInferenceIdleAsync();
                await OcrHelper.UnloadPaddleAsync();
                if (!PaddleRuntimeManager.TryRemove(out string error))
                {
                    ModernDialog.Show(Localization.PaddleDownloadFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: error);
                    return;
                }

                UpdateOcrModelDisplay();
                // 运行库已删除：若配置里仍是 PaddleOCR，回落 RapidOCR，避免下一次识别因缺少运行库直接失败
                if (string.Equals(ConfigManager.NormalizeOcrEngine(ConfigManager.Current.OcrEngine), "PaddleOCR", StringComparison.OrdinalIgnoreCase))
                {
                    ConfigManager.Current.OcrEngine = "RapidOCR";
                    ConfigManager.Save();
                    SelectComboItemByTag(OcrEngineComboBox, "RapidOCR");
                    UpdateOcrModelDisplay();
                }
                ModernDialog.Show(Localization.PaddleRemoved, Localization.TitleInfo, MessageBoxButton.OK, MessageBoxImage.Information, owner: this);
            }
            catch (Exception ex)
            {
                // 事件级 async void 兜底：异常记录并提示，避免进程级未处理异常或界面卡在“移除中”。
                try { DiagLog.Error("Settings", "Paddle remove failed", ex); } catch { }
                ModernDialog.Show(Localization.MsgSettingsSaveFailed, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error, owner: this, details: ex.Message);
            }
        }

        internal void PaddleCancelButton_Click(object sender, RoutedEventArgs e)
        {
            _paddleInstallCts?.Cancel();
        }

        /// <summary>
        /// 旧「Paddle 版」升级迁移：用户在启动提示里选择“下载 PaddleOCR”后，
        /// 设置页一打开就自动下载运行库；成功后把引擎恢复成用户原本的 PaddleOCR 偏好，
        /// 这样老用户不会被“静默换成 RapidOCR”弄丢自己的选择。
        /// </summary>
        internal async Task RunPendingPaddleRestoreAsync()
        {
            if (!LegacyOcrMigration.TakePaddleRestoreRequest()) return;

            string model = GetSelectedOcrModel();
            string source = ConfigManager.Current.PaddleDownloadSource;
            if (!await EnsurePaddleRuntimeAsync(model, source, prompt: false)) return;

            if (ConfigManager.Current.PaddleRestorePending)
            {
                ConfigManager.Current.PaddleRestorePending = false;
                ConfigManager.Current.OcrEngine = "PaddleOCR";
                ConfigManager.Save();
                SelectComboItemByTag(OcrEngineComboBox, "PaddleOCR");
                UpdateOcrModelDisplay();
                RefreshOcrCapabilityUi();
            }
        }

        internal void LanguageComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            // 仅记录待保存，点击“保存”后再切换语言并刷新界面
            if (_isInitializing) return;
            MarkDirty();
        }

        public void SelectTab(string tabName)
        {
            if (_isDownloading) return;

            string normalizedTab = NormalizeTab(tabName);
            _currentActiveTab = normalizedTab;

            bool isPreferencesTab = normalizedTab is "general" or "hotkeys" or "capture" or "ocr";
            if (PanelPreferences != null) PanelPreferences.Visibility = Visibility.Visible;
            if (GeneralTab != null) GeneralTab.Visibility = normalizedTab == "general" ? Visibility.Visible : Visibility.Collapsed;
            if (HotkeysTab != null) HotkeysTab.Visibility = normalizedTab == "hotkeys" ? Visibility.Visible : Visibility.Collapsed;
            if (CaptureTab != null) CaptureTab.Visibility = normalizedTab == "capture" ? Visibility.Visible : Visibility.Collapsed;
            if (OcrTab != null) OcrTab.Visibility = normalizedTab == "ocr" ? Visibility.Visible : Visibility.Collapsed;
            if (PluginsTab != null) PluginsTab.Visibility = normalizedTab == "plugins" ? Visibility.Visible : Visibility.Collapsed;
            if (AboutTab != null) AboutTab.Visibility = normalizedTab == "about" ? Visibility.Visible : Visibility.Collapsed;
            // 更新 UI 已并入「关于」页的更新卡，不再有独立的 PanelUpdates 页

            UIElement? activePanel = normalizedTab switch
            {
                "general" => GeneralTab,
                "hotkeys" => HotkeysTab,
                "capture" => CaptureTab,
                "ocr" => OcrTab,
                "plugins" => PluginsTab,
                "about" => AboutTab,
                _ => null
            };

            // 页面切换：只对“真正被切换的那一层”做单层入场（120 ms / 8 px / 0.85→1）。
            // 旧面板直接消失、不做淡出：两层文字交叠会产生双影，比硬切更难读。
            // 侧边栏选中态不参与动画——它是“我刚点了哪里”的定位锚点，必须瞬时。
            if (activePanel is FrameworkElement activeFe &&
                _lastEntrancePanel != null &&
                !ReferenceEquals(activeFe, _lastEntrancePanel))
            {
                Motion.Entrance(activeFe);
            }
            _lastEntrancePanel = activePanel as FrameworkElement;

            if (RadioGeneral != null) RadioGeneral.IsChecked = normalizedTab == "general";
            if (RadioHotkeys != null) RadioHotkeys.IsChecked = normalizedTab == "hotkeys";
            if (RadioCapture != null) RadioCapture.IsChecked = normalizedTab == "capture";
            if (RadioOcr != null) RadioOcr.IsChecked = normalizedTab == "ocr";
            if (RadioPlugins != null) RadioPlugins.IsChecked = normalizedTab == "plugins";
            if (RadioAbout != null) RadioAbout.IsChecked = normalizedTab == "about";

            if (normalizedTab is "general" or "capture") UpdatePluginDependentUI();
            if (normalizedTab == "hotkeys") RefreshPluginHotkeysInHotkeysTab();
            if (normalizedTab == "plugins") RefreshPluginsList();

            if (normalizedTab == "about")
            {
                PopulateDiagnostics();
                // 先用缓存秒显，必要时后台拉一次，避免“更新日志”必须先手点“检查更新”
                _ = EnsureReleaseInfoAsync(force: false);
            }
            if (normalizedTab == "ocr")
            {
                RefreshOcrCapabilityUi();
                // 迁移提示里已点「下载 PaddleOCR」但设置窗已经开着时，OpenSettings 复用旧窗口、不会再触发
                // Window_Loaded，所以这里补一次消费（TakePaddleRestoreRequest 只生效一次，不会重复下载）。
                if (!_isInitializing) _ = RunPendingPaddleRestoreAsync();
            }

            if (SettingsFooterBar != null)
                SettingsFooterBar.Visibility = isPreferencesTab ? Visibility.Visible : Visibility.Collapsed;

            ShowActivePreferencesPanel();

            // 页面切换后延迟到布局完成再应用硬编码文案映射：同步执行时新建页面的
            // ScrollViewer 内容可能还没进入可视树，导致英文界面残留中文。
            Dispatcher.BeginInvoke(new Action(ApplyHardcodedLocalization), System.Windows.Threading.DispatcherPriority.Loaded);
        }

        private void ShowActivePreferencesPanel()
        {
            string normalizedTab = NormalizeTab(_currentActiveTab);

            if (GeneralTab != null) GeneralTab.Visibility = normalizedTab == "general" ? Visibility.Visible : Visibility.Collapsed;
            if (HotkeysTab != null) HotkeysTab.Visibility = normalizedTab == "hotkeys" ? Visibility.Visible : Visibility.Collapsed;
            if (CaptureTab != null) CaptureTab.Visibility = normalizedTab == "capture" ? Visibility.Visible : Visibility.Collapsed;
            if (OcrTab != null) OcrTab.Visibility = normalizedTab == "ocr" ? Visibility.Visible : Visibility.Collapsed;
        }

        public void SetReleaseInfo(GitHubRelease releaseInfo)
        {
            _releaseInfo = releaseInfo;
            // 「更新」页已并入「关于」，不能再以已移除的 updates 标签作为刷新条件。
            try { DisplayReleaseInfo(_releaseInfo); } catch { }
        }

        private void Sidebar_Click(object sender, RoutedEventArgs e)
        {
            if (_isDownloading)
            {
                if (_currentActiveTab == "general") RadioGeneral.IsChecked = true;
                else if (_currentActiveTab == "hotkeys") RadioHotkeys.IsChecked = true;
                else if (_currentActiveTab == "capture") RadioCapture.IsChecked = true;
                else if (_currentActiveTab == "ocr") RadioOcr.IsChecked = true;
                else if (_currentActiveTab == "plugins") RadioPlugins.IsChecked = true;
                else if (_currentActiveTab == "about") RadioAbout.IsChecked = true;
                return;
            }

            if (sender is System.Windows.Controls.RadioButton rb && rb.Tag != null)
            {
                SelectTab(rb.Tag.ToString() ?? "general");
            }
        }

    }
}
