using System;
using System.Windows;
using System.Windows.Controls;

namespace __NS__;

/// <summary>
/// 插件自带的下拉 / 开关模板（<c>PluginStyles.xaml</c>）。
///
/// 为什么不用宿主的：插件是给别人导入到**官方宿主**里用的，宿主模板的细节（下拉弹层投影、
/// 悬停与选中同色、勾选态悬停把白滑块刷黑）我们改不了，也不能要求用户换宿主。
///
/// 加载方式刻意用**相对 pack URI**（和 XAML 生成的 InitializeComponent 同一套）：
/// 插件被宿主加载进独立 AssemblyLoadContext 时，绝对 pack URI 可能解析不到程序集；
/// 失败就回退到宿主模板，宁可样式普通也不能让窗口打不开。
/// </summary>
internal static class PluginStyles
{
    private static bool _loaded;
    private static Style? _comboBox;
    private static Style? _comboBoxItem;
    private static Style? _switch;

    public static void ApplyComboBox(ComboBox combo)
    {
        EnsureLoaded();
        if (_comboBox != null) combo.Style = _comboBox;
        else if (Application.Current?.TryFindResource("ThemeComboBoxTemplate") is ControlTemplate hostTemplate)
        {
            combo.Template = hostTemplate;
        }

        if (_comboBoxItem != null) combo.ItemContainerStyle = _comboBoxItem;
    }

    public static void ApplySwitch(CheckBox toggle)
    {
        EnsureLoaded();
        if (_switch != null)
        {
            toggle.Style = _switch;
            return;
        }

        if (Application.Current?.TryFindResource("FluentSwitchStyle") is Style hostSwitch) toggle.Style = hostSwitch;
    }

    private static void EnsureLoaded()
    {
        if (_loaded) return;
        _loaded = true;

        try
        {
            var dictionary = (ResourceDictionary)Application.LoadComponent(
                new Uri("/__ID__;component/PluginStyles.xaml", UriKind.Relative));

            _comboBox = dictionary["PluginComboBox"] as Style;
            _comboBoxItem = dictionary["PluginComboBoxItem"] as Style;
            _switch = dictionary["PluginSwitch"] as Style;
        }
        catch (Exception)
        {
            // 资源加载失败：调用方回退到宿主模板。
        }
    }
}
