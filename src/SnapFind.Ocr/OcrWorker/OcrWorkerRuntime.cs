namespace SnapFind.OcrWorker
{
    /// <summary>给宿主程序用的极简门面：子进程运行入口 + 预热 + 关闭。</summary>
    public static class OcrWorkerRuntime
    {
        /// <summary>以 OCR 子进程模式运行（阻塞直到 stdin 关闭），返回进程退出码。</summary>
        public static int RunHost() => OcrWorkerHost.Run();

        /// <summary>后台预热子进程与引擎，避免第一次截图多等几百毫秒。</summary>
        public static void Warmup() => OcrWorkerClient.Warmup();

        /// <summary>结束子进程（应用退出或切换引擎时调用）。</summary>
        public static void Shutdown() => OcrWorkerClient.Shutdown();
    }
}
