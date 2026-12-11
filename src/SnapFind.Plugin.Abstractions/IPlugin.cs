using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 插件入口契约。一个插件 = 一个实现 <see cref="IPlugin"/> 的类；
/// 额外实现的能力接口（ITextTransform / IResultAction / ...）由宿主自动发现并接入。
/// </summary>
public interface IPlugin : IDisposable
{
    PluginManifest Manifest { get; }
    Task InitializeAsync(IHostServices host);
    Task ActivateAsync();
    Task DeactivateAsync();

    // 插件当前实际生效的全局快捷键：修饰键（逗号分隔，如 "Control,Shift"）+ 主键（如 "D"）。
    //
    // 用「默认接口成员」实现，是为了让宿主和插件可以错版升级：
    //   - 老插件 + 新宿主：老插件没实现这两个成员，宿主拿到空串，回退到 manifest.DefaultHotkey；
    //   - 新插件 + 老宿主：新插件多出来的公开属性对老宿主只是普通属性，插件照常加载，不会 TypeLoadException。
    // 插件只要写出同名公开属性即可覆盖。
    string CurrentHotkeyModifiers => "";
    string CurrentHotkeyKey => "";

    // 宿主在插件卡片上录制新快捷键时调用；返回 false 表示该插件不接受由宿主改写。
    bool TrySetHotkey(string modifiers, string key) => false;


    /// <summary>插件当前生效的热键列表（设置页展示/重绑用）。默认空。</summary>
    IReadOnlyList<PluginHotkeyBinding> GetHotkeys() => Array.Empty<PluginHotkeyBinding>();

    /// <summary>按声明 id 重绑热键；返回 false 表示插件不接受由宿主改写。</summary>
    bool TryRebindHotkey(string id, string gesture) => false;

    /// <summary>所有业务窗口关闭并闲置后触发，供插件释放重型缓存或推理会话。</summary>
    void OnIdleTrim() { }
}
