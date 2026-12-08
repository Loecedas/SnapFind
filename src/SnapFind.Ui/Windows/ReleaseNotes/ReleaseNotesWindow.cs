using System;
using System.Windows;
using System.Windows.Controls;
using Button = System.Windows.Controls.Button;
using Panel = System.Windows.Controls.Panel;

namespace SnapFind
{
    /// <summary>
    /// 更新日志弹窗。
    ///
    /// 外壳（44px 标题栏、滚动正文、外框、拖动与 Esc/关闭动效）全部来自
    /// <see cref="FluentDialogWindow"/>；这里只负责渲染 markdown 正文和
    /// 「打开发布页」这个真正的操作。
    /// </summary>
    internal sealed class ReleaseNotesWindow : FluentDialogWindow
    {
        private readonly Panel _bodyHost;
        private readonly Button? _openReleaseButton;

        public ReleaseNotesWindow(string tagName, string? releaseUrl, string markdown, bool isEnglish, string? customTitle = null)
            : base(customTitle ?? (isEnglish
                ? $"{tagName} release notes"
                : $"{tagName} 更新日志"), isEnglish)
        {
            // 正文由调用方填充（复用关于页同一套 markdown 渲染）
            var body = new StackPanel();
            DialogBody = body;
            _bodyHost = body;
            SettingsWindow.RenderChangelog(_bodyHost, markdown);

            if (!string.IsNullOrWhiteSpace(releaseUrl))
            {
                string url = releaseUrl;
                Button openBtn = CreateFooterButton(isEnglish ? "Open release page" : "打开发布页");
                openBtn.Margin = new Thickness(0, 0, 8, 0);
                openBtn.Click += (_, _) =>
                {
                    try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); }
                    catch { }
                };
                _openReleaseButton = openBtn;
                SetFooterItems(openBtn);
            }

            // 不再加底部「关闭」按钮：标题栏右上角已经有 ✕，两个关闭按钮重复。
            // 底部只保留"打开发布页"这类真正的操作。
        }

        /// <summary>在「打开发布页」前追加主要操作按钮（如插件一键下载更新）。</summary>
        public void SetPrimaryActions(params Button[] primaryButtons)
        {
            var list = new System.Collections.Generic.List<UIElement>();
            if (_openReleaseButton != null)
            {
                list.Add(_openReleaseButton);
            }
            foreach (Button btn in primaryButtons)
            {
                if (btn != null)
                {
                    btn.Margin = new Thickness(8, 0, 0, 0);
                    list.Add(btn);
                }
            }
            SetFooterItems(list.ToArray());
        }

        /// <summary>供测试与外部填充正文。</summary>
        public Panel BodyHost => _bodyHost;

        /// <summary>替换正文（用于“先打开再异步填充”）。</summary>
        public void UpdateBody(string markdown)
        {
            SettingsWindow.RenderChangelog(_bodyHost, markdown);
        }
    }
}
