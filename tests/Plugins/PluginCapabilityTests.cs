using System;
using System.Collections.Generic;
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
        public void SearchProvider_BuildsUrlFromQuery()
        {
            var plugin = new FakeSearchExportPlugin();
            Assert.Equal("https://example.com/?q=a%20b", plugin.BuildUrl("a b"));
        }
    }
}
