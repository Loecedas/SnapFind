using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    public class HostCommandsTests
    {
        private sealed class FakeDispatcher : IHostCommands
        {
            public Task<CaptureResult> CaptureAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new CaptureResult { Text = "captured" });

            public Task<string> RecognizeAsync(byte[] pngImage, CancellationToken cancellationToken = default) =>
                Task.FromResult("recognized");

            public Task ShowResultAsync(string text) => Task.CompletedTask;
            public Task OpenSettingsAsync(string tab = "general") => Task.CompletedTask;
            public Task<bool> OpenSearchAsync(string query) => Task.FromResult(true);
            public Task<IReadOnlyList<string>> GetStagedTextsAsync() =>
                Task.FromResult<IReadOnlyList<string>>(new[] { "staged" });
            public Task<string?> GetClipboardTextAsync() => Task.FromResult<string?>("clip");
            public Task<bool> SetClipboardTextAsync(string text) => Task.FromResult(true);
            public Task ShowNotificationAsync(string title, string message) => Task.CompletedTask;
        }

        [Fact]
        public async Task Commands_RequireDeclaredPermissions()
        {
            var previous = HostCommandRouting.Current;
            HostCommandRouting.Current = new FakeDispatcher();
            try
            {
                var host = new HostServices("Test.Plugin", ".", new[] { PluginPermissions.Clipboard });
                Assert.NotNull(host.Commands);

                Assert.Equal("clip", await host.Commands!.GetClipboardTextAsync());
                Assert.True(await host.Commands.SetClipboardTextAsync("x"));

                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Commands.CaptureAsync());
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Commands.RecognizeAsync(Array.Empty<byte>()));
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => host.Commands.ShowResultAsync("x"));
            }
            finally
            {
                HostCommandRouting.Current = previous;
            }
        }

        [Fact]
        public async Task Commands_WithPermissions_DelegateToHost()
        {
            var previous = HostCommandRouting.Current;
            HostCommandRouting.Current = new FakeDispatcher();
            try
            {
                var host = new HostServices("Test.Plugin", ".", new[]
                {
                    PluginPermissions.Capture,
                    PluginPermissions.Screenshot,
                    PluginPermissions.Ocr,
                    PluginPermissions.Ui,
                    PluginPermissions.Search,
                    PluginPermissions.Notifications
                });

                var capture = await host.Commands!.CaptureAsync();
                Assert.Equal("captured", capture.Text);
                Assert.Equal("recognized", await host.Commands.RecognizeAsync(new byte[] { 1 }));
                Assert.True(await host.Commands.OpenSearchAsync("q"));
                Assert.Equal("staged", Assert.Single(await host.Commands.GetStagedTextsAsync()));
            }
            finally
            {
                HostCommandRouting.Current = previous;
            }
        }
    }
}
