<div align="center">

# SnapFind

Windows 本地离线截图 OCR 与快速搜索工具

<p>
  <a href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat" alt=".NET 10.0" /></a>
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/License-MIT-blue?style=flat" alt="License" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/v/release/Loecedas/SnapFind?style=flat&logo=github" alt="Latest Release" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/downloads/Loecedas/SnapFind/total?style=flat&logo=github" alt="Downloads" /></a>
  <a href="https://github.com/Loecedas/SnapFind"><img src="https://img.shields.io/github/stars/Loecedas/SnapFind?style=flat&logo=github" alt="Stars" /></a>
</p>

<p>
  <b>简体中文</b> · <a href="README.en.md">English</a>
</p>

</div>

---

**SnapFind** 是一款面向 Windows 10 / 11 的轻量级截图 OCR 与即时搜索工具，基于 WPF 与 .NET 10 构建。内置开箱即用的 RapidOCR 引擎，同时支持按需下载 PaddleOCR 引擎与多语系模型。

OCR 推理全程在本地完成，截图与识别文本不会上传至任何服务器。仅在检查更新，或由用户主动下载可选运行库、模型与插件时访问对应下载源。

## 核心特性

- **本地离线推理**：内置基于 ONNX Runtime 的 RapidOCR 引擎，无需联网即可完成识别；推理过程中不上传屏幕内容与文本数据。
- **低常驻内存**：默认不在启动时预热 OCR 引擎，识别完成后主动回收大对象堆并收缩工作集，闲置 30 秒后自动卸载引擎，后台常驻内存低于 10 MB。
- **同屏多选区与跨屏暂存**：支持在单次截图中连续框选多个区域并按序合并；支持在不同应用窗口之间切换截图，前序内容自动收纳至顶部暂存胶囊，可在插入抽屉中预览缩略图、调整顺序、删除或撤销（`Ctrl + Z`）。
- **单版本与按需下载**：只发布一个基础包，体积轻巧；`PP-OCRv6 small` 精度档位、PaddleOCR 原生运行库以及 10 个多语系识别包均可在设置中按需下载。
- **原生 Windows 体验**：支持多显示器与独立 DPI 缩放（Per-Monitor V2），自适应系统亮色/暗色主题，采用 Windows 11 原生 DWM 圆角与 Fluent 风格控件；提供中英文双语界面。
- **可扩展插件机制**：支持通过独立插件扩展后处理、翻译、结果操作、全局热键等能力，支持多插件一次性导入、声明式图标与插件更新检查。
- **灵活的交互设置**：支持自定义托盘单击/双击动作、自动复制并关闭编辑窗口、结果字体大小调节、可选 OCR 子进程模式以及多源更新（GitHub 优先，访问缓慢时自动回退加速镜像，不做 IP 地区探测）。

## 安装

### 系统要求

| 项目 | 要求 |
| :--- | :--- |
| 操作系统 | Windows 10 / Windows 11（64 位） |
| 运行环境 | [.NET 10.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| 源码编译 | .NET 10 SDK (x64) |

> [!NOTE]
> 若系统尚未安装 .NET 10 Desktop Runtime，启动时会出现系统提示框。选择 **Download it now** 并安装 **Windows x64** 版本的 **Desktop Runtime**（非 SDK）后重新启动即可。

### 下载安装

前往 [Releases](https://github.com/Loecedas/SnapFind/releases) 页面获取最新版本：

- **安装版**：`SnapFindSetup_v*.exe`（通过 Inno Setup 打包）
- **便携版**：`SnapFindPortable_v*.zip`（解压后确保 `libs/` 与 `SnapFind.exe` 位于同一目录）

## 使用说明

### 默认快捷键与操作

所有全局热键均可在控制中心（**设置 > 通用**）中重新绑定。

| 快捷键 | 作用域 | 说明 |
| :--- | :--- | :--- |
| `Ctrl + Alt + S` | 全局 | 唤起截图 OCR |
| `Ctrl + Alt + C` | 全局 | 打开控制中心（设置、插件管理、关于与更新） |
| `Ctrl + C` | 结果窗口 | 复制识别文本并关闭窗口 |
| `Enter` | 结果窗口 | 使用默认浏览器搜索当前文本 |
| `Ctrl + Z` | 暂存抽屉 | 撤销上一次删除或调序操作 |
| 双击托盘图标 | 系统托盘 | 唤起截图 OCR（单击/双击动作均可自定义） |

## OCR 引擎与模型

### 引擎对比

在 **设置 > OCR 与语言** 中可随时切换引擎，各引擎独立记忆所选的模型档位。

| 维度 | RapidOCR（内置） | PaddleOCR（可选） |
| :--- | :--- | :--- |
| 推理后端 | ONNX Runtime | Paddle Inference（原生 C++） |
| 基础包 | 已内置（`libs/rapid`） | 不内置 |
| 安装目录 | 随程序提供 | 按需下载至 `libs/paddle` |
| 下载来源 | 无需下载 | NuGet 官方源（支持加速源回退） |
| 适用场景 | 屏幕截图、代码、界面文字、日常办公 | 复杂文档排版或需要 Paddle 原生算子的场景 |

> [!TIP]
> 卸载 PaddleOCR 运行库不会影响内置 RapidOCR 引擎的正常使用。

### 识别模型档位

两个引擎共用同一套 `PP-OCRv6` 档位：

| 档位 | 体积 | 内置 | 说明 |
| :--- | ---: | :---: | :--- |
| `PP-OCRv6 tiny` | 6.3 MB | 是 | 默认档位，识别速度更快 |
| `PP-OCRv6 small` | 28 MB | 否 | 识别精度更高，按需下载 |

若在 RapidOCR 下选中尚未下载的 `small` 档位，系统会自动回退至 `tiny` 并提示下载入口。

### 多语系模型包

内置主链路已覆盖中文、英文与日文等常用场景；其余 10 个语系识别包可在 **设置 > OCR 与语言** 中按需下载（模型版本锁定 `v3.10.0`，来源为 ModelScope `RapidAI/RapidOCR`）：

`arabic` · `cyrillic` · `devanagari` · `el` · `eslav` · `korean` · `latin` · `ta` · `te` · `th`

若程序目录可写，模型包保存在程序目录下；否则自动回退至 `%LOCALAPPDATA%\SnapFind\model-packs`。

## 插件生态

SnapFind 提供轻量的宿主插件机制，插件契约、开发模板及官方插件（如翻译插件等）均维护在独立仓库：

- 官方插件仓库：[Loecedas/SnapFind.Plugin](https://github.com/Loecedas/SnapFind.Plugin)

在控制中心的插件管理页中，你可以启用/禁用插件、一次性导入多个插件包、检查插件更新，并统一管理由插件注册的全局热键。

## 从源码构建

### 目录结构

```text
SnapFind/
├── src/                               # 源码（WPF / C#，按依赖方向分层）
│   ├── App/                           # 程序入口：启动、单实例、托盘、更新与服务装配
│   ├── Assets/                        # 图标、应用清单等打包资源
│   ├── Resources/                     # 内嵌资源（modelpacks.json）
│   ├── SnapFind.Core/                 # 纯业务逻辑（无 WPF 依赖）
│   ├── SnapFind.Diagnostics/          # 诊断日志
│   ├── SnapFind.Platform/             # Win32 封装：热键、剪贴板、托盘
│   ├── SnapFind.Infrastructure/       # 配置、本地化、通知与运行时状态
│   ├── SnapFind.Ui.Primitives/        # 共享对话框、动效与主题应用
│   ├── SnapFind.Ocr/                  # OCR 引擎管理、模型下载、语系包与推理子进程
│   ├── SnapFind.Plugins/              # 插件加载、宿主服务与扩展点管线
│   ├── SnapFind.Plugin.Abstractions/  # 插件契约定义
│   ├── SnapFind.Plugin.TestHost/      # 插件静态体检器（--verify-plugin）
│   ├── SnapFind.Ui/                   # 窗口、控件、主题与交互动效
│   └── SnapFind.csproj                # 主工程文件（同目录含 setup.iss）
├── tests/                             # xUnit 单元测试（按模块分目录）
├── scripts/                           # fetch-libs.ps1 与 build.ps1
├── tools/                             # 打包工具（Inno Setup）
└── .github/                           # CI 工作流与模板
```

### 获取运行时依赖并编译

`libs/` 目录不纳入 Git 仓库，但编译与运行均依赖其中的文件：`src/SnapFind.Ocr` 在编译期以 `EmbeddedResource` 嵌入两份词表（`ppocrv6_dict.txt`、`ppocrv6_tiny_dict.txt`），运行期依赖 `libs/rapid/` 下的原生库与模型。

```powershell
git clone https://github.com/Loecedas/SnapFind.git
cd SnapFind

# 1. 拉取基础运行时依赖（约 27 MB）
powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1

# 2. 编译与测试
dotnet build SnapFind.sln -c Release
dotnet test SnapFind.sln -c Release --nologo

# 3. 本地运行
dotnet run --project src\SnapFind.csproj
```

| `fetch-libs.ps1` 参数 | 预计体积 | 用途 |
| :--- | ---: | :--- |
| 无参数 | ~27 MB | 日常编译、调试与打包基础包 |
| `-WithScriptModels` | ~108 MB | 额外拉取 10 个语系识别模型 |
| `-Full -WithScriptModels` | ~540 MB | 额外拉取 PaddleOCR 原生库，用于打 `-Full` 离线包 |

打包发布说明与脚本参数详见 [scripts/README.md](scripts/README.md)。

<details>
<summary>手动获取运行时依赖清单（不使用脚本时展开）</summary>

#### 最小集合（编译与基础包必需）

| 目标路径 | 官方来源 |
| :--- | :--- |
| `libs/rapid/onnxruntime.dll`<br>`libs/rapid/onnxruntime_providers_shared.dll` | NuGet [`Microsoft.ML.OnnxRuntime` 1.32.0](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0) → `runtimes/win-x64/native/` |
| `libs/rapid/rapid_models/PP-OCRv6_det_tiny.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv6/det/PP-OCRv6_det_tiny.onnx) |
| `libs/rapid/rapid_models/PP-OCRv6_rec_tiny.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv6/rec/PP-OCRv6_rec_tiny.onnx) |
| `libs/rapid/rapid_models/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx) |
| `libs/rapid/rapid_models/ppocrv6_tiny_dict.txt` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_tiny/ppocrv6_tiny_dict.txt) |
| `libs/paddle/inference/ppocrv6_tiny_dict.txt` | 同上 `ppocrv6_tiny_dict.txt`（编译期嵌入，两处都需要） |
| `libs/paddle/inference/ppocrv6_dict.txt` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt) |

#### 完整集合（仅构建 `-Full` 离线包时需要）

| 目标路径 | 官方来源 |
| :--- | :--- |
| `libs/paddle/*.dll`、`ytcputools.exe` | NuGet [`paddle.runtime.win_x64` 3.3.0.1](https://www.nuget.org/packages/paddle.runtime.win_x64/3.3.0.1) → `build/win_x64/` |
| `libs/paddle/PaddleOCR.dll` | NuGet [`PaddleOCRSharp` 6.2.0](https://www.nuget.org/packages/PaddleOCRSharp/6.2.0) → `build/ytLib/PaddleOCR.dll` |
| `libs/paddle/inference/PP-OCRv6_{tiny,small}_{det,rec}_infer/`<br>`libs/paddle/inference/PP-OCRv5_mobile_cls_infer/` | 同一 `PaddleOCRSharp` 6.2.0 包内 `build/ytLib/inference/` |

> 模型版本必须锁定为 `v3.10.0`（与 `src/Resources/modelpacks.json` 一致）。`paddle_inference.dll` 与 `PaddleOCRSharp 6.2.0` 存在 ABI 绑定，请勿混用其他版本。

</details>

## 常见问题

**Q: 运行便携版（ZIP 解压）时弹出 `DllNotFoundException` 错误？**

> **A**: 请确保 `libs/rapid/` 依赖目录与主程序 `SnapFind.exe` 处于同一目录下；若已切换至 PaddleOCR，同时确认 `libs/paddle/` 下载完整。

**Q: 全局快捷键按下没有反应？**

> **A**: 该快捷键可能已被系统中其他软件占用。可右键托盘图标或按 `Ctrl + Alt + C` 打开控制中心重新绑定快捷键。

**Q: 开机自启动未生效？**

> **A**: 软件通过当前用户注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 实现自启，请确认安全软件未拦截注册表写入。

**Q: 完全离线环境下能否正常使用？**

> **A**: 可以。内置 RapidOCR 模型随包提供，除检查更新及按需下载可选组件外，日常截图与识别无需联网。

## 隐私与网络说明

- 所有截图画面、OCR 识别结果与暂存数据均仅在本地内存中处理，不会上传至任何第三方服务器。
- 检查更新默认采用 GitHub 优先策略，在访问缓慢或失败时可回退至加速镜像源，不执行基于 IP 的地区探测；你也可以在设置中固定为仅使用 GitHub。

## 参与贡献

欢迎通过 [Issues](https://github.com/Loecedas/SnapFind/issues) 反馈问题或提出建议。提交 Pull Request 前，请确保已在本地通过 `dotnet build SnapFind.sln -c Release` 与 `dotnet test SnapFind.sln -c Release --nologo`。

## 许可证与致谢

- 本项目基于 [MIT License](LICENSE.md) 开源。
- 感谢 [RapidOCR](https://github.com/RapidAI/RapidOCR)、[PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR)、[ONNX Runtime](https://github.com/microsoft/onnxruntime) 与 [Inno Setup](https://jrsoftware.org/isinfo.php)。
