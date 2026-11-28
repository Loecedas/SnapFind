using SnapFind.Core.Services;

namespace SnapFind
{
    /// <summary>
    /// 组合根：集中构造服务实现，供 UI 逐步改为依赖接口（Phase 1 仅搭建，不改变现有调用点）。
    /// 后续把各窗口的静态调用替换为注入本服务的接口即可，无需改动实现。
    /// </summary>
    public static class AppServices
    {
        public static IClipboardService Clipboard { get; } = new ClipboardService();
        public static IPluginCatalogService PluginCatalog { get; } = new PluginCatalogService();
        public static IOcrMemoryService OcrMemory { get; } = new OcrMemoryService();
    }
}
