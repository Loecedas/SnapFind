using System;
using System.Collections.Generic;
using Xunit;

namespace SnapFind.Tests
{
    public class OcrLayoutEngineTests
    {
        [Fact]
        public void MergeParagraphLines_PreservesEveryPhysicalLine()
        {
            string raw = "第一行\r\n第二行\r\n• 列表一\r\n  • 列表二";
            string result = OcrLayoutEngine.MergeParagraphLines(raw);

            Assert.Equal("第一行\n第二行\n• 列表一\n  • 列表二", result);
        }

        [Fact]
        public void FormatBlocks_PreservesTwoVisualLines()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "First visual line", X = 10, Y = 10, Width = 140, Height = 20 },
                new OcrBlockInfo { Text = "Second visual line", X = 10, Y = 40, Width = 150, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks);
            Assert.Equal($"First visual line{Environment.NewLine}Second visual line", result);
        }

        [Fact]
        public void FormatBlocks_JoinsFragmentsOnTheSameVisualLine()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "PaddleOCR", X = 10, Y = 10, Width = 80, Height = 20 },
                new OcrBlockInfo { Text = "is awesome", X = 100, Y = 10, Width = 100, Height = 20 },
                new OcrBlockInfo { Text = "for multilingual text.", X = 10, Y = 40, Width = 180, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks, smartParagraphMerge: true);
            string[] lines = result.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(2, lines.Length);
            Assert.Equal("PaddleOCR is awesome", lines[0]);
            Assert.Equal("for multilingual text.", lines[1]);
        }

        [Fact]
        public void FormatBlocks_PreservesListOrderAndIndentation()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "支持语言：", X = 10, Y = 10, Width = 100, Height = 20 },
                new OcrBlockInfo { Text = "1. 中文", X = 10, Y = 40, Width = 80, Height = 20 },
                new OcrBlockInfo { Text = "2. English", X = 10, Y = 70, Width = 90, Height = 20 },
                new OcrBlockInfo { Text = "子项", X = 46, Y = 100, Width = 50, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks);
            string[] lines = result.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(4, lines.Length);
            Assert.StartsWith("1. 中文", lines[1]);
            Assert.StartsWith("2. English", lines[2]);
            Assert.Equal("子项", lines[3]);
        }

        [Fact]
        public void FormatBlocks_EdgeAdjacentText_DoesNotAddLeadingSpaces()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "  ◎ 无有效插件资产", X = 120, Y = 10, Width = 140, Height = 20 },
                new OcrBlockInfo { Text = "v1.2.1 异常兜底场景", X = 10, Y = 40, Width = 180, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks);
            string[] lines = result.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(2, lines.Length);
            Assert.Equal("◎ 无有效插件资产", lines[0]);
            Assert.Equal("v1.2.1 异常兜底场景", lines[1]);
        }

        [Fact]
        public void FormatBlocks_CenteredCard_DoesNotAddLeadingSpaces()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "Add a README", X = 150, Y = 10, Width = 100, Height = 20 },
                new OcrBlockInfo { Text = "Help people interested in this repository understand your project.", X = 20, Y = 45, Width = 360, Height = 18 },
                new OcrBlockInfo { Text = "Add a README", X = 150, Y = 80, Width = 100, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks);
            string[] lines = result.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(3, lines.Length);
            Assert.Equal("Add a README", lines[0]);
            Assert.Equal("Help people interested in this repository understand your project.", lines[1]);
            Assert.Equal("Add a README", lines[2]);
        }

        [Fact]
        public void FormatBlocks_SmallIconOffset_DoesNotAddLeadingSpaces()
        {
            var blocks = new List<OcrBlockInfo>
            {
                new OcrBlockInfo { Text = "Releases 34", X = 10, Y = 10, Width = 90, Height = 20 },
                new OcrBlockInfo { Text = "  v2.5.9Latest", X = 30, Y = 40, Width = 110, Height = 20 },
                new OcrBlockInfo { Text = "19 hours ago", X = 30, Y = 70, Width = 105, Height = 20 },
                new OcrBlockInfo { Text = "+ 33 releases", X = 10, Y = 100, Width = 100, Height = 20 }
            };

            string result = OcrLayoutEngine.FormatBlocks(blocks);
            string[] lines = result.Split(new[] { Environment.NewLine }, StringSplitOptions.None);
            Assert.Equal(4, lines.Length);
            Assert.Equal("Releases 34", lines[0]);
            Assert.Equal("v2.5.9Latest", lines[1]);
            Assert.Equal("19 hours ago", lines[2]);
            Assert.Equal("+ 33 releases", lines[3]);
        }

        [Fact]
        public void TerminalPunctuation_RecognizesCommonLanguages()
        {
            Assert.True(OcrLayoutEngine.IsTerminalPunctuation("Hello world."));
            Assert.True(OcrLayoutEngine.IsTerminalPunctuation("你好世界！"));
            Assert.True(OcrLayoutEngine.IsTerminalPunctuation("こんにちは。"));
            Assert.False(OcrLayoutEngine.IsTerminalPunctuation("e.g."));
        }
    }
}
