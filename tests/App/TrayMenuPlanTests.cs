using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 托盘右键菜单的插件命令分组：单命令直挂根菜单、多命令进插件名子菜单、
    /// 标签为空回退插件名、取标签抛异常的命令跳过。
    /// </summary>
    public class TrayMenuPlanTests
    {
        [Fact]
        public void SingleCommandPlugin_BecomesRootItem()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("demo", "演示插件", "clean", new FakeCommand("清理缓存"))
            });

            var single = Assert.IsType<TrayMenuPlan.Single>(Assert.Single(plan));
            Assert.Equal("清理缓存", single.Label);
            Assert.Equal("clean", single.Entry.CommandId);
        }

        [Fact]
        public void MultiCommandPlugin_BecomesSubmenuTitledByPluginName()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("demo", "演示插件", "a", new FakeCommand("命令 A")),
                Entry("demo", "演示插件", "b", new FakeCommand("命令 B"))
            });

            var group = Assert.IsType<TrayMenuPlan.Group>(Assert.Single(plan));
            Assert.Equal("演示插件", group.Title);
            Assert.Equal(new[] { "命令 A", "命令 B" }, group.Commands.Select(c => c.Label).ToArray());
        }

        [Fact]
        public void MixedPlugins_KeepSingleAndGroupApart()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("one", "单命令插件", "x", new FakeCommand("执行")),
                Entry("two", "多命令插件", "a", new FakeCommand("A")),
                Entry("two", "多命令插件", "b", new FakeCommand("B"))
            });

            Assert.Collection(plan,
                item => Assert.IsType<TrayMenuPlan.Single>(item),
                item => Assert.Equal("多命令插件", Assert.IsType<TrayMenuPlan.Group>(item).Title));
        }

        [Fact]
        public void BlankDisplayName_FallsBackToPluginName()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("demo", "演示插件", "noop", new FakeCommand("   "))
            });

            Assert.Equal("演示插件", Assert.IsType<TrayMenuPlan.Single>(Assert.Single(plan)).Label);
        }

        [Fact]
        public void ThrowingDisplayName_SkipsOnlyThatCommand()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("demo", "演示插件", "bad", new ThrowingCommand()),
                Entry("demo", "演示插件", "good", new FakeCommand("还能用"))
            });

            // 只剩一条可用命令 → 直挂根菜单，不因为兄弟命令坏掉就整组消失。
            var single = Assert.IsType<TrayMenuPlan.Single>(Assert.Single(plan));
            Assert.Equal("还能用", single.Label);
        }

        [Fact]
        public void AllCommandsBroken_ProducesNoItems()
        {
            List<TrayMenuPlan.Item> plan = TrayMenuPlan.Build(new[]
            {
                Entry("demo", "演示插件", "bad", new ThrowingCommand())
            });

            Assert.Empty(plan);
        }

        [Fact]
        public void NoCommands_ProducesEmptyPlan()
        {
            Assert.Empty(TrayMenuPlan.Build(Array.Empty<PluginManager.PluginCommandEntry>()));
        }

        private static PluginManager.PluginCommandEntry Entry(
            string pluginId, string pluginName, string commandId, IPluginCommand command)
            => new(pluginId, pluginName, commandId, command);

        private sealed class FakeCommand : IPluginCommand
        {
            public FakeCommand(string displayName) => DisplayName = displayName;

            public string Id => "cmd";
            public string DisplayName { get; }
            public Task ExecuteAsync(PluginCommandContext context) => Task.CompletedTask;
        }

        private sealed class ThrowingCommand : IPluginCommand
        {
            public string Id => "bad";
            public string DisplayName => throw new InvalidOperationException("插件把显示名写炸了");
            public Task ExecuteAsync(PluginCommandContext context) => Task.CompletedTask;
        }
    }
}
