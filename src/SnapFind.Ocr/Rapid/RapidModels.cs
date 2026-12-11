using System;
using System.Drawing;

namespace SnapFind.Rapid
{
    public sealed record RapidOcrModelSet
    {
        public string DetModelPath { get; init; } = string.Empty;
        public string ClsModelPath { get; init; } = string.Empty;
        public string RecModelPath { get; init; } = string.Empty;
        public string KeysPath { get; init; } = string.Empty;
        public float[] DetMean { get; init; } = { 127.5f, 127.5f, 127.5f };
        public float[] DetStd { get; init; } = { 127.5f, 127.5f, 127.5f };

        public static RapidOcrModelSet PPOCRv6Tiny { get; } = new()
        {
            DetModelPath = @"models\v6\PP-OCRv6_det_tiny.onnx",
            ClsModelPath = @"models\v5\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx",
            RecModelPath = @"models\v6\PP-OCRv6_rec_tiny.onnx",
            KeysPath = @"models\v6\ppocrv6_tiny_dict.txt",
            DetMean = new[] { 127.5f, 127.5f, 127.5f },
            DetStd = new[] { 127.5f, 127.5f, 127.5f }
        };

        public static RapidOcrModelSet PPOCRv6Small { get; } = new()
        {
            DetModelPath = @"models\v6\PP-OCRv6_det_small.onnx",
            ClsModelPath = @"models\v5\ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx",
            RecModelPath = @"models\v6\PP-OCRv6_rec_small.onnx",
            KeysPath = @"models\v6\ppocrv6_dict.txt",
            DetMean = new[] { 127.5f, 127.5f, 127.5f },
            DetStd = new[] { 127.5f, 127.5f, 127.5f }
        };
    }

    public sealed record RapidOcrOptions
    {
        public int Padding { get; init; } = 50;
        public int ImgResize { get; init; } = 1024;
        public int LimitSideLen { get; init; } = 736;
        public int MaxSideLen { get; init; } = 2000;
        public int MinSideLen { get; init; } = 30;
        public float WidthHeightRatio { get; init; } = -1f;
        public int MinHeight { get; init; } = 30;
        public float TextScore { get; init; } = 0.5f;
        public float ClsThresh { get; init; } = 0.9f;
        public bool ClsPreserveAspectRatio { get; init; } = true;
        public int RecMaxDegreeOfParallelism { get; init; } = 1;
        public float BoxScoreThresh { get; init; } = 0.5f;
        public float BoxThresh { get; init; } = 0.3f;
        public float UnClipRatio { get; init; } = 1.6f;
        public bool DoAngle { get; init; } = true;
        public bool MostAngle { get; init; } = false;

        public static RapidOcrOptions Default { get; } = new();
    }

    internal sealed class TextBox
    {
        public Point[] Points { get; init; } = Array.Empty<Point>();
        public float Score { get; init; }
    }

    public sealed class TextBlock
    {
        public Point[] BoxPoints { get; init; } = Array.Empty<Point>();
        public float BoxScore { get; init; }
        public int AngleIndex { get; init; }
        public float AngleScore { get; init; }
        public string Text { get; init; } = string.Empty;
        public float[] CharScores { get; init; } = Array.Empty<float>();
    }

    public sealed class OcrResult
    {
        public TextBlock[] TextBlocks { get; init; } = Array.Empty<TextBlock>();
        public string StrRes { get; init; } = string.Empty;
    }
}
