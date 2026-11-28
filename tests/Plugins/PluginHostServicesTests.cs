using System;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    public class PluginHostServicesTests
    {
        [Fact]
        public void RegisterHotkeyEx_Failure_DoesNotSpamToast()
        {
            var previousSink = AppNotifications.Sink;
            string? title = null;
            string? message = null;
            int count = 0;

            AppNotifications.Sink = (t, m) =>
            {
                title = t;
                message = m;
                count++;
            };

            try
            {
                var host = new HostServices("Test.Hotkey", ".", Array.Empty<string>());

                Assert.Null(host.RegisterHotkeyEx("open", "Control,Shift+Y", () => { }));
                Assert.Null(host.RegisterHotkeyEx("open", "Control,Shift+Y", () => { }));

                // 热键冲突改由插件卡片的「未注册（冲突）」表达，不再叠一条右下角系统通知。
                Assert.Equal(0, count);
                Assert.Null(title);
                Assert.Null(message);
            }
            finally
            {
                AppNotifications.Sink = previousSink;
            }
        }

        [Fact]
        public void HostServices_ExposesLanguageAndNotifiesChanges()
        {
            string previousLanguage = ConfigManager.Current.Language;
            try
            {
                Localization.SetLanguage("zh-CN");

                var host = new HostServices("Test.Lang", ".", Array.Empty<string>());
                string? seen = null;
                using var subscription = host.OnLanguageChanged(language => seen = language);

                Assert.Equal("zh-CN", host.Language);

                Localization.SetLanguage("en-US");

                Assert.Equal("en-US", host.Language);
                Assert.Equal("en-US", seen);
            }
            finally
            {
                Localization.SetLanguage(previousLanguage);
            }
        }
    }
}
