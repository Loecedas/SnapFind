using SnapFind.Core.Services;

namespace SnapFind
{
    /// <summary>IOcrMemoryService 的默认实现：委托现有 OcrHelper 内存整理方法。</summary>
    public sealed class OcrMemoryService : IOcrMemoryService
    {
        public void RequestTrim(int delayMs = 500) => OcrHelper.RequestMemoryTrim(delayMs);
        public void TrimWorkingSet() => OcrHelper.TrimWorkingSet();
        public void Optimize() => OcrHelper.OptimizeMemory();
    }
}
