using System.Collections.Generic;

namespace SnapFind.Core.Services;

/// <summary>插件目录/能力只读查询抽象。默认实现见 SnapFind.Plugins.PluginCatalogService。</summary>
public interface IPluginCatalogService
{
    IReadOnlyList<string> GetInstalledPluginIds();
    bool IsTranslationPluginAvailable { get; }
    int TextTransformCount { get; }
    int CommandCount { get; }
    int ResultActionCount { get; }
}
