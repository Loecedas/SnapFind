using SnapFind;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 旧配置（v2.5.2 及更早）缺少 OcrEngine / ModelMigratedToV6Small 字段时，
    /// 必须按“字段是否存在”补齐迁移，而不是被默认值静默跳过。
    /// </summary>
    public class ConfigMigrationsTests
    {
        [Fact]
        public void MissingMigrationFlag_StillMigratesTinyModel()
        {
            var config = new AppConfig { OcrModel = ConfigMigrations.TinyModel };

            ConfigMigrations.Apply(config, hadModelMigrationFlag: false);

            Assert.Equal(ConfigMigrations.SmallModel, config.OcrModel);
            Assert.True(config.ModelMigratedToV6Small);
        }

        [Fact]
        public void ExplicitFalseFlag_MigratesTinyModel()
        {
            var config = new AppConfig { OcrModel = ConfigMigrations.TinyModel, ModelMigratedToV6Small = false };

            ConfigMigrations.Apply(config, hadModelMigrationFlag: true);

            Assert.Equal(ConfigMigrations.SmallModel, config.OcrModel);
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
        public void HasJsonProperty_DistinguishesMissingFields()
        {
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
