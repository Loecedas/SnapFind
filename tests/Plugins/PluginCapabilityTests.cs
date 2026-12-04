using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    public class PluginCapabilityTests
    {
        private sealed class FakeSearchExportPlugin : IPlugin, ISearchProvider, IExportSink, IOcrEngineProvider
        {
            public PluginManifest Manifest { get; } = new() { Id = "Test.SearchExport" };

            public string Id => "search-export";
            public string DisplayName => "Search & Export";

            public string BuildUrl(string query) => "https://example.com/?q=" + Uri.EscapeDataString(query);

            public Task<bool> ExportAsync(IReadOnlyList<string> blocks, ExportContext context) => Task.FromResult(true);

            public Task<OcrEngineResult> RecognizeAsync(OcrEngineRequest request) =>
                Task.FromResult(new OcrEngineResult { Text = "fake" });

            public Task InitializeAsync(IHostServices host) => Task.CompletedTask;
            public Task ActivateAsync() => Task.CompletedTask;
            public Task DeactivateAsync() => Task.CompletedTask;
            public void Dispose() { }
        }

        private sealed class FakePreProcessorPlugin : IPlugin, IOcrPreProcessor
        {
            public PluginManifest Manifest { get; } = new()
            {
                Id = "Test.PreProcessor",
                Permissions = new List<string> { PluginPermissions.Screenshot }
            };

            public string Id => "fake-pre";
            public string DisplayName => "Fake pre-processor";

            public Task<OcrPreProcessResult?> TryProcessAsync(OcrEngineRequest request) =>
                Task.FromResult<OcrPreProcessResult?>(new OcrPreProcessResult { Handled = false, PrefixText = "CODE" });

            public Task InitializeAsync(IHostServices host) => Task.CompletedTask;
            public Task ActivateAsync() => Task.CompletedTask;
            public Task DeactivateAsync() => Task.CompletedTask;
            public void Dispose() { }
        }

        /// <summary>只实现旧成员、不关心前置识别：验证接口默认实现保持旧行为。</summary>
        private sealed class EngineOnlyDispatcher : IPluginOcrDispatcher
        {
            public bool CanHandle(string engineTag) => false;

            public Task<(string Text, string Error)> RecognizeAsync(string engineTag, byte[] pngImage, CancellationToken cancellationToken) =>
                Task.FromResult((string.Empty, string.Empty));
        }

        [Fact]
        public void BuildMultiTableCaptureResult_KeepsRegionCoordinatesAndMergedText()
        {
            var regions = new[]
            {
                new TableRegionResult
                {
                    Text = " A ",
                    PngImage = new byte[] { 1 },
                    Blocks = new[] { new OcrTextBlock { Text = "A", X = 4, Y = 5, Width = 12, Height = 8 } },
                    BlocksAvailable = true
                },
                new TableRegionResult { Text = " ", BlocksAvailable = false },
                new TableRegionResult
                {
                    Text = "B",
                    PngImage = new byte[] { 2 },
                    Blocks = new[] { new OcrTextBlock { Text = "B", X = 20, Y = 5, Width = 12, Height = 8 } },
                    BlocksAvailable = true
                }
            };

            TableCaptureResult result = App.BuildMultiTableCaptureResult(regions);

            Assert.Equal("A\nB", result.Text);
            Assert.Equal(3, result.Regions.Count);
            Assert.Same(regions[1], result.Regions[1]);
            Assert.True(result.BlocksAvailable);
            Assert.Null(result.PngImage);
            Assert.Empty(result.Blocks);
        }
        [Fact]
        public void DescribeCapabilities_ReportsSearchAndExport()
        {
            var capabilities = PluginManager.DescribeCapabilities(new PluginManifest { Id = "Test.SearchExport" }, new FakeSearchExportPlugin());

            Assert.Contains(PluginCapability.SearchProvider, capabilities);
            Assert.Contains(PluginCapability.ExportSink, capabilities);
            Assert.Contains(PluginCapability.OcrEngine, capabilities);
        }

        [Fact]
        public void PluginOcrDispatcher_OnlyHandlesPluginTags()
        {
            var dispatcher = new PluginOcrDispatcher();

            Assert.True(dispatcher.CanHandle("plugin:My.Plugin:engine"));
            Assert.False(dispatcher.CanHandle("RapidOCR"));
            Assert.False(dispatcher.CanHandle(""));
        }

        [Fact]
        public void DescribeCapabilities_ReportsOcrPreProcessor()
        {
            var capabilities = PluginManager.DescribeCapabilities(
                new PluginManifest { Id = "Test.PreProcessor", Permissions = new List<string> { PluginPermissions.Screenshot } },
                new FakePreProcessorPlugin());

            Assert.Contains(PluginCapability.OcrPreProcessor, capabilities);
            Assert.DoesNotContain(PluginCapability.OcrEngine, capabilities);
        }

        [Fact]
        public void OcrPreProcessor_DefaultsToEnabledAndMiddlePriority()
        {
            IOcrPreProcessor processor = new FakePreProcessorPlugin();

            Assert.True(processor.IsEnabled);
            Assert.Equal(100, processor.Priority);
        }

        [Fact]
        public async Task PluginOcrDispatcher_WithoutPreProcessorOverride_KeepsHostBehavior()
        {
            // 没实现前置识别方法的 dispatcher 走接口默认实现：宿主按“无前置处理器”处理，
            // 不能把截图丢掉或返回 Handled=true。
            IPluginOcrDispatcher dispatcher = new EngineOnlyDispatcher();

            Assert.False(dispatcher.HasPreProcessors());

            var (handled, text, prefix) = await dispatcher
                .TryPreProcessAsync(Array.Empty<byte>(), CancellationToken.None);

            Assert.False(handled);
            Assert.Equal(string.Empty, text);
            Assert.Null(prefix);
        }

        [Fact]
        public void SearchProvider_BuildsUrlFromQuery()
        {
            var plugin = new FakeSearchExportPlugin();
            Assert.Equal("https://example.com/?q=a%20b", plugin.BuildUrl("a b"));
        }
    }
}
