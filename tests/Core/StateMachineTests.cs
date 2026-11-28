using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Xunit;

namespace SnapFind.Tests
{
    public class StateMachineTests
    {
        private enum Probe
        {
            Idle,
            Running,
            Done
        }

        private static StateMachine<Probe> NewMachine()
        {
            return new StateMachine<Probe>(Probe.Idle, "Probe", static (from, to) => (from, to) switch
            {
                (Probe.Idle, Probe.Running) => true,
                (Probe.Running, Probe.Done) => true,
                (Probe.Done, Probe.Idle) => true,
                _ => false
            });
        }

        [Fact]
        public void NewMachine_StartsAtInitialState_WithCleanCounters()
        {
            var machine = NewMachine();

            Assert.Equal(Probe.Idle, machine.State);
            Assert.Equal(0, machine.Revision);
            Assert.Equal(0, machine.RejectedTransitions);
            Assert.Null(machine.LastChange);
            Assert.Contains("Probe=Idle", machine.Describe());
        }

        [Fact]
        public void DeclaredTransitions_AreAcceptedAndCounted()
        {
            var machine = NewMachine();
            var seen = new List<StateChange<Probe>>();
            machine.Changed += seen.Add;

            Assert.True(machine.TryTransition(Probe.Running, "start"));
            Assert.True(machine.TryTransition(Probe.Done, "finish"));
            Assert.True(machine.TryTransition(Probe.Idle, "reset"));

            Assert.Equal(Probe.Idle, machine.State);
            Assert.Equal(3, machine.Revision);
            Assert.Equal(3, seen.Count);
            Assert.All(seen, change => Assert.True(change.Accepted));
            Assert.Equal(new[] { Probe.Idle, Probe.Running, Probe.Done }, seen.Select(c => c.From));
        }

        [Fact]
        public void UndeclaredTransition_IsRejected_WithoutChangingState()
        {
            var machine = NewMachine();
            var changes = new List<StateChange<Probe>>();
            machine.Changed += changes.Add;

            Assert.False(machine.TryTransition(Probe.Done, "skip ahead"));

            Assert.Equal(Probe.Idle, machine.State);
            Assert.Equal(0, machine.Revision);
            Assert.Equal(1, machine.RejectedTransitions);
            var change = Assert.Single(changes);
            Assert.False(change.Accepted);
            Assert.Equal(Probe.Done, change.To);
            Assert.Contains("skip ahead", change.Reason);
        }

        [Fact]
        public void SameState_IsIdempotent_AndDoesNotRaise()
        {
            var machine = NewMachine();
            var raised = 0;
            machine.Changed += _ => raised++;

            Assert.True(machine.TryTransition(Probe.Idle, "no-op"));
            Assert.Equal(Probe.Idle, machine.State);
            Assert.Equal(0, machine.Revision);
            Assert.Equal(0, machine.RejectedTransitions);
            Assert.Equal(0, raised);
        }

        [Fact]
        public void CanTransitionTo_ReflectsTable_AndSelfIsAlwaysReachable()
        {
            var machine = NewMachine();

            Assert.True(machine.CanTransitionTo(Probe.Running));
            Assert.False(machine.CanTransitionTo(Probe.Done));
            Assert.True(machine.CanTransitionTo(Probe.Idle));

            machine.TryTransition(Probe.Running);
            Assert.True(machine.CanTransitionTo(Probe.Running));
            Assert.False(machine.CanTransitionTo(Probe.Idle));
            Assert.True(machine.CanTransitionTo(Probe.Done));
        }

        [Fact]
        public void TransitionTo_ThrowsOnIllegalTransition_WithDiagnosticDetail()
        {
            var machine = NewMachine();

            var ex = Assert.Throws<InvalidOperationException>(() => machine.TransitionTo(Probe.Done, "unit-test"));
            Assert.Contains("Probe", ex.Message);
            Assert.Contains("Idle", ex.Message);
            Assert.Contains("Done", ex.Message);
            Assert.Equal(Probe.Idle, machine.State);
        }

        [Fact]
        public void ThrowingSubscriber_DoesNotCorruptMachine()
        {
            var machine = NewMachine();
            machine.Changed += _ => throw new InvalidOperationException("subscriber bug");

            Assert.True(machine.TryTransition(Probe.Running));

            Assert.Equal(Probe.Running, machine.State);
            Assert.Equal(1, machine.Revision);
            Assert.Equal(1, machine.SubscriberFailures);
        }

        [Fact]
        public async Task ConcurrentTransitions_NeverThrow_AndExposeConsistentState()
        {
            var machine = NewMachine();
            using var start = new ManualResetEventSlim(false);
            var errors = new List<Exception>();
            var tasks = Enumerable.Range(0, 16).Select(_ => Task.Run(() =>
            {
                start.Wait();
                try
                {
                    for (int i = 0; i < 200; i++)
                    {
                        machine.TryTransition(Probe.Running);
                        machine.TryTransition(Probe.Done);
                        machine.TryTransition(Probe.Idle);
                    }
                }
                catch (Exception ex)
                {
                    lock (errors) { errors.Add(ex); }
                }
            })).ToArray();

            start.Set();
            await Task.WhenAll(tasks);

            Assert.Empty(errors);
            Assert.Contains(machine.State, new[] { Probe.Idle, Probe.Running, Probe.Done });
            Assert.True(machine.Revision <= 16 * 200 * 3);
        }
    }

    public class CaptureSessionRulesTests
    {
        public static IEnumerable<object[]> AllPairs()
        {
            foreach (CaptureSessionState from in Enum.GetValues(typeof(CaptureSessionState)))
            {
                foreach (CaptureSessionState to in Enum.GetValues(typeof(CaptureSessionState)))
                {
                    yield return new object[] { from, to };
                }
            }
        }

        [Theory]
        [MemberData(nameof(AllPairs))]
        public void TransitionTable_OnlyAllowsTheLifecycleLoop(CaptureSessionState from, CaptureSessionState to)
        {
            bool expected =
                (from == CaptureSessionState.Idle && to == CaptureSessionState.Capturing) ||
                (from == CaptureSessionState.Capturing && to == CaptureSessionState.Closing) ||
                (from == CaptureSessionState.Closing && to == CaptureSessionState.Idle);

            Assert.Equal(expected, CaptureSessionRules.CanTransition(from, to));
        }

        [Fact]
        public void Machine_CompletesAFullCaptureCycle()
        {
            var machine = CaptureSessionRules.Create();
            Assert.Equal(CaptureSessionState.Idle, machine.State);

            Assert.True(machine.TryTransition(CaptureSessionState.Capturing, "hotkey"));
            Assert.True(CaptureSessionRules.IsOverlayOpen(machine.State));

            Assert.True(machine.TryTransition(CaptureSessionState.Closing, "teardown"));
            Assert.False(CaptureSessionRules.IsOverlayOpen(machine.State));

            Assert.True(machine.TryTransition(CaptureSessionState.Idle, "done"));
            Assert.Equal(3, machine.Revision);
        }

        [Fact]
        public void StartIsOnlyAllowedFromIdle()
        {
            Assert.True(CaptureSessionRules.CanStart(CaptureSessionState.Idle));
            Assert.False(CaptureSessionRules.CanStart(CaptureSessionState.Capturing));
            Assert.False(CaptureSessionRules.CanStart(CaptureSessionState.Closing));

            var machine = CaptureSessionRules.Create();
            machine.TryTransition(CaptureSessionState.Capturing);

            // 幂等迁移会返回 true，所以“开始”必须额外看 CanStart，不能只看 TryTransition。
            Assert.True(machine.TryTransition(CaptureSessionState.Capturing, "reentrant hotkey"));
            Assert.False(CaptureSessionRules.CanStart(machine.State));
        }

        [Fact]
        public void ClosingCannotBeReentered_SoUserCloseHandlersCannotLoop()
        {
            var machine = CaptureSessionRules.Create();
            machine.TryTransition(CaptureSessionState.Capturing);

            // 程序拆除期间再次触发收尾（Closed 回调重入）是幂等的：不会二次迁移，也不会产生拒绝噪声。
            machine.TryTransition(CaptureSessionState.Closing, "first teardown");
            Assert.True(machine.TryTransition(CaptureSessionState.Closing, "reentrant teardown"));
            Assert.Equal(CaptureSessionState.Closing, machine.State);
            Assert.Equal(2, machine.Revision);
            Assert.Equal(0, machine.RejectedTransitions);

            // 也不允许在拆除期间重新开始截图。
            Assert.False(machine.TryTransition(CaptureSessionState.Capturing, "hotkey during teardown"));
            Assert.Equal(1, machine.RejectedTransitions);
        }
    }

    public class HotkeyRegistrationResultTests
    {
        [Fact]
        public void TranslateNotRequested_IsTreatedAsSatisfied()
        {
            var result = new HotkeyRegistrationResult(Screenshot: true, ControlPanel: true, TranslateRequested: false, Translate: false);

            Assert.True(result.CoreRegistered);
            Assert.True(result.TranslateRegistered);
            Assert.True(result.AllRegistered);
            Assert.Contains("n/a", result.Describe());
        }

        [Fact]
        public void RequestedTranslateFailure_IsVisibleInResult()
        {
            var result = new HotkeyRegistrationResult(Screenshot: true, ControlPanel: true, TranslateRequested: true, Translate: false);

            Assert.True(result.CoreRegistered);
            Assert.False(result.TranslateRegistered);
            Assert.False(result.AllRegistered);
            Assert.Contains("translate=False", result.Describe());
        }

        [Fact]
        public void CoreFailure_IsVisibleEvenWhenTranslateSucceeds()
        {
            var result = new HotkeyRegistrationResult(Screenshot: false, ControlPanel: true, TranslateRequested: true, Translate: true);

            Assert.False(result.CoreRegistered);
            Assert.False(result.AllRegistered);
            Assert.Contains("screenshot=False", result.Describe());
        }

        [Fact]
        public void DisabledControlPanelHotkey_IsTreatedAsSatisfied()
        {
            var result = new HotkeyRegistrationResult(
                Screenshot: true, ControlPanel: false, TranslateRequested: false, Translate: false,
                ScreenshotRequested: true, ControlPanelRequested: false);

            Assert.True(result.ControlPanelSatisfied);
            Assert.True(result.CoreRegistered);
            Assert.True(result.AllRegistered);
            Assert.Contains("controlPanel=n/a", result.Describe());
        }

        [Fact]
        public void DisabledScreenshotHotkey_IsTreatedAsSatisfied()
        {
            var result = new HotkeyRegistrationResult(
                Screenshot: false, ControlPanel: true, TranslateRequested: false, Translate: false,
                ScreenshotRequested: false, ControlPanelRequested: true);

            Assert.True(result.CoreRegistered);
            Assert.Contains("screenshot=n/a", result.Describe());
        }

        [Fact]
        public void NonEmptyKeyThatFailsToRegister_IsStillAFailure()
        {
            var result = new HotkeyRegistrationResult(
                Screenshot: true, ControlPanel: false, TranslateRequested: false, Translate: false,
                ScreenshotRequested: true, ControlPanelRequested: true);

            Assert.False(result.CoreRegistered);
            Assert.Contains("controlPanel=False", result.Describe());
        }
    }
}
