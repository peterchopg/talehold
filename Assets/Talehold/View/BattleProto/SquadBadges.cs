using System.Collections.Generic;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>부대 표 하나에 넣을 내용.</summary>
    public struct BadgeInfo
    {
        public bool Enemy;
        public string Name;
        /// <summary>대장 일러스트(없으면 이름 첫 글자 문장).</summary>
        public Sprite Leader;
        /// <summary>대원 일러스트(대장 제외, 최대 3). null이면 빈 칸.</summary>
        public Sprite[] Members;
        public bool[] MembersDown;
        public float Hp;
        public int Up, Total;
        public bool Fighting;
        /// <summary>한 줄 상태(행군·교전·후퇴 …).</summary>
        public string Doing;
    }

    /// <summary>
    /// 유니콘 오버로드식 부대 표: 지도 위 부대 말마다 대장 일러스트 액자 + 이름판 + 체력 + 대원 작은 얼굴을 화면에 띄운다.
    /// 아군은 파란 테, 적은 붉은 테, 교전 중이면 금색 테. 화면 크기는 카메라 거리와 무관하게 일정하다.
    /// </summary>
    public sealed class SquadBadges : MonoBehaviour
    {
        const float Frame = 92f, Mini = 26f;
        static readonly Color AllyFrame = new Color(0.25f, 0.45f, 0.85f), EnemyFrame = new Color(0.78f, 0.2f, 0.16f), FightFrame = new Color(1f, 0.78f, 0.25f);
        static readonly Color Plate = new Color(0.12f, 0.1f, 0.09f, 0.88f);

        sealed class View
        {
            public RectTransform Root, Fill, Inner;
            public Image Border, Portrait, Emblem, FillImage;
            public Text Initial, Name, Doing;
            public readonly List<Image> Minis = new List<Image>();
            public readonly List<Image> MiniFrames = new List<Image>();
            public bool Used;
        }

        Canvas _canvas;
        RectTransform _root;
        readonly Dictionary<string, View> _views = new Dictionary<string, View>();
        public Camera Camera;

        public bool Visible
        {
            get => _canvas != null && _canvas.enabled;
            set { if (_canvas != null) _canvas.enabled = value; }
        }

        public void Build(int sortingOrder)
        {
            var go = new GameObject("Squad Badges", typeof(RectTransform));
            go.transform.SetParent(transform, false);
            _canvas = go.AddComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = sortingOrder;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.matchWidthOrHeight = 0.5f;
            _root = (RectTransform)go.transform;
        }

        public void BeginFrame()
        {
            foreach (var v in _views.Values) v.Used = false;
        }

        public void EndFrame()
        {
            foreach (var v in _views.Values) if (!v.Used && v.Root.gameObject.activeSelf) v.Root.gameObject.SetActive(false);
        }

        public void Clear()
        {
            foreach (var v in _views.Values) if (v.Root != null) Destroy(v.Root.gameObject);
            _views.Clear();
        }

        /// <summary>부대 표 하나를 월드 점(말 머리 위) 위에 그린다.</summary>
        public void Badge(string key, Vector3 world, BadgeInfo info)
        {
            if (Camera == null) return;
            if (!_views.TryGetValue(key, out var v)) { v = Make(); _views[key] = v; }
            v.Used = true;
            var screen = Camera.WorldToScreenPoint(world);
            bool inside = RectTransformUtility.ScreenPointToLocalPointInRectangle(_root, new Vector2(screen.x, screen.y), null, out var local);
            bool show = screen.z > 0f && inside;
            if (v.Root.gameObject.activeSelf != show) v.Root.gameObject.SetActive(show);
            if (!show) return;
            v.Root.anchoredPosition = local;

            v.Border.color = info.Fighting ? FightFrame : info.Enemy ? EnemyFrame : AllyFrame;
            bool hasArt = info.Leader != null;
            v.Portrait.gameObject.SetActive(hasArt);
            v.Emblem.gameObject.SetActive(!hasArt);
            if (hasArt) v.Portrait.sprite = info.Leader;
            else
            {
                v.Emblem.color = info.Enemy ? new Color(0.35f, 0.08f, 0.07f) : new Color(0.12f, 0.2f, 0.38f);
                v.Initial.text = string.IsNullOrEmpty(info.Name) ? "?" : info.Name.Substring(0, 1);
            }
            v.Name.text = info.Name + (info.Total > 0 ? $"  {info.Up}/{info.Total}" : "");
            v.Doing.text = info.Fighting ? "⚔ 교전 중" : info.Doing ?? "";
            v.Doing.color = info.Fighting ? FightFrame : new Color(0.9f, 0.88f, 0.82f);
            UiKit.SetBar(v.Fill, info.Hp);
            v.FillImage.color = info.Enemy ? new Color(0.9f, 0.32f, 0.28f) : new Color(0.45f, 0.8f, 0.4f);
            for (int i = 0; i < v.Minis.Count; i++)
            {
                bool has = info.Members != null && i < info.Members.Length;
                if (v.MiniFrames[i].gameObject.activeSelf != has) v.MiniFrames[i].gameObject.SetActive(has);
                if (!has) continue;
                var s = info.Members[i];
                v.Minis[i].sprite = s;
                bool down = info.MembersDown != null && i < info.MembersDown.Length && info.MembersDown[i];
                v.Minis[i].color = s == null ? (info.Enemy ? new Color(0.45f, 0.15f, 0.13f) : new Color(0.2f, 0.3f, 0.5f)) : down ? new Color(0.3f, 0.3f, 0.3f, 0.8f) : Color.white;
                v.MiniFrames[i].color = down ? new Color(0.25f, 0.25f, 0.25f) : v.Border.color;
            }
        }

        View Make()
        {
            var v = new View();
            v.Root = UiKit.Rect("Badge", _root);
            v.Root.anchorMin = v.Root.anchorMax = new Vector2(0.5f, 0.5f);
            v.Root.pivot = new Vector2(0.5f, 0f); // 말 머리 위에 아래 가운데를 맞춘다
            v.Root.sizeDelta = new Vector2(Frame + 40f, Frame + 66f);

            // 받침 꼬리(말을 가리키는 작은 삼각형 대신 막대)
            var stem = UiKit.Image(v.Root, "Stem", null, new Color(0.12f, 0.1f, 0.09f, 0.7f), false).rectTransform;
            stem.anchorMin = stem.anchorMax = stem.pivot = new Vector2(0.5f, 0f);
            stem.sizeDelta = new Vector2(3f, 12f);
            stem.anchoredPosition = Vector2.zero;

            // 이름판·상태·체력
            var plate = UiKit.Image(v.Root, "Plate", null, Plate, false).rectTransform;
            plate.anchorMin = plate.anchorMax = plate.pivot = new Vector2(0.5f, 0f);
            plate.sizeDelta = new Vector2(Frame + 40f, 46f);
            plate.anchoredPosition = new Vector2(0f, 12f);
            v.Name = UiKit.Text(plate, "Name", 14, Color.white, TextAnchor.UpperCenter, FontStyle.Bold);
            v.Name.rectTransform.Fill(4, 2, 4, 0);
            v.Name.horizontalOverflow = HorizontalWrapMode.Overflow;
            v.Doing = UiKit.Text(plate, "Doing", 12, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
            v.Doing.rectTransform.anchorMin = new Vector2(0f, 0f);
            v.Doing.rectTransform.anchorMax = new Vector2(1f, 0f);
            v.Doing.rectTransform.pivot = new Vector2(0.5f, 0f);
            v.Doing.rectTransform.sizeDelta = new Vector2(0f, 16f);
            v.Doing.rectTransform.anchoredPosition = new Vector2(0f, 9f);
            v.Doing.horizontalOverflow = HorizontalWrapMode.Overflow;
            var bar = UiKit.Bar(plate, "Hp", out var fill, out var fillImg);
            bar.anchorMin = new Vector2(0f, 0f);
            bar.anchorMax = new Vector2(1f, 0f);
            bar.pivot = new Vector2(0.5f, 0f);
            bar.sizeDelta = new Vector2(-12f, 6f);
            bar.anchoredPosition = new Vector2(0f, 3f);
            v.Fill = fill;
            v.FillImage = fillImg;

            // 대장 일러스트 액자
            v.Border = UiKit.Image(v.Root, "Border", null, AllyFrame, false);
            var br = v.Border.rectTransform;
            br.anchorMin = br.anchorMax = br.pivot = new Vector2(0.5f, 0f);
            br.sizeDelta = new Vector2(Frame + 8f, Frame + 8f);
            br.anchoredPosition = new Vector2(0f, 58f);
            var back = UiKit.Image(br, "Back", null, new Color(0.93f, 0.88f, 0.78f), false).rectTransform;
            back.Fill(4, 4, 4, 4);
            v.Portrait = UiKit.Image(back, "Portrait", null, Color.white, false);
            v.Portrait.preserveAspect = true;
            v.Portrait.rectTransform.Fill();
            v.Emblem = UiKit.Image(back, "Emblem", null, Color.gray, false);
            v.Emblem.rectTransform.Fill();
            v.Initial = UiKit.Text(v.Emblem.rectTransform, "Initial", 44, new Color(1f, 0.92f, 0.8f), TextAnchor.MiddleCenter, FontStyle.Bold);
            v.Initial.rectTransform.Fill();

            // 대원 작은 얼굴(액자 오른쪽 아래에 겹쳐)
            for (int i = 0; i < 3; i++)
            {
                var f = UiKit.Image(br, "MiniFrame" + i, null, AllyFrame, false);
                var fr = f.rectTransform;
                fr.anchorMin = fr.anchorMax = fr.pivot = new Vector2(1f, 0f);
                fr.sizeDelta = new Vector2(Mini + 4f, Mini + 4f);
                fr.anchoredPosition = new Vector2(14f, -2f + i * (Mini + 3f));
                var m = UiKit.Image(fr, "Mini", null, Color.white, false);
                m.preserveAspect = true;
                m.rectTransform.Fill(2, 2, 2, 2);
                v.Minis.Add(m);
                v.MiniFrames.Add(f);
                f.gameObject.SetActive(false);
            }
            return v;
        }
    }
}
