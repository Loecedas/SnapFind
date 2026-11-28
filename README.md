<div align="center">

# SnapFind

<p>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 8.0" /></a>
  <a href="./LICENSE.md"><img src="https://img.shields.io/badge/License-MIT-blue" alt="License" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/v/release/Loecedas/SnapFind?logo=github" alt="Latest Release" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/downloads/Loecedas/SnapFind/total?logo=github" alt="Downloads" /></a>
  <a href="https://github.com/Loecedas/SnapFind"><img src="https://img.shields.io/github/stars/Loecedas/SnapFind?logo=github" alt="Stars" /></a>
</p>

*一款专为 Windows 系统深度定制的高性能、纯本地离线截图 OCR 识别与搜索工具*

<p>
  <b>简体中文</b> | <a href="README.en.md">English</a>
</p>

</div>

---

**SnapFind** 是一款专为 Windows 系统深度定制的高性能、纯本地离线截图 OCR 识别与搜索工具。它内置轻量化 RapidOCR 引擎，并以 PaddleOCR 作为可选引擎按需下载，拥有毫秒级的截图唤起速度，OCR 推理全程本地，截图与文字不上传；仅「检查更新」会连接 GitHub；并提供快速复制、一键搜索与多图暂存抽屉等强大交互。

### 📊 为什么选择 SnapFind？

| 特性 / 指标 | 常见在线/云端 OCR | Electron 架构工具 | **SnapFind** |
| :--- | :---: | :---: | :---: |
| **数据隐私** | ⚠️ 截图需上传云端 | 视服务而定 | 🟢 **本地推理，截图不上传** |
| **后台待机内存** | ~50MB - 100MB | 🔴 **200MB - 500MB** | 🟢 **< 10MB（智能内存回收）** |
| **多界面连续暂存** | ❌ 不支持 | ❌ 多数不支持 | 🟢 **支持（多选区胶囊抽屉）** |
| **启动/响应速度** | 受网络延迟影响 | 较慢 | 🟢 **毫秒级极速唤起** |
| **Win11 原生契合** | 基础适配 | 网页渲染感 | 🟢 **Fluent 极细滚动条 / DWM 圆角** |

---

## 🎬 动态功能演示

### 1. 框选极速 OCR 与自动复制到剪贴板
按下全局热键（默认 `Ctrl + Alt + S`）唤起截图，框选文字区域后即可自动识别并写入系统剪贴板。

<p align="center">
  <img src="assets/screenshots/1.webp" alt="框选后自动复制到剪切板" width="650" />
</p>

---

### 2. 同屏多选区连续框选
支持在单次截图会话中连续框选多个图文片段，左上方带有序号角标，多段内容自动按序汇总合并。

<p align="center">
  <img src="assets/screenshots/2.webp" alt="同屏连续框选" width="650" />
</p>

---

### 3. 跨多应用/多界面连续截取与胶囊抽屉插入
支持在不同应用与窗口之间穿梭截图。点击【切换界面】后前序截取自动收纳至顶部暂存胶囊条，再次截图时画布 100% 纯净无历史重影；通过专属【插入】抽屉可随时预览高清缩略卡片、自由【上移】/【下移】调序、删除以及 `Ctrl + Z` 撤销恢复。

<p align="center">
  <img src="assets/screenshots/3.webp" alt="连续在不同界面框选并进行插入" width="650" />
</p>

---

## ✨ 核心特性

- 🔒 **100% 本地离线推理**：内置 RapidOCR 引擎开箱即用，覆盖中、英、日、韩、俄、阿拉伯、天城文、泰、希腊及拉丁系文本；PaddleOCR 作为可选引擎按需下载，推理全程本地，无需联网，隐私零外泄。
- ⚡ **智能内存自动回收**：识别完成后闲置 5 分钟自动卸载推理引擎并调用 Windows `EmptyWorkingSet`，后台常驻内存从 ~40MB **骤降至 < 10MB**。
- 🌐 **多源智能翻译插件 (SnapFind.Plugin.Translation)**：
  - **同步翻译**：OCR 框选识别后自动同步翻译译文并在底部贴合展示（可设置开关，未勾选不触发）。
  - **独立翻译窗口**：支持全局热键随时唤起/关闭独立翻译浮窗，支持实时互译、简繁转换与智能网络代理。
  - **极简原生交互**：界面无冗余滚动条，一键 SVG 按钮复制译文，无缝契合系统主题。
- 🖥️ **多显示器与高 DPI 自适应**：精确适配多屏幕与不同 DPI 缩放比例，杜绝跨屏截图下的偏移和黑屏。
- 🎨 **Win11 原生现代 UI**：自适应系统暗色/亮色主题、Windows 11 原生 DWM 圆角与阴影特效、6px 极细 Fluent 动态滚动条。
- 🎛️ **四合一控制中心**：集成通用设置、扩展插件管理、关于与 GitHub 更新检查，支持中英文双语一键无缝切换。
- ⌨️ **便捷快捷键体系**：
  - `Ctrl + Alt + S`：全局极速截图 OCR（支持在控制面板自定义）
  - `Ctrl + Alt + C`：一键呼出控制中心
  - `Ctrl + Alt + T`：唤起/关闭独立翻译窗口（需安装翻译插件，支持自定义）
  - `Ctrl + C`：结果框内快捷复制并自动关闭窗口
  - `Enter`：一键拉起系统默认浏览器进行网页检索
  - `Ctrl + Z`：暂存抽屉内快速撤销删除/调序操作

---

## 📂 项目结构

```text
SnapFind/
├── src/                       # 核心源代码（WPF / C#）
│   ├── App/                   # 主程序入口：启动、单实例、托盘、更新部署、服务装配
│   ├── Assets/                # 图标、清单等资源
│   ├── Resources/             # 内嵌资源（如 modelpacks.json）
│   ├── SnapFind.Core/         # 纯逻辑（状态机、配置模型、排版、更新匹配；不引用 WPF）
│   ├── SnapFind.Diagnostics/  # 诊断日志
│   ├── SnapFind.Platform/     # Win32：热键、剪贴板
│   ├── SnapFind.Infrastructure/  # 配置、本地化、通知、运行时状态
│   ├── SnapFind.Ui.Primitives/   # 共享对话框、动效、主题应用
│   ├── SnapFind.Ocr/          # OCR：引擎管理、语系路由、模型包
│   ├── SnapFind.Plugins/      # 插件加载、宿主服务、扩展点管线
│   │   └── Templates/         # 插件模板：plugin-full(六能力完整示例) / plugin-starter(新建骨架)
│   ├── SnapFind.Ui/           # 窗口、控件、主题、动效
│   ├── SnapFind.Plugin.Abstractions/  # 插件契约（一个能力一个文件）
│   └── SnapFind.csproj        # 主程序工程（另含 setup.iss 安装脚本）
├── tests/      # 单元测试（xUnit）
├── libs/       # 【不入库】RapidOCR / PaddleOCR 运行库与模型，按下方说明自行下载
├── scripts/    # 构建脚本：fetch-libs.ps1(依赖) / build.ps1(打包发布)
├── assets/     # 资源：screenshots/(README 演示动图)
├── .agents/    # AI agent 配置：AGENTS.md(本地规范)、skills/(插件开发 Skill，本地软链/不入库)
├── cache/      # 运行时用户偏好配置 (config.json，不入库)
├── releases/   # 【不入库】发布归档：installers/(安装包) / portables/(便携包)
└── tools/      # Inno Setup 等本地发布工具
```

---

## 🤖 OCR 引擎选择 (单版本，按需下载)

SnapFind 只发布一个版本。RapidOCR 作为内置引擎开箱即用；PaddleOCR 作为可选引擎，默认不预置，用户在“设置 > OCR 与语言”中选择后再下载。

| 比较维度 | RapidOCR (内置) | PaddleOCR (可选) |
| :--- | :--- | :--- |
| **推理引擎** | ONNX Runtime | Paddle Inference (C++ 原生) |
| **基础包** | 包含 `libs/rapid` | 不包含 |
| **多语言** | 中、英、日、韩、俄、阿拉伯、天城文、泰、希腊及拉丁系模型 | 中、英、日为主，其他语系按模型能力覆盖 |
| **安装位置** | 随基础包提供 | 下载到 `libs/paddle` |
| **下载来源** | 无需下载 | NuGet 官方源，支持华为云加速源与自动回退 |
| **适用场景** | 屏幕截图、代码、UI 文本和日常办公 | 更复杂的文档排版或需要 Paddle 原生算子的场景 |

基础包解压后只保留：

```text
SnapFind.exe
libs\
  rapid\
```

> 源码目录中的 `libs/` 不入库，获取方式见上一节「获取运行时依赖 `libs/`」。
用户选择 PaddleOCR 后会弹出下载确认，运行库与所选模型下载完成并校验后才允许切换。删除 PaddleOCR 运行库不会影响内置 RapidOCR。

---

## 🚀 快速上手

### 环境要求
- 操作系统：Windows 10 / Windows 11 (64 位)
- 运行环境：[.NET 8.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/8.0)

### 安装与使用
1. **下载使用**：前往 [Releases 页面](https://github.com/Loecedas/SnapFind/releases) 下载安装包（`SnapFindSetup_*.exe`）或便携 ZIP（`SnapFindPortable_*.zip`）。
2. **源码调试**：先按下节获取 `libs/`，再执行：
   ```bash
   git clone https://github.com/Loecedas/SnapFind.git
   cd SnapFind/src
   dotnet run --project SnapFind.csproj
   ```

### 获取运行时依赖 `libs/`（源码编译必读）

`libs/` 约 537 MB（原生 DLL + OCR 模型 + 词表），**不纳入 Git 仓库**，但它是编译与打包的必需输入：`src/Ocr/SnapFind.Ocr.csproj` 通过 `EmbeddedResource` 嵌入 `libs/paddle/inference/ppocrv6_dict.txt`、`ppocrv6_tiny_dict.txt` 两份词表（以及 `src/Resources/modelpacks.json`），这两份词表缺失会导致该工程编译失败；`libs/rapid/**` 作为运行库随包复制，缺失会导致运行期 `DllNotFoundException`。

**首次 clone 后二选一：**

- **方式 A（推荐）**：运行脚本自动从官方源拉取
  ```powershell
  # 编译 / 打基础包所需（约 62 MB）
  powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1

  # 打 -Full 离线包所需（含 Paddle 原生库 + 语系模型，约 540 MB）
  powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1 -Full -WithScriptModels
  ```
  可选参数：`-Full`（额外拉 Paddle 原生库）、`-WithScriptModels`（额外拉 7 个语系模型）、`-Force`（强制重下）。
- **方式 B（手动）**：按下表自行下载，放到对应路径。

#### 最小集合（只编译 / 打包基础包时需要）

只需 `libs/rapid/**` 加上两个词表。

| 目标路径 | 官方下载地址 | 校验 |
| :--- | :--- | :--- |
| `libs/rapid/onnxruntime.dll`<br>`libs/rapid/onnxruntime_providers_shared.dll` | NuGet [`microsoft.ml.onnxruntime` **1.29.0**](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.29.0) → 包内 `runtimes/win-x64/native/` | — |
| `libs/rapid/libSkiaSharp.dll` | NuGet [`skiasharp.nativeassets.win32` **3.119.1**](https://www.nuget.org/packages/SkiaSharp.NativeAssets.Win32/3.119.1) → 包内 `runtimes/win-x64/native/` | — |
| `libs/rapid/rapid_models/PP-OCRv6_rec_small.onnx` | [PP-OCRv6_rec_small.onnx](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv6/rec/PP-OCRv6_rec_small.onnx) | 21,234,383 B |
| `libs/rapid/rapid_models/ch_PP-OCRv4_det_mobile.onnx` | [ch_PP-OCRv4_det_mobile.onnx](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv4/det/ch_PP-OCRv4_det_mobile.onnx) | 4,745,517 B |
| `libs/rapid/rapid_models/ch_PP-OCRv4_rec_mobile.onnx` | [ch_PP-OCRv4_rec_mobile.onnx](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv4/rec/ch_PP-OCRv4_rec_mobile.onnx) | 10,857,958 B |
| `libs/rapid/rapid_models/ch_ppocr_mobile_v2.0_cls_mobile.onnx` | [ch_ppocr_mobile_v2.0_cls_mobile.onnx](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv4/cls/ch_ppocr_mobile_v2.0_cls_mobile.onnx) | 585,532 B |
| `libs/rapid/rapid_models/ppocr_keys.txt` | [ppocr_keys_v1.txt](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv4/rec/ch_PP-OCRv4_rec_mobile/ppocr_keys_v1.txt) | 26,249 B · SHA256 `28B2362A…DC7F7` |
| `libs/rapid/rapid_models/ppocrv6_dict.txt` | [ppocrv6_dict.txt](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt) | 18,708 行 |
| `libs/paddle/inference/ppocrv6_dict.txt` | 同上（同一份，两处都要） | 18,708 行 |
| `libs/paddle/inference/ppocrv6_tiny_dict.txt` | [ppocrv6_tiny_dict.txt](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_tiny/ppocrv6_tiny_dict.txt) | 27,156 B |

> 下方多语系模型中 `…` = `https://www.modelscope.cn/models/RapidAI/RapidOCR`。模型版本必须锁 **v3.10.0**，与 `src/Resources/modelpacks.json` 保持一致。

**多语系识别模型**（7 个，可选，缺失时设置页会提示按需下载）：

```text
…/resolve/v3.10.0/onnx/PP-OCRv5/rec/{lang}_PP-OCRv5_rec_mobile.onnx
…/resolve/v3.10.0/paddle/PP-OCRv5/rec/{lang}_PP-OCRv5_rec_mobile/ppocrv5_{lang}_dict.txt
```

`{lang}` 取 `arabic` / `cyrillic` / `devanagari` / `el` / `korean` / `latin` / `th`，分别落到 `libs/rapid/rapid_models/`，词典命名为 `ppocrv5_{lang}_dict.txt`。

#### 完整集合（要打 `-Full` 离线包时额外需要）

`libs/paddle/` 的 21 个原生文件全部来自一个 NuGet 包，加上 `paddleocrsharp` 里的入口与模型：

| 目标路径 | 官方下载地址 |
| :--- | :--- |
| `libs/paddle/*.dll`、`ytcputools.exe`（21 个：`paddle_inference`、`mklml`、`opencv_world470`、`paddle_yt_phi`、`mkldnn`、`tbb12`、`msvcp140*`、`vcruntime140*` 等） | NuGet [`paddle.runtime.win_x64` **3.3.0.1**](https://www.nuget.org/packages/paddle.runtime.win_x64) → 包内 `build/win_x64/` |
| `libs/paddle/PaddleOCR.dll` | NuGet [`paddleocrsharp` **6.2.0**](https://www.nuget.org/packages/PaddleOCRSharp/6.2.0) → 包内 `build/ytLib/PaddleOCR.dll` |
| `libs/paddle/inference/PP-OCRv6_{tiny,small}_{det,rec}_infer/`<br>`libs/paddle/inference/PP-OCRv5_mobile_cls_infer/` | 同一 `paddleocrsharp 6.2.0` 包内 `build/ytLib/inference/` |
| `libs/paddle/inference/ppocr_keys.txt` | 同最小集合里的 `ppocr_keys_v1.txt` |

> **版本必须严格匹配。** `paddle_inference.dll` 与 `paddleocrsharp 6.2.0` 的 ABI 绑定，换成其他版本会在运行期报 `0xc000007b` / `DllNotFound`，而报错信息不会指向真正原因。

#### 校验

下载完成后可用 SHA-256 自查（与 `scripts/fetch-libs.ps1` 内置的校验同源）：

```powershell
Get-FileHash libs\rapid\rapid_models\PP-OCRv6_rec_small.onnx -Algorithm SHA256
```

---

## 🧩 扩展插件安装与使用

SnapFind 采用纯净的外部插件架构，核心包零捆绑无冗余。您可以根据需要下载安装官方扩展插件：

### 安装官方翻译插件 (`SnapFind.Plugin.Translation`)
1. **获取插件包**：前往 [Releases 页面](https://github.com/Loecedas/SnapFind/releases) 下载 `SnapFind.Plugin.Translation_v*.zip`。
2. **导入安装**：
   - **方式一（推荐）**：按下 `Ctrl + Alt + C` 打开控制中心，切换至【扩展插件】标签页，点击【导入插件包】选择下载的 zip 文件即可自动解压安装并即时热加载生效。
   - **方式二（手动）**：将 zip 包内容解压至 SnapFind 运行目录下的 `plugins/SnapFind.Plugin.Translation` 文件夹中。
3. **功能配置**：
   - 安装插件后，控制中心的【设置】页面将动态呈现【智能翻译插件】配置区块。
   - 可随需勾选【OCR 识别后同步翻译】；未勾选时仅作文本提取，不会发起任何翻译操作。
   - 支持自定义独立翻译浮窗快捷键（默认 `Ctrl + Alt + T`），随时呼出进行多语言文本互译与简繁转换。

### 想自己开发插件？

- **可编译模板**：[`plugin-full`](src/SnapFind.Plugins/Templates/plugin-full)（一个类实现 6 种能力，按需删减——开发就从这里起步最稳）、[`plugin-starter`](src/SnapFind.Plugins/Templates/plugin-starter)（`New-Plugin.ps1` 用的双语骨架）。
- **导入前自检**：`SnapFind.exe --verify-plugin <目录>`。

---

## 🛠️ 开发者文档

- [构建与发布脚本说明](scripts/README.md)：`fetch-libs.ps1`（获取 `libs/` 运行时依赖）与 `build.ps1`（发布打包）的参数、常用命令与产物目录。
- [插件开发](src/SnapFind.Plugins/Templates/plugin-full/README.md)：能力驱动扩展点（文本变换、结果动作、全局命令、事件订阅、自定义 UI、热键）。

---

## ❓ 常见问题

**Q: 运行便携版（ZIP 解压）时弹出 `DllNotFoundException` 错误？**
> **A**: 请确保 `libs/` 依赖目录与主程序 `SnapFind.exe` 处于同级目录下。该目录包含 OCR 所需的原生动态链接库与离线模型。

**Q: 全局快捷键按下没有反应？**
> **A**: 该快捷键可能被系统中其他软件占用。可右键托盘图标或按 `Ctrl + Alt + C` 打开控制中心重新绑定快捷键。

**Q: 开机自启动未生效？**
> **A**: 软件通过当前用户注册表 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 实现自启，请确认杀毒软件未拦截注册表写入。

---

## 📄 许可证与致谢

- 本项目基于 [MIT License](LICENSE.md) 许可协议开源。
- 感谢 [RapidOCR](https://github.com/RapidAI/RapidOCR)、[PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR) 与 [Inno Setup](https://jrsoftware.org/isinfo.php) 提供的卓越技术支持。

> **免责声明**：本项目所有 OCR 推理均在本地计算完成，绝不会将您的屏幕画面或文本数据上传至任何第三方服务器。
