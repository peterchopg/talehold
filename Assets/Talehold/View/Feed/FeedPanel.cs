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
            var at = _markers.PositionOf(item.Actors[0]);
            if (!at.HasValue) return false;
            _markers.Selected = item.Actors[0];
            if (_camera != null) _camera.transform.position = new Vector3(at.Value.x, at.Value.y, _camera.transform.position.z);
            return true;
        }

        void OnGUI()
        {
            if (_feed == null) return;
            GUI.skin.font = WhiteboxSprites.Font;
            var area = new Rect(Screen.width - width - 8f, top, width, Screen.height * 0.6f);
            GUI.Box(area, _data.Strings.Get("feed.title"));

            var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.UpperLeft, wordWrap = true };
            float inner = width - 28f;
            var view = new Rect(0, 0, inner, _feed.Items.Sum(i => style.CalcHeight(new GUIContent(i.Label(_data.Strings)), inner) + 2f));
            _scroll = GUI.BeginScrollView(new Rect(area.x + 4f, area.y + 22f, width - 8f, area.height - 26f), _scroll, view);
            float y = 0f;
            var normal = GUI.contentColor;
            foreach (var item in _feed.Items)
            {
                var content = new GUIContent(item.Label(_data.Strings));
                float h = style.CalcHeight(content, inner);
                GUI.contentColor = item.Highlight ? HighlightColor : normal;
                if (GUI.Button(new Rect(0, y, inner, h), content, style)) Focus(item);
                y += h + 2f;
            }
            GUI.contentColor = normal;
            GUI.EndScrollView();
        }
    }
}
