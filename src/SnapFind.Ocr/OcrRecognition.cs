using System;
using System.Collections.Generic;

namespace SnapFind
{
    /// <summary>一个识别块及其置信度（坐标已映射回原图像素）。</summary>
    public sealed class OcrRecognizedBlock
    {
        public OcrBlockInfo Block { get; init; } = new OcrBlockInfo();
        public float Score { get; init; }
    }

    /// <summary>
    /// 一次识别结果：文本 + 文本块坐标。
    /// <see cref="BlocksAvailable"/> 为 false 表示本次没有走宿主内置引擎
    /// （例如配置的是插件 OCR 引擎，或初始化失败），此时 <see cref="Blocks"/> 为空。
    /// </summary>
    public sealed class OcrRecognition
    {
        public string Text { get; init; } = "";
        public IReadOnlyList<OcrRecognizedBlock> Blocks { get; init; } = Array.Empty<OcrRecognizedBlock>();
        public bool BlocksAvailable { get; init; }
    }
}
