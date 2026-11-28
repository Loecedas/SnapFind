using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;

namespace SnapFind
{
    /// <summary>文本变换管线的结果：最终文本 + 被隔离的插件故障（用于诊断，不打断主流程）。</summary>
    public sealed record TextTransformOutcome(string Text, IReadOnlyList<string> Faults)
    {
        public bool HasFaults => Faults.Count > 0;
    }

    /// <summary>
    /// 纯逻辑的插件文本管线：
    /// - 按顺序执行，前一个的输出是后一个的输入；
    /// - 单个插件抛异常/超时只影响它自己（保留当时文本，记录故障）；
    /// - 总预算用尽后停止执行剩余变换，避免 OCR 结果被插件拖住。
    /// 不依赖 UI，可单测。
    /// </summary>
    public static class PluginPipeline
    {
        public static async Task<TextTransformOutcome> ApplyTextTransformsAsync(
            IReadOnlyList<(string Owner, ITextTransform Transform)> transforms,
            string text,
            string source,
            TimeSpan perTransformTimeout,
            TimeSpan totalBudget,
            CancellationToken cancellationToken = default)
        {
            var faults = new List<string>();
            string current = text ?? string.Empty;

            if (transforms.Count == 0)
            {
                return new TextTransformOutcome(current, faults);
            }

            var stopwatch = Stopwatch.StartNew();

            foreach (var (owner, transform) in transforms)
            {
                if (cancellationToken.IsCancellationRequested)
                {
                    faults.Add(owner + ": cancelled");
                    break;
                }

                if (stopwatch.Elapsed >= totalBudget)
                {
                    faults.Add($"{owner}: skipped, pipeline budget exhausted");
                    break;
                }

                string label = owner + "/" + SafeId(transform);

                bool enabled;
                try
                {
                    enabled = transform.IsEnabled;
                }
                catch (Exception ex)
                {
                    faults.Add($"{label}: IsEnabled threw {ex.GetType().Name}");
                    continue;
                }

                if (!enabled) continue;

                var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeoutCts.CancelAfter(perTransformTimeout);

                // Task.Run：插件即使写成同步阻塞，也不会卡住调用方（UI）。超时后不再等它。
                Task<string> task = Task.Run(
                    () => transform.TransformAsync(current, new TextTransformContext
                    {
                        Source = source,
                        CancellationToken = timeoutCts.Token
                    }),
                    CancellationToken.None);

                Task completed = await Task.WhenAny(task, Task.Delay(perTransformTimeout, cancellationToken)).ConfigureAwait(false);

                if (completed != task)
                {
                    timeoutCts.Cancel();
                    ObserveFault(task);
                    faults.Add($"{label}: timed out after {perTransformTimeout.TotalMilliseconds:0} ms");
                    continue;
                }

                try
                {
                    string? result = await task.ConfigureAwait(false);
                    if (result != null)
                    {
                        current = result;
                    }
                }
                catch (OperationCanceledException)
                {
                    faults.Add($"{label}: cancelled");
                }
                catch (Exception ex)
                {
                    faults.Add($"{label}: {ex.GetType().Name}: {Trim(ex.Message)}");
                }
                finally
                {
                    timeoutCts.Dispose();
                }
            }

            return new TextTransformOutcome(current, faults);
        }

        private static string SafeId(ITextTransform transform)
        {
            try { return string.IsNullOrWhiteSpace(transform.Id) ? transform.GetType().Name : transform.Id; }
            catch { return transform.GetType().Name; }
        }

        private static string Trim(string? message)
        {
            if (string.IsNullOrEmpty(message)) return "";
            return message!.Length <= 200 ? message : message.Substring(0, 200) + "…";
        }

        private static void ObserveFault(Task task)
        {
            // 超时后插件任务可能稍后抛异常：观察掉，避免 UnobservedTaskException 噪音。
            _ = task.ContinueWith(
                t => { _ = t.Exception; },
                CancellationToken.None,
                TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
    }
}
