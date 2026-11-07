using System;
using System.Collections.Generic;

namespace Talehold.Sim.Core
{
    /// <summary>Sim이 View에 알리는 일의 기반 클래스. 사실(LogEntry)은 W3에서 이 위에 얹는다.</summary>
    public abstract class SimEvent
    {
        public long Tick { get; internal set; }
    }

    /// <summary>
    /// 틱 동안 생긴 이벤트를 모았다가 틱 마지막 단계(08 8.4 단계 11)에 한꺼번에 발행한다.
    /// Sim은 틱 도중에 View 콜백을 부르지 않는다(08 8.7).
    /// </summary>
    public sealed class EventBus
    {
        readonly List<SimEvent> _pending = new List<SimEvent>();
        readonly List<Action<IReadOnlyList<SimEvent>>> _subscribers = new List<Action<IReadOnlyList<SimEvent>>>();

        public int PendingCount => _pending.Count;

        public void Raise(SimEvent simEvent, long tick)
        {
            if (simEvent == null) throw new ArgumentNullException(nameof(simEvent));
            simEvent.Tick = tick;
            _pending.Add(simEvent);
        }

        /// <summary>구독자는 구독한 순서대로 호출된다.</summary>
        public void Subscribe(Action<IReadOnlyList<SimEvent>> handler)
        {
            if (handler == null) throw new ArgumentNullException(nameof(handler));
            _subscribers.Add(handler);
        }

        public void Unsubscribe(Action<IReadOnlyList<SimEvent>> handler) => _subscribers.Remove(handler);

        /// <summary>모인 이벤트를 발행하고 비운다. 발행할 것이 없으면 구독자를 부르지 않는다.</summary>
        public void Flush()
        {
            if (_pending.Count == 0) return;

            var batch = _pending.ToArray();
            _pending.Clear();

            var subscribers = _subscribers.ToArray();
            foreach (var subscriber in subscribers) subscriber(batch);
        }
    }
}
