using System;
using Xunit;

namespace SnapFind.Tests
{
    public class UiFlowRulesTests
    {
        [Fact]
        public void PaddleInstall_AllowsTheDocumentedLifecycle()
        {
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Idle, PaddleInstallPhase.Prompting));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Prompting, PaddleInstallPhase.Downloading));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Downloading, PaddleInstallPhase.Installing));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Installing, PaddleInstallPhase.Idle));

            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Downloading, PaddleInstallPhase.Cancelling));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Cancelling, PaddleInstallPhase.Idle));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Downloading, PaddleInstallPhase.Failed));
            Assert.True(UiFlowRules.CanTransition(PaddleInstallPhase.Failed, PaddleInstallPhase.Idle));
        }

        [Fact]
        public void PaddleInstall_RejectsSkippingAndReentry()
        {
            Assert.False(UiFlowRules.CanTransition(PaddleInstallPhase.Idle, PaddleInstallPhase.Installing));
            Assert.False(UiFlowRules.CanTransition(PaddleInstallPhase.Idle, PaddleInstallPhase.Cancelling));
            Assert.False(UiFlowRules.CanTransition(PaddleInstallPhase.Installing, PaddleInstallPhase.Downloading));
            Assert.False(UiFlowRules.CanTransition(PaddleInstallPhase.Cancelling, PaddleInstallPhase.Downloading));
        }

        [Fact]
        public void UpdateDownload_AllowsDownloadVerifyApply()
        {
            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Idle, UpdateDownloadPhase.Downloading));
            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Downloading, UpdateDownloadPhase.Verifying));
            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Verifying, UpdateDownloadPhase.Applying));
            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Applying, UpdateDownloadPhase.Idle));

            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Downloading, UpdateDownloadPhase.Failed));
            Assert.True(UiFlowRules.CanTransition(UpdateDownloadPhase.Failed, UpdateDownloadPhase.Idle));
        }

        [Fact]
        public void UpdateDownload_RejectsSkipping()
        {
            Assert.False(UiFlowRules.CanTransition(UpdateDownloadPhase.Idle, UpdateDownloadPhase.Applying));
            Assert.False(UiFlowRules.CanTransition(UpdateDownloadPhase.Downloading, UpdateDownloadPhase.Applying));
            Assert.False(UiFlowRules.CanTransition(UpdateDownloadPhase.Applying, UpdateDownloadPhase.Downloading));
        }
    }
}
