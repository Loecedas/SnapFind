using Xunit;

namespace SnapFind.Tests
{
    public class Win32TrayIconTests
    {
        [Fact]
        public void DoubleClickTrailingButtonUp_IsSuppressed()
        {
            var gate = new TrayLeftClickGate();

            // 第一次按下/抬起：进入等待双击
            gate.OnLeftButtonDown();
            Assert.Equal(TrayLeftClickGate.UpAction.DeferForDoubleClick, gate.OnLeftButtonUp(hasLeftClickAction: true, hasDoubleClickAction: true));

            // 触发双击后，紧随的第二次 WM_LBUTTONUP 必须被抑制，不能再次触发单击
            gate.OnLeftDoubleClick();
            Assert.Equal(TrayLeftClickGate.UpAction.Ignore, gate.OnLeftButtonUp(hasLeftClickAction: true, hasDoubleClickAction: true));

            // 之后全新的一次左键点击可以正常触发
            gate.OnLeftButtonDown();
            Assert.Equal(TrayLeftClickGate.UpAction.DeferForDoubleClick, gate.OnLeftButtonUp(hasLeftClickAction: true, hasDoubleClickAction: true));
        }

        [Fact]
        public void SingleClickOnly_DispatchesImmediatelyWithoutDelay()
        {
            var gate = new TrayLeftClickGate();

            gate.OnLeftButtonDown();
            Assert.Equal(TrayLeftClickGate.UpAction.DispatchImmediately, gate.OnLeftButtonUp(hasLeftClickAction: true, hasDoubleClickAction: false));
        }

        [Fact]
        public void NoLeftClickAction_IgnoresButtonUp()
        {
            var gate = new TrayLeftClickGate();

            gate.OnLeftButtonDown();
            Assert.Equal(TrayLeftClickGate.UpAction.Ignore, gate.OnLeftButtonUp(hasLeftClickAction: false, hasDoubleClickAction: true));
        }

        [Fact]
        public void RightClickContextMenu_OnlyDispatchesWmContextMenu()
        {
            Assert.True(Win32TrayIcon.IsContextMenuMessage(0x007B));  // WM_CONTEXTMENU
            Assert.False(Win32TrayIcon.IsContextMenuMessage(0x0204)); // WM_RBUTTONDOWN
            Assert.False(Win32TrayIcon.IsContextMenuMessage(0x0205)); // WM_RBUTTONUP
        }

        [Fact]
        public void NotifyFlags_IncludeNifShowTipForVersion4Tooltip()
        {
            const uint nifTip = 0x00000004;
            const uint nifShowTip = 0x00000080;
            const uint nifIcon = 0x00000002;

            Assert.Equal(nifTip | nifShowTip, Win32TrayIcon.BuildTipFlags());
            Assert.NotEqual(0u, Win32TrayIcon.BuildIconFlags(hasIcon: false) & nifShowTip);
            Assert.NotEqual(0u, Win32TrayIcon.BuildIconFlags(hasIcon: true) & nifIcon);
            Assert.NotEqual(0u, Win32TrayIcon.BuildIconFlags(hasIcon: true) & nifShowTip);
        }
    }
}
