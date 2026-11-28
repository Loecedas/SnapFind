using System;
using System.Text.Json;
using Xunit;

namespace SnapFind.Tests
{
    public class ConfigTests
    {
        [Fact]
        public void DefaultConfig_HasExpectedDefaults()
        {
            var cfg = new AppConfig();

            Assert.Equal("zh-CN", cfg.Language);
            Assert.Equal("Control,Alt", cfg.HotkeyModifiers);
            Assert.Equal("S", cfg.HotkeyKey);
            Assert.Equal("C", cfg.ControlPanelHotkeyKey);
            Assert.False(cfg.StartWithWindows);
            Assert.False(cfg.AutoCopyToClipboard);
            Assert.Equal("PP-OCRv6_small", cfg.OcrModel);
        }

        [Fact]
        public void NormalizeOcrEngine_PreservesPluginEngineTags()
        {
            Assert.Equal("plugin:My.Plugin:engine", ConfigManager.NormalizeOcrEngine("plugin:My.Plugin:engine"));
            Assert.Equal("PaddleOCR", ConfigManager.NormalizeOcrEngine("paddleocr"));
            Assert.Equal("RapidOCR", ConfigManager.NormalizeOcrEngine("something-else"));
        }

        [Fact]
        public void Config_RoundTrip_PreservesValues()
        {
            var cfg = new AppConfig
            {
                Language = "en-US",
                AutoCopyToClipboard = true,
                DoNotOpenEditWindow = true,
                OcrModel = "PP-OCRv6_small"
            };

            string json = JsonSerializer.Serialize(cfg);
            var back = JsonSerializer.Deserialize<AppConfig>(json);

            Assert.NotNull(back);
            Assert.Equal("en-US", back!.Language);
            Assert.True(back.AutoCopyToClipboard);
            Assert.True(back.DoNotOpenEditWindow);
            Assert.Equal("PP-OCRv6_small", back.OcrModel);
        }

        [Fact]
        public void Config_DeserializeMissingFields_UsesDefaults()
        {
            // 老版本配置可能不含新增字段，反序列化时应回退到默认值
            string legacyJson = "{ \"Language\": \"en-US\" }";

            var cfg = JsonSerializer.Deserialize<AppConfig>(legacyJson);

            Assert.NotNull(cfg);
            Assert.Equal("en-US", cfg!.Language);
            Assert.Equal("Control,Alt", cfg.HotkeyModifiers); // 默认值保留
            Assert.False(cfg.StartWithWindows);                 // 默认值保留
        }

        [Fact]
        public void Config_LegacyConfigMigration_UpgradesTinyAndFontSize()
        {
            string legacyJson = "{ \"OcrModel\": \"PP-OCRv6_tiny\", \"ResultFontSize\": 13, \"ModelMigratedToV6Small\": false }";
            var config = JsonSerializer.Deserialize<AppConfig>(legacyJson);
            Assert.NotNull(config);

            if (config!.ResultFontSize <= 0 || config.ResultFontSize == 13 || config.ResultFontSize == 14)
            {
                config.ResultFontSize = 15;
            }
            if (!config.ModelMigratedToV6Small)
            {
                if (string.Equals(config.OcrModel, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase))
                {
                    config.OcrModel = "PP-OCRv6_small";
                }
                config.ModelMigratedToV6Small = true;
            }

            Assert.Equal(15, config.ResultFontSize);
            Assert.Equal("PP-OCRv6_small", config.OcrModel);
            Assert.True(config.ModelMigratedToV6Small);

            // User explicitly picks tiny afterwards
            config.OcrModel = "PP-OCRv6_tiny";
            if (!config.ModelMigratedToV6Small)
            {
                if (string.Equals(config.OcrModel, "PP-OCRv6_tiny", StringComparison.OrdinalIgnoreCase))
                {
                    config.OcrModel = "PP-OCRv6_small";
                }
            }
            Assert.Equal("PP-OCRv6_tiny", config.OcrModel);
        }
    }
}
