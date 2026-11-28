namespace SnapFind
{
    /// <summary>
    /// 全局截图会话（多显示器覆盖层）的显式三态。
    /// 迁移：Idle → Capturing → Closing → Idle。
    /// Capturing = 覆盖层仍然“有效打开”，用户主动关窗（Alt+F4 等）应触发收尾；
    /// Closing  = 程序自己正在拆除覆盖层（先置位再 Close，避免 Closed 回调重入收尾逻辑）。
    /// </summary>
    public enum CaptureSessionState
    {
        /// <summary>没有覆盖层，也没有正在拆除的覆盖层。</summary>
        Idle,

        /// <summary>覆盖层已创建并显示，等待用户框选。</summary>
        Capturing,

        /// <summary>正在拆除覆盖层（瞬态），Closed 回调不得再次触发收尾。</summary>
        Closing
    }

    /// <summary>截图会话迁移表。只允许 Idle→Capturing→Closing→Idle 这一条闭环。</summary>
    public static class CaptureSessionRules
    {
        public static bool CanTransition(CaptureSessionState from, CaptureSessionState to)
        {
            return (from, to) switch
            {
                (CaptureSessionState.Idle, CaptureSessionState.Capturing) => true,
                (CaptureSessionState.Capturing, CaptureSessionState.Closing) => true,
                (CaptureSessionState.Closing, CaptureSessionState.Idle) => true,
                _ => false
            };
        }

        /// <summary>新会话机（初始 Idle）。</summary>
        public static StateMachine<CaptureSessionState> Create()
        {
            return new StateMachine<CaptureSessionState>(CaptureSessionState.Idle, "CaptureSession", CanTransition);
        }

        /// <summary>覆盖层是否“有效打开”（用户关窗需要收尾）。Closing 不算。</summary>
        public static bool IsOverlayOpen(CaptureSessionState state)
        {
            return state == CaptureSessionState.Capturing;
        }

        /// <summary>
        /// 是否允许开始一次新的截图。只能从 Idle 开始。
        /// 注意：不能只靠 TryTransition 的返回值做守卫——迁回当前状态是幂等成功（返回 true），
        /// 否则“已处于 Capturing 时再按热键”会被当成允许，重复创建覆盖层。
        /// </summary>
        public static bool CanStart(CaptureSessionState state)
        {
            return state == CaptureSessionState.Idle;
        }
    }
}
