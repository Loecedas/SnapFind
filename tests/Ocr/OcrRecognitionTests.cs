using System;
using System.IO;
using Xunit;

namespace SnapFind.Tests
{
    [Trait("Category", "Ocr")]
    public class OcrRecognitionTests
    {
        private readonly Xunit.Abstractions.ITestOutputHelper _output;

        public OcrRecognitionTests(Xunit.Abstractions.ITestOutputHelper output)
        {
            _output = output;
        }

        [Fact]
        public void Dictionary_ContainsMultilingualCharacters()
        {
            string dictPath = Path.Combine(TestPaths.RepositoryRoot, "libs", "paddle", "inference", "ppocrv6_dict.txt");
            Assert.True(File.Exists(dictPath), $"Dict file should exist at {dictPath}");

            string[] lines = File.ReadAllLines(dictPath);
            Assert.True(lines.Length >= 18000, $"Expected 18000+ characters, got {lines.Length}");

            bool hasJapanese = Array.Exists(lines, l => l.Contains("あ"));
            bool hasFrench = Array.Exists(lines, l => l.Contains("é"));

            Assert.True(hasJapanese, "Dictionary should contain Japanese hiragana");
            Assert.True(hasFrench, "Dictionary should contain French accents");
        }
    }
}
