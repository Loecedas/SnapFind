using System.Collections.Generic;
using System.Linq;
using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 代码/符号补充扫描的两个纯函数：
    /// 先判断整图是否像代码，再只并入第一轮没覆盖到的块（不能覆盖已有正文）。
    /// </summary>
    public class OcrCodeModeTests
    {
        private static OcrBlockInfo Block(string text, double x, double y, double width, double height) =>
            new() { Text = text, X = x, Y = y, Width = width, Height = height };

        [Fact]
        public void LooksLikeCode_DetectsCSharpSnippet()
        {
            var blocks = new List<OcrBlockInfo>
            {
                Block("public class OcrResultDto", 10, 10, 220, 16),
                Block("{", 10, 30, 6, 16),
                Block("public string Text { get; set; } = string.Empty;", 30, 50, 320, 16),
                Block("}", 10, 70, 6, 16)
            };

            Assert.True(OcrHelper.LooksLikeCode(blocks));
        }

        [Fact]
        public void LooksLikeCode_RejectsChineseProse()
        {
            var blocks = new List<OcrBlockInfo>
            {
                Block("这是一段普通的中文说明文字，用于验证不会被误判为代码。", 10, 10, 420, 18),
                Block("第二行同样只是自然语言描述，没有大量符号。", 10, 34, 380, 18),
                Block("第三行继续描述功能行为与使用方式。", 10, 58, 300, 18)
            };

            Assert.False(OcrHelper.LooksLikeCode(blocks));
        }

        [Fact]
        public void LooksLikeCode_RejectsFewBlocks()
        {
            var blocks = new List<OcrBlockInfo>
            {
                Block("{", 10, 10, 6, 16),
                Block("}", 10, 30, 6, 16)
            };

            Assert.False(OcrHelper.LooksLikeCode(blocks));
        }

        [Fact]
        public void MergeRescueBlocks_KeepsPrimaryAndAddsOnlyUncovered()
        {
            var primary = new List<OcrBlockInfo>
            {
                Block("public class OcrResultDto", 10, 10, 220, 16)
            };
            var rescue = new List<OcrBlockInfo>
            {
                // 与已有块重叠：必须丢弃，不能覆盖第一轮结果
                Block("public class OcrResultDta", 12, 11, 218, 16),
                // 独占一行的大括号：第一轮漏掉，应当补进来
                Block("{", 10, 40, 6, 16)
            };

            var merged = OcrHelper.MergeRescueBlocks(primary, rescue);

            Assert.Equal(2, merged.Count);
            Assert.Equal("public class OcrResultDto", merged[0].Text);
            Assert.Equal("{", merged[1].Text);
        }

        [Fact]
        public void MergeRescueBlocks_RejectsLetterGarbageForLoneBraces()
        {
            var primary = new List<OcrBlockInfo> { Block("public class OcrResultDto", 10, 10, 220, 16) };
            var rescue = new List<OcrBlockInfo>
            {
                Block("J", 10, 40, 6, 16),   // `{` 被误读成字母，不能收
                Block("1", 10, 80, 6, 16)    // `}` 被误读成数字，不能收
            };

            var merged = OcrHelper.MergeRescueBlocks(primary, rescue);

            Assert.Single(merged);
        }

        [Fact]
        public void IsPlausibleSymbolText_AcceptsBracesAndRejectsLookalikes()
        {
            Assert.True(OcrHelper.IsPlausibleSymbolText("{"));
            Assert.True(OcrHelper.IsPlausibleSymbolText("}"));
            Assert.True(OcrHelper.IsPlausibleSymbolText("()"));
            Assert.False(OcrHelper.IsPlausibleSymbolText("J"));
            Assert.False(OcrHelper.IsPlausibleSymbolText("1"));
            Assert.False(OcrHelper.IsPlausibleSymbolText("{}x"));
            Assert.False(OcrHelper.IsPlausibleSymbolText(""));
        }

        [Fact]
        public void InferBraces_UsesIndentationToRecoverLoneBraces()
        {
            var primary = new List<OcrBlockInfo>
            {
                Block("public class OcrResultDto", 10, 10, 220, 16),
                Block("public string Text { get; set; }", 40, 50, 300, 16),
            };
            // 补充扫描得到的两个极窄乱码块（{ 被读成 1，} 被读成 r）
            var rescue = new List<OcrBlockInfo>
            {
                Block("1", 10, 30, 8, 16),
                Block("r", 10, 70, 8, 14)
            };

            OcrHelper.InferBraces(rescue, primary.Concat(rescue));

            Assert.Equal("{", rescue[0].Text);
            Assert.Equal("}", rescue[1].Text);
        }

        [Fact]
        public void InferBraces_LeavesPlausibleSymbolsAndWideBlocksAlone()
        {
            var primary = new List<OcrBlockInfo>
            {
                Block("        indented line", 40, 10, 200, 16),
            };
            var rescue = new List<OcrBlockInfo>
            {
                Block("|", 10, 30, 8, 16),          // 合法符号：不改
                Block("1", 10, 50, 60, 16)          // 够宽：不改
            };

            OcrHelper.InferBraces(rescue, primary.Concat(rescue));

            Assert.Equal("|", rescue[0].Text);
            Assert.Equal("1", rescue[1].Text);
        }

        [Fact]
        public void InferBraces_RequiresIndentationDifference()
        {
            var primary = new List<OcrBlockInfo>
            {
                Block("same indent line", 10, 40, 200, 16),
            };
            var rescue = new List<OcrBlockInfo> { Block("J", 10, 10, 8, 16) };

            OcrHelper.InferBraces(rescue, primary.Concat(rescue));

            Assert.Equal("J", rescue[0].Text);
        }

        [Fact]
        public void MergeRescueBlocks_SkipsBlankText()
        {
            var primary = new List<OcrBlockInfo> { Block("}", 10, 10, 6, 16) };
            var rescue = new List<OcrBlockInfo> { Block("   ", 10, 40, 6, 16) };

            var merged = OcrHelper.MergeRescueBlocks(primary, rescue);

            Assert.Single(merged);
        }
    }
}
