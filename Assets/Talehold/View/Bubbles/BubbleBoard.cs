using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Sim.Core;

namespace Talehold.View.Bubbles
{
    /// <summary>화면에 띄울 말풍선 하나.</summary>
    public sealed class Bubble
    {
        public long FactId;
        public bool Spoken;
        public CharacterId Speaker;
        /// <summary>아이콘 자리 (화이트박스에서는 상호작용 이름).</summary>
        public string Icon;
        /// <summary>대사 문장. 없으면 아이콘만.</summary>
        public string Text;
        /// <summary>이름 줄 ("화자 → 상대", W6 말풍선 정리).</summary>
        public string Title;
        /// <summary>원 안 그림 아이콘 ID (09 9.8). 없으면 Icon 첫 글자.</summary>
        public string IconId;
        /// <summary>아이콘 원 색.</summary>
        public UnityEngine.Color Tint = UnityEngine.Color.gray;
        public int Importance;
        /// <summary>띄운 실제 시각(초).</summary>
        public float ShownAt;
    }

    /// <summary>
    /// 말풍선 표시 규칙 (05 5.9 구현 규칙). Unity와 무관하게 시험한다.
    /// 같은 화자는 하나만, 실제 시간으로 만료, 상한을 넘으면 중요도 → 카메라 거리 → 나중 사실 순으로 남기고 나머지는 버린다.
    /// </summary>
    public sealed class BubbleBoard
    {
        readonly int _maxVisible;
        readonly float _seconds;
        readonly List<Bubble> _active = new List<Bubble>();

        public BubbleBoard(int maxVisible, float seconds)
        {
            _maxVisible = maxVisible;
            _seconds = seconds;
        }

        public IReadOnlyList<Bubble> Active => _active;

        public void Add(Bubble bubble)
        {
            _active.RemoveAll(b => b.Speaker == bubble.Speaker);
            _active.Add(bubble);
        }

        /// <summary>만료되거나 현재 말할 수 없는 화자의 말풍선을 지우고 상한까지 줄인다.</summary>
        public IReadOnlyList<Bubble> Update(float now, Func<CharacterId, float> distanceToCamera, Func<CharacterId, bool> canShow = null)
        {
            _active.RemoveAll(b => now - b.ShownAt >= _seconds || (canShow != null && !canShow(b.Speaker)));
            if (_active.Count > _maxVisible)
            {
                var keep = _active
                    .OrderByDescending(b => b.Importance)
                    .ThenBy(b => distanceToCamera(b.Speaker))
                    .ThenByDescending(b => b.FactId)
                    .Take(_maxVisible)
                    .ToList();
                _active.RemoveAll(b => !keep.Contains(b));
            }
            return _active;
        }
    }
}
