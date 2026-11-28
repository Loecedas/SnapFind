using System.Linq;
using Xunit;

namespace SnapFind.Tests
{
    public class ModelPacksTests
    {
        [Fact]
        public void GetPacks_LoadsEmbeddedManifest_FromOcrAssembly()
        {
            // 语系包清单随 SnapFind.Ocr 程序集嵌入；这条测试防止资源被误移回主程序集后静默失效。
            var packs = ModelPacks.GetPacks(ModelPackEngine.Rapid);

            Assert.NotNull(packs);
            Assert.NotEmpty(packs);
            Assert.Contains(packs, p => p.Id == "cyrillic");
            Assert.All(packs, p => Assert.False(string.IsNullOrWhiteSpace(p.Id)));
        }
    }
}
