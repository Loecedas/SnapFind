using Xunit;

namespace SnapFind.Tests
{
    [Trait("Category", "Ocr")]
    public class OcrBlocksEngineTests
    {
        [Theory]
        [InlineData("RapidOCR", false, "RapidOCR")]
        [InlineData("PaddleOCR", false, "PaddleOCR")]
        [InlineData("plugin:foo:bar", false, "plugin:foo:bar")]
        [InlineData("plugin:foo:bar", true, "RapidOCR")]
        [InlineData("RapidOCR", true, "RapidOCR")]
        [InlineData("PaddleOCR", true, "PaddleOCR")]
        public void ResolveBlocksEngine_ForcesRapidOnlyForPluginEngine(
            string configured, bool forceBuiltIn, string expected)
        {
            Assert.Equal(expected, OcrHelper.ResolveBlocksEngine(configured, forceBuiltIn));
        }
    }
}
