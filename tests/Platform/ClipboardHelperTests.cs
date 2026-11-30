using System;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Xunit;

namespace SnapFind.Tests
{
    public class ClipboardHelperTests
    {
        [Fact]
        public void BuildCfHtml_HeaderOffsetsAreUtf8ByteOffsets()
        {
            const string fragment = "<table><tr><td>中文 A1</td><td>B1</td></tr></table>";
            string html = ClipboardHelper.BuildCfHtml(fragment);
            byte[] bytes = Encoding.UTF8.GetBytes(html);

            int startHtml = ReadOffset(html, "StartHTML");
            int endHtml = ReadOffset(html, "EndHTML");
            int startFragment = ReadOffset(html, "StartFragment");
            int endFragment = ReadOffset(html, "EndFragment");

            Assert.Equal("<html>", Encoding.UTF8.GetString(bytes, startHtml, "<html>".Length));
            Assert.Equal(fragment, Encoding.UTF8.GetString(bytes, startFragment, endFragment - startFragment));
            Assert.Equal(bytes.Length, endHtml);
            Assert.True(startHtml < startFragment && startFragment <= endFragment && endFragment < endHtml);
        }

        private static int ReadOffset(string html, string name)
        {
            int index = html.IndexOf(name + ":", StringComparison.Ordinal);
            Assert.True(index >= 0, $"missing {name}");
            return int.Parse(html.Substring(index + name.Length + 1, 10), CultureInfo.InvariantCulture);
        }

        [Fact]
        public void SetText_FastAndAccurate()
        {
            string testContent = "SnapFind_Test_" + System.Guid.NewGuid().ToString("N");

            var sw = Stopwatch.StartNew();
            bool result = ClipboardHelper.SetText(testContent);
            sw.Stop();

            Assert.True(result, "ClipboardHelper.SetText 应写入成功");
            Assert.True(sw.ElapsedMilliseconds < 500, $"写入耗时应小于 500ms（实际耗时: {sw.ElapsedMilliseconds}ms）");

            string? current = ClipboardHelper.GetTextNative();
            Assert.Equal(testContent, current);
        }

        [Fact]
        public void Clear_EmptiesClipboard()
        {
            ClipboardHelper.SetText("TempTextToClear");
            System.Threading.Thread.Sleep(50);
            bool cleared = ClipboardHelper.Clear();

            Assert.True(cleared);
            string? current = ClipboardHelper.GetTextNative();
            Assert.True(string.IsNullOrEmpty(current), $"Expected empty clipboard, but got: '{current}'");
        }

        [Fact]
        public void SetText_NullOrEmpty_ClearsClipboard()
        {
            ClipboardHelper.SetText("TempText");
            bool emptyResult = ClipboardHelper.SetText("");

            Assert.True(emptyResult);
            string? current = ClipboardHelper.GetTextNative();
            Assert.True(string.IsNullOrEmpty(current), $"Expected empty clipboard, but got: '{current}'");
        }
    }
}
