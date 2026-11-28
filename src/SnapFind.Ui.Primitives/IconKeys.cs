namespace SnapFind
{
    /// <summary>
    /// 阶段 1.3 图标语义键（IconKey）：业务侧将来只引用这里的稳定键名，
    /// 整体替换图标体系时只改本文件与 Icons.xaml 之间的映射，不动调用点。
    ///
    /// 本批次只建映射层：src/SnapFind.Ui/Theme/Icons.xaml 里的 GeoXxx Geometry
    /// 资源原样保留、路径数据未改；现有调用点（Theme\ 以外的 XAML / 代码）尚未替换为语义键。
    /// 完整对照表（GeoXxx → 语义键 → 含义 / 来源）见 src/SnapFind.Ui/Theme/IconKey-Mapping.md。
    /// </summary>
    public static class IconKeys
    {
        // ── 品牌 / 入口 ──────────────────────────────────────────────────────

        /// <summary>Logo（自有标记）。映射现有资源键 GeoLogo；来源：Custom · SnapFind Mark（取景框角标 + 查找镜）。</summary>
        public const string Logo = "IconLogo";

        /// <summary>截图 / 识别入口。映射现有资源键 GeoScan；来源：Lucide · scan-line。</summary>
        public const string Scan = "IconScan";

        /// <summary>设置 / 分类网格入口。映射现有资源键 GeoGrid；来源：Lucide · layout-grid。</summary>
        public const string Grid = "IconGrid";

        /// <summary>快捷键导航。映射现有资源键 GeoKeyboard；来源：Lucide · keyboard。</summary>
        public const string Keyboard = "IconKeyboard";

        /// <summary>OCR 引擎。映射现有资源键 GeoCpu；来源：Lucide · cpu。</summary>
        public const string Cpu = "IconCpu";

        /// <summary>插件 / 扩展能力。映射现有资源键 GeoPlug；来源：Lucide · puzzle。</summary>
        public const string Plug = "IconPlug";

        /// <summary>设置项滑杆。映射现有资源键 GeoSettings；来源：Lucide · settings-2。</summary>
        public const string Settings = "IconSettings";

        // ── 信息 / 状态 ──────────────────────────────────────────────────────

        /// <summary>通用信息。映射现有资源键 GeoInfo；来源：Lucide · info。</summary>
        public const string Info = "IconInfo";

        /// <summary>确认 / 成功 / 完成。映射现有资源键 GeoCheck；来源：Lucide · check。</summary>
        public const string Check = "IconCheck";

        /// <summary>隐私与安全承诺。映射现有资源键 GeoShield；来源：Lucide · shield-check。</summary>
        public const string Shield = "IconShield";

        /// <summary>警告。映射现有资源键 GeoWarning；来源：Lucide · triangle-alert。</summary>
        public const string Warning = "IconWarning";

        /// <summary>错误。映射现有资源键 GeoError；来源：Lucide · circle-x。</summary>
        public const string Error = "IconError";

        /// <summary>询问 / 帮助。映射现有资源键 GeoQuestion；来源：Lucide · circle-help。</summary>
        public const string Question = "IconQuestion";

        /// <summary>问题反馈。映射现有资源键 GeoFeedback；来源：Lucide · message-square-warning。</summary>
        public const string Feedback = "IconFeedback";

        // ── 链接 / 外链 / 品牌 ───────────────────────────────────────────────

        /// <summary>通用 URL / 链接。映射现有资源键 GeoLink；来源：Lucide · link-2。</summary>
        public const string Link = "IconLink";

        /// <summary>官方网站。映射现有资源键 GeoGlobe；来源：Lucide · globe。</summary>
        public const string Globe = "IconGlobe";

        /// <summary>外链尾标。映射现有资源键 GeoExternal；来源：Lucide · arrow-up-right。</summary>
        public const string External = "IconExternal";

        /// <summary>GitHub 品牌入口。映射现有资源键 GeoGithub；来源：Simple Icons · github。</summary>
        public const string Github = "IconGithub";

        // ── 动作 ──────────────────────────────────────────────────────────────

        /// <summary>复制。映射现有资源键 GeoCopy；来源：Lucide · copy。</summary>
        public const string Copy = "IconCopy";

        /// <summary>导入 / 下载。映射现有资源键 GeoDownload；来源：Lucide · download。</summary>
        public const string Download = "IconDownload";

        /// <summary>流程右箭头。映射现有资源键 GeoArrowRight；来源：Lucide · arrow-right。</summary>
        public const string ArrowRight = "IconArrowRight";

        /// <summary>刷新 / 重新加载。映射现有资源键 GeoRotate；来源：Lucide · refresh-cw。</summary>
        public const string Rotate = "IconRotate";

        /// <summary>撤销。映射现有资源键 GeoUndo；来源：Lucide · undo-2。</summary>
        public const string Undo = "IconUndo";

        /// <summary>显示 / 预览。映射现有资源键 GeoEye；来源：Lucide · eye。</summary>
        public const string Eye = "IconEye";

        /// <summary>搜索。映射现有资源键 GeoSearch；来源：Lucide · search。</summary>
        public const string Search = "IconSearch";

        /// <summary>删除。映射现有资源键 GeoTrash；来源：Lucide · trash-2。</summary>
        public const string Trash = "IconTrash";

        /// <summary>固定。映射现有资源键 GeoPin；来源：Lucide · pin。</summary>
        public const string Pin = "IconPin";

        /// <summary>翻译。映射现有资源键 GeoLanguages；来源：Lucide · languages。</summary>
        public const string Languages = "IconLanguages";

        // ── 窗口 / 文档 ──────────────────────────────────────────────────────

        /// <summary>关闭 / 清空。映射现有资源键 GeoClose；来源：Lucide · x。</summary>
        public const string Close = "IconClose";

        /// <summary>最小化。映射现有资源键 GeoMinus；来源：Lucide · minus。</summary>
        public const string Minus = "IconMinus";

        /// <summary>新增 / 添加。映射现有资源键 GeoPlus；来源：Lucide · plus。</summary>
        public const string Plus = "IconPlus";

        /// <summary>最大化。映射现有资源键 GeoMaximize；来源：Lucide · square。</summary>
        public const string Maximize = "IconMaximize";

        /// <summary>还原。映射现有资源键 GeoRestore；来源：Lucide · square-stack。</summary>
        public const string Restore = "IconRestore";

        /// <summary>应用窗口。映射现有资源键 GeoAppWindow；来源：Lucide · app-window。</summary>
        public const string AppWindow = "IconAppWindow";

        /// <summary>切换窗口。映射现有资源键 GeoWindowSwitch；来源：Lucide · copy 双窗。</summary>
        public const string WindowSwitch = "IconWindowSwitch";

        /// <summary>文件夹。映射现有资源键 GeoFolder；来源：Lucide · folder。</summary>
        public const string Folder = "IconFolder";

        /// <summary>文档。映射现有资源键 GeoFile；来源：Lucide · file-text。</summary>
        public const string File = "IconFile";

        // ── 指示箭头 ──────────────────────────────────────────────────────────

        /// <summary>下拉箭头。映射现有资源键 GeoChevronDown；来源：Lucide · chevron-down。</summary>
        public const string ChevronDown = "IconChevronDown";

        /// <summary>上拉箭头。映射现有资源键 GeoChevronUp；来源：Lucide · chevron-up。</summary>
        public const string ChevronUp = "IconChevronUp";
    }
}
