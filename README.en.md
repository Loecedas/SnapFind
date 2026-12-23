<div align="center">

# SnapFind

Offline-first local screenshot OCR and quick search utility for Windows

<p>
  <a href="https://dotnet.microsoft.com/en-us/download/dotnet/10.0"><img src="https://img.shields.io/badge/.NET-10.0-512BD4?style=flat" alt=".NET 10.0" /></a>
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/License-MIT-blue?style=flat" alt="License" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/v/release/Loecedas/SnapFind?style=flat&logo=github" alt="Latest Release" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/downloads/Loecedas/SnapFind/total?style=flat&logo=github" alt="Downloads" /></a>
  <a href="https://github.com/Loecedas/SnapFind"><img src="https://img.shields.io/github/stars/Loecedas/SnapFind?style=flat&logo=github" alt="Stars" /></a>
</p>

<p>
  <a href="README.md">简体中文</a> · <b>English</b>
</p>

</div>

---

**SnapFind** is a lightweight screenshot OCR and instant search tool for Windows 10 / 11, built with WPF and .NET 10. It ships with RapidOCR ready to use out of the box and supports optional PaddleOCR runtimes and script packs downloaded on demand.

OCR inference runs entirely on your device. Screenshots and recognized text are never uploaded. Network access occurs only when checking for updates or when you explicitly download optional runtimes, models, or plugins.

## Features

- **Local Offline Inference**: Built-in RapidOCR powered by ONNX Runtime works without an internet connection and never uploads screen content or extracted text.
- **Low Idle Memory**: The OCR engine is not preloaded at startup by default. After each recognition pass, the large object heap is compacted and the working set is trimmed; after 30 seconds idle, the engine is unloaded and background memory drops below 10 MB.
- **Multi-Region and Cross-Window Staging**: Capture multiple regions in sequence within a single overlay session, or switch between windows while staging previous captures in a top capsule bar. The insert drawer supports thumbnail previews, reordering, deletion, and undo (`Ctrl + Z`).
- **Single Build, On-Demand Extras**: Only one base package is distributed. The `PP-OCRv6 small` model tier, native PaddleOCR runtime, and 10 multilingual script packs can all be downloaded on demand from Settings.
- **Native Windows Experience**: Supports multi-monitor setups with independent DPI scaling (Per-Monitor V2), follows system light/dark themes with Windows 11 DWM rounded corners and Fluent-styled controls, and provides bilingual UI (Simplified Chinese and English).
- **Extensible Plugin System**: Supports plugins for post-processing, translation, result actions, and custom global hotkeys, with multi-plugin import, declarative manifest icons, and plugin update checks.
- **Flexible Workflow Options**: Customizable tray click/double-click actions, auto-copy without opening the result window, adjustable result font size, optional out-of-process OCR worker mode, and multi-source updates (GitHub first with automatic mirror fallback, without IP-based region detection).

## Install

### Requirements

| Item | Requirement |
| :--- | :--- |
| Operating System | Windows 10 / Windows 11 (64-bit) |
| Runtime | [.NET 10.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) |
| Building from Source | .NET 10 SDK (x64) |

> [!NOTE]
> If the .NET 10 Desktop Runtime is not installed, launching SnapFind displays the standard .NET prompt. Select **Download it now**, install the **Windows x64 Desktop Runtime** (not the SDK), and reopen the app.

### Download

Download the latest release from the [Releases](https://github.com/Loecedas/SnapFind/releases) page:

- **Installer**: `SnapFindSetup_v*.exe` (built with Inno Setup)
- **Portable**: `SnapFindPortable_v*.zip` (keep the `libs/` directory alongside `SnapFind.exe` after extraction)

## Usage

### Default Shortcuts

All global shortcuts can be rebound under **Control Center > Settings > General**.

| Shortcut | Scope | Action |
| :--- | :--- | :--- |
| `Ctrl + Alt + S` | Global | Start screenshot OCR |
| `Ctrl + Alt + C` | Global | Open Control Center (Settings, Plugins, About & Updates) |
| `Ctrl + C` | Result Window | Copy recognized text and close window |
| `Enter` | Result Window | Search the current text in the default browser |
| `Ctrl + Z` | Staging Drawer | Undo the last removal or reorder |
| Double-click tray icon | System Tray | Start screenshot OCR (single/double-click actions are customizable) |

## OCR Engines and Models

### Engine Comparison

Switch engines anytime under **Settings > OCR & Language**. Each engine remembers its own selected model tier independently.

| Dimension | RapidOCR (Built In) | PaddleOCR (Optional) |
| :--- | :--- | :--- |
| Backend | ONNX Runtime | Paddle Inference (native C++) |
| Base Package | Included (`libs/rapid`) | Not included |
| Install Path | Bundled with app | Downloaded to `libs/paddle` |
| Download Source | None required | Official NuGet (with mirror fallback) |
| Best For | Screenshots, code, UI text, everyday use | Complex layouts or Paddle native operators |

> [!TIP]
> Removing the PaddleOCR runtime does not affect the built-in RapidOCR engine.

### Model Tiers

Both engines share the same `PP-OCRv6` model tiers:

| Tier | Size | Bundled | Notes |
| :--- | ---: | :---: | :--- |
| `PP-OCRv6 tiny` | 6.3 MB | Yes | Default tier, faster inference |
| `PP-OCRv6 small` | 28 MB | No | Higher accuracy, downloaded on demand |

Selecting `small` in RapidOCR before downloading it automatically falls back to `tiny` and displays a download prompt.

### Multilingual Script Packs

The bundled pipeline covers Chinese, English, and Japanese. Ten additional script recognition packs can be downloaded on demand from **Settings > OCR & Language** (locked to `v3.10.0` from ModelScope `RapidAI/RapidOCR`):

`arabic` · `cyrillic` · `devanagari` · `el` · `eslav` · `korean` · `latin` · `ta` · `te` · `th`

When the application directory is writable, script packs are stored there; otherwise they fall back to `%LOCALAPPDATA%\SnapFind\model-packs`.

## Plugins

SnapFind exposes a lightweight plugin system. Plugin contracts, starter templates, and official plugins (such as translation) are maintained in a separate repository:

- Official plugin repository: [Loecedas/SnapFind.Plugin](https://github.com/Loecedas/SnapFind.Plugin)

From the Plugins page in the Control Center, you can enable or disable plugins, import multiple plugin packages at once, check for plugin updates, and manage global hotkeys registered by plugins.

## Building from Source

### Project Layout

```text
SnapFind/
├── src/                               # Source code (WPF / C#, layered by dependency)
│   ├── App/                           # Entry point: startup, single instance, tray, updates, DI
│   ├── Assets/                        # Icons, manifest, and packaged assets
│   ├── Resources/                     # Embedded resources (modelpacks.json)
│   ├── SnapFind.Core/                 # Pure domain logic (no WPF dependency)
│   ├── SnapFind.Diagnostics/          # Diagnostic logging
│   ├── SnapFind.Platform/             # Win32 interop: hotkeys, clipboard, tray
│   ├── SnapFind.Infrastructure/       # Configuration, localization, notifications, runtime state
│   ├── SnapFind.Ui.Primitives/        # Shared dialogs, motion, and theme helpers
│   ├── SnapFind.Ocr/                  # OCR engines, model downloads, script packs, worker process
│   ├── SnapFind.Plugins/              # Plugin loader, host services, extension pipeline
│   ├── SnapFind.Plugin.Abstractions/  # Plugin contract interfaces
│   ├── SnapFind.Plugin.TestHost/      # Static plugin verifier (--verify-plugin)
│   ├── SnapFind.Ui/                   # Windows, controls, themes, and animations
│   └── SnapFind.csproj                # Main project (setup.iss sits alongside)
├── tests/                             # xUnit tests grouped by module
├── scripts/                           # fetch-libs.ps1 and build.ps1
├── tools/                             # Packaging tool (Inno Setup)
└── .github/                           # CI workflows and templates
```

### Fetching Dependencies and Building

The `libs/` directory is not tracked in Git, but it is required to build and run the app: `src/SnapFind.Ocr` embeds two dictionaries (`ppocrv6_dict.txt`, `ppocrv6_tiny_dict.txt`) as `EmbeddedResource`, and runtime requires the native libraries and models under `libs/rapid/`.

```powershell
git clone https://github.com/Loecedas/SnapFind.git
cd SnapFind

# 1. Fetch base runtime dependencies (~27 MB)
powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1

# 2. Build and test
dotnet build SnapFind.sln -c Release
dotnet test SnapFind.sln -c Release --nologo

# 3. Run locally
dotnet run --project src\SnapFind.csproj
```

| `fetch-libs.ps1` Flags | Approx. Size | Purpose |
| :--- | ---: | :--- |
| None | ~27 MB | Local builds, debugging, and base packages |
| `-WithScriptModels` | ~108 MB | Also fetch the 10 multilingual script models |
| `-Full -WithScriptModels` | ~540 MB | Also fetch PaddleOCR native libs for `-Full` offline packages |

For packaging options and script details, see [scripts/README.md](scripts/README.md).

<details>
<summary>Manual runtime dependency list (expand if not using the script)</summary>

#### Minimal Set (required for building and base packages)

| Target Path | Official Source |
| :--- | :--- |
| `libs/rapid/onnxruntime.dll`<br>`libs/rapid/onnxruntime_providers_shared.dll` | NuGet [`Microsoft.ML.OnnxRuntime` 1.32.0](https://www.nuget.org/packages/Microsoft.ML.OnnxRuntime/1.32.0) -> `runtimes/win-x64/native/` |
| `libs/rapid/rapid_models/PP-OCRv6_det_tiny.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv6/det/PP-OCRv6_det_tiny.onnx) |
| `libs/rapid/rapid_models/PP-OCRv6_rec_tiny.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv6/rec/PP-OCRv6_rec_tiny.onnx) |
| `libs/rapid/rapid_models/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/onnx/PP-OCRv5/cls/ch_PP-LCNet_x0_25_textline_ori_cls_mobile.onnx) |
| `libs/rapid/rapid_models/ppocrv6_tiny_dict.txt` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_tiny/ppocrv6_tiny_dict.txt) |
| `libs/paddle/inference/ppocrv6_tiny_dict.txt` | Same `ppocrv6_tiny_dict.txt` (embedded at compile time; required in both paths) |
| `libs/paddle/inference/ppocrv6_dict.txt` | [ModelScope `v3.10.0`](https://www.modelscope.cn/models/RapidAI/RapidOCR/resolve/v3.10.0/paddle/PP-OCRv6/rec/PP-OCRv6_rec_small/ppocrv6_dict.txt) |

#### Full Set (only needed for `-Full` offline packages)

| Target Path | Official Source |
| :--- | :--- |
| `libs/paddle/*.dll`, `ytcputools.exe` | NuGet [`paddle.runtime.win_x64` 3.3.0.1](https://www.nuget.org/packages/paddle.runtime.win_x64/3.3.0.1) -> `build/win_x64/` |
| `libs/paddle/PaddleOCR.dll` | NuGet [`PaddleOCRSharp` 6.2.0](https://www.nuget.org/packages/PaddleOCRSharp/6.2.0) -> `build/ytLib/PaddleOCR.dll` |
| `libs/paddle/inference/PP-OCRv6_{tiny,small}_{det,rec}_infer/`<br>`libs/paddle/inference/PP-OCRv5_mobile_cls_infer/` | Same `PaddleOCRSharp` 6.2.0 package -> `build/ytLib/inference/` |

> Model revisions must remain locked to `v3.10.0` (matching `src/Resources/modelpacks.json`). `paddle_inference.dll` is ABI-bound to `PaddleOCRSharp 6.2.0`; do not mix other versions.

</details>

## FAQ

**Q: Prompted with `DllNotFoundException` when running the portable version?**

> **A**: Ensure the built-in `libs/rapid/` folder is located in the same directory as `SnapFind.exe`. If you switched to PaddleOCR, verify that `libs/paddle/` has finished downloading.

**Q: Global shortcuts do not respond?**

> **A**: The shortcut may be occupied by another application. Right-click the system tray icon or press `Ctrl + Alt + C` to open the Control Center and rebind your hotkeys.

**Q: Auto-start on boot does not work?**

> **A**: Auto-launch registers the current-user key `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Please check whether security software is blocking that registry write.

**Q: Can SnapFind be used completely offline?**

> **A**: Yes. The built-in RapidOCR models ship with the package; day-to-day capture and OCR require no internet access except when checking for updates or downloading optional components.

## Privacy and Network

- Screen captures, OCR output, and staged items are processed strictly in local memory and are never uploaded to third-party servers.
- Update checks try GitHub first and fall back to an accelerated mirror when GitHub is slow or unreachable, without performing IP-based region detection. You can also lock updates to GitHub only in Settings.

## Contributing

Feel free to open [Issues](https://github.com/Loecedas/SnapFind/issues) for bug reports or feature suggestions. Before submitting a Pull Request, please verify locally with `dotnet build SnapFind.sln -c Release` and `dotnet test SnapFind.sln -c Release --nologo`.

## License and Acknowledgments

- Released under the [MIT License](LICENSE.md).
- Built with [RapidOCR](https://github.com/RapidAI/RapidOCR), [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR), [ONNX Runtime](https://github.com/microsoft/onnxruntime), and [Inno Setup](https://jrsoftware.org/isinfo.php).
