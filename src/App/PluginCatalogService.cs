using System.Collections.Generic;
using System.Linq;
using SnapFind.Core.Services;

namespace SnapFind
{
    /// <summary>IPluginCatalogService 的默认实现：委托现有 PluginManager 查询方法。</summary>
    public sealed class PluginCatalogService : IPluginCatalogService
    {
        public IReadOnlyList<string> GetInstalledPluginIds() =>
            PluginManager.GetInstalledPlugins().Select(p => p.Id).ToList();

        public bool IsTranslationPluginAvailable => PluginManager.IsTranslationPluginAvailable;

        public int TextTransformCount => PluginManager.GetTextTransforms().Count;

        public int CommandCount => PluginManager.GetCommands().Count;

        public int ResultActionCount => PluginManager.GetResultActions().Count;
    }
}
