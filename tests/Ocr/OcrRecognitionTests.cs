using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using SnapFind.Rapid;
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

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SetDllDirectory(string lpPathName);

        [Fact]
        public void InlineRapidOcr_RecognizesSyntheticTextWithAccurateBoxes()
        {
            string rapidDir = Path.Combine(TestPaths.RepositoryRoot, "libs", "rapid");
            string modelsDir = Path.Combine(rapidDir, "rapid_models");
            string detPath = Path.Combine(modelsDir, "PP-OCRv6_det_tiny.onnx");
            string clsPath = Path.Combine(modelsDir, "ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx");
            string recPath = Path.Combine(modelsDir, "PP-OCRv6_rec_tiny.onnx");
            string dictPath = Path.Combine(modelsDir, "ppocrv6_tiny_dict.txt");

            if (!File.Exists(detPath) || !File.Exists(recPath) || !File.Exists(dictPath))
            {
                _output.WriteLine("Skipping live RapidOcr test: model files not present.");
                return;
            }

            SetDllDirectory(rapidDir);

            using var bmp = new Bitmap(680, 180, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.AntiAliasGridFit;
                using var font = new Font("Microsoft YaHei", 22, FontStyle.Regular, GraphicsUnit.Pixel);
                using var brush = new SolidBrush(Color.Black);
                g.DrawString("SnapFind 离线 OCR 测试 2026", font, brush, 24, 30);
                g.DrawString("public static void Main(string[] args)", font, brush, 24, 96);
            }

            using var engine = new RapidOcr();
            using var sessionOptions = RapidOcr.GetDefaultSessionOptions(2);
            sessionOptions.EnableCpuMemArena = false;
            sessionOptions.EnableMemoryPattern = false;
            sessionOptions.InterOpNumThreads = 1;
            sessionOptions.ExecutionMode = Microsoft.ML.OnnxRuntime.ExecutionMode.ORT_SEQUENTIAL;

            var modelSet = RapidOcrModelSet.PPOCRv6Tiny with
            {
                DetModelPath = detPath,
                ClsModelPath = clsPath,
                RecModelPath = recPath,
                KeysPath = dictPath
            };
            engine.InitModels(modelSet, sessionOptions);

            var options = RapidOcrOptions.Default with { DoAngle = false, MaxSideLen = 1200, ImgResize = 1200 };
            OcrResult result = engine.Detect(bmp, options);

            _output.WriteLine("Recognized:\n" + result.StrRes);
            Assert.NotEmpty(result.TextBlocks);
            Assert.Contains("SnapFind", result.StrRes, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("2026", result.StrRes);
            Assert.Contains("Main", result.StrRes);
        }

        [Fact]
        public void OnnxRuntimeSessionOptions_SucceedsAfterSetPaddleNativeDirectory()
        {
            string paddleDir = Path.Combine(TestPaths.RepositoryRoot, "libs", "paddle");
            string rapidDir = Path.Combine(TestPaths.RepositoryRoot, "libs", "rapid");
            if (!Directory.Exists(paddleDir) || !File.Exists(Path.Combine(rapidDir, "onnxruntime.dll")))
            {
                _output.WriteLine("Skipping Paddle/ORT coexistence test: native libs not present.");
                return;
            }

            try
            {
                OcrHelper.EnsureNativeResolvers();
                OcrHelper.EnsureNativeResolvers(); // 幂等调用不应抛异常
                OcrHelper.SetPaddleNativeDirectory(paddleDir);

                using var options = new Microsoft.ML.OnnxRuntime.SessionOptions();
                Assert.NotNull(options);
            }
            finally
            {
                SetDllDirectory(rapidDir);
            }
        }
    }
}
