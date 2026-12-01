using System.Collections.Generic;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 统一设置弹窗的来源判定：content 优先于 schema，两者都没有时返回 false
    /// （决策逻辑抽成静态方法，不需要真的 ShowDialog）。
    /// </summary>
    public class PluginSettingsDialogTests
    {
        [Fact]
        public void ResolveContentKind_PrefersCustomContentOverSchema()
        {
            UiTestHost.RunOnSta(() =>
            {
                var schema = Schema("demo", new PluginSettingDescriptor
                {
                    Key = "enabled",
                    Type = PluginSettingTypes.Bool
                });

                Assert.Equal(
                    PluginSettingsContentKind.Custom,
                    PluginSettingsDialog.ResolveContentKind(new Border(), schema));

                Assert.Equal(
                    PluginSettingsContentKind.Schema,
                    PluginSettingsDialog.ResolveContentKind(null, schema));

                Assert.Equal(
                    PluginSettingsContentKind.None,
                    PluginSettingsDialog.ResolveContentKind(null, null));

                // 空 schema 等同于没有 schema。
                Assert.Equal(
                    PluginSettingsContentKind.None,
                    PluginSettingsDialog.ResolveContentKind(null, new PluginSettingsSchema()));
            });
        }

        [Fact]
        public void Show_UnknownPlugin_ReturnsFalse_WithoutCreatingWindow()
        {
            Assert.False(PluginSettingsDialog.Show("snapfind.tests.plugin-that-does-not-exist"));
        }

        private static PluginSettingsSchema Schema(string id, params PluginSettingDescriptor[] items) =>
            new(id, new List<PluginSettingDescriptor>(items));
    }
}
