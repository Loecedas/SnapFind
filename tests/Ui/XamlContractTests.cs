using System.IO;
using Xunit;

namespace SnapFind.Tests
{
    public class XamlContractTests
    {
        [Fact]
        public void MultiRegionUI_XamlAndResources_ComplyWithModernFluentStandards()
        {
            string repoRoot = TestPaths.RepositoryRoot;

            string screenshotPath = Path.Combine(repoRoot, "src", "Ui", "Windows", "Capture", "CaptureOverlayWindow.xaml");
            if (File.Exists(screenshotPath))
            {
                string xaml = File.ReadAllText(screenshotPath);
                Assert.Contains("x:Name=\"DragGripBorder\"", xaml);
                Assert.DoesNotContain("x:Name=\"DragGripTextBlock\"", xaml);
                Assert.DoesNotContain("Text=\"⋮⋮\"", xaml);
                Assert.Contains("PillMiniButton", xaml);
                Assert.Contains("PillDeleteButton", xaml);
            }

            string sessionPath = Path.Combine(repoRoot, "src", "Ui", "Windows", "Staged", "StagedSnippetsWindow.xaml");
            if (File.Exists(sessionPath))
            {
                string xaml = File.ReadAllText(sessionPath);
                Assert.Contains("x:Name=\"DragGripBorder\"", xaml);
                Assert.DoesNotContain("x:Name=\"DragGripTextBlock\"", xaml);
                Assert.DoesNotContain("Text=\"⋮⋮\"", xaml);
                Assert.Contains("ThemeHoverBg", xaml);
            }
        }
    }
}
