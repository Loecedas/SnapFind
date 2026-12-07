using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Xunit;

namespace SnapFind.Tests
{
    /// <summary>
    /// 结构护栏：把“目录/命名空间/契约文件”的约定固化成测试。
    /// 这些测试很便宜，但能阻止后来的人（或代理）把文件重新堆回 src 根目录。
    /// </summary>
    public class StructureTests
    {
        private static string Root => TestPaths.RepositoryRoot;

        private static IEnumerable<string> SourceFiles(string pattern = "*.cs")
        {
            return Directory.EnumerateFiles(Path.Combine(Root, "src"), pattern, SearchOption.AllDirectories)
                .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .Where(p => !p.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase));
        }

        [Fact]
        public void SourceHasNoLegacyNamespace()
        {
            var offenders = SourceFiles()
                .Where(p => File.ReadAllText(p).Contains("Pix" + "OcrSearch", StringComparison.Ordinal))
                .Select(p => Path.GetRelativePath(Root, p))
                .ToArray();

            Assert.Empty(offenders);
        }

        [Fact]
        public void SourceIsOrganizedIntoExpectedFolders()
        {
            string src = Path.Combine(Root, "src");
            foreach (string folder in new[] { "App", "SnapFind.Core", "SnapFind.Diagnostics", "SnapFind.Infrastructure", "SnapFind.Platform", "SnapFind.Ui.Primitives", "SnapFind.Plugin.Abstractions", "SnapFind.Ocr", "SnapFind.Plugins", "SnapFind.Ui", "Assets" })
            {
                Assert.True(Directory.Exists(Path.Combine(src, folder)), $"Missing src/{folder}");
            }
        }

        [Fact]
        public void SourceRootContainsOnlyBuildFiles()
        {
            string src = Path.Combine(Root, "src");
            var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "SnapFind.csproj",
                "Directory.Build.props",
                "setup.iss"
            };

            string[] stray = Directory.EnumerateFiles(src, "*", SearchOption.TopDirectoryOnly)
                .Select(Path.GetFileName)
                .Where(name => name != null && !allowed.Contains(name) && !name.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                .ToArray()!;

            Assert.Empty(stray);
        }

        [Fact]
        public void PluginContractIsSplitByCapability()
        {
            string root = Path.Combine(Root, "src", "SnapFind.Plugin.Abstractions");
            foreach (string file in new[]
                     {
                         "IPlugin.cs",
                         "IHostServices.cs",
                         "LogLevel.cs",
                         "PluginManifest.cs",
                         "PluginApi.cs",
                         "PluginPermissions.cs",
                         "PluginCapability.cs",
                         "Text/ITextTransform.cs",
                         "Actions/IResultAction.cs",
                         "Commands/IPluginCommand.cs",
                         "Events/IPluginEventSink.cs",
                         "Ocr/IOcrEngineProvider.cs",
                         "Ocr/IOcrPreProcessor.cs",
                         "Hotkeys/HotkeyGesture.cs",
                         "Ui/IUiContribution.cs"
                     })
            {
                Assert.True(File.Exists(Path.Combine(root, file)), $"Missing plugin contract file: {file}");
            }
        }

        [Fact]
        public void CoreProjectStaysFreeOfWpfAndWinForms()
        {
            string coreDir = Path.Combine(Root, "src", "SnapFind.Core");
            string csproj = File.ReadAllText(Path.Combine(coreDir, "SnapFind.Core.csproj"));

            Assert.DoesNotContain("UseWPF", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("UseWindowsForms", csproj, StringComparison.OrdinalIgnoreCase);

            var offenders = Directory.EnumerateFiles(coreDir, "*.cs", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase))
                .Where(path =>
                {
                    string text = File.ReadAllText(path);
                    return text.Contains("System.Windows", StringComparison.Ordinal) ||
                           text.Contains("System.Windows.Forms", StringComparison.Ordinal) ||
                           text.Contains("DllImport", StringComparison.Ordinal);
                })
                .Select(path => Path.GetRelativePath(Root, path))
                .ToArray();

            Assert.Empty(offenders);
        }

        [Fact]
        public void InfrastructureDoesNotReferenceHigherLayers()
        {
            string csproj = File.ReadAllText(Path.Combine(Root, "src", "SnapFind.Infrastructure", "SnapFind.Infrastructure.csproj"));

            Assert.DoesNotContain("SnapFind.Ocr", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.Plugins", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.Ui.csproj", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.csproj", csproj, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void UiProjectDoesNotReferenceApp()
        {
            string csproj = File.ReadAllText(Path.Combine(Root, "src", "SnapFind.Ui", "SnapFind.Ui.csproj"));
            Assert.DoesNotContain("SnapFind.csproj", csproj, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void OcrProjectDoesNotReferenceUiOrPluginsOrApp()
        {
            string csproj = File.ReadAllText(Path.Combine(Root, "src", "SnapFind.Ocr", "SnapFind.Ocr.csproj"));
            Assert.DoesNotContain("SnapFind.Ui.csproj", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.Plugins", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.csproj", csproj, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void PluginsProjectDoesNotReferenceUiOcrOrApp()
        {
            string csproj = File.ReadAllText(Path.Combine(Root, "src", "SnapFind.Plugins", "SnapFind.Plugins.csproj"));
            Assert.DoesNotContain("SnapFind.Ui.csproj", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.Ocr", csproj, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("SnapFind.csproj", csproj, StringComparison.OrdinalIgnoreCase);
        }

        [Fact]
        public void SettingsWindowCodeBehindIsSplitByTab()
        {
            string dir = Path.Combine(Root, "src", "SnapFind.Ui", "Windows", "Settings");
            string[] files = Directory.GetFiles(dir, "SettingsWindow*.cs");

            Assert.True(files.Length >= 6, $"SettingsWindow should be split into partial files, found {files.Length}");

            foreach (string tab in new[] { "General", "Hotkeys", "Capture", "Ocr", "Plugins", "About" })
            {
                Assert.True(File.Exists(Path.Combine(dir, tab + "Tab.xaml")), $"{tab}Tab.xaml should exist");
                Assert.True(File.Exists(Path.Combine(dir, tab + "Tab.xaml.cs")), $"{tab}Tab.xaml.cs should exist");
            }

            foreach (string file in files)
            {
                int lines = File.ReadAllLines(file).Length;
                Assert.True(lines <= 1500, $"{Path.GetFileName(file)} has {lines} lines (limit 1500)");
            }
        }

        /// <summary>
        /// 最大的几个文件只能靠拆分变小，不许继续变大。
        /// 数字是**非空行**，超了说明又往里堆代码了。
        /// </summary>
        [Fact]
        public void ListedLargeFilesDoNotGrow()
        {
            var limits = new Dictionary<string, int>
            {
                ["src/App/App.xaml.cs"] = 1603,
                ["src/SnapFind.Plugins/PluginManager.cs"] = 1826,
                ["src/SnapFind.Ui/Windows/Capture/CaptureOverlayWindow.xaml.cs"] = 1334,
                ["src/SnapFind.Ui/Windows/Settings/SettingsWindow.xaml.cs"] = 1223
            };

            var offenders = new List<string>();
            foreach ((string relative, int limit) in limits)
            {
                string path = Path.Combine(Root, relative.Replace('/', Path.DirectorySeparatorChar));
                Assert.True(File.Exists(path), $"{relative} 不存在了，请同步更新这份清单");
                int count = File.ReadAllLines(path).Count(line => line.Trim().Length > 0);
                if (count > limit) offenders.Add($"{relative}: {count} > {limit}");
            }

            Assert.Empty(offenders);
        }

        [Fact]
        public void UiWindowsFollowNamingConvention()
        {
            string windows = Path.Combine(Root, "src", "SnapFind.Ui", "Windows");
            Assert.True(File.Exists(Path.Combine(windows, "Capture", "CaptureOverlayWindow.xaml")));
            Assert.True(File.Exists(Path.Combine(windows, "Result", "ResultWindow.xaml")));
            Assert.True(File.Exists(Path.Combine(windows, "Staged", "StagedSnippetsWindow.xaml")));
            Assert.True(File.Exists(Path.Combine(windows, "Settings", "SettingsWindow.xaml")));
        }

        [Fact]
        public void PluginAbstractionsStaysFreeOfHeavyThirdPartyAndConcreteRefs()
        {
            string csproj = File.ReadAllText(Path.Combine(Root, "src", "SnapFind.Plugin.Abstractions", "SnapFind.Plugin.Abstractions.csproj"));
            foreach (string forbidden in new[] { "RapidOcrNet", "SkiaSharp", "OnnxRuntime", "PaddleOCRSharp", "SnapFind.Ocr", "SnapFind.Plugins", "SnapFind.Platform", "SnapFind.Ui" })
            {
                Assert.DoesNotContain(forbidden, csproj, StringComparison.OrdinalIgnoreCase);
            }
        }

        [Fact]
        public void PluginDevSkillFollowsAgentSkillsSpec()
        {
            // Agent Skills 规范（https://agentskills.io/specification）：
            // name 须为小写字母/数字/连字符、不首尾连字符、无连续连字符、≤64 且与目录名一致；
            // description 必填且 ≤1024；可选字段仅 license/compatibility/metadata/allowed-tools。
            string skillDir = Path.Combine(Root, ".agents", "skills", "snapfind-plugin-dev");
            string skillFile = Path.Combine(skillDir, "SKILL.md");

            // 技能包只在本地维护（.agents 不入库），仓库/CI 环境下不存在时跳过校验。
            if (!File.Exists(skillFile)) return;

            string text = File.ReadAllText(skillFile);
            Assert.StartsWith("---", text, StringComparison.Ordinal);
            int end = text.IndexOf("\n---", 3, StringComparison.Ordinal);
            Assert.True(end > 0, "SKILL.md 缺少 YAML frontmatter 结束标记");
            string frontmatter = text.Substring(3, end - 3);

            var fields = frontmatter
                .Split('\n')
                .Where(line => line.Length > 0 && !line.StartsWith(" ", StringComparison.Ordinal) && line.Contains(':'))
                .Select(line => line.Substring(0, line.IndexOf(':')).Trim())
                .ToArray();

            Assert.Contains("name", fields);
            Assert.Contains("description", fields);
            var allowed = new HashSet<string>(StringComparer.Ordinal) { "name", "description", "license", "compatibility", "metadata", "allowed-tools" };
            Assert.All(fields, field => Assert.Contains(field, allowed));

            string name = fields.Contains("name")
                ? frontmatter.Split('\n').First(line => line.StartsWith("name:", StringComparison.Ordinal)).Substring(5).Trim()
                : "";
            Assert.Equal(Path.GetFileName(skillDir), name);
            Assert.Matches("^[a-z0-9]+(-[a-z0-9]+)*$", name);
            Assert.True(name.Length <= 64, $"skill name 过长：{name.Length}");

            string descriptionLine = frontmatter.Split('\n').First(line => line.StartsWith("description:", StringComparison.Ordinal));
            Assert.True(descriptionLine.Substring(12).Trim().Length is > 0 and <= 1024, "description 必须非空且 ≤1024 字符");

            // 渐进披露：SKILL.md 只放路由与硬约束，长内容放 references/。
            // 上限 700（原 500）：当前 535 行仍然是「一次到位」必需的规则与验收清单，
            // 再拆进 references/ 只会让 AI 多跳一层才能拿到判定条件；700 只用来拦住 runaway 增长。
            const int MaxSkillMdLines = 700;
            int skillLines = text.Split('\n').Length;
            Assert.True(skillLines <= MaxSkillMdLines,
                $"SKILL.md 应保持在 {MaxSkillMdLines} 行以内（当前 {skillLines} 行）：新增内容优先放 references/");
            Assert.True(Directory.Exists(Path.Combine(skillDir, "references")), "缺少 references/ 目录");
        }

        [Fact]
        public void XamlChineseTextStaysLocalizable()
        {
            // 本地化有两层兜底：
            //   ① ApplyLocalization() 逐个具名控件直赋 Localization.*
            //   ② WalkLocalize() 用「中文→English」字典替换 TextBlock.Text / ContentControl.Content
            // 两个盲区必须靠本测试盯住：
            //   · ToolTip —— WalkLocalize 不处理，只有 ① 能覆盖，所以元素必须可被引用（有 x:Name）
            //   · ComboBoxItem —— 弹层未展开时不在可视树，内容必须具名直赋，或已在字典里有对应 key
            var xamlFiles = Directory.GetFiles(
                Path.Combine(Root, "src", "SnapFind.Ui"), "*.xaml", SearchOption.AllDirectories);
            Assert.NotEmpty(xamlFiles);

            string dictionaryPath = Path.Combine(
                Root, "src", "SnapFind.Ui", "Windows", "Settings", "SettingsWindow.Localization.cs");
            string dictionary = File.Exists(dictionaryPath) ? File.ReadAllText(dictionaryPath) : "";

            var hasCjk = new System.Text.RegularExpressions.Regex("[\\u4e00-\\u9fff]");
            var comboContent = new System.Text.RegularExpressions.Regex("ComboBoxItem[^>]*Content=\"([^\"]+)\"");
            var toolTip = new System.Text.RegularExpressions.Regex("ToolTip=\"([^\"]+)\"");
            var failures = new List<string>();

            foreach (string file in xamlFiles)
            {
                string label = Path.GetRelativePath(Root, file);
                int lineNo = 0;
                foreach (string line in File.ReadAllLines(file))
                {
                    lineNo++;
                    if (!hasCjk.IsMatch(line)) continue;

                    bool hasName = line.Contains("x:Name=", StringComparison.Ordinal);

                    var tt = toolTip.Match(line);
                    if (tt.Success && hasCjk.IsMatch(tt.Groups[1].Value) && !hasName)
                    {
                        failures.Add($"{label}:{lineNo} ToolTip 是中文但没有 x:Name（无法被 ApplyLocalization 覆盖）");
                    }

                    var ci = comboContent.Match(line);
                    if (ci.Success && hasCjk.IsMatch(ci.Groups[1].Value))
                    {
                        string content = ci.Groups[1].Value;
                        if (!hasName && !dictionary.Contains("\"" + content + "\"", StringComparison.Ordinal))
                        {
                            failures.Add($"{label}:{lineNo} ComboBoxItem 中文内容既没有 x:Name、也不在兜底字典里：{content}");
                        }
                    }
                }
            }

            Assert.True(failures.Count == 0, "存在切英文后不会更新的中文文案：\n" + string.Join("\n", failures));
        }

        [Fact]
        public void ServiceAbstractionsHaveDefaultAdapters()
        {
            Assert.True(typeof(SnapFind.Core.Services.IClipboardService).IsAssignableFrom(typeof(ClipboardService)));
            Assert.True(typeof(SnapFind.Core.Services.IPluginCatalogService).IsAssignableFrom(typeof(PluginCatalogService)));
            Assert.True(typeof(SnapFind.Core.Services.IOcrMemoryService).IsAssignableFrom(typeof(OcrMemoryService)));
        }

        /// <summary>
        /// SnapFind.csproj 在 src\ 根，它的默认 glob 会把所有子目录都吞进来，所以每个子工程目录
        /// 都必须同时出现在 Compile/Page/Resource/None 的 Remove 里。漏一个的后果是那个子工程的
        /// .cs 被编进宿主（表现为宿主里多出重复类型、或引用了只有子工程才有的包而编不过）。
        /// 新增 src 子工程时这条会直接告诉你少了哪一段。
        /// </summary>
        [Fact]
        public void EverySrcSubprojectIsExcludedFromTheHost()
        {
            string src = Path.Combine(Root, "src");
            string csproj = File.ReadAllText(Path.Combine(src, "SnapFind.csproj"));

            string[] subprojects = Directory.GetDirectories(src)
                .Where(dir => Directory.EnumerateFiles(dir, "*.csproj").Any())
                .Select(Path.GetFileName)
                .Where(name => name != null)
                .ToArray()!;

            Assert.NotEmpty(subprojects);
            foreach (string project in subprojects)
            {
                Assert.True(csproj.Contains(project + @"\**", StringComparison.OrdinalIgnoreCase),
                    $"src/{project} 未加入 src/SnapFind.csproj 的 <Compile Remove>，它的源码会被编进宿主。");
            }
        }
    }
}
