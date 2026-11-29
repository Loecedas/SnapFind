using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 旧配置（v2.5.2 及更早）缺少 OcrEngine / ModelMigratedToV6Small 字段时，
    /// 必须按“字段是否存在”补齐迁移。注意：tiny 现在是默认档位，
    /// 迁移只负责补标记，任何情况下都不许改写用户选的档位。
    /// </summary>
    public class ConfigMigrationsTests
    {
        [Fact]
        public void MissingMigrationFlag_KeepsUserChosenTinyModel()
        {
            var config = new AppConfig { OcrModel = ConfigMigrations.TinyModel };

            ConfigMigrations.Apply(config, hadModelMigrationFlag: false);

            Assert.Equal(ConfigMigrations.TinyModel, config.OcrModel);
            Assert.True(config.ModelMigratedToV6Small);
        }

        [Fact]
        public void ExplicitFalseFlag_KeepsUserChosenTinyModel()
        {
            var config = new AppConfig { OcrModel = ConfigMigrations.TinyModel, ModelMigratedToV6Small = false };

            ConfigMigrations.Apply(config, hadModelMigrationFlag: true);

            Assert.Equal(ConfigMigrations.TinyModel, config.OcrModel);
            Assert.True(config.ModelMigratedToV6Small);
        }

        [Fact]
        public void UserChosenTinyAfterMigration_IsNotMigratedAgain()
        {
            var config = new AppConfig { OcrModel = ConfigMigrations.TinyModel, ModelMigratedToV6Small = true };

            ConfigMigrations.Apply(config, hadModelMigrationFlag: true);

            Assert.Equal(ConfigMigrations.TinyModel, config.OcrModel);
        }

        [Fact]
        public void NormalizeOcrModel_FallsBackToSmall()
        {
            Assert.Equal(ConfigMigrations.TinyModel, ConfigManager.NormalizeOcrModel("PP-OCRv6_tiny"));
            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.NormalizeOcrModel("pp-ocrv6_small"));
            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.NormalizeOcrModel(""));
            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.NormalizeOcrModel(null));
        }

        [Fact]
        public void ModelForEngine_LegacyConfig_UsesSharedOcrModelForBothEngines()
        {
            // 升级前只有一个 OcrModel：两个引擎都应拿到同一个值（等同于旧行为）
            var cfg = new AppConfig { OcrModel = ConfigMigrations.SmallModel };

            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.GetModelForEngine("RapidOCR", cfg));
            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.GetModelForEngine("PaddleOCR", cfg));
        }

        [Fact]
        public void ModelForEngine_RemembersTierPerEngine()
        {
            var cfg = new AppConfig
            {
                OcrModel = ConfigMigrations.TinyModel,
                RapidModel = ConfigMigrations.TinyModel,
                PaddleModel = ConfigMigrations.SmallModel
            };

            // 切引擎不会改变另一个引擎记住的档位
            Assert.Equal(ConfigMigrations.TinyModel, ConfigManager.GetModelForEngine("RapidOCR", cfg));
            Assert.Equal(ConfigMigrations.SmallModel, ConfigManager.GetModelForEngine("PaddleOCR", cfg));
        }

        [Fact]
        public void HasJsonProperty_DistinguishesMissingFields()        {
            const string legacy = "{ \"Language\": \"zh-CN\", \"OcrModel\": \"PP-OCRv6_tiny\" }";
            const string modern = "{ \"OcrEngine\": \"RapidOCR\", \"ModelMigratedToV6Small\": true }";

            Assert.False(ConfigMigrations.HasJsonProperty(legacy, nameof(AppConfig.OcrEngine)));
            Assert.False(ConfigMigrations.HasJsonProperty(legacy, nameof(AppConfig.ModelMigratedToV6Small)));
            Assert.True(ConfigMigrations.HasJsonProperty(modern, nameof(AppConfig.OcrEngine)));
            Assert.True(ConfigMigrations.HasJsonProperty(modern, nameof(AppConfig.ModelMigratedToV6Small)));

            // 无法解析时按“字段存在”处理，避免把损坏配置当成旧配置去改模型。
            Assert.True(ConfigMigrations.HasJsonProperty("{ broken", nameof(AppConfig.OcrEngine)));
        }
    }
}
