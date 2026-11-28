using Xunit;

namespace SnapFind.Tests
{
    public class LocalizationUiTests
    {
        [Fact]
        public void MultiRegionBadges_DisplayCorrectCounts_BothLanguages()
        {
            string oldLang = ConfigManager.Current.Language;
            try
            {
                ConfigManager.Current.Language = "zh-CN";
                Assert.Contains("1", Localization.MultiRegionCountBadge(1));
                Assert.Contains("5", Localization.MultiRegionCountBadge(5));
                Assert.Contains("1", Localization.SwitchSessionBadge(1));
                Assert.Contains("9", Localization.SwitchSessionBadge(9));

                ConfigManager.Current.Language = "en-US";
                Assert.Contains("1", Localization.MultiRegionCountBadge(1));
                Assert.Contains("5", Localization.MultiRegionCountBadge(5));
                Assert.Contains("1", Localization.SwitchSessionBadge(1));
                Assert.Contains("9", Localization.SwitchSessionBadge(9));
            }
            finally
            {
                ConfigManager.Current.Language = oldLang;
            }
        }

        [Fact]
        public void Localization_EditWindowActionButtons_NotEmpty_BothLanguages()
        {
            string oldLang = ConfigManager.Current.Language;
            try
            {
                foreach (var lang in new[] { "zh-CN", "en-US" })
                {
                    ConfigManager.Current.Language = lang;

                    Assert.False(string.IsNullOrWhiteSpace(Localization.EditResultTitle));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnSettings));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnTranslate));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnCopy));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnSearch));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnFinishOcr));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnCancelOcr));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnUndo));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnMoveUp));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnMoveDown));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnDelete));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnClear));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.TipClear));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.TipCopyAll));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnPreviewStaged));
                    Assert.False(string.IsNullOrWhiteSpace(Localization.BtnSwitchContinue));
                }
            }
            finally
            {
                ConfigManager.Current.Language = oldLang;
            }
        }
    }
}
