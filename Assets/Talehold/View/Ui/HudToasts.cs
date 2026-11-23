using System.Collections.Generic;

namespace Talehold.View.Ui
{
    /// <summary>
    /// 장원 HUD 소식 쪽지 모델(07 7.3 Main3D 1층). 순수 C#: 알림 피드 칸의 사실 ID(LastFactId)만으로
    /// 새 소식을 골라 몇 초 띄우고, 안 읽은 수를 센다. 처음 본 목록은 "이미 본 것"으로 친다(불러온 저장의 옛 소식을 띄우지 않는다).
    /// </summary>
    public sealed class HudToasts
    {
        readonly int _shown;
        readonly float _seconds;
        long _seenMax = long.MinValue, _readMax = long.MinValue;
        bool _started;
        readonly List<(long id, float until)> _active = new List<(long, float)>();
        readonly List<long> _visible = new List<long>();

        public HudToasts(int shown, float seconds)
        {
            _shown = shown < 0 ? 0 : shown;
            _seconds = seconds;
        }

        /// <summary>지금 띄울 쪽지(최근 것 먼저).</summary>
        public IReadOnlyList<long> Visible => _visible;

        /// <param name="ids">피드 칸의 사실 ID, 최근 것 먼저(피드 순서 그대로).</param>
        /// <param name="suppress">참이면 새 소식을 쪽지로 띄우지 않는다(소식 판이 펴져 있을 때).</param>
        public void Update(IReadOnlyList<long> ids, float now, bool suppress)
        {
            long max = long.MinValue;
            for (int i = 0; i < ids.Count; i++) if (ids[i] > max) max = ids[i];
            if (!_started)
            {
                _started = true;
                _seenMax = _readMax = max;
            }
            else
            {
                // 오래된 것부터 넣어 최근 것이 맨 위에 오게
                for (int i = ids.Count - 1; i >= 0; i--)
                {
                    if (ids[i] <= _seenMax) continue;
                    if (!suppress) _active.Add((ids[i], now + _seconds));
                }
                if (max > _seenMax) _seenMax = max;
            }
            _active.RemoveAll(t => t.until <= now);
            while (_active.Count > _shown) _active.RemoveAt(0);
            _visible.Clear();
            for (int i = _active.Count - 1; i >= 0; i--) _visible.Add(_active[i].id);
        }

        /// <summary>안 읽은 소식 수(마지막으로 판을 편 뒤 들어온 칸).</summary>
        public int Unread(IReadOnlyList<long> ids)
        {
            int n = 0;
            for (int i = 0; i < ids.Count; i++) if (ids[i] > _readMax) n++;
            return n;
        }

        /// <summary>소식 판을 폈다: 모두 읽음, 쪽지는 걷는다.</summary>
        public void MarkAllRead()
        {
            if (_seenMax > _readMax) _readMax = _seenMax;
            _active.Clear();
            _visible.Clear();
        }

        public void Dismiss(long id)
        {
            _active.RemoveAll(t => t.id == id);
            _visible.Remove(id);
        }
    }
}
