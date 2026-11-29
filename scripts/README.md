# scripts/

构建、打包与运行时依赖拉取脚本。`src/` 只放源码、项目文件与 Inno Setup 脚本，仓库根目录不产生构建中间产物。

| 脚本 | 作用 | 是否需要手动执行 |
|---|---|---|
| `fetch-libs.ps1` | 把 OCR 运行库与模型拉取到 `libs/`（不入库）：默认约 38 MB；`-WithScriptModels` 约 119 MB；`-Full -WithScriptModels` 约 540 MB（含 Paddle 运行库）。不会拉 `.lib` / `.pdb` | 首次编译前 / `build.ps1` 会自动调用 |
| `build.ps1` | 发布打包：`dotnet publish` → 便携 ZIP → Inno Setup 安装包 → `SHA256SUMS.txt` | 本地出包时 |

> `libs/` 不入库；`releases/` 是产物目录（也已忽略）。
---

## fetch-libs.ps1

拉取编译与运行所需的 OCR 依赖。下载源固定为官方：NuGet.org（原生库）+ ModelScope（RapidOCR 模型）。

**执行顺序（4 步）**

1. ONNX Runtime + SkiaSharp 原生库（NuGet）；
2. RapidOCR 默认模型与词表（ModelScope，`-WithScriptModels` 额外的 7 个语系模型也在这步）；
3. PaddleOCR 词表（编译硬依赖，以 EmbeddedResource 方式编进 `SnapFind.Ocr`）；
4. Paddle 运行库（仅 `-Full`）。

**校验方式**：只校验文件是否存在与最小长度；清单声明了大小时不一致会打黄色告警但不中断（官方可能已更新版本），失败时重新执行即可（已下载的文件会跳过）。

**参数**

| 参数 | 说明 |
|---|---|
| 无参数 | 基础依赖（RapidOCR 运行库 + 默认模型），约 62 MB，日常编译够用 |
| `-Full` | 额外拉 PaddleOCR 原生库（打到安装版的 `libs\paddle`） |
| `-WithScriptModels` | 额外拉 7 个语系模型（离线完整包用） |
| `-Force` | 忽略本地已有文件，强制重新下载 |
| `-ModelRevision` | 模型版本，默认 `v3.10.0`，一般不用改 |

**执行后得到**

```
libs/
├─ rapid/            便携包与基础安装包都带
│  ├─ onnxruntime.dll、onnxruntime_providers_shared.dll、libSkiaSharp.dll
│  └─ rapid_models/
└─ paddle/           -Full 才有；安装后按需下载，不随便携包分发
   └─ inference/
```

**注意**

- `libs/` 已存在时会秒跳过；只有加 `-Force` 才强制重新下载。
- `build.ps1 -Full` 会自动检查 7 个语系模型，缺失时以 `-Full -WithScriptModels` 补拉，不会静默打出残缺的 “-full” 包。
- 拉到一半失败只需重跑，脚本会补齐缺失文件。

---

## build.ps1

一条命令完成发布打包。产物只写 `releases\`，中间目录放系统 `TEMP`。

**执行流程**

1. 检查 `libs/`，缺失或不完整时自动调用 `fetch-libs.ps1`；
2. 结束正在运行的 SnapFind 进程（否则 `SnapFind.exe` 被占用，publish / 压缩会失败）；
3. `dotnet publish src\SnapFind.csproj -c Release -r win-x64 --self-contained false`；
4. 生成便携 ZIP（只含 `SnapFind.exe` + `libs\rapid\**`）；
5. 用 `tools\InnoSetup\ISCC.exe` 编译安装包（`src\setup.iss`）；
6. 生成 `releases\SHA256SUMS.txt`（应用下载后据此校验安装包完整性）。

**参数**

| 参数 | 说明 |
|---|---|
| `-Version x.x.x` | 指定版本号；省略则读 `src\SnapFind.csproj` 的 `<Version>` |
| `-NoZip` | 只出安装包 |
| `-NoInstaller` | 只出便携 ZIP |
| `-Full` | 打离线完整包（文件名带 `-full`，含 Paddle 运行库与语系模型） |

**产物**

```
releases/portables/SnapFindPortable_v3.0.0[-full].zip
releases/installers/SnapFindSetup_v3.0.0[-full].exe
releases/SHA256SUMS.txt
```

**注意**

- 执行前先关掉你手上的 SnapFind 窗口：脚本会在打包前强制结束该进程。
- 只产出 ZIP：Windows 10+ 可直接解压，不依赖额外组件。
- 未指定 `-Version` 且 csproj 里也没有 `<Version>` 时直接报错，避免版本漂移；
- 安装包依赖 `tools\InnoSetup\ISCC.exe`，缺失会中止（不会产出半成品）；
- `SHA256SUMS.txt` 必须和 zip / exe 一起上传到 Release，否则客户端会拒绝安装未校验的包。

---

## 常用命令

```powershell
# 首次编译（基础依赖，约 62 MB）
powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1

# 打离线完整包（Paddle 原生库 + 7 个语系模型，约 540 MB）
powershell -ExecutionPolicy Bypass -File scripts\fetch-libs.ps1 -Full -WithScriptModels

# 出包（版本号取自 csproj）
powershell -ExecutionPolicy Bypass -File scripts\build.ps1

# 指定版本 / 只出便携包
powershell -ExecutionPolicy Bypass -File scripts\build.ps1 -Version 3.4.0 -NoInstaller
```

## 与 CI 的关系

`.github/workflows/build.yml`：多项目编译 + `dotnet test`（含覆盖率）。
`.github/workflows/release.yml`：推送 `v*` 标签触发 → `fetch-libs.ps1` → `dotnet test`（失败即中止）→ 便携 ZIP → 安装包 → 校验产物 → `SHA256SUMS.txt` → 创建 Release 并上传资产。

**发布只认标签**：只推 `main` 不会触发 Release。

## 常见问题

| 现象 | 原因与处理 |
|---|---|
| 编译缺 `libs/rapid` | 先跑 `fetch-libs.ps1`（或直接 `build.ps1`，它会自动补） |
| `-full` 包体积不对 | 拉 libs 时漏了 `-WithScriptModels`，加参数重跑；或直接 `build.ps1 -Full`，它会自动补拉 |
| `ISCC compiler not found` | `tools\InnoSetup\ISCC.exe` 缺失，恢复该目录后再打包 |
| 更新时提示“校验失败、已删除” | Release 里的 `SHA256SUMS.txt` 与包不匹配（包被重传过），重新生成并一起上传 |
