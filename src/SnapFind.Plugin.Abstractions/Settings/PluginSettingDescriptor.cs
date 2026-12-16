using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace SnapFind.Plugin.Abstractions;

/// <summary>
/// 设置项类型常量。plugin.json 的 <c>settings[].type</c> 只认这些值；
/// 未知值按 <c>string</c> 处理（保证新宿主遇到旧插件/新写法时不至于打不开设置页）。
/// </summary>
public static class PluginSettingTypes
{
    public const string Bool = "bool";
    public const string String = "string";
    public const string Number = "number";
    public const string Enum = "enum";
    public const string Path = "path";
    public const string Secret = "secret";
    public const string Hotkey = "hotkey";
    public const string Action = "action";
    public const string Group = "group";
    public const string Text = "text";

    /// <summary>全部合法类型（顺序即文档/诊断展示顺序）。</summary>
    public static IReadOnlyList<string> All { get; } = new[]
    {
        Bool, String, Number, Enum, Path, Secret, Hotkey, Action, Group, Text
    };

    /// <summary>类型是否合法（大小写不敏感）。</summary>
    public static bool IsKnown(string? type)
    {
        return !string.IsNullOrWhiteSpace(type) &&
               All.Contains(type!.Trim(), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>把声明里的类型规范化为小写合法值；为空或未知时回退 <c>string</c>。</summary>
    public static string Normalize(string? type)
    {
        if (string.IsNullOrWhiteSpace(type)) return String;

        string trimmed = type!.Trim().ToLowerInvariant();
        return All.Contains(trimmed, StringComparer.Ordinal) ? trimmed : String;
    }
}

/// <summary><c>visibleWhen</c> 支持的两种比较方式。</summary>
public enum PluginSettingConditionOperator
{
    /// <summary><c>key == value</c></summary>
    Equal,
    /// <summary><c>key != value</c></summary>
    NotEqual
}

/// <summary>
/// 单个设置项的 schema 声明（plugin.json 的 <c>settings[]</c>）。
/// 所有字段都是可选的：旧清单不写 settings 完全不受影响，新清单少写字段也能渲染。
/// 反序列化由 System.Text.Json 完成，未知字段被忽略。
/// </summary>
public sealed class PluginSettingDescriptor
{
    private List<string> _values = new();
    private List<string> _valueLabels = new();
    private List<string> _valueLabelsEn = new();
    private List<PluginSettingDescriptor> _items = new();

    /// <summary>设置键（宿主存储 settings.json 与插件 <c>GetSetting</c> 都用它）。</summary>
    public string Key { get; set; } = "";

    /// <summary>
    /// 类型字符串，取值见 <see cref="PluginSettingTypes"/>。原样保留（便于诊断），
    /// 实际渲染请用 <see cref="NormalizedType"/>。
    /// </summary>
    public string Type { get; set; } = PluginSettingTypes.String;

    /// <summary>中文显示名。</summary>
    public string? Label { get; set; }

    /// <summary>英文显示名；缺省时回退中文。</summary>
    public string? LabelEn { get; set; }

    /// <summary>中文说明。</summary>
    public string? Description { get; set; }

    /// <summary>英文说明；缺省时回退中文。</summary>
    public string? DescriptionEn { get; set; }

    /// <summary>
    /// 默认值，可为任意 JSON 值（bool/number/string）。
    /// 读取请走 <see cref="GetDefaultAs{T}"/> / <see cref="GetDefaultBool"/> 等方法：
    /// 类型不匹配时回退到类型默认值，不让坏清单把设置页打挂。
    /// </summary>
    public JsonElement? Default { get; set; }

    /// <summary>enum 的候选值；<c>values</c> 被写成 null 时自动替换为空集合。</summary>
    public List<string> Values
    {
        get => _values;
        set => _values = value == null ? new List<string>() : value.Where(v => v != null).ToList();
    }

    /// <summary>enum 候选项的显示名（可选，与 <see cref="Values"/> 按下标对应）。</summary>
    public List<string> ValueLabels
    {
        get => _valueLabels;
        set => _valueLabels = value == null ? new List<string>() : value.Where(v => v != null).ToList();
    }

    /// <summary>enum 候选项的英文显示名（可选，与 <see cref="Values"/> 按下标对应；缺省时回退 <see cref="ValueLabels"/>）。</summary>
    public List<string> ValueLabelsEn
    {
        get => _valueLabelsEn;
        set => _valueLabelsEn = value == null ? new List<string>() : value.Where(v => v != null).ToList();
    }

    /// <summary>number 的最小值。</summary>
    public double? Min { get; set; }

    /// <summary>number 的最大值。</summary>
    public double? Max { get; set; }

    /// <summary>number 的步进。</summary>
    public double? Step { get; set; }

    /// <summary>text 是否多行。</summary>
    public bool Multiline { get; set; }

    /// <summary>输入框占位提示。</summary>
    public string? Placeholder { get; set; }

    /// <summary>输入校验正则（宿主用，注意正则本身写错时按“不校验”处理）。</summary>
    public string? Pattern { get; set; }

    /// <summary>校验失败时的提示文案（中文）。</summary>
    public string? ErrorMessage { get; set; }

    /// <summary>
    /// 可见性条件，只支持三种写法：<c>key</c>（该值为真时可见）、
    /// <c>key == value</c>、<c>key != value</c>。解析请用 <see cref="TryParseVisibleWhen"/>。
    /// </summary>
    public string? VisibleWhen { get; set; }

    /// <summary>hotkey 的默认手势，格式与现有热键一致（如 <c>Control,Shift+B</c>）。</summary>
    public string? DefaultGesture { get; set; }

    /// <summary>action 按钮的回调标识（插件据此在宿主回调里认出是哪个按钮）。</summary>
    public string? ActionId { get; set; }

    /// <summary>action 行的左侧主标题（中文，可选；留空时仅展示 description）。</summary>
    public string? Title { get; set; }

    /// <summary>action 行的左侧主标题（英文，可选）。</summary>
    public string? TitleEn { get; set; }

    /// <summary>action 行的状态徽标（中文，可选，例如“约 7.4 MB”）。</summary>
    public string? Badge { get; set; }

    /// <summary>action 行的状态徽标（英文，可选）。</summary>
    public string? BadgeEn { get; set; }

    /// <summary>action 行徽标色调（可选："success" 绿色，其余默认中性灰）。</summary>
    public string? BadgeTone { get; set; }

    /// <summary>action 按钮样式（可选："primary" 使用主色蓝按钮，其余使用常规白底按钮）。</summary>
    public string? ButtonStyle { get; set; }

    /// <summary>secret 在开关关闭时是否清除已存值（避免留着一份没人用的密钥）。</summary>
    public bool WipeOnDisable { get; set; }

    /// <summary>group 的子项；<c>items</c> 被写成 null 时自动替换为空集合。</summary>
    public List<PluginSettingDescriptor> Items
    {
        get => _items;
        set => _items = value == null ? new List<PluginSettingDescriptor>() : value.Where(i => i != null).ToList();
    }

    /// <summary>规范化后的类型：空/未知 → <c>string</c>；enum 没有候选值也按 string 处理。</summary>
    public string NormalizedType
    {
        get
        {
            string type = PluginSettingTypes.Normalize(Type);
            if (type == PluginSettingTypes.Enum && Values.Count == 0) return PluginSettingTypes.String;
            return type;
        }
    }

    /// <summary>是否真的声明了默认值（JSON null 视为“没声明”）。</summary>
    public bool HasDefault =>
        Default is { } value &&
        value.ValueKind != JsonValueKind.Null &&
        value.ValueKind != JsonValueKind.Undefined;

    /// <summary>显示名：英文缺失回退中文，中文也缺失回退 Key。</summary>
    public string LabelFor(bool isEnglish)
    {
        string preferred = isEnglish ? (LabelEn ?? "") : (Label ?? "");
        if (!string.IsNullOrWhiteSpace(preferred)) return preferred;
        if (!string.IsNullOrWhiteSpace(Label)) return Label!;
        if (!string.IsNullOrWhiteSpace(LabelEn)) return LabelEn!;
        return Key ?? "";
    }

    /// <summary>说明文案：英文缺失回退中文；都没有时返回空串（不要拿 Key 当说明）。</summary>
    public string DescriptionFor(bool isEnglish)
    {
        string preferred = isEnglish ? (DescriptionEn ?? "") : (Description ?? "");
        if (!string.IsNullOrWhiteSpace(preferred)) return preferred;
        if (!string.IsNullOrWhiteSpace(Description)) return Description!;
        if (!string.IsNullOrWhiteSpace(DescriptionEn)) return DescriptionEn!;
        return "";
    }

    public string TitleFor(bool isEnglish)
    {
        string preferred = isEnglish ? (TitleEn ?? "") : (Title ?? "");
        if (!string.IsNullOrWhiteSpace(preferred)) return preferred;
        if (!string.IsNullOrWhiteSpace(Title)) return Title!;
        if (!string.IsNullOrWhiteSpace(TitleEn)) return TitleEn!;
        return "";
    }

    public string BadgeFor(bool isEnglish)
    {
        string preferred = isEnglish ? (BadgeEn ?? "") : (Badge ?? "");
        if (!string.IsNullOrWhiteSpace(preferred)) return preferred;
        if (!string.IsNullOrWhiteSpace(Badge)) return Badge!;
        if (!string.IsNullOrWhiteSpace(BadgeEn)) return BadgeEn!;
        return "";
    }

    /// <summary>该类型在“没有默认值 / 默认值类型不对”时使用的值。</summary>
    public object GetTypeDefaultValue()
    {
        return NormalizedType switch
        {
            PluginSettingTypes.Bool => false,
            PluginSettingTypes.Number => 0d,
            PluginSettingTypes.Enum => Values.Count > 0 ? Values[0] : "",
            _ => ""
        };
    }

    /// <summary>
    /// 按指定类型读取默认值；声明缺失、JSON 值类型不匹配、反序列化异常都返回 <paramref name="fallback"/>。
    /// </summary>
    public T? GetDefaultAs<T>(T? fallback = default)
    {
        if (!HasDefault) return fallback;

        try
        {
            return Default!.Value.Deserialize<T>() is { } value ? value : fallback;
        }
        catch
        {
            return fallback;
        }
    }

    /// <summary>读取 bool 默认值：兼容 <c>true</c>/<c>"true"</c>/<c>1</c>/<c>"on"</c> 等写法。</summary>
    public bool GetDefaultBool(bool fallback = false)
    {
        if (!HasDefault) return fallback;

        try
        {
            JsonElement value = Default!.Value;
            if (value.ValueKind == JsonValueKind.True) return true;
            if (value.ValueKind == JsonValueKind.False) return false;
            if (value.ValueKind == JsonValueKind.Number) return value.GetDouble() != 0d;
            if (value.ValueKind == JsonValueKind.String)
            {
                string text = (value.GetString() ?? "").Trim();
                if (text.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
                if (text.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
                if (text == "1") return true;
                if (text == "0") return false;
                if (text.Equals("on", StringComparison.OrdinalIgnoreCase)) return true;
                if (text.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
            }
        }
        catch
        {
            // 回退
        }

        return fallback;
    }

    /// <summary>读取 number 默认值：兼容数字字符串；其余情况回退。</summary>
    public double GetDefaultNumber(double fallback = 0d)
    {
        if (!HasDefault) return fallback;

        try
        {
            JsonElement value = Default!.Value;
            if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out double number)) return number;
            if (value.ValueKind == JsonValueKind.String)
            {
                string text = (value.GetString() ?? "").Trim();
                if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out double parsed))
                {
                    return parsed;
                }
            }
        }
        catch
        {
            // 回退
        }

        return fallback;
    }

    /// <summary>读取字符串默认值：只接受 JSON 字符串，其他类型回退。</summary>
    public string GetDefaultString(string fallback = "")
    {
        if (!HasDefault) return fallback;

        try
        {
            JsonElement value = Default!.Value;
            if (value.ValueKind == JsonValueKind.String) return value.GetString() ?? fallback;
        }
        catch
        {
            // 回退
        }

        return fallback;
    }

    /// <summary>enum 第 <paramref name="index"/> 项的显示名：缺显示名时用值本身。</summary>
    public string ValueLabelAt(int index) => ValueLabelAt(index, isEnglish: false);

    /// <summary>enum 第 <paramref name="index"/> 项的显示名：英文缺失时依次回退中文显示名与值本身。</summary>
    public string ValueLabelAt(int index, bool isEnglish)
    {
        if (index < 0 || index >= Values.Count) return "";
        if (isEnglish && index < ValueLabelsEn.Count && !string.IsNullOrWhiteSpace(ValueLabelsEn[index])) return ValueLabelsEn[index];
        if (index < ValueLabels.Count && !string.IsNullOrWhiteSpace(ValueLabels[index])) return ValueLabels[index];
        return Values[index];
    }

    /// <summary>
    /// 解析 <see cref="VisibleWhen"/>。语法只支持 <c>key</c>、<c>key == value</c>、<c>key != value</c>；
    /// 其他写法返回 false（调用方应保守地视为“可见”）。
    /// </summary>
    public bool TryParseVisibleWhen(
        out string conditionKey,
        out PluginSettingConditionOperator conditionOperator,
        out string? expectedValue)
    {
        conditionKey = "";
        conditionOperator = PluginSettingConditionOperator.Equal;
        expectedValue = null;

        string text = (VisibleWhen ?? "").Trim();
        if (text.Length == 0) return false;

        int notEqual = text.IndexOf("!=", StringComparison.Ordinal);
        int equal = text.IndexOf("==", StringComparison.Ordinal);

        // "!=" 必须先判断：否则 "a != b" 会被 "==" 误判。
        if (notEqual >= 0 && (equal < 0 || notEqual < equal))
        {
            conditionKey = text.Substring(0, notEqual).Trim();
            expectedValue = Unquote(text.Substring(notEqual + 2).Trim());
            conditionOperator = PluginSettingConditionOperator.NotEqual;
            return conditionKey.Length > 0;
        }

        if (equal >= 0)
        {
            conditionKey = text.Substring(0, equal).Trim();
            expectedValue = Unquote(text.Substring(equal + 2).Trim());
            conditionOperator = PluginSettingConditionOperator.Equal;
            return conditionKey.Length > 0;
        }

        // 只写 key：值“为真”时可见。
        if (text.IndexOfAny(new[] { '=', '<', '>', '!', '(', ')', '&', '|' }) >= 0) return false;
        conditionKey = text;
        return true;
    }

    /// <summary>
    /// 用给定的取值函数判断本项是否可见。
    /// 条件非法、取不到值、读取抛异常时一律返回 true（宁可多显示，也不要把设置项藏掉）。
    /// </summary>
    public bool IsVisible(Func<string, string?>? readValue)
    {
        if (string.IsNullOrWhiteSpace(VisibleWhen)) return true;
        if (readValue == null) return true;
        if (!TryParseVisibleWhen(out string key, out var op, out string? expected)) return true;

        string? actual;
        try { actual = readValue(key); }
        catch { return true; }

        if (expected == null)
        {
            // 只写 key：按布尔语义判断。
            return IsTruthy(actual);
        }

        bool equal = string.Equals((actual ?? "").Trim(), expected, StringComparison.OrdinalIgnoreCase);
        return op == PluginSettingConditionOperator.Equal ? equal : !equal;
    }

    /// <summary>兼容常见布尔写法；未知值按“非空即可见”处理。</summary>
    private static bool IsTruthy(string? text)
    {
        string value = (text ?? "").Trim();
        if (value.Length == 0) return false;
        if (value.Equals("true", StringComparison.OrdinalIgnoreCase)) return true;
        if (value.Equals("false", StringComparison.OrdinalIgnoreCase)) return false;
        if (value == "1" || value.Equals("on", StringComparison.OrdinalIgnoreCase)) return true;
        if (value == "0" || value.Equals("off", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private static string Unquote(string text)
    {
        if (text.Length >= 2)
        {
            char first = text[0];
            char last = text[text.Length - 1];
            if ((first == '"' && last == '"') || (first == '\'' && last == '\''))
            {
                return text.Substring(1, text.Length - 2).Trim();
            }
        }

        return text;
    }
}
