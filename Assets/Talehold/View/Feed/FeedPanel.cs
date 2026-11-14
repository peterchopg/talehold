using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.Sim.Log;
using Talehold.View.Characters;
using UnityEngine;

namespace Talehold.View.Feed
{
    /// <summary>
    /// 알림 피드 화면 (07 7.3). 화이트박스: 우측 IMGUI 패널. 항목 클릭 → 첫 관련 캐릭터 선택 + 카메라 이동.
    /// Sim 상태는 읽기만 한다.
    /// </summary>
    public sealed class FeedPanel : MonoBehaviour
    {
        [SerializeField] float width = 340f;
        [SerializeField] float top = WhiteboxBootstrap.TopBarHeight + 6f;

        static readonly Color HighlightColor = new Color(1f, 0.85f, 0.4f);

        GameData _data;
        CharacterMarkers _markers;
        Camera _camera;
        NotificationFeed _feed;
        Vector2 _scroll;

        public NotificationFeed Feed => _feed;

        public void Build(World world, GameData data, CharacterMarkers markers, Camera camera)
        {
            _data = data;
            _markers = markers;
            _camera = camera;
            _feed = new NotificationFeed(data.Balance.Feed);
            world.Events.Subscribe(OnBatch);
        }

        void OnBatch(IReadOnlyList<SimEvent> batch)
        {
            foreach (var f in batch.OfType<FactRecorded>())
                _feed.Add(FeedFact.From(f.Entry, _data));
        }

        /// <summary>항목의 첫 관련 캐릭터를 선택하고 카메라를 옮긴다. 옮겼으면 true.</summary>
        public bool Focus(FeedItem item)
        {
            if (item == null || item.Actors.Count == 0 || _markers == null) return false;
            return _markers.Focus(item.Actors[0], _camera);
        }

    }
}
