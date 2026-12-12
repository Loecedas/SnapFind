using System;
using System.Runtime;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace SnapFind
{
    public partial class App
    {
        private long _idleTrimGen;
        private long _deactivatedTrimGen;
        private bool _idleTrimRegistered;

        private void InitializeIdleTrimMonitoring()
        {
            if (_idleTrimRegistered) return;
            _idleTrimRegistered = true;

            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler(OnAnyWindowLoadedForIdleTrim));
        }

        private void OnAnyWindowLoadedForIdleTrim(object sender, RoutedEventArgs e)
        {
            if (!IsTrackedBusinessWindow(sender) || sender is not Window win) return;

            Interlocked.Increment(ref _idleTrimGen);
            Interlocked.Increment(ref _deactivatedTrimGen);
            win.Closed -= OnAnyWindowClosedForIdleTrim;
            win.Closed += OnAnyWindowClosedForIdleTrim;
            win.Activated -= OnAnyWindowActivatedForIdleTrim;
            win.Activated += OnAnyWindowActivatedForIdleTrim;
            win.Deactivated -= OnAnyWindowDeactivatedForIdleTrim;
            win.Deactivated += OnAnyWindowDeactivatedForIdleTrim;

            int delayMs = win switch
            {
                SettingsWindow => 850,
                ResultWindow => 500,
                CaptureOverlayWindow => 350,
                _ => 0
            };
            if (delayMs > 0)
            {
                long gen = Volatile.Read(ref _deactivatedTrimGen);
                _ = Task.Run(async () =>
                {
                    await Task.Delay(delayMs).ConfigureAwait(false);
                    if (Volatile.Read(ref _deactivatedTrimGen) != gen) return;
                    try { OcrHelper.TrimWorkingSet(); } catch { }
                });
            }
        }

        private void OnAnyWindowActivatedForIdleTrim(object? sender, EventArgs e)
        {
            if (!IsTrackedBusinessWindow(sender)) return;
            Interlocked.Increment(ref _deactivatedTrimGen);
        }

        private void OnAnyWindowDeactivatedForIdleTrim(object? sender, EventArgs e)
        {
            if (!IsTrackedBusinessWindow(sender)) return;
            long gen = Interlocked.Increment(ref _deactivatedTrimGen);

            _ = Task.Run(async () =>
            {
                await Task.Delay(300).ConfigureAwait(false);
                if (Volatile.Read(ref _deactivatedTrimGen) != gen) return;
                try { OcrHelper.TrimWorkingSet(); } catch { }
            });
        }

        private void OnAnyWindowClosedForIdleTrim(object? sender, EventArgs e)
        {
            if (!IsTrackedBusinessWindow(sender)) return;
            ScheduleDebouncedIdleTrim(excludeWindow: sender as Window);
        }

        private static bool IsTrackedBusinessWindow(object? window)
        {
            return window is CaptureOverlayWindow
                or ResultWindow
                or SettingsWindow
                or StagedSnippetsWindow
                or ToastWindow;
        }

        private bool HasOpenBusinessWindow(Window? excludeWindow = null)
        {
            foreach (Window win in Windows)
            {
                if (ReferenceEquals(win, excludeWindow)) continue;
                if (!IsTrackedBusinessWindow(win)) continue;
                if (win.IsVisible) return true;
            }
            return false;
        }

        private void ScheduleDebouncedIdleTrim(Window? excludeWindow = null)
        {
            if (HasOpenBusinessWindow(excludeWindow)) return;

            long gen = Interlocked.Increment(ref _idleTrimGen);
            _ = Task.Run(async () =>
            {
                await Task.Delay(250).ConfigureAwait(false);
                if (Volatile.Read(ref _idleTrimGen) != gen) return;
                try { OcrHelper.TrimWorkingSet(); } catch { }

                await Task.Delay(1250).ConfigureAwait(false);
                if (Volatile.Read(ref _idleTrimGen) != gen) return;

                bool shouldProceed = false;
                await Dispatcher.InvokeAsync(() =>
                {
                    if (Volatile.Read(ref _idleTrimGen) != gen) return;
                    if (HasOpenBusinessWindow()) return;

                    shouldProceed = true;
                    try { PluginManager.NotifyIdleTrim(); } catch { }
                });

                if (!shouldProceed || Volatile.Read(ref _idleTrimGen) != gen) return;

                await Task.Delay(150).ConfigureAwait(false);
                if (Volatile.Read(ref _idleTrimGen) != gen) return;

                try { OcrHelper.ClearBitmapPool(); } catch { }
                try
                {
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                    GC.WaitForPendingFinalizers();
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(2, GCCollectionMode.Aggressive, true, true);
                }
                catch { }
                try { OcrHelper.TrimWorkingSet(); } catch { }
            });
        }
    }
}
