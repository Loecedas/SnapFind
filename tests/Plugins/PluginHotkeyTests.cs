using System.Text.Json;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    public class PluginHotkeyTests
    {
        [Fact]
        public void Manifest_DeserializesMultipleHotkeys()
        {
            string json = "{ \"Id\": \"p\", \"Hotkeys\": [ { \"Id\": \"a\", \"Default\": \"Control,Shift+Y\" }, { \"Id\": \"b\", \"Default\": \"F8\" } ] }";

            var manifest = JsonSerializer.Deserialize<PluginManifest>(json);

            Assert.NotNull(manifest);
            Assert.Equal(2, manifest!.Hotkeys.Count);
            Assert.Equal("a", manifest.Hotkeys[0].Id);
            Assert.Equal("Control,Shift+Y", manifest.Hotkeys[0].Default);
            Assert.Equal("F8", manifest.Hotkeys[1].Default);
        }

        [Fact]
        public void HotkeyGesture_CanonicalizesRebindInput()
        {
            Assert.True(HotkeyGesture.TryParse("shift+ctrl+y", out HotkeyGesture gesture, out string error), error);
            Assert.Equal("Control,Shift,Y", gesture.ToString());
        }

        [Fact]
        public void TrySetPluginHotkey_RejectsCoreReservedGesture()
        {
            string oldModifiers = ConfigManager.Current.HotkeyModifiers;
            string oldKey = ConfigManager.Current.HotkeyKey;
            try
            {
                ConfigManager.Current.HotkeyModifiers = "Control,Alt";
                ConfigManager.Current.HotkeyKey = "S";

                (bool ok, string error) = PluginManager.TrySetPluginHotkey("Test.Plugin", "default", "Control,Alt,S");

                Assert.False(ok);
                Assert.False(string.IsNullOrWhiteSpace(error));
            }
            finally
            {
                ConfigManager.Current.HotkeyModifiers = oldModifiers;
                ConfigManager.Current.HotkeyKey = oldKey;
            }
        }
    }
}
