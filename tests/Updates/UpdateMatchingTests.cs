using Xunit;

namespace SnapFind.Tests
{
    public class UpdateMatchingTests
    {
        [Fact]
        public void Installed_PrefersSingleVersionSetup()
        {
            var assets = new[]
            {
                "SnapFindPortable_v2.5.5.zip",
                "SnapFindSetup_Rapid_v2.5.5.exe",
                "SnapFindSetup_v2.5.5.exe"
            };

            Assert.Equal("SnapFindSetup_v2.5.5.exe", UpdateHelper.SelectAsset(assets, isInstalled: true));
        }

        [Fact]
        public void Portable_PrefersSingleVersionZip()
        {
            var assets = new[]
            {
                "SnapFindPortable_Rapid_v2.5.5.7z.exe",
                "SnapFindPortable_Rapid_v2.5.5.zip",
                "SnapFindPortable_v2.5.5.zip",
                "SnapFindSetup_v2.5.5.exe"
            };

            Assert.Equal("SnapFindPortable_v2.5.5.zip", UpdateHelper.SelectAsset(assets, isInstalled: false));
        }

        [Fact]
        public void Installed_IgnoresPortablePackages()
        {
            var assets = new[]
            {
                "SnapFindPortable_v2.5.5.zip",
                "SnapFindPortable_v2.5.5.7z.exe"
            };

            Assert.Null(UpdateHelper.SelectAsset(assets, isInstalled: true));
        }

        [Fact]
        public void Portable_DoesNotUseInstaller()
        {
            var assets = new[]
            {
                "SnapFindSetup_v2.5.5.exe"
            };

            Assert.Null(UpdateHelper.SelectAsset(assets, isInstalled: false));
        }

        [Fact]
        public void Installed_FallsBackToHistoricalEditionSetup()
        {
            var assets = new[]
            {
                "SnapFindPortable_v2.4.8.zip",
                "SnapFindSetup_Rapid_v2.4.8.exe"
            };

            Assert.Equal("SnapFindSetup_Rapid_v2.4.8.exe", UpdateHelper.SelectAsset(assets, isInstalled: true));
        }

        [Fact]
        public void Portable_FallsBackToHistoricalZipBefore7z()
        {
            var assets = new[]
            {
                "SnapFindPortable_Rapid_v2.4.8.7z.exe",
                "SnapFindPortable_Rapid_v2.4.8.zip"
            };

            Assert.Equal("SnapFindPortable_Rapid_v2.4.8.zip", UpdateHelper.SelectAsset(assets, isInstalled: false));
        }

        [Fact]
        public void Portable_FallsBackToHistorical7zOnlyWhenZipMissing()
        {
            var assets = new[]
            {
                "SnapFindPortable_Rapid_v2.4.8.7z.exe"
            };

            Assert.Equal("SnapFindPortable_Rapid_v2.4.8.7z.exe", UpdateHelper.SelectAsset(assets, isInstalled: false));
        }

        [Fact]
        public void EmptyAssets_ReturnNull()
        {
            Assert.Null(UpdateHelper.SelectAsset(System.Array.Empty<string>(), isInstalled: true));
            Assert.Null(UpdateHelper.SelectAsset(System.Array.Empty<string>(), isInstalled: false));
        }
    }
}
