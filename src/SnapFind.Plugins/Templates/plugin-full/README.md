# 示例插件（模板）

这是插件开发指南（API v2）的可编译示例：**一个类实现 6 种能力**，按需删减即可。

## 目录

```text
src/SnapFind.Plugins/Templates/plugin-full/
  SnapFind.Plugin.Sample.csproj   # 引用 ../../../SnapFind.Plugin.Abstractions
  Plugin.cs                       # 示例实现（文本变换/结果动作/命令/事件/UI/热键）
  plugin.json                     # 清单
  build.ps1                       # 发布 + 打 zip
  README.md
```

## 构建

```powershell
# 在仓库根目录执行
powershell -ExecutionPolicy Bypass -File src\SnapFind.Plugins\Templates\plugin-full\build.ps1
```

产物：`src/SnapFind.Plugins/Templates/plugin-full/SnapFind.Plugin.Sample.zip`

## 安装

SnapFind → 扩展插件 →「导入插件包」→ 选择上面的 zip。

导入后：

- 结果窗口右侧出现 **“复制为大写”** 按钮（`IsPrimary=true`）
- 扩展插件卡片里出现「插件设置」折叠区块（`IUiContribution.CreateSettingsSection`）
- 托盘右键 →「插件」→「示例：截图并复制」
- `Control+Shift+Y` 触发“截图并复制”（可在设置区块里关掉）
- OCR 完成事件写入 SnapFind 诊断日志（示例只订阅 `OcrCompleted`）
- 注意：`IUiContribution.CreateOcrPanel` 返回的面板会挂在结果窗口识别框下方，由宿主「翻译」按钮切换显隐；示例里返回的是 null，想看效果把它改成自己的面板即可

## 改成你自己的插件

1. 复制整个 `plugin-full` 目录到新位置，改名。
2. 修改 `plugin.json` 的 `id`、`name`、`entry`、`entryType`。
3. 修改 `Plugin.cs`：只保留你要实现的接口。
4. 如果不需要热键，删掉 `plugin.json` 顶层的 `hasHotkey`/`defaultHotkey`，以及 `permissions` 里的 `hotkey`。
5. 构建、导入。

> 契约程序集（`SnapFind.Plugin.Abstractions`）由宿主提供，**不要**打进插件包。
