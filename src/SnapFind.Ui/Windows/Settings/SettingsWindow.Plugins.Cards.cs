using System;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Application = System.Windows.Application;

namespace SnapFind
{
    /// <summary>
    /// 插件卡片与插件热键面板的构建（纯 UI 组装，无业务状态）。
    /// 从 SettingsWindow.Plugins.cs 拆出：那个文件已超过 1500 行上限。
    /// </summary>
    public partial class SettingsWindow
    {
        private FrameworkElement BuildPluginHotkeysPanel(PluginInfo plugin, System.Windows.Media.Brush textMain, System.Windows.Media.Brush textSub)
        {
            // 插件声明 hotkeysInSettings 时，卡片不再平铺热键行：热键改键由插件自己的设置弹窗负责，
            // 这里只留一行摘要，避免用户说的「快捷键整块堆在卡片里」。
            if (plugin.HotkeysInSettings)
            {
                var summary = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
                summary.Children.Add(new TextBlock
                {
                    Text = Localization.IsEnglish
                        ? $"Hotkeys: {plugin.Hotkeys.Count} · change them in Settings"
                        : $"快捷键 {plugin.Hotkeys.Count} 个 · 在「设置」里修改",
                    FontSize = 11.5,
                    Foreground = textSub,
                    VerticalAlignment = VerticalAlignment.Center
                });
                return summary;
            }

            var panel = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(new TextBlock
            {
                Text = Localization.PluginHotkeysLabel,
                FontWeight = FontWeights.SemiBold,
                FontSize = 12.5,
                Foreground = textMain,
                Margin = new Thickness(0, 0, 0, 6)
            });

            foreach (PluginHotkeyInfo hotkey in plugin.Hotkeys)
            {
                var row = new Grid { Margin = new Thickness(0, 0, 0, 4) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var left = new StackPanel
                {
                    Orientation = System.Windows.Controls.Orientation.Horizontal,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                };

                if (!string.IsNullOrWhiteSpace(hotkey.Description))
                {
                    left.Children.Add(new TextBlock
                    {
                        Text = hotkey.Description,
                        FontSize = 11.5,
                        Foreground = textSub,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 8, 0)
                    });
                }

                var capsule = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(8, 3, 8, 3),
                    BorderThickness = new Thickness(1),
                    Child = new TextBlock
                    {
                        Text = string.IsNullOrWhiteSpace(hotkey.Gesture)
                            ? Localization.NoHotkey
                            : hotkey.Gesture.Replace(",", " + "),
                        FontSize = 11
                    }
                };
                // 颜色全部走 DynamicResource，跟随宿主主题（浅色/深色/英文）切换，不再写死。
                capsule.SetResourceReference(Border.BackgroundProperty, "InputBg");
                capsule.SetResourceReference(Border.BorderBrushProperty, "BorderLight");
                ((TextBlock)capsule.Child).SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");
                left.Children.Add(capsule);

                if (!hotkey.IsRegistered)
                {
                    var conflict = new TextBlock
                    {
                        Text = Localization.PluginHotkeyConflict,
                        FontSize = 11,
                        VerticalAlignment = System.Windows.VerticalAlignment.Center,
                        Margin = new Thickness(8, 0, 0, 0)
                    };
                    conflict.SetResourceReference(TextBlock.ForegroundProperty, "WarningInk");
                    left.Children.Add(conflict);
                }

                Grid.SetColumn(left, 0);
                row.Children.Add(left);

                var rebind = new System.Windows.Controls.Button
                {
                    Content = Localization.BtnRebindHotkey,
                    Style = _styleModernButton,
                    Height = 24,
                    Padding = new Thickness(10, 0, 10, 0),
                    FontSize = 11.5,
                    Margin = new Thickness(8, 0, 0, 0)
                };
                rebind.Click += (_, _) => RebindPluginHotkey(plugin, hotkey);
                Grid.SetColumn(rebind, 1);
                row.Children.Add(rebind);

                panel.Children.Add(row);
            }

            return panel;
        }

        private FrameworkElement BuildPluginCard(PluginInfo plugin)
        {
            var textMain = ResBrush("TextMain", 0x0F, 0x17, 0x2A);
            var textSub = ResBrush("TextSecondary", 0x47, 0x55, 0x69);
            var mute = ResBrush("TextMuted", 0x64, 0x74, 0x8B);
            var line = ResBrush("BorderLight", 0xE2, 0xE8, 0xF0);
            var blue = ResBrush("BrandBlue", 0x00, 0x67, 0xC0);
            var green = ResBrush("SuccessGreen", 0x0F, 0x6B, 0x3F);

            var card = new Border
            {
                Background = ResBrush("CardBg", 0xFF, 0xFF, 0xFF),
                BorderBrush = line,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(20, 16, 20, 16),
                Margin = new Thickness(0, 0, 0, 12)
            };

            var mainStack = new StackPanel();

            // 顶部：图标 + 名称/元信息 + 状态与开关
            var topGrid = new Grid();
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var leftPanel = new DockPanel { LastChildFill = true };

            var iconBorder = new Border
            {
                Width = 40,
                Height = 40,
                CornerRadius = new CornerRadius(10),
                Background = plugin.IsActive ? ResBrush("BrandBlueSoft", 0xED, 0xF5, 0xFC) : ResBrush("SubtleNoteBg", 0xF1, 0xF5, 0xF9),
                BorderBrush = plugin.IsActive ? ResBrush("BrandBlueBorder", 0xB9, 0xD9, 0xF3) : line,
                BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 2, 14, 0),
                VerticalAlignment = System.Windows.VerticalAlignment.Top
            };
            DockPanel.SetDock(iconBorder, System.Windows.Controls.Dock.Left);

            iconBorder.Child = new LucideIcon
            {
                Data = ResolvePluginIconGeometry(plugin.Icon),
                Stroke = plugin.IsActive ? blue : mute,
                StrokeThickness = 1.8,
                Width = 20,
                Height = 20,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Center,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            };
            leftPanel.Children.Add(iconBorder);

            var infoStack = new StackPanel { VerticalAlignment = System.Windows.VerticalAlignment.Center };
            string? pendingVer = PendingPluginUpdateStore.GetPendingVersion(GetPluginsDirectory(), plugin.Location, plugin.Id);

            var titleRow = new WrapPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
            titleRow.Children.Add(new TextBlock
            {
                Text = string.IsNullOrWhiteSpace(plugin.Name) ? plugin.Id : plugin.Name,
                FontWeight = FontWeights.SemiBold,
                FontSize = 14.5,
                Foreground = textMain,
                TextTrimming = System.Windows.TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            });

            if (!string.IsNullOrWhiteSpace(pendingVer))
            {
                var pendingBadge = new Border
                {
                    CornerRadius = new CornerRadius(5),
                    Padding = new Thickness(7, 2, 7, 2),
                    Margin = new Thickness(8, 0, 0, 0),
                    BorderThickness = new Thickness(1),
                    Background = ResBrush("SubtleNoteBg", 0xF1, 0xF5, 0xF9),
                    BorderBrush = line,
                    VerticalAlignment = VerticalAlignment.Center
                };
                var pendingText = new TextBlock
                {
                    Text = Localization.IsEnglish
                        ? $"Restart to apply (v{pendingVer})"
                        : $"待重启生效 (v{pendingVer})",
                    FontSize = 11,
                    FontWeight = FontWeights.SemiBold
                };
                pendingText.SetResourceReference(TextBlock.ForegroundProperty, "WarningInk");
                pendingBadge.Child = pendingText;
                titleRow.Children.Add(pendingBadge);
            }

            infoStack.Children.Add(titleRow);

            string meta = "v" + plugin.Version;
            if (!string.IsNullOrWhiteSpace(plugin.Author))
            {
                meta += " · " + plugin.Author;
            }
            if (!string.IsNullOrWhiteSpace(plugin.TypeName))
            {
                meta += " · " + plugin.TypeName;
            }
            infoStack.Children.Add(new TextBlock
            {
                Text = meta,
                FontSize = 12,
                Foreground = mute,
                Margin = new Thickness(0, 3, 0, 0),
                TextTrimming = System.Windows.TextTrimming.CharacterEllipsis
            });

            leftPanel.Children.Add(infoStack);
            Grid.SetColumn(leftPanel, 0);
            topGrid.Children.Add(leftPanel);

            var actionsPanel = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0)
            };

            if (!string.IsNullOrWhiteSpace(pendingVer))
            {
                var restartQuickBtn = new System.Windows.Controls.Button
                {
                    Content = Localization.IsEnglish ? "Restart now" : "立即重启",
                    Style = _styleModernButton,
                    Height = 26,
                    Padding = new Thickness(10, 0, 10, 0),
                    FontSize = 11.5,
                    Margin = new Thickness(0, 0, 10, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                restartQuickBtn.Click += (_, _) => RestartApplicationNow();
                actionsPanel.Children.Add(restartQuickBtn);
            }

            var stateText = new TextBlock
            {
                Text = plugin.IsActive ? (Localization.IsEnglish ? "Enabled" : "已启用") : (Localization.IsEnglish ? "Disabled" : "已停用"),
                FontWeight = FontWeights.SemiBold,
                FontSize = 12,
                Foreground = plugin.IsActive ? green : mute,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 10, 0)
            };
            actionsPanel.Children.Add(stateText);

            var switchToggle = new System.Windows.Controls.CheckBox
            {
                IsChecked = plugin.IsActive,
                Style = TryFindResource("FluentSwitchStyle") as Style,
                VerticalAlignment = System.Windows.VerticalAlignment.Center,
                ToolTip = Localization.TipPluginToggle(plugin.IsActive)
            };

            FrameworkElement? pluginSettingsSection = null;

            // 卡片内所有“随启用状态变化”的元素都就地更新，不重建列表：
            // 重建会让整块列表闪一下，也会打断 FluentSwitchStyle 的 160 ms 滑块位移。
            System.Windows.Controls.Button? footerSettingsBtn = null;

            void ApplyState(bool active)
            {
                iconBorder.Background = active
                    ? ResBrush("BrandBlueSoft", 0xED, 0xF5, 0xFC)
                    : ResBrush("SubtleNoteBg", 0xF1, 0xF5, 0xF9);
                iconBorder.BorderBrush = active
                    ? ResBrush("BrandBlueBorder", 0xB9, 0xD9, 0xF3)
                    : line;
                if (iconBorder.Child is LucideIcon icon)
                {
                    icon.Stroke = active ? blue : mute;
                }
                stateText.Text = active
                    ? (Localization.IsEnglish ? "Enabled" : "已启用")
                    : (Localization.IsEnglish ? "Disabled" : "已停用");
                stateText.Foreground = active ? green : mute;
                switchToggle.ToolTip = Localization.TipPluginToggle(active);
                if (footerSettingsBtn != null)
                {
                    footerSettingsBtn.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                }
            }

            switchToggle.Click += (s, ev) =>
            {
                bool active = switchToggle.IsChecked == true;
                try
                {
                    PluginManager.SetPluginActive(plugin.Id, active);
                    EnsurePluginOcrEngineItems();
                    // 插件启停只重注册插件热键，不动 SnapFind 核心热键。
                    try { HostActions.Current?.ReRegisterPluginHotkeys(); } catch { }
                    ApplyState(active);
                    if (pluginSettingsSection != null)
                    {
                        pluginSettingsSection.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
                    }
                    RefreshPluginsSummary();
                    if (!active)
                    {
                        Dispatcher.BeginInvoke(new Action(() => _ = Task.Run(OcrHelper.TrimNow)), System.Windows.Threading.DispatcherPriority.Background);
                    }
                }
                catch (Exception ex)
                {
                    // 激活/停用失败：回滚开关与视觉状态，避免 UI 显示已启用但实际未激活。
                    switchToggle.IsChecked = !active;
                    ApplyState(!active);
                    if (pluginSettingsSection != null)
                    {
                        pluginSettingsSection.Visibility = !active ? Visibility.Visible : Visibility.Collapsed;
                    }
                    ModernDialog.Show(Localization.PluginsToggleFailed, Localization.TitleWarning,
                        MessageBoxButton.OK, MessageBoxImage.Warning, owner: this, details: ex.Message);
                }
            };
            actionsPanel.Children.Add(switchToggle);

            Grid.SetColumn(actionsPanel, 1);
            topGrid.Children.Add(actionsPanel);
            mainStack.Children.Add(topGrid);

            // 描述与能力标签
            if (!string.IsNullOrWhiteSpace(plugin.Description))
            {
                mainStack.Children.Add(new TextBlock
                {
                    Text = plugin.Description,
                    FontSize = 12,
                    Foreground = textSub,
                    Margin = new Thickness(0, 10, 0, 0),
                    TextWrapping = System.Windows.TextWrapping.Wrap,
                    LineHeight = 18
                });
            }

            // 能力接口名（text-transform 等）属于内部术语，不展示给用户；诊断报告里仍可查到。

            // 权限是"用户信任依据"，必须保留：插件与宿主同进程完全信任运行，启用前要让用户看到它会碰什么。
            if (plugin.Permissions != null && plugin.Permissions.Count > 0)
            {
                mainStack.Children.Add(new TextBlock
                {
                    Text = Localization.PluginPermissionsLabel + string.Join(" · ",
                        plugin.Permissions.Select(Localization.PluginPermissionName)),
                    FontSize = 11.5,
                    Foreground = mute,
                    Margin = new Thickness(0, 6, 0, 0),
                    TextWrapping = System.Windows.TextWrapping.Wrap
                });
            }

            // 多热键：每个声明一行，支持重绑与冲突提示。
            // 插件声明 hotkeysInSettings 时，卡片不再出现任何热键摘要——热键全部收进插件自己的设置弹窗，
            // 卡片只保留「描述 + 权限」两行。
            if (!plugin.HotkeysInSettings && plugin.Hotkeys != null && plugin.Hotkeys.Count > 0)
            {
                mainStack.Children.Add(BuildPluginHotkeysPanel(plugin, textMain, textSub));
            }

            // 插件自定义设置区块：仅当插件没有自带设置弹窗时才内联到卡片正文，
            // 有设置弹窗的插件把入口放到下面操作栏（和「目录 / 删除」并排）。
            try
            {
                FrameworkElement? section = PluginManager.PluginHasSettingsDialog(plugin.Id)
                    ? null
                    : PluginManager.CreateSettingsSection(plugin.Id);
                if (section != null)
                {
                    // 不再套 Expander：插件设置区块本身就是一张紧凑卡片 + 一个「打开设置」按钮，
                    // 外面再套一层"点击展开"的折叠条等于让用户点两次，而且折叠条只有一个箭头时很难看。
                    // 现在直接把插件给的区块放进卡片，入口统一是按钮。
                    section.Margin = new Thickness(0, 12, 0, 0);
                    section.Visibility = plugin.IsActive ? Visibility.Visible : Visibility.Collapsed;
                    pluginSettingsSection = section;
                    mainStack.Children.Add(section);
                }
            }
            catch (Exception ex)
            {
                try { DiagLog.Warn("Plugin", "settings section failed: " + ex.Message); } catch { }
            }

            // 分隔线 + 操作栏：给卡片一个视觉收口，避免按钮"漂"在空白里
            var footerRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            footerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            footerRow.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var footerLine = new Border
            {
                Height = 1,
                Background = TryFindResource("BorderSubLight") as System.Windows.Media.Brush ?? line
            };
            Grid.SetRow(footerLine, 0);
            footerRow.Children.Add(footerLine);

            var buttonRow = new StackPanel
            {
                Orientation = System.Windows.Controls.Orientation.Horizontal,
                HorizontalAlignment = System.Windows.HorizontalAlignment.Right,
                Margin = new Thickness(0, 10, 0, 0)
            };
            Grid.SetRow(buttonRow, 1);
            footerRow.Children.Add(buttonRow);

            // 「设置」进操作栏：插件自带设置弹窗时，入口和「目录 / 删除」并排，
            // 不再在卡片正文里单独漂一个按钮，也不再有那个点了没反应的「测试」。
            if (!string.IsNullOrEmpty(plugin.Id) && PluginManager.PluginHasSettingsDialog(plugin.Id))
            {
                footerSettingsBtn = new System.Windows.Controls.Button
                {
                    Visibility = plugin.IsActive ? Visibility.Visible : Visibility.Collapsed,
                    Style = _stylePrimaryButton,
                    Padding = new Thickness(12, 0, 12, 0),
                    Height = 28,
                    Margin = new Thickness(0, 0, 8, 0),
                    ToolTip = Localization.IsEnglish ? "Open the plugin's settings" : "打开插件设置"
                };
                var settingsPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
                settingsPanel.Children.Add(CreatePluginActionIcon("GeoSettings", System.Windows.Media.Brushes.White));
                settingsPanel.Children.Add(new TextBlock
                {
                    Text = Localization.IsEnglish ? "Settings" : "设置",
                    FontSize = 12,
                    VerticalAlignment = System.Windows.VerticalAlignment.Center
                });
                footerSettingsBtn.Content = settingsPanel;
                footerSettingsBtn.Click += (s, ev) => PluginManager.ShowPluginSettingsDialog(plugin.Id);
                buttonRow.Children.Add(footerSettingsBtn);
            }

            var openFolderBtn = new System.Windows.Controls.Button
            {
                Style = _styleModernButton,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 28,
                Margin = new Thickness(0, 0, 8, 0),
                ToolTip = Localization.TipPluginOpenFolder
            };
            var folderPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
            folderPanel.Children.Add(CreatePluginActionIcon("GeoFolder", textSub));
            folderPanel.Children.Add(new TextBlock
            {
                Text = Localization.IsEnglish ? "Folder" : "目录",
                FontSize = 12,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            });
            openFolderBtn.Content = folderPanel;
            openFolderBtn.Click += (s, ev) =>
            {
                try
                {
                    string target = Directory.Exists(plugin.Location) ? plugin.Location : (Path.GetDirectoryName(plugin.Location) ?? GetPluginsDirectory());
                    if (!Directory.Exists(target)) target = GetPluginsDirectory();
                    Process.Start(new ProcessStartInfo { FileName = target, UseShellExecute = true });
                }
                catch { }
            };
            buttonRow.Children.Add(openFolderBtn);

            var deleteBtn = new System.Windows.Controls.Button
            {
                Style = _styleDangerButton,
                Padding = new Thickness(10, 0, 10, 0),
                Height = 28,
                ToolTip = Localization.TipPluginDelete
            };
            var delPanel = new StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal, VerticalAlignment = System.Windows.VerticalAlignment.Center };
            delPanel.Children.Add(CreatePluginActionIcon("GeoTrash", ResBrush("ThemeDanger", 0xC4, 0x2B, 0x1C)));
            delPanel.Children.Add(new TextBlock
            {
                Text = Localization.BtnDeletePlugin,
                FontSize = 12,
                VerticalAlignment = System.Windows.VerticalAlignment.Center
            });
            deleteBtn.Content = delPanel;
            deleteBtn.Click += (s, ev) =>
            {
                string displayName = string.IsNullOrWhiteSpace(plugin.Name) ? plugin.Id : plugin.Name;
                var confirm = ModernDialog.Show(
                    Localization.MsgConfirmDeletePlugin(displayName),
                    Localization.TitleDeletePlugin(displayName),
                    MessageBoxButton.OKCancel,
                    MessageBoxImage.Warning,
                    confirmLabel: Localization.BtnDeletePluginConfirm,
                    cancelLabel: Localization.BtnCancel,
                    primaryLast: true,
                    destructiveConfirm: true);
                if (confirm == MessageBoxResult.OK)
                {
                    var (ok, msg) = PluginManager.DeletePlugin(plugin.Id);
                    RefreshPluginsList();
                    if (!ok && !string.IsNullOrEmpty(msg))
                    {
                        ModernDialog.Show(msg, Localization.TitleError, MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            };
            buttonRow.Children.Add(deleteBtn);

            mainStack.Children.Add(footerRow);
            card.Child = mainStack;
            return card;
        }

        /// <summary>
        /// 解析插件声明的图标：优先匹配宿主内置 <c>Geo*</c> 资源键，其次按 SVG Path Data 解析；
        /// 未声明或解析失败时统一回退默认图标 <c>GeoPlug</c>。
        /// </summary>
        internal static Geometry ResolvePluginIconGeometry(string? iconSpec)
        {
            if (!string.IsNullOrWhiteSpace(iconSpec))
            {
                string spec = iconSpec.Trim();
                if (spec.StartsWith("Geo", StringComparison.Ordinal))
                {
                    if (Application.Current?.TryFindResource(spec) is Geometry resGeo)
                    {
                        return resGeo;
                    }
                }
                else
                {
                    try
                    {
                        var parsed = Geometry.Parse(spec);
                        if (parsed.CanFreeze) parsed.Freeze();
                        return parsed;
                    }
                    catch
                    {
                        // 非法路径忽略并回退默认图标。
                    }
                }
            }

            return (Application.Current?.TryFindResource("GeoPlug") as Geometry) ?? Geometry.Empty;
        }
    }
}
