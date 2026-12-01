using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using SnapFind.Plugin.Abstractions;
using Xunit;

namespace SnapFind.Tests
{
    public class PluginPipelineTests
    {
        private sealed class FakeTransform : ITextTransform
        {
            public string Id { get; init; } = "fake";
            public string DisplayName => Id;
            public int Order { get; init; } = 100;
            public bool IsEnabled { get; init; } = true;
            public Func<string, TextTransformContext, Task<string>> Body { get; init; } =
                (text, _) => Task.FromResult(text);
            public Action? OnEnabledRead { get; init; }

            public Task<string> TransformAsync(string text, TextTransformContext context) => Body(text, context);
        }

        private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(250);
        private static readonly TimeSpan Budget = TimeSpan.FromSeconds(5);

        [Fact]
        public async Task AppliesTransformsInOrder_ChainingOutput()
        {
            var a = new FakeTransform { Id = "a", Order = 10, Body = (t, _) => Task.FromResult("[" + t + "]") };
            var b = new FakeTransform { Id = "b", Order = 20, Body = (t, _) => Task.FromResult(t + "!") };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)a), ("p", (ITextTransform)b) }, "x", "single", Timeout, Budget);

            Assert.Equal("[x]!", result.Text);
            Assert.False(result.HasFaults);
        }

        [Fact]
        public async Task ThrowingTransform_IsIsolated_AndLaterTransformsStillRun()
        {
            var boom = new FakeTransform { Id = "boom", Body = (_, _) => throw new InvalidOperationException("kaboom") };
            var after = new FakeTransform { Id = "after", Body = (t, _) => Task.FromResult(t + "+") };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)boom), ("p", (ITextTransform)after) }, "x", "single", Timeout, Budget);

            Assert.Equal("x+", result.Text);
            var fault = Assert.Single(result.Faults);
            Assert.Contains("boom", fault);
            Assert.Contains("kaboom", fault);
        }

        [Fact]
        public async Task SlowTransform_TimesOut_AndDoesNotBlockTheResult()
        {
            var slow = new FakeTransform
            {
                Id = "slow",
                Body = async (_, _) => { await Task.Delay(5000); return "too late"; }
            };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)slow) }, "x", "single", TimeSpan.FromMilliseconds(50), Budget);

            Assert.Equal("x", result.Text);
            Assert.Contains("slow", result.Faults.Single());
            Assert.Contains("timed out", result.Faults.Single());
        }

        [Fact]
        public async Task DisabledTransform_IsSkipped_WithoutFault()
        {
            var disabled = new FakeTransform { Id = "off", IsEnabled = false, Body = (_, _) => Task.FromResult("WRONG") };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)disabled) }, "x", "single", Timeout, Budget);

            Assert.Equal("x", result.Text);
            Assert.False(result.HasFaults);
        }

        [Fact]
        public async Task NullResult_LeavesTextUnchanged()
        {
            var nullTransform = new FakeTransform { Id = "null", Body = (_, _) => Task.FromResult<string>(null!) };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)nullTransform) }, "x", "single", Timeout, Budget);

            Assert.Equal("x", result.Text);
            Assert.False(result.HasFaults);
        }

        [Fact]
        public async Task BudgetExhausted_SkipsRemainingTransforms()
        {
            var first = new FakeTransform
            {
                Id = "first",
                Body = async (_, _) => { await Task.Delay(300); return "first"; }
            };
            var second = new FakeTransform { Id = "second", Body = (_, _) => Task.FromResult("second") };

            var result = await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)first), ("p", (ITextTransform)second) },
                "x",
                "single",
                TimeSpan.FromSeconds(2),
                TimeSpan.FromMilliseconds(100));

            Assert.Equal("first", result.Text);
            Assert.Contains(result.Faults, f => f.Contains("budget"));
        }

        [Fact]
        public async Task EmptyTransformList_ReturnsInput()
        {
            var result = await PluginPipeline.ApplyTextTransformsAsync(
                Array.Empty<(string, ITextTransform)>(), "hello", "single", Timeout, Budget);

            Assert.Equal("hello", result.Text);
            Assert.False(result.HasFaults);
            Assert.Empty(result.Faults);
        }

        [Fact]
        public async Task TransformReceivesTheSourceKind()
        {
            string? seenSource = null;
            var capture = new FakeTransform
            {
                Id = "capture",
                Body = (t, ctx) => { seenSource = ctx.Source; return Task.FromResult(t); }
            };

            await PluginPipeline.ApplyTextTransformsAsync(
                new[] { ("p", (ITextTransform)capture) }, "x", "clipboard", Timeout, Budget);

            Assert.Equal("clipboard", seenSource);
        }
    }

    public class PluginInvokerTests
    {
        /// <summary>模拟被阻塞的 UI 线程：Post 进去的回调永远不会被泵执行。</summary>
        private sealed class BlockedUiSynchronizationContext : SynchronizationContext
        {
            public override void Post(SendOrPostCallback d, object? state)
            {
                // 故意不执行：真实场景里 UI 线程正阻塞在 GetResult，不做消息泵。
            }

            public override void Send(SendOrPostCallback d, object? state)
            {
                // 同样不执行，避免调用方线程被意外推进。
            }
        }

        [Fact]
        public void RunAsync_DoesNotDeadlockWhenCallerBlocksOnUiThread()
        {
            // 回归护栏：LoadAndRegisterPlugin 在 UI 线程上是
            // PluginInvoker.RunAsync(...).GetAwaiter().GetResult() 同步等待的。
            // 若 RunCoreAsync 的 await 捕获调用方 SynchronizationContext，
            // continuation 要回 UI 线程而 UI 线程正被阻塞 → 永久死锁，
            // 连超时分支都跑不到（表现：导入插件时软件卡死）。
            var completed = new ManualResetEventSlim(false);
            Exception? failure = null;

            var worker = new Thread(() =>
            {
                SynchronizationContext.SetSynchronizationContext(new BlockedUiSynchronizationContext());
                try
                {
                    // 该测试刻意在受阻的 UI 同步上下文线程内同步等待，用于验证不会死锁
#pragma warning disable xUnit1030, xUnit1031
                    var result = PluginInvoker
                        .RunAsync(async () => await Task.Delay(50).ConfigureAwait(false), TimeSpan.FromSeconds(5))
                        .GetAwaiter()
                        .GetResult();
#pragma warning restore xUnit1030, xUnit1031

                    Assert.True(result.Ok, "插件回调应成功完成：" + result.Error);
                    completed.Set();
                }
                catch (Exception ex)
                {
                    failure = ex;
                    completed.Set();
                }
                finally
                {
                    SynchronizationContext.SetSynchronizationContext(null);
                }
            })
            {
                IsBackground = true,
                Name = "plugin-invoker-deadlock-test"
            };

            worker.Start();

            Assert.True(
                completed.Wait(TimeSpan.FromSeconds(15)),
                "插件回调在同步阻塞的调用方上发生了死锁：RunCoreAsync 的 await 不应捕获调用方的 SynchronizationContext。");
            Assert.Null(failure);
        }

        [Fact]
        public async Task RunAsync_SuccessfulAction_ReturnsOk()
        {
            (bool ok, string error) = await PluginInvoker.RunAsync(() => Task.CompletedTask, TimeSpan.FromSeconds(1));
            Assert.True(ok);
            Assert.Equal("", error);
        }

        [Fact]
        public async Task RunAsync_ThrowingAction_IsReportedNotPropagated()
        {
            (bool ok, string error) = await PluginInvoker.RunAsync(
                () => throw new InvalidOperationException("plugin bug"),
                TimeSpan.FromSeconds(1));

            Assert.False(ok);
            Assert.Contains("plugin bug", error);
        }

        [Fact]
        public async Task RunAsync_SlowAction_TimesOutWithoutBlocking()
        {
            var stopwatch = System.Diagnostics.Stopwatch.StartNew();
            (bool ok, string error) = await PluginInvoker.RunAsync(
                async () => await Task.Delay(5000),
                TimeSpan.FromMilliseconds(80));
            stopwatch.Stop();

            Assert.False(ok);
            Assert.Contains("timed out", error);
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(2), $"Invoker must return quickly, took {stopwatch.ElapsedMilliseconds} ms");
        }

        [Fact]
        public async Task RunAsync_NullAction_FailsSafely()
        {
            (bool ok, string error) = await PluginInvoker.RunAsync(null!, TimeSpan.FromSeconds(1));
            Assert.False(ok);
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
    }

    public class HotkeyGestureTests
    {
        [Theory]
        [InlineData("Control,Shift+D", "Control,Shift", "D")]
        [InlineData("Ctrl+Alt+T", "Control,Alt", "T")]
        [InlineData("shift+ctrl+f8", "Control,Shift", "F8")]
        [InlineData("F8", "", "F8")]
        [InlineData("control,space", "Control", "Space")]
        [InlineData("Control,Control+D", "Control", "D")]
        [InlineData("5", "", "5")]
        [InlineData("numpad5", "", "NumPad5")]
        [InlineData("PageDown", "", "PageDown")]
        public void TryParse_ValidGestures_AreNormalized(string input, string expectedModifiers, string expectedKey)
        {
            Assert.True(HotkeyGesture.TryParse(input, out HotkeyGesture gesture, out string error), error);
            Assert.Equal(expectedModifiers, gesture.Modifiers);
            Assert.Equal(expectedKey, gesture.Key);
        }

        [Theory]
        [InlineData("")]
        [InlineData("   ")]
        [InlineData("Control,Alt")]
        [InlineData("Control,Hyper+X")]
        [InlineData("F25")]
        [InlineData("Control+Shift")]
        [InlineData("Control+D+E")]
        public void TryParse_InvalidGestures_FailWithReason(string input)
        {
            Assert.False(HotkeyGesture.TryParse(input, out _, out string error));
            Assert.False(string.IsNullOrWhiteSpace(error));
        }

        [Fact]
        public void ToString_RoundTripsCanonicalForm()
        {
            Assert.True(HotkeyGesture.TryParse("shift + ctrl + k", out HotkeyGesture gesture, out _));
            Assert.Equal("Control,Shift,K", gesture.ToString());
            Assert.False(gesture.IsEmpty);
        }
    }

    public class PluginPathSafetyTests
    {
        private static string NewRoot()
        {
            return Path.Combine(Path.GetTempPath(), "snapfind-tests", Guid.NewGuid().ToString("N"));
        }

        [Fact]
        public void TryResolveInside_NormalRelativePath_StaysUnderRoot()
        {
            string root = NewRoot();
            Assert.True(PluginPathSafety.TryResolveInside(root, "bin/Plugin.dll", out string full, out string error), error);
            Assert.StartsWith(Path.GetFullPath(root), full, StringComparison.OrdinalIgnoreCase);
        }

        [Theory]
        [InlineData("../evil.dll")]
        [InlineData("bin/../../evil.dll")]
        [InlineData("..\\evil.dll")]
        [InlineData("")]
        public void TryResolveInside_TraversalOrEmpty_IsRejected(string relative)
        {
            Assert.False(PluginPathSafety.TryResolveInside(NewRoot(), relative, out _, out string error));
            Assert.False(string.IsNullOrWhiteSpace(error));
        }

        [Fact]
        public void TryResolveInside_AbsolutePathOutsideRoot_IsRejected()
        {
            string outside = Path.Combine(Path.GetTempPath(), "evil.dll");
            Assert.False(PluginPathSafety.TryResolveInside(NewRoot(), outside, out _, out _));
        }

        [Theory]
        [InlineData("SnapFind.Plugin.Translation", true)]
        [InlineData("my-plugin_2", true)]
        [InlineData("a.b.c", true)]
        [InlineData("", false)]
        [InlineData("..", false)]
        [InlineData("../x", false)]
        [InlineData("evil/x", false)]
        [InlineData(".hidden", false)]
        [InlineData("bad name", false)]
        public void IsValidPluginId_EnforcesSafeShape(string id, bool expected)
        {
            Assert.Equal(expected, PluginPathSafety.IsValidPluginId(id));
        }

        [Fact]
        public void ToSafeDirectoryName_NeverReturnsTraversal()
        {
            Assert.Equal("unknown-plugin", PluginPathSafety.ToSafeDirectoryName("../../etc"));
            Assert.Equal("SnapFind.Plugin.Translation", PluginPathSafety.ToSafeDirectoryName("SnapFind.Plugin.Translation"));
        }
    }

    public class PluginDataStoreTests
    {
        private static string NewRoot()
        {
            return Path.Combine(Path.GetTempPath(), "snapfind-tests", Guid.NewGuid().ToString("N"));
        }

        private sealed class SampleConfig
        {
            public string Target { get; set; } = "zh-CN";
            public int Count { get; set; } = 3;
        }

        [Fact]
        public void SaveThenLoad_RoundTrips()
        {
            string root = NewRoot();
            try
            {
                var store = new PluginDataStore(root);
                Assert.True(store.Save(new SampleConfig { Target = "ja", Count = 7 }, "config"));

                SampleConfig? loaded = store.Load<SampleConfig>("config");
                Assert.NotNull(loaded);
                Assert.Equal("ja", loaded!.Target);
                Assert.Equal(7, loaded.Count);
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Fact]
        public void Load_MissingFile_ReturnsDefault()
        {
            var store = new PluginDataStore(NewRoot());
            Assert.Null(store.Load<SampleConfig>("nope"));
        }

        [Fact]
        public void Load_CorruptFile_ReturnsDefaultInsteadOfThrowing()
        {
            string root = NewRoot();
            try
            {
                var store = new PluginDataStore(root);
                Directory.CreateDirectory(root);
                File.WriteAllText(store.GetPath("config"), "{ not json ");

                Assert.Null(store.Load<SampleConfig>("config"));
            }
            finally
            {
                try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
            }
        }

        [Theory]
        [InlineData("../../evil")]
        [InlineData("a/b/c")]
        [InlineData("..")]
        [InlineData("")]
        public void GetPath_UnsafeNames_StayDirectlyUnderRoot(string name)
        {
            string root = NewRoot();
            var store = new PluginDataStore(root);
            string path = store.GetPath(name);

            Assert.Equal(Path.GetFullPath(root), Path.GetDirectoryName(Path.GetFullPath(path)));
            Assert.EndsWith(".json", path, StringComparison.OrdinalIgnoreCase);
        }
    }
}
