using System;
using System.IO;
using System.Text.Json;

namespace SnapFind
{
    /// <summary>
    /// 配置读写（cache/config.json）。进程内唯一真值入口：<see cref="Current"/>。
    /// 写入采用“临时文件 + 替换”，避免半截 JSON。
    /// 依赖 AppConfig（Core）与 Windows 注册表，因此放在基础设施层。
    /// </summary>
    public static class ConfigManager
    {
        // 缓存目录（配置、日志、安装包等）的唯一来源，关于页/设置页统一从这里取。
        public static string ConfigDirectory => Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cache");

        private static readonly string ConfigPath = Path.Combine(ConfigDirectory, "config.json");
        public static AppConfig Current { get; private set; } = new AppConfig();

        /// <summary>本次加载的 JSON 里是否真的存在 OcrEngine 字段（旧版 v2.5.2 及更早没有）。</summary>
        public static bool LastLoadHadOcrEngineField { get; private set; } = true;

        /// <summary>本次启动前是否已存在 config.json（旧用户可能从未改过设置，也就没有配置文件）。</summary>
        public static bool LastLoadHadConfigFile { get; private set; } = true;

        static ConfigManager()
        {
            try
            {
                string cacheDir = ConfigDirectory;
                if (!Directory.Exists(cacheDir))
                {
                    Directory.CreateDirectory(cacheDir);
                }
            }
            catch { }

            Load();
        }

        private static readonly object ConfigLock = new object();

        public static bool IsAutoStartDisabledByWindows { get; private set; }

        public static bool IsStartupApprovedDisabled(byte[]? data)
            => data != null && data.Length > 0 && (data[0] & 0x01) != 0;

        public static void ClearAutoStartDisabledFlag() => IsAutoStartDisabledByWindows = false;

        private static bool CheckRegistryAutoStart()
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run", false);
                if (key?.GetValue("SnapFind") == null)
                {
                    IsAutoStartDisabledByWindows = false;
                    return false;
                }

                using var approvedKey = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false);
                if (approvedKey?.GetValue("SnapFind") is byte[] data && IsStartupApprovedDisabled(data))
                {
                    IsAutoStartDisabledByWindows = true;
                    return false;
                }

                IsAutoStartDisabledByWindows = false;
                return true;
            }
            catch
            {
                IsAutoStartDisabledByWindows = false;
                return false;
            }
        }

        public static void Load()
        {
            lock (ConfigLock)
            {
                try
                {
                    if (File.Exists(ConfigPath))
                    {
                        string json = File.ReadAllText(ConfigPath);
                        var config = JsonSerializer.Deserialize<AppConfig>(json);
                        if (config != null)
                        {
                            bool hadModelMigrationFlag = ConfigMigrations.HasJsonProperty(json, nameof(AppConfig.ModelMigratedToV6Small));
                            LastLoadHadOcrEngineField = ConfigMigrations.HasJsonProperty(json, nameof(AppConfig.OcrEngine));
                            LastLoadHadConfigFile = true;

                            ConfigMigrations.Apply(config, hadModelMigrationFlag);
                            config.OcrEngine = NormalizeOcrEngine(config.OcrEngine);
                            ApplyOcrModelMigration(config);
                            config.PaddleDownloadSource = NormalizePaddleDownloadSource(config.PaddleDownloadSource);
                            config.UpdateDownloadSource = NormalizeUpdateDownloadSource(config.UpdateDownloadSource);
                            config.LastGoodUpdateSource = NormalizeUpdateSourceName(config.LastGoodUpdateSource);
                            config.TrayClickAction = NormalizeTrayAction(config.TrayClickAction, "none");
                            config.TrayDoubleClickAction = NormalizeTrayAction(config.TrayDoubleClickAction, "screenshot");
                            config.ModelPackStorageRoot = (config.ModelPackStorageRoot ?? "").Trim();
                            config.HotkeyModifiers = (config.HotkeyModifiers ?? "").Trim();
                            config.HotkeyKey = (config.HotkeyKey ?? "").Trim();
                            config.ControlPanelHotkeyModifiers = (config.ControlPanelHotkeyModifiers ?? "").Trim();
                            config.ControlPanelHotkeyKey = (config.ControlPanelHotkeyKey ?? "").Trim();
                            config.TranslateHotkeyModifiers = (config.TranslateHotkeyModifiers ?? "").Trim();
                            config.TranslateHotkeyKey = (config.TranslateHotkeyKey ?? "").Trim();
                            config.PluginHotkeyGestures ??= new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                            // 旧版翻译插件同时受 EnableTranslation 与 DisabledPlugins 两个开关影响，
                            // 两者不同步时会出现「界面显示已启用、热键没注册」。以 EnableTranslation 为准迁到唯一真值源。
                            config.DisabledPlugins ??= new List<string>();
                            if (config.EnableTranslation)
                            {
                                config.DisabledPlugins.RemoveAll(x =>
                                    string.Equals(x, "SnapFind.Plugin.Translation", StringComparison.OrdinalIgnoreCase));
                            }
                            // 界面语言仅提供简体中文/英文；历史 zh-TW 等值归一为简体，避免“选繁体仍显示简体”
                            config.Language = string.Equals(config.Language, "en-US", StringComparison.OrdinalIgnoreCase) ? "en-US" : "zh-CN";
                            Current = config;
                            Current.StartWithWindows = CheckRegistryAutoStart();
                            return;
                        }
                    }
                }
                catch
                {
                    // Fallback to default config on error
                }
                Current = new AppConfig();
                ApplyOcrModelMigration(Current);
                LastLoadHadOcrEngineField = true;
                LastLoadHadConfigFile = File.Exists(ConfigPath);
                Current.StartWithWindows = CheckRegistryAutoStart();
            }
        }

        /// <summary>档位只接受两个值，非法值（空串、旧配置残留）回落 small。</summary>
        public static string NormalizeOcrModel(string? value)
        {
            return string.Equals(value, ConfigMigrations.TinyModel, StringComparison.OrdinalIgnoreCase)
                ? ConfigMigrations.TinyModel
                : ConfigMigrations.SmallModel;
        }

        /// <summary>
        /// 档位迁移：新字段 RapidModel / PaddleModel 为空时，两边都取旧的 OcrModel，
        /// 保证升级后不丢用户原来的选择（两边都等于原值，与“一份设置两个引擎共用”的旧行为一致）。
        /// </summary>
        private static void ApplyOcrModelMigration(AppConfig config)
        {
            string fallback = NormalizeOcrModel(config.OcrModel);
            config.OcrModel = fallback;
            config.RapidModel = string.IsNullOrWhiteSpace(config.RapidModel) ? fallback : NormalizeOcrModel(config.RapidModel);
            config.PaddleModel = string.IsNullOrWhiteSpace(config.PaddleModel) ? fallback : NormalizeOcrModel(config.PaddleModel);
        }

        /// <summary>按引擎取它记住的档位（插件引擎共用当前 OcrModel）。</summary>
        public static string GetModelForEngine(string? engine, AppConfig? config = null)
        {
            AppConfig cfg = config ?? Current;
            if (string.Equals(engine, "PaddleOCR", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(cfg.PaddleModel) ? NormalizeOcrModel(cfg.OcrModel) : NormalizeOcrModel(cfg.PaddleModel);
            }
            if (string.Equals(engine, "RapidOCR", StringComparison.OrdinalIgnoreCase))
            {
                return string.IsNullOrWhiteSpace(cfg.RapidModel) ? NormalizeOcrModel(cfg.OcrModel) : NormalizeOcrModel(cfg.RapidModel);
            }
            return NormalizeOcrModel(cfg.OcrModel);
        }

        public static string NormalizeOcrEngine(string? value)
        {
            // 插件引擎使用 plugin:<pluginId>:<providerId> 形式，必须原样保留。
            if (value != null && value.Trim().StartsWith("plugin:", StringComparison.OrdinalIgnoreCase))
            {
                return value.Trim();
            }

            return string.Equals(value, "PaddleOCR", StringComparison.OrdinalIgnoreCase)
                ? "PaddleOCR"
                : "RapidOCR";
        }

        public static string NormalizePaddleDownloadSource(string? value)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "official" => "official",
                "huawei" => "huawei",
                _ => "auto"
            };
        }

        /// <summary>托盘图标单击/双击动作：none / screenshot / controlCenter / contextMenu。</summary>
        public static string NormalizeTrayAction(string? value, string fallback)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "none" => "none",
                "screenshot" => "screenshot",
                "controlcenter" => "controlCenter",
                "contextmenu" => "contextMenu",
                _ => fallback
            };
        }

        /// <summary>更新源：auto（默认，GitHub 优先，失败回退）/ official / mirror，非法值归一到 auto。</summary>
        public static string NormalizeUpdateDownloadSource(string? value)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "official" => "official",
                "mirror" => "mirror",
                _ => "auto"
            };
        }

        /// <summary>上次成功源名只接受 github / gitee / mirror，其余归一为空。</summary>
        public static string NormalizeUpdateSourceName(string? value)
        {
            return value?.Trim().ToLowerInvariant() switch
            {
                "github" => "github",
                "gitee" => "gitee",
                "mirror" => "mirror",
                _ => ""
            };
        }

        /// <summary>记录上次成功的更新源；只保存源名，不保存 IP / 地区。</summary>
        public static void RememberUpdateSource(string? source)
        {
            string normalized = NormalizeUpdateSourceName(source);
            if (normalized.Length == 0) return;
            if (string.Equals(Current.LastGoodUpdateSource, normalized, StringComparison.OrdinalIgnoreCase)) return;
            Current.LastGoodUpdateSource = normalized;
            Save();
        }

        public static void Save()
        {
            lock (ConfigLock)
            {
                try
                {
                    string json = JsonSerializer.Serialize(Current, new JsonSerializerOptions { WriteIndented = true });
                    string tempPath = ConfigPath + ".tmp";
                    File.WriteAllText(tempPath, json);
                    // 原子替换：File.Move(overwrite:true) 避免 Delete 与 Move 之间崩溃导致配置丢失。
                    File.Move(tempPath, ConfigPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    // 保存失败不再完全静默：记录诊断日志便于排障（仍不抛出，避免影响 UI 主流程）。
                    try { DiagLog.Error("Config", "Failed to save config", ex); } catch { }
                }
            }
        }
    }
}
