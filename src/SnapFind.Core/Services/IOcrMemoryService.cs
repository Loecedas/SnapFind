namespace SnapFind.Core.Services;

/// <summary>OCR 内存整理抽象（把 UI 与 OcrHelper 静态实现解耦）。默认实现见 SnapFind.Ocr.OcrMemoryService。</summary>
public interface IOcrMemoryService
{
    void RequestTrim(int delayMs = 500);
    void TrimWorkingSet();
    void Optimize();
}
