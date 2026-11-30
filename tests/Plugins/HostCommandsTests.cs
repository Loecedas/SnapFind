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

        private sealed class FakeTableDispatcher : IHostTableCommands
        {
            public Task<TableCaptureResult> CaptureTableAsync(CancellationToken cancellationToken = default) =>
                Task.FromResult(new TableCaptureResult
                {
                    Text = "table",
                    BlocksAvailable = true,
                    Blocks = new[]
                    {
                        new OcrTextBlock { Text = "A1", X = 1, Y = 2, Width = 3, Height = 4, Confidence = 0.9f }
                    }
                });

            public Task<OcrBlockResult> RecognizeBlocksAsync(byte[] pngImage, CancellationToken cancellationToken = default) =>
                Task.FromResult(new OcrBlockResult
                {
                    Text = "blocks",
                    BlocksAvailable = true,
                    Blocks = new[] { new OcrTextBlock { Text = "B2" } }
                });

            public Task<bool> SetClipboardTableAsync(string tsv, string? html, CancellationToken cancellationToken = default) =>
                Task.FromResult(true);
        }

        [Fact]
        public async Task TableCommands_RequireDeclaredPermissions_AndDelegate()
        {
            var previousCurrent = HostCommandRouting.Current;
            var previousTables = HostCommandRouting.Tables;
            HostCommandRouting.Current = new FakeDispatcher();
            HostCommandRouting.Tables = new FakeTableDispatcher();
            try
            {
                var denied = new HostServices("Test.Plugin", ".", new[] { PluginPermissions.Clipboard });
                Assert.NotNull(denied.Tables);
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Tables!.CaptureTableAsync());
                await Assert.ThrowsAsync<UnauthorizedAccessException>(() => denied.Tables!.RecognizeBlocksAsync(new byte[] { 1 }));
                Assert.True(await denied.Tables!.SetClipboardTableAsync("a\tb", null));

                var allowed = new HostServices("Test.Plugin", ".", new[]
                {
                    PluginPermissions.Capture,
                    PluginPermissions.Screenshot,
                    PluginPermissions.Ocr,
                    PluginPermissions.Clipboard
                });
                TableCaptureResult result = await allowed.Tables!.CaptureTableAsync();
                Assert.Equal("table", result.Text);
                Assert.True(result.BlocksAvailable);
                OcrTextBlock block = Assert.Single(result.Blocks);
                Assert.Equal("A1", block.Text);
                Assert.Equal(1, block.X);
                Assert.Equal(0.9f, block.Confidence, 3);

                OcrBlockResult recognized = await allowed.Tables!.RecognizeBlocksAsync(new byte[] { 1 });
                Assert.Equal("blocks", recognized.Text);
                Assert.Equal("B2", Assert.Single(recognized.Blocks).Text);

                Assert.True(await allowed.Tables!.SetClipboardTableAsync("a\tb", "<table></table>"));
            }
            finally
            {
                HostCommandRouting.Current = previousCurrent;
                HostCommandRouting.Tables = previousTables;
            }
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
