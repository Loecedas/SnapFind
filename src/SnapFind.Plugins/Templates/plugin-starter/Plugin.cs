using System.Windows;
using System.Windows.Controls;
using SnapFind.Plugin.Abstractions;

namespace __NS__;

/// <summary>
/// __ZH__ / __EN__ 的起始插件。
///
/// 已经替你接好的部分（不要删）：
/// 1. 中英文双语：所有可见文字都走 L(zh, en)，并且订阅 OnLanguageChanged 即时刷新；
/// 2. 配置读写：LoadPluginConfig / SavePluginConfig，开关改动自动保存；
/// 3. 设置区块：CreateSettingsSection 用宿主资源画控件，导入后与 SnapFind 卡片同一套观感；
/// 4. 一个结果窗口动作示例（IResultAction）。
///
/// 你要改的只有 TODO 标出的业务逻辑。不要改 .csproj，不要硬编码颜色和字号以外的样式。
/// </summary>
public sealed class __CLASS__ : IPlugin, IResultAction, IUiContribution
{
    private IHostServices _host = null!;
    private Config _config = new();
    private IDisposable? _languageSubscription;
    private readonly List<Action> _textUpdaters = new();

    public PluginManifest Manifest { get; } = new()
    {
        Id = "__ID__",
        Name = "__ZH__",
        Version = "1.0.0",
        Entry = "__CLASS__.dll",
        ApiVersion = 2
    };

    private bool IsEnglish => _host is not null &&
        _host.Language.StartsWith("en", StringComparison.OrdinalIgnoreCase);

    /// <summary>唯一的文案出口：中文在前、英文在后，任何用户能看到的地方都必须经过它。</summary>
    private string L(string zh, string en) => IsEnglish ? en : zh;

    // ───────────────────────── 生命周期 ─────────────────────────

    public Task InitializeAsync(IHostServices host)
    {
        _host = host;
        _config = host.LoadPluginConfig<Config>() ?? new Config();
        // plugin.json 里的 settings 由宿主统一设置页写入 SettingsStore；
        // 需要读取时用 host.GetSetting<bool>("enabled")（默认值由宿主在首次打开设置页时落盘）。
        // 本模板仍保留 LoadPluginConfig 示例，方便对比旧的自由配置方式。
        // 只在这里读配置，不注册热键、不建窗口（宿主会阻塞等待本方法返回）。
        _languageSubscription = host.OnLanguageChanged(_ =>
        {
            foreach (Action update in _textUpdaters)
            {
                try { update(); } catch { }
            }
        });
        host.Log("__EN__ initialized");
        return Task.CompletedTask;
    }

    public Task ActivateAsync()
    {
        // 热键必须在这里注册、在 DeactivateAsync 里释放，否则关掉插件后仍会触发。
        return Task.CompletedTask;
    }

    public Task DeactivateAsync() => Task.CompletedTask;

    public void Dispose()
    {
        _languageSubscription?.Dispose();
        _languageSubscription = null;
    }

    // ───────────────────── 能力：结果窗口动作 ─────────────────────

    string IResultAction.Id => "__ID__.count";

    string IResultAction.DisplayName => L("统计字数", "Count characters");

    // true = 直接显示为结果窗口按钮（最多两个），false = 收进「插件」菜单。
    bool IResultAction.IsPrimary => false;

    Task<bool> IResultAction.ExecuteAsync(ResultActionContext ctx)
    {
        // TODO: 换成你的业务逻辑。这里只演示结果窗口拿到的文本怎么用。
        int chars = ctx.Text?.Length ?? 0;
        _host.ShowNotification(L("__ZH__", "__EN__"), L($"共 {chars} 个字符", $"{chars} characters"));
        return Task.FromResult(true);
    }

    // ─────────────────────── 能力：设置区块 ───────────────────────

    FrameworkElement? IUiContribution.CreateOcrPanel(TextBox resultTextBox) => null;

    // 卡片正文只留宿主渲染的描述 + 权限：插件不往卡片塞设置区块。
    FrameworkElement? IUiContribution.CreateSettingsSection() => null;

    // 设置入口由宿主渲染在操作栏（与 目录/删除 并排）。
    // 本模板已经在 plugin.json 里声明了 settings：宿主会用它渲染统一设置弹窗，
    // 因此下面这段自绘弹窗通常不会触发，只作为「新机制无法承载时的旧路径」保留。
    bool IUiContribution.HasSettingsDialog => true;

    // 旧路径：仅当 plugin.json 的 settings 无法表达你的 UI（例如需要实时预览）时才使用。
    // 新代码优先声明 settings；确需自绘时改成返回控件、由宿主套统一外壳。
    void IUiContribution.ShowSettingsDialog()
    {
        var dialog = new Window
        {
            Title = L("设置", "Settings"),
            Width = 420,
            SizeToContent = SizeToContent.Height,
            ResizeMode = ResizeMode.NoResize,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Owner = Application.Current?.MainWindow,
            Content = new Border { Padding = new Thickness(14), Child = BuildSettingsSection() }
        };
        dialog.SetResourceReference(Window.BackgroundProperty, "ThemeWindowBg");
        dialog.ShowDialog();
    }

    // 新机制：返回 null 表示交给宿主按 plugin.json 的 settings 渲染统一设置页。
    FrameworkElement? IUiContribution.CreateSettingsDialogContent() => null;

    private FrameworkElement BuildSettingsSection()
    {
        var section = new StackPanel { Margin = new Thickness(0, 6, 0, 0) };

        // 行结构永远是「左文字 * 列 / 右控件 Auto 列」，不要塞进同一个单元格。
        var row = new Grid { Margin = new Thickness(0, 0, 0, 2) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var texts = new StackPanel
        {
            Margin = new Thickness(0, 0, 16, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var label = new TextBlock { FontSize = 12 };
        label.SetResourceReference(TextBlock.ForegroundProperty, "TextMain");
        var hint = new TextBlock
        {
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 2, 0, 0)
        };
        hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondary");

        texts.Children.Add(label);
        texts.Children.Add(hint);
        row.Children.Add(texts);

        // 开关：用插件自带的模板（PluginStyles.xaml）。
        // 不要直接套宿主的 FluentSwitchStyle：它的 IsMouseOver 触发器会把已勾选的白色滑块刷成 #383838，
        // 表现就是“打开状态下鼠标一悬停，滑块变黑”。详见 references/wpf-pitfalls.md §9。
        var toggle = new CheckBox
        {
            IsChecked = _config.Enabled,
            VerticalAlignment = VerticalAlignment.Center,
            FocusVisualStyle = TryResource("FocusRing") as Style
        };
        PluginStyles.ApplySwitch(toggle); // 加载失败会自动回退到宿主模板，不会让面板打不开
        toggle.Checked += (_, _) => Persist(true);
        toggle.Unchecked += (_, _) => Persist(false);
        Grid.SetColumn(toggle, 1);
        row.Children.Add(toggle);

        var meta = new TextBlock { FontSize = 11, Margin = new Thickness(0, 4, 0, 0) };
        meta.SetResourceReference(TextBlock.ForegroundProperty, "TextMuted");

        void ApplyText()
        {
            label.Text = L("示例开关", "Sample switch");
            hint.Text = L("打开后执行本插件的示例逻辑；改动会自动保存。", "Runs the sample logic while on. Changes save automatically.");
            meta.Text = L("修改会自动保存。", "Changes are saved automatically.");
        }

        ApplyText();
        _textUpdaters.Add(ApplyText);

        section.Children.Add(row);
        section.Children.Add(meta);
        return section;
    }

    private void Persist(bool enabled)
    {
        _config.Enabled = enabled;
        _host.SavePluginConfig(_config); // 每次变更都写盘，用户不需要再点保存
    }

    private object? TryResource(object key) => Application.Current?.TryFindResource(key);

    private sealed class Config
    {
        public bool Enabled { get; set; } = true;
    }
}
