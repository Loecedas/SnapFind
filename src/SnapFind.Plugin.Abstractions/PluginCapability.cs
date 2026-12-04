namespace SnapFind.Plugin.Abstractions;

/// <summary>运行时能力名（用于设置页/诊断展示）。</summary>
public static class PluginCapability
{
    public const string TextTransform = "text-transform";
    public const string Command = "command";
    public const string ResultAction = "result-action";
    public const string SearchProvider = "search-provider";
    public const string ExportSink = "export-sink";
    public const string OcrEngine = "ocr-engine";
    public const string OcrPreProcessor = "ocr-pre-processor";
    public const string Events = "events";
    public const string Ui = "ui";
    public const string Hotkey = "hotkey";
}
