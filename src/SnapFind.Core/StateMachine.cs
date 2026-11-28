using System;
using System.Collections.Generic;

namespace SnapFind
{
    /// <summary>
    /// 一次状态迁移尝试的不可变记录。<see cref="Accepted"/> = false 表示被迁移表拒绝，
    /// 用于诊断“为什么状态没动”，而不是静默失败。
    /// </summary>
    public readonly record struct StateChange<TState>(TState From, TState To, string Reason, bool Accepted, DateTimeOffset AtUtc)
        where TState : struct, Enum
    {
        public string Describe()
        {
            string arrow = Accepted ? "->" : "-x->";
            string reason = string.IsNullOrEmpty(Reason) ? "" : " [" + Reason + "]";
            return $"{From} {arrow} {To}{reason}";
        }
    }

    /// <summary>
    /// 轻量显式状态机：把散落的 bool 组合收敛为「枚举状态 + 迁移表」。
    /// 设计约束：
    /// 1) 不依赖 UI / IO，可在单元测试里直接验证迁移表；
    /// 2) 非法迁移只返回 false 并计数，绝不抛异常（UI 线程不因一次误调用崩掉）；
    /// 3) 迁移到当前状态视为幂等成功：不触发 Changed、不增加 Revision；
    /// 4) Changed 在锁外触发，订阅方可以安全地回读 State；
    /// 5) 订阅方抛异常不会破坏状态机自身（计入 SubscriberFailures）。
    /// </summary>
    public sealed class StateMachine<TState> where TState : struct, Enum
    {
        private readonly object _gate = new object();
        private readonly Func<TState, TState, bool> _isAllowed;

        private TState _state;
        private long _revision;
        private int _rejected;
        private int _subscriberFailures;
        private StateChange<TState>? _lastChange;

        public StateMachine(TState initial, string name, Func<TState, TState, bool> isAllowed)
        {
            _state = initial;
            Name = string.IsNullOrWhiteSpace(name) ? typeof(TState).Name : name;
            _isAllowed = isAllowed ?? throw new ArgumentNullException(nameof(isAllowed));
        }

        /// <summary>诊断名（出现在日志与诊断报告里）。</summary>
        public string Name { get; }

        public TState State
        {
            get { lock (_gate) { return _state; } }
        }

        /// <summary>真实发生过的迁移次数（幂等调用与非法调用都不计数）。</summary>
        public long Revision
        {
            get { lock (_gate) { return _revision; } }
        }

        /// <summary>被迁移表拒绝的次数；非 0 说明调用方与迁移表不一致，应视为缺陷信号。</summary>
        public int RejectedTransitions
        {
            get { lock (_gate) { return _rejected; } }
        }

        public int SubscriberFailures
        {
            get { lock (_gate) { return _subscriberFailures; } }
        }

        public StateChange<TState>? LastChange
        {
            get { lock (_gate) { return _lastChange; } }
        }

        /// <summary>迁移成功后触发；非法迁移也会触发（Accepted=false），便于统一记录。</summary>
        public event Action<StateChange<TState>>? Changed;

        public bool Is(TState state)
        {
            return EqualityComparer<TState>.Default.Equals(State, state);
        }

        /// <summary>当前状态下 to 是否可达（迁移到自身返回 true）。</summary>
        public bool CanTransitionTo(TState to)
        {
            lock (_gate)
            {
                return EqualityComparer<TState>.Default.Equals(_state, to) || _isAllowed(_state, to);
            }
        }

        /// <summary>
        /// 尝试迁移。非法迁移返回 false 且状态不变；恢复到自身返回 true 且不触发事件。
        /// </summary>
        public bool TryTransition(TState to, string reason = "")
        {
            StateChange<TState> change;
            bool raised;
            lock (_gate)
            {
                TState from = _state;
                bool same = EqualityComparer<TState>.Default.Equals(from, to);
                bool accepted = same || _isAllowed(from, to);

                if (accepted && !same)
                {
                    _state = to;
                    _revision++;
                }
                else if (!accepted)
                {
                    _rejected++;
                }

                change = new StateChange<TState>(from, to, reason ?? string.Empty, accepted, DateTimeOffset.UtcNow);
                _lastChange = change;
                raised = !same;
            }

            if (raised)
            {
                Raise(change);
            }
            return change.Accepted;
        }

        /// <summary>
        /// 必须成功的迁移（测试与“不可能发生”的程序缺陷断言用）。UI 代码请用 <see cref="TryTransition"/>。
        /// </summary>
        public TState TransitionTo(TState to, string reason = "")
        {
            TState from = State;
            if (!TryTransition(to, reason))
            {
                string detail = string.IsNullOrEmpty(reason) ? string.Empty : " (" + reason + ")";
                throw new InvalidOperationException($"{Name}: illegal transition {from} -> {to}{detail}");
            }
            return State;
        }

        /// <summary>单行诊断文本，可直接写入日志或“复制详情”。</summary>
        public string Describe()
        {
            lock (_gate)
            {
                string last = _lastChange.HasValue ? _lastChange.Value.Describe() : "none";
                return $"{Name}={_state} rev={_revision} rejected={_rejected} last={last}";
            }
        }

        private void Raise(StateChange<TState> change)
        {
            Action<StateChange<TState>>? handlers = Changed;
            if (handlers == null) return;
            foreach (Action<StateChange<TState>> handler in handlers.GetInvocationList())
            {
                try
                {
                    handler(change);
                }
                catch
                {
                    // 订阅方（UI/日志）出错不能反过来破坏状态一致性。
                    lock (_gate) { _subscriberFailures++; }
                }
            }
        }
    }
}
