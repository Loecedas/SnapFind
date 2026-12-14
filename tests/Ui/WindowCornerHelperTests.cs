using System;
using System.Windows;
using Xunit;

namespace SnapFind.Tests
{
    public class WindowCornerHelperTests
    {
        [Theory]
        [InlineData(10, 0, 19045, false, 0)] // Win10 22H2: 直角
        [InlineData(10, 0, 19041, false, 0)] // Win10 2004: 直角
        [InlineData(10, 0, 22000, true, 8)]  // Win11 21H2: 圆角
        [InlineData(10, 0, 26100, true, 8)]  // Win11 24H2: 圆角
        public void ShellCornerRadius_AdaptsToWindowsVersion(
            int major, int minor, int build, bool expectedRounded, double expectedRadius)
        {
            var version = new Version(major, minor, build);
            Assert.Equal(expectedRounded, WindowCornerHelper.SupportsRoundedCornersForVersion(version));
            Assert.Equal(new CornerRadius(expectedRadius), WindowCornerHelper.GetShellCornerRadius(version, 8));
        }
    }
}
