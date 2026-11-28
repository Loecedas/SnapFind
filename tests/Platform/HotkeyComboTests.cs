using Xunit;

namespace SnapFind.Tests
{
    public class HotkeyComboTests
    {
        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("   ")]
        public void EmptyKey_IsNotParsed(string? key)
        {
            Assert.False(HotkeyCombo.TryParseKey(key, out uint vk));
            Assert.Equal(0u, vk);
        }

        [Fact]
        public void UnparsableKey_DoesNotFallBackToDefaultLetter()
        {
            Assert.False(HotkeyCombo.TryParseKey("NotAKey", out uint vk));
            Assert.Equal(0u, vk);
        }

        [Fact]
        public void ValidKey_MapsToVirtualKey()
        {
            Assert.True(HotkeyCombo.TryParseKey("S", out uint vk));
            Assert.Equal(0x53u, vk);
        }

        [Fact]
        public void EmptyHotkeyConfig_IsRejectedAsAWhole()
        {
            Assert.False(HotkeyCombo.TryBuild("", "", out _, out _));
            Assert.False(HotkeyCombo.TryBuild(null, null, out _, out _));
            Assert.False(HotkeyCombo.TryBuild("Control,Alt", "", out _, out _));
        }

        [Fact]
        public void BareLetterOrDigit_IsRejected()
        {
            Assert.True(HotkeyCombo.TryParseKey("S", out uint letterS));
            Assert.False(HotkeyCombo.IsComboAllowed(0, letterS));

            Assert.True(HotkeyCombo.TryParseKey("D1", out uint digit1));
            Assert.Equal(0x31u, digit1);
            Assert.False(HotkeyCombo.IsComboAllowed(0, digit1));

            Assert.False(HotkeyCombo.TryBuild("", "S", out _, out _));
        }

        [Fact]
        public void BareFunctionKey_IsStillAllowed()
        {
            Assert.True(HotkeyCombo.TryBuild("", "F8", out uint modifiers, out uint vk));
            Assert.Equal(0u, modifiers);
            Assert.Equal(0x77u, vk);
        }

        [Fact]
        public void ModifierCombo_IsAllowed()
        {
            Assert.True(HotkeyCombo.TryBuild("Control,Alt", "C", out uint modifiers, out uint vk));
            Assert.Equal(HotkeyCombo.ModControl | HotkeyCombo.ModAlt, modifiers);
            Assert.Equal(0x43u, vk);
        }

        [Fact]
        public void ParseModifiers_ToleratesNullAndUnknownParts()
        {
            Assert.Equal(0u, HotkeyCombo.ParseModifiers(null));
            Assert.Equal(0u, HotkeyCombo.ParseModifiers(""));
            Assert.Equal(HotkeyCombo.ModShift, HotkeyCombo.ParseModifiers("Shift"));
            Assert.Equal(
                HotkeyCombo.ModControl | HotkeyCombo.ModShift,
                HotkeyCombo.ParseModifiers("ctrl,shift"));
        }
    }
}
