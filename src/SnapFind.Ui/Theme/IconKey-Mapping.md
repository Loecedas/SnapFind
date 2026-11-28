# IconKey → Geometry 映射对照表（阶段 1.3）

> 适用范围：`src\SnapFind.Ui\Theme\Icons.xaml` 内全部矢量图标资源。
> 语义键常量定义在 `src\SnapFind.Ui.Primitives\IconKeys.cs`（命名空间 `SnapFind`）。
>
> 本批次状态：**只建映射层**。`Icons.xaml` 里现有 `GeoXxx` 的 Geometry 资源原样保留、路径数据未改；
> `Theme\` 以外的现有调用点尚未替换为语义键（改调用点会触碰本批次范围外的 XAML / 代码，留待后续阶段）。
> 将来整体替换图标体系时，只需在本表与 `IconKeys.cs` 之间调整映射，业务侧引用语义键即可。

## 一、Geometry 图标（共 39 个，按 Icons.xaml 出现顺序）

| # | 现有 Geometry x:Key | 语义键常量（IconKeys） | 语义键字符串 | 图标含义 | 来源 / 规范 |
|---|---|---|---|---|---|
| 1 | `GeoLogo` | `IconKeys.Logo` | `IconLogo` | 自有产品标记：取景框角标 + 查找镜 | Custom · SnapFind Mark |
| 2 | `GeoScan` | `IconKeys.Scan` | `IconScan` | 截图 / 识别入口，中央扫描线表达截图识别语义 | Lucide · scan-line |
| 3 | `GeoGrid` | `IconKeys.Grid` | `IconGrid` | 通用设置 / 分类入口，7px 模块网格 | Lucide · layout-grid |
| 4 | `GeoKeyboard` | `IconKeys.Keyboard` | `IconKeyboard` | 快捷键导航，完整键帽轮廓 | Lucide · keyboard |
| 5 | `GeoCpu` | `IconKeys.Cpu` | `IconCpu` | OCR 引擎，对称芯片（外框 / 内芯 / 三向引脚居中） | Lucide · cpu |
| 6 | `GeoPlug` | `IconKeys.Plug` | `IconPlug` | 插件 / 可扩展能力 | Lucide · puzzle |
| 7 | `GeoInfo` | `IconKeys.Info` | `IconInfo` | 通用信息（圆形 info） | Lucide · info |
| 8 | `GeoGlobe` | `IconKeys.Globe` | `IconGlobe` | 官方网站 | Lucide · globe |
| 9 | `GeoLink` | `IconKeys.Link` | `IconLink` | 通用 URL / 链接资源 | Lucide · link-2 |
| 10 | `GeoCheck` | `IconKeys.Check` | `IconCheck` | 确认 / 成功 / 完成状态 | Lucide · check |
| 11 | `GeoShield` | `IconKeys.Shield` | `IconShield` | 隐私与安全承诺（盾牌勾选） | Lucide · shield-check |
| 12 | `GeoCopy` | `IconKeys.Copy` | `IconCopy` | 复制，双页叠放轮廓 | Lucide · copy |
| 13 | `GeoExternal` | `IconKeys.External` | `IconExternal` | 外链尾标（arrow-up-right，无外框） | Lucide · arrow-up-right |
| 14 | `GeoDownload` | `IconKeys.Download` | `IconDownload` | 导入 / 下载，托盘 + 下箭头 | Lucide · download |
| 15 | `GeoArrowRight` | `IconKeys.ArrowRight` | `IconArrowRight` | 框选内容到识别结果的流程箭头 | Lucide · arrow-right |
| 16 | `GeoClose` | `IconKeys.Close` | `IconClose` | 关闭 / 清空（X，不画圆圈） | Lucide · x |
| 17 | `GeoMinus` | `IconKeys.Minus` | `IconMinus` | 最小化，单横线 | Lucide · minus |
| 18 | `GeoPlus` | `IconKeys.Plus` | `IconPlus` | 新增 / 添加，单层十字 | Lucide · plus |
| 19 | `GeoRotate` | `IconKeys.Rotate` | `IconRotate` | 刷新 / 重新加载，双箭头环 | Lucide · refresh-cw |
| 20 | `GeoUndo` | `IconKeys.Undo` | `IconUndo` | 撤销，左箭头 + 回环 | Lucide · undo-2 |
| 21 | `GeoEye` | `IconKeys.Eye` | `IconEye` | 显示 / 预览 | Lucide · eye |
| 22 | `GeoSearch` | `IconKeys.Search` | `IconSearch` | 搜索（8px 镜片 + 长手柄） | Lucide · search |
| 23 | `GeoWarning` | `IconKeys.Warning` | `IconWarning` | 警告（圆角三角叹号） | Lucide · triangle-alert |
| 24 | `GeoError` | `IconKeys.Error` | `IconError` | 错误（圆环 X，颜色由上下文承载） | Lucide · circle-x |
| 25 | `GeoQuestion` | `IconKeys.Question` | `IconQuestion` | 询问 / 帮助（问号圆环） | Lucide · circle-help |
| 26 | `GeoFolder` | `IconKeys.Folder` | `IconFolder` | 文件夹（页签 + 圆角轮廓） | Lucide · folder |
| 27 | `GeoFile` | `IconKeys.File` | `IconFile` | 文档（折角 + 三行正文） | Lucide · file-text |
| 28 | `GeoPin` | `IconKeys.Pin` | `IconPin` | 固定（图钉轮廓） | Lucide · pin |
| 29 | `GeoSettings` | `IconKeys.Settings` | `IconSettings` | 设置，滑杆样式（settings-2） | Lucide · settings-2 |
| 30 | `GeoLanguages` | `IconKeys.Languages` | `IconLanguages` | 翻译，“文 / A”双语义 | Lucide · languages |
| 31 | `GeoTrash` | `IconKeys.Trash` | `IconTrash` | 删除，桶盖 + 两侧竖线 | Lucide · trash-2 |
| 32 | `GeoChevronDown` | `IconKeys.ChevronDown` | `IconChevronDown` | 下拉箭头（开口 V） | Lucide · chevron-down |
| 33 | `GeoChevronUp` | `IconKeys.ChevronUp` | `IconChevronUp` | 上拉箭头（24 网格） | Lucide · chevron-up |
| 34 | `GeoMaximize` | `IconKeys.Maximize` | `IconMaximize` | 最大化（圆角方框，无内部标题栏） | Lucide · square |
| 35 | `GeoRestore` | `IconKeys.Restore` | `IconRestore` | 还原（标准叠层窗口） | Lucide · square-stack |
| 36 | `GeoAppWindow` | `IconKeys.AppWindow` | `IconAppWindow` | 应用窗口轮廓 | Lucide · app-window |
| 37 | `GeoWindowSwitch` | `IconKeys.WindowSwitch` | `IconWindowSwitch` | 切换窗口，两扇错位窗口 | Lucide · copy 双窗 |
| 38 | `GeoGithub` | `IconKeys.Github` | `IconGithub` | GitHub 品牌入口（官方 mark，实心填充） | Simple Icons · github |
| 39 | `GeoFeedback` | `IconKeys.Feedback` | `IconFeedback` | 问题反馈，带警示的对话气泡 | Lucide · message-square-warning |

## 二、图标样式资源（非 Geometry，无独立语义键，保留原键）

| 现有 Style x:Key | 作用 | 备注 |
|---|---|---|
| `IconGlyphStyle` | 常规功能图标描边样式：1.8 笔宽、Round 端点 / 连接、透明填充 | 描边类图标共用 |
| `BrandGlyphStyle` | 品牌图标实心填充样式（如 GitHub） | 填充类图标共用；前景绑定到 ContentControl.Foreground |

## 三、设计标准（沿用 Icons.xaml 头部注释）

- 24×24 网格视口，安全留白区间 3–21；
- 统一 1.8 笔画宽度，Round 端点与圆角连接；
- 实心品牌图标用 `BrandGlyphStyle` 填充，常规功能图标用 `IconGlyphStyle` 描边。
