using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>
    /// 宿主能力总线的注入点：App 在启动时把真正的实现放进来，
    /// Plugins 程序集只依赖 Abstractions/Infrastructure，不反向引用 App。
    /// </summary>
    public static class HostCommandRouting
    {
        public static IHostCommands? Current;
        public static IHostTableCommands? Tables;
    }
}
