using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;
using Talehold.View.Characters;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Talehold.View.Portraits
{
    /// <summary>
    /// 초상화 목록 화면 (07 7.3). 화이트박스: 좌측 IMGUI 패널. 클릭 → 선택 + 카메라 이동, Tab → 경고가 있는 다음 주민.
    /// Sim 상태는 읽기만 한다. 목록은 틱이 바뀔 때만 다시 만든다.
    /// </summary>
    public sealed class PortraitPanel : MonoBehaviour
    {
        [SerializeField] float width = 190f;
        [Tooltip("이 시간(실제 초) 안에 같은 주민을 두 번 누르면 정보창을 연다")]
        [SerializeField] float doubleClickSeconds = 0.35f;

        /// <summary>더블클릭 → 정보창(07 7.8).</summary>
        public System.Action<CharacterId> OpenInfo { get; set; }
        CharacterId? _lastClicked;
        float _lastClickTime;

        static readonly Color WarningColor = new Color(1f, 0.55f, 0.45f);
        const float PortraitSize = 40f;

        /// <summary>스프라이트 하나를 IMGUI 사각형에 그린다(아틀라스 안 위치 그대로).</summary>
        static void DrawSprite(Rect rect, Sprite sprite)
        {
            var t = sprite.texture;
            var r = sprite.textureRect;
            GUI.DrawTextureWithTexCoords(rect, t, new Rect(r.x / t.width, r.y / t.height, r.width / t.width, r.height / t.height));
        }

        World _world;
        GameData _data;
        CharacterMarkers _markers;
        Camera _camera;
        List<PortraitRow> _rows = new List<PortraitRow>();
        long _builtTick = -1;
        Vector2 _scroll;

        public IReadOnlyList<PortraitRow> Rows
        {
            get
            {
                if (_world != null && _builtTick != _world.Clock.Tick)
                {
                    _rows = PortraitList.Build(_world, _data);
                    _builtTick = _world.Clock.Tick;
                }
                return _rows;
            }
        }

        public void Build(World world, GameData data, CharacterMarkers markers, Camera camera)
        {
            _world = world;
            _data = data;
            _markers = markers;
            _camera = camera;
        }

        void Update()
        {
            if (_world == null) return;
            var keyboard = Keyboard.current;
            if (keyboard != null && keyboard.tabKey.wasPressedThisFrame)
            {
                var next = PortraitList.NextWithWarning(Rows, _markers.Selected);
                if (next.HasValue) _markers.Focus(next.Value, _camera);
            }
        }

        void Click(CharacterId id)
        {
            _markers.Focus(id, _camera);
            bool twice = _lastClicked == id && Time.unscaledTime - _lastClickTime <= doubleClickSeconds;
            _lastClicked = id;
            _lastClickTime = Time.unscaledTime;
            if (twice) OpenInfo?.Invoke(id);
        }

        void OnGUI()
        {
            if (_world == null) return;
            GUI.skin.font = WhiteboxSprites.Font;
            var s = _data.Strings;
            var rows = Rows;
            var area = new Rect(8f, WhiteboxBootstrap.TopBarHeight + 6f, width, Screen.height * 0.6f);
            GUI.Box(area, GUIContent.none);

            var style = new GUIStyle(GUI.skin.button) { alignment = TextAnchor.UpperLeft, wordWrap = true, richText = true };
            float inner = width - 28f;
            var contents = new List<GUIContent>();
            float total = 0f;
            foreach (var row in rows)
            {
                string text = row.Label(s);
                var warnings = string.Join(" · ", row.WarningLabels(s));
                if (warnings.Length > 0) text += $"\n<color=#{ColorUtility.ToHtmlStringRGB(WarningColor)}>! {warnings}</color>";
                var content = new GUIContent(text);
                contents.Add(content);
                total += Mathf.Max(style.CalcHeight(content, inner), PortraitSize + 4f) + 2f; // 초상화가 있는 줄의 높이까지
            }

            _scroll = GUI.BeginScrollView(new Rect(area.x + 4f, area.y + 4f, width - 8f, area.height - 8f), _scroll, new Rect(0, 0, inner, total));
            float y = 0f;
            var normal = GUI.backgroundColor;
            for (int i = 0; i < rows.Count; i++)
            {
                float h = style.CalcHeight(contents[i], inner);
                GUI.backgroundColor = _markers.Selected == rows[i].Id ? new Color(1f, 0.85f, 0.4f) : normal;
                var c = _world.Characters.Get(rows[i].Id);
                var portrait = c == null ? null : Art.ArtRegistry.Current.Portrait(c.ArchetypeId, rows[i].Emotion); // 초상화 에셋 (09 9.7)
                if (portrait != null)
                {
                    h = Mathf.Max(h, PortraitSize + 4f);
                    if (GUI.Button(new Rect(0, y, inner, h), GUIContent.none, style)) Click(rows[i].Id);
                    DrawSprite(new Rect(2f, y + 2f, PortraitSize, PortraitSize), portrait);
                    GUI.Label(new Rect(PortraitSize + 6f, y + 2f, inner - PortraitSize - 8f, h - 4f), contents[i], new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true });
                }
                else if (GUI.Button(new Rect(0, y, inner, h), contents[i], style)) Click(rows[i].Id);
                y += h + 2f;
            }
            GUI.backgroundColor = normal;
            GUI.EndScrollView();
        }
    }
}
