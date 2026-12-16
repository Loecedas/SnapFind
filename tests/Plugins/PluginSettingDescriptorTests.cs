using System;
using System.Linq;
using System.Text.Json;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 设置 schema 的反序列化容错：旧清单、缺字段、未知 type、坏 values/visibleWhen
    /// 都不能把加载或渲染卡死。
    /// </summary>
    public class PluginSettingDescriptorTests
    {
        private static readonly JsonSerializerOptions JsonOptions = new()
        {
            PropertyNameCaseInsensitive = true
        };

        [Fact]
        public void Manifest_MissingSettings_KeepsEmptyList()
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                """{"id":"demo","entry":"demo.dll"}""", JsonOptions);

            Assert.NotNull(manifest);
            Assert.NotNull(manifest!.Settings);
            Assert.Empty(manifest.Settings);
        }

        [Fact]
        public void Descriptor_MissingOptionalFields_UsesDefaults()
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                """{"id":"demo","entry":"demo.dll","settings":[{"key":"enabled","type":"bool"}]}""",
                JsonOptions);

            var descriptor = Assert.Single(manifest!.Settings);

            Assert.Equal("enabled", descriptor.Key);
            Assert.Equal(PluginSettingTypes.Bool, descriptor.Type);
            Assert.Null(descriptor.Label);
            Assert.Null(descriptor.Description);
            Assert.False(descriptor.HasDefault);
            Assert.Empty(descriptor.Values);
            Assert.Empty(descriptor.ValueLabels);
            Assert.Empty(descriptor.Items);
            Assert.False(descriptor.Multiline);
            Assert.False(descriptor.WipeOnDisable);
            Assert.Null(descriptor.DefaultGesture);
            Assert.Null(descriptor.ActionId);

            // 无显示名时回退 Key，说明文案回退空串。
            Assert.Equal("enabled", descriptor.LabelFor(false));
            Assert.Equal("enabled", descriptor.LabelFor(true));
            Assert.Equal("", descriptor.DescriptionFor(true));
        }

        [Fact]
        public void Manifest_UnknownFields_AreIgnored()
        {
            // PluginLoader 用默认 System.Text.Json 选项反序列化：未知字段必须被忽略，
            // 否则新增 schema 字段后旧宿主/旧清单会互相打挂。
            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                """
                {
                  "id": "demo",
                  "entry": "demo.dll",
                  "futureTopLevelField": { "nested": [1, 2, 3] },
                  "settings": [
                    { "key": "mode", "type": "enum", "values": ["a", "b"], "futureField": true }
                  ]
                }
                """,
                JsonOptions);

            Assert.NotNull(manifest);
            var descriptor = Assert.Single(manifest!.Settings);
            Assert.Equal(new[] { "a", "b" }, descriptor.Values);
        }

        [Fact]
        public void Descriptor_UnknownType_FallsBackToString()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"tint","type":"color-picker"}""", JsonOptions)!;

            // 原值保留供诊断，渲染用规范化结果。
            Assert.Equal("color-picker", descriptor.Type);
            Assert.Equal(PluginSettingTypes.String, descriptor.NormalizedType);
            Assert.Equal("", descriptor.GetTypeDefaultValue());
        }

        [Fact]
        public void Descriptor_EnumWithoutValues_FallsBackToString()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"mode","type":"enum"}""", JsonOptions)!;

            Assert.Equal(PluginSettingTypes.String, descriptor.NormalizedType);
        }

        [Fact]
        public void Descriptor_NullLists_AreNormalizedToEmpty()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"x","values":null,"valueLabels":null,"valueLabelsEn":null,"items":null}""", JsonOptions)!;

            Assert.NotNull(descriptor.Values);
            Assert.Empty(descriptor.Values);
            Assert.NotNull(descriptor.ValueLabels);
            Assert.Empty(descriptor.ValueLabels);
            Assert.NotNull(descriptor.ValueLabelsEn);
            Assert.Empty(descriptor.ValueLabelsEn);
            Assert.NotNull(descriptor.Items);
            Assert.Empty(descriptor.Items);
        }

        [Fact]
        public void Descriptor_ValuesWithNullEntries_AreFiltered()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"mode","type":"enum","values":["auto",null,"manual"]}""", JsonOptions)!;

            Assert.Equal(new[] { "auto", "manual" }, descriptor.Values);
            Assert.Equal("manual", descriptor.ValueLabelAt(1));
        }

        [Fact]
        public void Descriptor_ValueLabels_ProvideDisplayNames()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"mode","type":"enum","values":["a","b"],"valueLabels":["自动","手动"]}""",
                JsonOptions)!;

            Assert.Equal("自动", descriptor.ValueLabelAt(0));
            Assert.Equal("手动", descriptor.ValueLabelAt(1));
            Assert.Equal("", descriptor.ValueLabelAt(5));
        }

        [Fact]
        public void Descriptor_ValueLabelsEn_ProvideEnglishDisplayNamesAndFallback()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"mode","type":"enum","values":["a","b","c"],"valueLabels":["自动","手动"],"valueLabelsEn":["Auto",""]}""",
                JsonOptions)!;

            // 英文模式：优先返回 valueLabelsEn，空白或越界依次回退 valueLabels 与 values
            Assert.Equal("Auto", descriptor.ValueLabelAt(0, isEnglish: true));
            Assert.Equal("手动", descriptor.ValueLabelAt(1, isEnglish: true));
            Assert.Equal("c", descriptor.ValueLabelAt(2, isEnglish: true));
            Assert.Equal("", descriptor.ValueLabelAt(-1, isEnglish: true));
            Assert.Equal("", descriptor.ValueLabelAt(5, isEnglish: true));

            // 中文模式：始终忽略 valueLabelsEn
            Assert.Equal("自动", descriptor.ValueLabelAt(0, isEnglish: false));
            Assert.Equal("自动", descriptor.ValueLabelAt(0));
        }

        [Fact]
        public void Descriptor_LabelAndDescription_FallBackToChinese()
        {
            var descriptor = new PluginSettingDescriptor
            {
                Key = "k",
                Label = "中文名",
                LabelEn = null,
                Description = "中文说明"
            };

            Assert.Equal("中文名", descriptor.LabelFor(true));
            Assert.Equal("中文说明", descriptor.DescriptionFor(true));

            descriptor.LabelEn = "English";
            descriptor.DescriptionEn = "English description";
            Assert.Equal("English", descriptor.LabelFor(true));
            Assert.Equal("English description", descriptor.DescriptionFor(true));
            Assert.Equal("中文名", descriptor.LabelFor(false));
        }

        [Fact]
        public void Descriptor_DefaultValue_TypeMismatch_FallsBackToTypeDefault()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"retries","type":"number","default":"not-a-number"}""", JsonOptions)!;

            Assert.True(descriptor.HasDefault);
            Assert.Equal(0d, descriptor.GetDefaultNumber());
            Assert.Equal(5d, descriptor.GetDefaultNumber(5));
            Assert.False(descriptor.GetDefaultBool());

            // 声明的是 number，但默认值给了字符串：number 的默认值仍是 0。
            Assert.Equal(0d, (double)descriptor.GetTypeDefaultValue());
        }

        [Fact]
        public void Descriptor_DefaultValue_LenientPrimitives_AreReadable()
        {
            var boolDescriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"b","type":"bool","default":"on"}""", JsonOptions)!;
            var numberDescriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"n","type":"number","default":"2.5"}""", JsonOptions)!;
            var stringDescriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"s","type":"string","default":"hello"}""", JsonOptions)!;

            Assert.True(boolDescriptor.GetDefaultBool());
            Assert.Equal(2.5, numberDescriptor.GetDefaultNumber());
            Assert.Equal("hello", stringDescriptor.GetDefaultString());
        }

        [Fact]
        public void Descriptor_DefaultNull_TreatedAsMissing()
        {
            var descriptor = JsonSerializer.Deserialize<PluginSettingDescriptor>(
                """{"key":"s","type":"string","default":null}""", JsonOptions)!;

            Assert.False(descriptor.HasDefault);
            Assert.Equal("fallback", descriptor.GetDefaultString("fallback"));
        }

        [Theory]
        [InlineData("enabled", "enabled", PluginSettingConditionOperator.Equal, null)]
        [InlineData("mode == advanced", "mode", PluginSettingConditionOperator.Equal, "advanced")]
        [InlineData("mode != basic", "mode", PluginSettingConditionOperator.NotEqual, "basic")]
        [InlineData("mode == \"advanced mode\"", "mode", PluginSettingConditionOperator.Equal, "advanced mode")]
        public void VisibleWhen_ValidSyntax_Parses(
            string expression,
            string expectedKey,
            PluginSettingConditionOperator expectedOperator,
            string? expectedValue)
        {
            var descriptor = new PluginSettingDescriptor { VisibleWhen = expression };

            Assert.True(descriptor.TryParseVisibleWhen(out string key, out var op, out string? value));
            Assert.Equal(expectedKey, key);
            Assert.Equal(expectedOperator, op);
            Assert.Equal(expectedValue, value);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("mode > advanced")]
        [InlineData("mode ~= advanced")]
        [InlineData("(a && b)")]
        public void VisibleWhen_InvalidSyntax_IsConservative(string expression)
        {
            var descriptor = new PluginSettingDescriptor
            {
                Key = "child",
                VisibleWhen = expression
            };

            Assert.False(descriptor.TryParseVisibleWhen(out _, out _, out _));

            // 条件写坏了也不能把设置项藏掉。
            Assert.True(descriptor.IsVisible(_ => "whatever"));
        }

        [Theory]
        [InlineData("enabled", "true", true)]
        [InlineData("enabled", "false", false)]
        [InlineData("enabled", "1", true)]
        [InlineData("enabled", null, false)]
        [InlineData("mode == advanced", "advanced", true)]
        [InlineData("mode == advanced", "basic", false)]
        [InlineData("mode != basic", "advanced", true)]
        [InlineData("mode != basic", "basic", false)]
        public void IsVisible_EvaluatesSupportedConditions(string expression, string? actual, bool expected)
        {
            var descriptor = new PluginSettingDescriptor { VisibleWhen = expression };

            Assert.Equal(expected, descriptor.IsVisible(key => key == "enabled" || key == "mode" ? actual : null));
        }

        [Fact]
        public void IsVisible_ReadValueThrows_ReturnsTrue()
        {
            var descriptor = new PluginSettingDescriptor { VisibleWhen = "mode == advanced" };

            Assert.True(descriptor.IsVisible(_ => throw new InvalidOperationException("boom")));
        }

        [Fact]
        public void Schema_EnumeratesGroupsRecursively_AndFindsByKey()
        {
            var manifest = JsonSerializer.Deserialize<PluginManifest>(
                """
                {
                  "id": "demo",
                  "entry": "demo.dll",
                  "settings": [
                    { "key": "general", "type": "group", "items": [
                        { "key": "enabled", "type": "bool" },
                        { "key": "mode", "type": "enum", "values": ["a"] }
                    ]},
                    { "key": "token", "type": "secret" },
                    { "key": "", "type": "string" }
                  ]
                }
                """,
                JsonOptions);

            var schema = PluginSettingsSchema.FromManifest(manifest);

            Assert.NotNull(schema);
            Assert.False(schema!.IsEmpty);
            Assert.Equal(
                new[] { "general", "enabled", "mode", "token" },
                schema.EnumerateAll().Select(d => d.Key).ToArray());
            Assert.Equal("secret", schema.Find("TOKEN")!.Type);
            Assert.Null(schema.Find("missing"));
        }

        [Fact]
        public void Schema_FromManifest_ReturnsNullWhenNoSettings()
        {
            Assert.Null(PluginSettingsSchema.FromManifest(null));
            Assert.Null(PluginSettingsSchema.FromManifest(new PluginManifest { Settings = new() }));
        }

        [Fact]
        public void Schema_NullItems_DoesNotThrow()
        {
            var schema = new PluginSettingsSchema { Items = null! };

            Assert.True(schema.IsEmpty);
            Assert.Empty(schema.EnumerateAll());
        }
    }
}
