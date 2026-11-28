namespace SnapFind
{
    /// <summary>Paddle 运行库安装的显式阶段（磁盘状态之外的活动状态）。</summary>
    public enum PaddleInstallPhase
    {
        Idle,
        Prompting,
        Downloading,
        Installing,
        Cancelling,
        Failed
    }

    /// <summary>应用更新下载的显式阶段。</summary>
    public enum UpdateDownloadPhase
    {
        Idle,
        Downloading,
        Verifying,
        Applying,
        Failed
    }

    /// <summary>暂存片段的状态（集合为空 / 已有片段）。</summary>
    public enum StagedSnippetsState
    {
        Empty,
        Staged
    }

    /// <summary>结果窗口的状态（普通 / 置顶 / 关闭中）。</summary>
    public enum ResultWindowState
    {
        Normal,
        Pinned,
        Closing
    }

    /// <summary>纯迁移表：把“取消/失败/完成”这些终态固定下来，避免流程里再靠多个 bool 推导。</summary>
    public static class UiFlowRules
    {
        public static bool CanTransition(PaddleInstallPhase from, PaddleInstallPhase to)
        {
            return (from, to) switch
            {
                (PaddleInstallPhase.Idle, PaddleInstallPhase.Prompting) => true,
                (PaddleInstallPhase.Prompting, PaddleInstallPhase.Downloading) => true,
                (PaddleInstallPhase.Prompting, PaddleInstallPhase.Idle) => true,
                (PaddleInstallPhase.Downloading, PaddleInstallPhase.Installing) => true,
                (PaddleInstallPhase.Downloading, PaddleInstallPhase.Cancelling) => true,
                (PaddleInstallPhase.Downloading, PaddleInstallPhase.Failed) => true,
                (PaddleInstallPhase.Installing, PaddleInstallPhase.Idle) => true,
                (PaddleInstallPhase.Installing, PaddleInstallPhase.Failed) => true,
                (PaddleInstallPhase.Cancelling, PaddleInstallPhase.Idle) => true,
                (PaddleInstallPhase.Failed, PaddleInstallPhase.Idle) => true,
                _ => false
            };
        }

        public static bool CanTransition(UpdateDownloadPhase from, UpdateDownloadPhase to)
        {
            return (from, to) switch
            {
                (UpdateDownloadPhase.Idle, UpdateDownloadPhase.Downloading) => true,
                (UpdateDownloadPhase.Downloading, UpdateDownloadPhase.Verifying) => true,
                (UpdateDownloadPhase.Downloading, UpdateDownloadPhase.Failed) => true,
                (UpdateDownloadPhase.Verifying, UpdateDownloadPhase.Applying) => true,
                (UpdateDownloadPhase.Verifying, UpdateDownloadPhase.Failed) => true,
                (UpdateDownloadPhase.Applying, UpdateDownloadPhase.Idle) => true,
                (UpdateDownloadPhase.Applying, UpdateDownloadPhase.Failed) => true,
                (UpdateDownloadPhase.Failed, UpdateDownloadPhase.Idle) => true,
                _ => false
            };
        }
    }
}
