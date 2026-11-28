using System;
using System.Text.Json;

namespace SnapFind
{
    /// <summary>
    /// 旧配置（v2.5.2 及更早）迁移。
    /// 旧 config.json 没有 OcrEngine / ModelMigratedToV6Small 字段，反序列化后会直接拿到
    /// 新默认值，因此必须按“字段是否真的存在”判断，只看值会把迁移静默跳过。
    /// </summary>
    public static class ConfigMigrations
    {
        public const string TinyModel = "PP-OCRv6_tiny";
        public const string SmallModel = "PP-OCRv6_small";

        public static void Apply(AppConfig config, bool hadModelMigrationFlag)
        {
            if (config == null) return;

            if (config.ResultFontSize <= 0 || config.ResultFontSize == 13 || config.ResultFontSize == 14)
            {
                config.ResultFontSize = 15;
            }
            else if (config.ResultFontSize == 17)
            {
                config.ResultFontSize = 16;
            }

            if (hadModelMigrationFlag && config.ModelMigratedToV6Small) return;

            if (string.Equals(config.OcrModel, TinyModel, StringComparison.OrdinalIgnoreCase))
            {
                config.OcrModel = SmallModel;
            }
            config.ModelMigratedToV6Small = true;
        }

        /// <summary>判断原始 JSON 是否真的包含某字段；无法解析时按“存在”处理，避免误迁移。</summary>
        public static bool HasJsonProperty(string? json, string propertyName)
        {
            if (string.IsNullOrWhiteSpace(json)) return true;

            try
            {
                using JsonDocument doc = JsonDocument.Parse(json);
                return doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty(propertyName, out _);
            }
            catch
            {
                return true;
            }
        }
    }
}
