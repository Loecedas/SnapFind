using System.Collections.Generic;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 搜索源扩展点：插件可以提供自己的搜索目标（内部 Wiki、垂直搜索等）。
/// 宿主把它加入结果窗口的搜索菜单；只负责拼 URL，是否联网由用户点击决定。
/// </summary>
public interface ISearchProvider
{
    string Id { get; }
    string DisplayName { get; }
    bool IsEnabled => true;

    /// <summary>把查询词拼成完整 URL（http/https）。</summary>
    string BuildUrl(string query);
}

/// <summary>一个插件可以提供多个搜索源。</summary>
public interface ISearchProviderProvider
{
    IEnumerable<ISearchProvider> GetSearchProviders();
}
