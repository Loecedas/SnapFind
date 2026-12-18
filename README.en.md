<div align="center">

# SnapFind

<p>
  <a href="https://dotnet.microsoft.com/"><img src="https://img.shields.io/badge/.NET-8.0-512BD4?logo=dotnet&logoColor=white" alt=".NET 8.0" /></a>
  <a href="./LICENSE.md"><img src="https://img.shields.io/badge/License-MIT-blue" alt="License" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/v/release/Loecedas/SnapFind?logo=github" alt="Latest Release" /></a>
  <a href="https://github.com/Loecedas/SnapFind/releases"><img src="https://img.shields.io/github/downloads/Loecedas/SnapFind/total?logo=github" alt="Downloads" /></a>
  <a href="https://github.com/Loecedas/SnapFind"><img src="https://img.shields.io/github/stars/Loecedas/SnapFind?style=flat&logo=github" alt="Stars" /></a>
</p>

*High-performance, offline-first local screenshot OCR and instant search tool deeply customized for Windows*

<p>
  <a href="README.md">简体中文</a> | <b>English</b>
</p>

</div>

**SnapFind** is a high-performance, lightweight, and offline-first screenshot OCR and search utility deeply customized for Windows. RapidOCR is built in, while PaddleOCR can be downloaded on demand. OCR inference runs entirely on your machine; screenshots and text are not uploaded. Only the update check connects to GitHub. It also provides quick search, automated copy-to-close workflows, and multi-session staged drawers.

### 📊 Why Choose SnapFind?

| Features / Metrics | Common Online/Cloud OCR | Electron-based Tools | **SnapFind** |
| :--- | :---: | :---: | :---: |
| **Data Privacy** | ⚠️ Uploads screenshots to cloud | Depends on service | 🟢 **Local inference, screenshots not uploaded** |
| **Standby RAM** | ~50MB - 100MB | 🔴 **200MB - 500MB** | 🟢 **< 10MB (Smart Idle Memory Reclamation)** |
| **Multi-Screen Staging** | ❌ Not Supported | ❌ Mostly Unsupported | 🟢 **Supported (Staged Drawer Capsule)** |
| **Startup / Response** | Network-dependent latency | Sluggish | 🟢 **Millisecond-Level Instant Response** |
| **Win11 Native Aesthetics** | Basic adaptation | Web-rendered feel | 🟢 **Fluent Ultra-thin Scrollbar / DWM Rounded Corners** |

## 🎬 Feature Demos

### 1. Instant OCR & Auto-Copy to Clipboard
Press the global hotkey (default `Ctrl + Alt + S`) to invoke the screenshot overlay. Selecting the text region automatically recognizes and copies the extracted text to the clipboard.

<p align="center">
  <img src="assets/screenshots/1.webp" alt="Instant OCR & Auto-Copy" width="650" />
</p>

### 2. Multi-Region Continuous Selection
Supports selecting multiple snippets continuously within a single screenshot session, displaying index badges above top-left and aggregating recognized content in order.

<p align="center">
  <img src="assets/screenshots/2.webp" alt="Multi-Region Selection" width="650" />
</p>

### 3. Cross-Application Staging & Capsule Drawer Insertion
Seamlessly capture screenshots across different applications and windows. Selecting "Switch Interface" automatically stages previous captures into the top capsule bar, keeping new canvases 100% clean. The dedicated "Insert" drawer enables thumbnail previewing, reordering with Move Up / Move Down, deleting, and `Ctrl + Z` undo history.

<p align="center">
  <img src="assets/screenshots/3.webp" alt="Cross-Application Staging & Drawer Insertion" width="650" />
</p>

## ✨ Core Features

- 🔒 **100% Offline Local Inference**: Built-in RapidOCR supports Chinese, English, Japanese, Korean, Russian, Arabic, Devanagari, Thai, Greek, and Latin-script text. PaddleOCR remains available as an optional on-demand engine for local inference.
- ⚡ **Smart memory reclamation**: after each recognition it compacts the large object heap and calls Windows `EmptyWorkingSet` (measured on a 4K image: peak 204 MB → 153 MB, committed memory across repeated runs 134 MB → 89 MB). The engine is disposed after 30 seconds idle, dropping background memory below **10MB**.
- 🌐 **Intelligent Translation Plugin (`SnapFind.Plugin.Translation`)**:
  - **Synchronous Translation**: Automatically translates extracted text below the OCR results (toggleable in settings; zero overhead when disabled).
  - **Standalone Translation Window**: Press a customizable global hotkey to summon an instant lookup/translation float window supporting multi-lingual translation and proxy options.
  - **Clean Native UX**: Borderless UI without redundant scrollbars, one-click SVG copy button, and seamless dark/light theme integration.
- 🖥️ **Multi-Monitor & DPI Adaptation**: Automatically traverses screen monitors and handles independent DPI scaling factors across multi-screen setups.
- 🎨 **Modern Windows 11 UI**: Native dark/light theme integration, DWM rounded corners, drop shadows, and 6px ultra-thin Fluent animated scrollbars.
- 🎛️ **Unified Control Center**: Unified Settings, Plugin Management, About, and GitHub update checks with bilingual support.
- ⌨️ **Productive Shortcut Ecosystem**:
  - `Ctrl + Alt + S`: Global screenshot OCR trigger (customizable in settings)
  - `Ctrl + Alt + C`: Open the Control Center
  - `Ctrl + Alt + T`: Open/close standalone Translation Window (requires plugin, customizable)
  - `Ctrl + C`: Copy result and close popup immediately
  - `Enter`: Launch query in default web browser
  - `Ctrl + Z`: Undo accidental deletions/reorderings in staged drawer

## 📂 Project Structure

```text
SnapFind/
├── src/                          # Source (WPF / C#), layered by dependency direction
│   ├── App/                      # Entry: startup, single instance, tray, update, service wiring
│   ├── Assets/                   # Icons, manifest and other packaged assets
│   ├── Resources/                # Embedded resources (modelpacks.json)
│   ├── SnapFind.Core/            # Pure logic: config model, layout, update matching (no WPF)
│   ├── SnapFind.Diagnostics/     # Diagnostic log
│   ├── SnapFind.Platform/        # Win32: hotkeys, clipboard
│   ├── SnapFind.Infrastructure/  # Config, localization, notifications, runtime status
│   ├── SnapFind.Ui.Primitives/   # Shared dialogs, motion, theme application
│   ├── SnapFind.Ocr/             # OCR: engine manager, tier downloads, script packs, inference worker
│   │   └── OcrWorker/            # OCR child-process protocol and host
│   ├── SnapFind.Plugins/         # Plugin loader, host services, extension pipeline
│   ├── SnapFind.Plugin.Abstractions/  # Plugin contract (one capability per file)
│   ├── SnapFind.Plugin.TestHost/ # Plugin static checker (used by tests and --verify-plugin)
│   ├── SnapFind.Ui/              # Windows, controls, theme, motion
│   └── SnapFind.csproj           # Main project (setup.iss lives next to it)
├── tests/                        # Unit tests (xUnit, grouped per package)
├── scripts/                      # fetch-libs.ps1 (deps) / build.ps1 (packaging)
├── assets/                       # Repo assets: screenshots/ used by this README
├── tools/                        # Packaging tools: Inno Setup
├── .github/                      # CI and issue templates
├── SnapFind.sln
└── README.md · README.en.md · LICENSE.md
```

> These are the directories that actually live in the repository. Local folders such as `libs/`, `releases/` and `examples/` are not tracked; see `.gitignore` for the full list.

## 🤖 OCR Engine Selection (Single Build, On-Demand Models)

SnapFind ships as a single build. RapidOCR is built in and works immediately; PaddleOCR is optional and is not bundled by default. Select PaddleOCR under **Settings > OCR & Language** to download its runtime and models.

| Comparison | RapidOCR (Built In) | PaddleOCR (Optional) |
| :--- | :--- | :--- |
| **Inference Runtime** | ONNX Runtime | Paddle Inference (Native C++) |
| **Base Package** | Includes `libs/rapid` | Not included |
| **Multilingual Models** | Chinese, English, Japanese, Korean, Russian, Arabic, Devanagari, Thai, Greek, and Latin-script models | Coverage depends on downloaded Paddle models |
| **Install Location** | Included with the base package | Downloaded to `libs/paddle` |
| **Download Source** | No download required | NuGet official source, with Huawei Cloud acceleration and automatic fallback |
| **Best For** | Screen captures, code, UI text, and everyday office use | Complex document layouts or workloads that benefit from Paddle native operators |

The extracted base package contains only:

```text
SnapFind.exe
libs\
  rapid\
```

Selecting PaddleOCR reveals its own block (runtime status + **Download runtime**); the engine takes effect once the runtime and the selected model are downloaded and verified. Removing the runtime does not affect the built-in RapidOCR engine.

### Model Tiers

Both engines share the same `PP-OCRv6` tiers, chosen under **OCR & Language → OCR model**:

| Tier | Size | Bundled | Notes |
| :--- | ---: | :---: | :--- |
| `PP-OCRv6 tiny` | 6.3 MB | ✅ | Default, faster |
| `PP-OCRv6 small` | 28 MB | ❌ | More accurate, downloaded on first use |

A tier that is not downloaded can still be selected; the matching download row appears below it. If the Rapid `small` files are missing, recognition falls back to `tiny` and the hint line says so.

## 🚀 Quick Start

### System Requirements
- Operating System: Windows 10 / Windows 11 (64-bit)
- Runtime: [.NET 10.0 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0)

> If .NET 10 Desktop Runtime is not installed yet, launching SnapFind shows the native .NET prompt (“You must install or update .NET to run this application.”): click **Download it now** and install **.NET Desktop Runtime 10.0.x — Windows x64** (not the SDK), then reopen SnapFind.

### Installation & Usage
1. **Download**: Visit the [Releases Page](https://github.com/Loecedas/SnapFind/releases) to download the installer (`SnapFindSetup_*.exe`) or portable ZIP (`SnapFindPortable_*.zip`).
2. **Build from Source**:
   ```bash
   git clone https://github.com/Loecedas/SnapFind.git
   cd SnapFind/src
   dotnet run --project SnapFind.csproj
   ```

### Getting runtime dependencies (`libs/`)

`libs/` is **not committed to Git**, but it is required to build and package. `src/SnapFind.Ocr/SnapFind.Ocr.csproj` embeds two Paddle dictionaries (`libs/paddle/inference/ppocrv6_dict.txt`, `ppocrv6_tiny_dict.txt`) plus `src/Resources/modelpacks.json` via `EmbeddedResource` — if the two dictionaries are missing, the Ocr project fails to compile; `libs/rapid/**` is copied next to the app, and if it is missing you get `DllNotFoundException` at runtime.

Size depends on how much you fetch (measured):

| Scope | Size | When you need it |
| :--- | ---: | :--- |
| **Minimal** — default `fetch-libs.ps1` | **~38 MB** | Building, basic features, base package |
| **+ script models** — `fetch-libs.ps1 -WithScriptModels` | **~119 MB** | Local testing of multilingual recognition (users download these on demand) |
| **Full** — `fetch-libs.ps1 -Full -WithScriptModels` | **~540 MB** | Building the `-Full` offline package (includes the PaddleOCR runtime) |

> The script skips `.lib` / `.pdb` files: only `.dll` is used at runtime, and packaging strips the rest.

**After the first clone, pick one:**

- **Option A (recommended)** — fetch automatically from the official sources:
  ```powershell
  # Required to build / package the base build (~38 MB)
  powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1

  # Required for the -Full offline build (Paddle native libs + script models, ~540 MB)
  powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1 -Full -WithScriptModels
  ```
  Optional flags: `-Full` (also fetch Paddle native libs), `-WithScriptModels` (also fetch the 7 script models), `-Force` (force re-download).

- **Option B (manual)** — download the files into the matching paths. The authoritative table (minimal set / full set, with official sources and SHA-256 checks) is in the [Chinese README's "获取运行时依赖 libs/" section](README.md); target paths are identical.

## ❓ Frequently Asked Questions

**Q: Prompted with `DllNotFoundException` when running the portable version?**
> **A**: Ensure the built-in `libs/rapid/` folder is located in the same directory as `SnapFind.exe`. If PaddleOCR was selected separately, verify that its downloaded runtime is available under `libs/paddle/`.

**Q: Global shortcuts do not respond?**
> **A**: The shortcut key may be occupied by another application. Right-click the system tray icon or press `Ctrl + Alt + C` to open the Control Center and customize your hotkeys.

**Q: Auto-start on boot does not work?**
> **A**: Auto-launch configures the registry run key under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`. Please verify your security software hasn't blocked the registry edit.

## 📄 License & Acknowledgments

- Distributed under the [MIT License](LICENSE.md).
- Special thanks to [RapidOCR](https://github.com/RapidAI/RapidOCR), [PaddleOCR](https://github.com/PaddlePaddle/PaddleOCR), and [Inno Setup](https://jrsoftware.org/isinfo.php).

> **Disclaimer**: All OCR recognition is performed locally on your device. SnapFind will never upload screen content or extracted text to external servers.
