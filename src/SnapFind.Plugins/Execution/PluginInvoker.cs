using System;
using System.Threading.Tasks;

namespace SnapFind
{
    /// <summary>
    /// 通用“调用插件代码”隔离器：任何插件回调都走这里——超时、异常都只影响它自己。
    /// 纯逻辑，可单测。
    /// </summary>
    public static class PluginInvoker
    {
        /// <summary>
        /// 在后台线程执行插件回调（用于事件、文本变换等不应该碰 UI 的扩展点）。
        /// </summary>
        public static Task<(bool Ok, string Error)> RunAsync(Func<Task> action, TimeSpan timeout)
        {
            if (action == null) return Task.FromResult((false, "No action."));
            return RunCoreAsync(() => Task.Run(action), timeout);
        }

        /// <summary>
        /// 在调用方线程（通常是 UI）启动插件回调：命令/结果动作可以安全地创建窗口、弹窗。
        /// 只要插件不在 ExecuteAsync 里同步阻塞，UI 就不会被卡住；超时只作用于返回的 Task。
        /// </summary>
        public static async Task<(bool Ok, string Error)> RunOnCallerThreadAsync(Func<Task> action, TimeSpan timeout)
        {
            if (action == null) return (false, "No action.");
            return await RunCoreAsync(action, timeout).ConfigureAwait(true);
        }

        /// <summary>带返回值的后台执行（用于插件 OCR 等需要结果的扩展点）。</summary>
        public static async Task<(bool Ok, T? Result, string Error)> RunWithResultAsync<T>(Func<Task<T>> action, TimeSpan timeout)
        {
            if (action == null) return (false, default, "No action.");

            try
            {
                Task<T> task = Task.Run(action);
                Task completed = await Task.WhenAny(task, Task.Delay(timeout)).ConfigureAwait(false);

                if (completed != task)
                {
                    Observe(task);
                    return (false, default, $"timed out after {timeout.TotalMilliseconds:0} ms");
                }

                return (true, await task.ConfigureAwait(false), "");
            }
            catch (Exception ex)
            {
                return (false, default, ex.GetType().Name + ": " + Trim(ex.Message));
            }
        }

        private static async Task<(bool Ok, string Error)> RunCoreAsync(Func<Task> start, TimeSpan timeout)
        {
            try
            {
                Task task = start();

                if (!task.IsCompleted)
                {
                    // 必须 ConfigureAwait(false)：调用方（LoadAndRegisterPlugin）是在 UI 线程
                    // 用 .GetAwaiter().GetResult() 同步等待的。若这里捕获 UI 上下文，
                    // continuation 要回 UI 线程才能跑，而 UI 线程正被阻塞 → 死锁，
                    // 连下面的超时分支都执行不到，界面直接卡死。
                    Task completed = await Task.WhenAny(task, Task.Delay(timeout)).ConfigureAwait(false);
                    if (completed != task)
                    {
                        Observe(task);
                        return (false, $"timed out after {timeout.TotalMilliseconds:0} ms");
                    }
                }

                await task.ConfigureAwait(false);
                return (true, "");
            }
            catch (Exception ex)
            {
                return (false, ex.GetType().Name + ": " + Trim(ex.Message));
            }
        }

        private static string Trim(string? message)
        {
            if (string.IsNullOrEmpty(message)) return "";
            return message!.Length <= 200 ? message : message.Substring(0, 200) + "…";
        }

        private static void Observe(Task task)
        {
            _ = task.ContinueWith(
                t => { _ = t.Exception; },
                System.Threading.CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}
