using System;
using System.Collections.Generic;
using Talehold.View.BattleProto.Trial;
using Talehold.View.Ui;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Talehold.View.BattleProto
{
    /// <summary>
    /// 작전판 미니맵(오른쪽 아래): 작전판 전체(벌판·성벽)를 위에서 본 작은 지도에 아군·적 부대 점, 교전 표시, 지금 카메라가 보는 범위를 그린다.
    /// 좌표는 작전판 월드(XZ)라 BattleBoard.W로 바꾼 위치를 그대로 넘긴다. 북쪽(+Z)이 위. 누르면 Clicked(월드 위치).
    /// 부대 지도전(F5) 작전판·교전 화면, 실제 웨이브 전황판·전선 전투 화면이 함께 쓴다.
    /// </summary>
    public sealed class BoardMinimap : MonoBehaviour, IPointerClickHandler
    {
        public static readonly Color Ally = new Color(0.35f, 0.6f, 1f), Enemy = new Color(0.95f, 0.3f, 0.25f), Fight = new Color(1f, 0.62f, 0.15f);
        const float Pad = 8f;

        BattleBoard _board;
        RectTransform _rt, _map, _dots, _view;
        float _size;
        readonly List<Image> _pool = new List<Image>();
        readonly List<Text> _textPool = new List<Text>();
        readonly Image[] _viewLines = new Image[4];
        int _used, _textUsed;
        Vector3 _min, _max;
        Text _count;

        /// <summary>누르면 그 자리의 작전판 월드 위치.</summary>
        public Action<Vector3> Clicked;

        public static BoardMinimap Create(Transform parent, BattleBoard board, Vector2 pos, float size = 280f)
        {
            var rt = UiKit.Panel(parent, "Minimap");
            rt.Place(new Vector2(1f, 0f), pos, new Vector2(size, size + 30f));
            var m = rt.gameObject.AddComponent<BoardMinimap>();
            m._board = board;
            m._rt = rt;
            m._size = size - Pad * 2f;
            m.BuildFrame();
            return m;
        }

        void BuildFrame()
        {
            var inner = UiKit.Inner(_rt);
            var title = UiKit.Text(inner, "Title", 14, UiTheme.Ink, TextAnchor.MiddleLeft, FontStyle.Bold);
            title.rectTransform.Place(new Vector2(0f, 1f), new Vector2(8f, -14f), new Vector2(120f, 20f));
            title.text = "미니맵";
            _count = UiKit.Text(inner, "Count", 13, UiTheme.InkMuted, TextAnchor.MiddleRight, FontStyle.Bold);
            _count.rectTransform.Place(new Vector2(1f, 1f), new Vector2(-8f, -14f), new Vector2(200f, 20f));
            _count.supportRichText = true;
            _map = UiKit.Rect("Map", _rt);
            _map.Place(new Vector2(0.5f, 0f), new Vector2(0f, Pad), new Vector2(_size, _size));
            var ground = UiKit.Image(_map, "Ground", null, new Color(0.36f, 0.52f, 0.28f), false);
            ground.rectTransform.Fill();
            ground.raycastTarget = true;
            _dots = UiKit.Rect("Static", _map); // 성벽·성 안(작전판이 바뀌면 다시)
            _dots.Fill();
            _view = UiKit.Rect("View", _map);
            _view.Fill();
            for (int i = 0; i < 4; i++) _viewLines[i] = Line(_view, Color.white, 2f);
            var marks = UiKit.Rect("Marks", _map);
            marks.Fill();
            _marks = marks;
        }

        RectTransform _marks;
        Vector3 _builtMin = new Vector3(float.NaN, 0f, 0f);

        void Refresh()
        {
            _min = _board.MinBound;
            _max = _board.MaxBound;
            if (_builtMin == _min) return;
            _builtMin = _min;
            UiKit.Clear(_dots);
            var a = Map(_board.FortressMin); var b = Map(_board.FortressMax);
            var lo = Vector2.Min(a, b); var hi = Vector2.Max(a, b);
            var plaza = UiKit.Image(_dots, "Plaza", null, new Color(0.7f, 0.65f, 0.52f), false);
            plaza.rectTransform.anchorMin = plaza.rectTransform.anchorMax = plaza.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            plaza.rectTransform.anchoredPosition = (lo + hi) * 0.5f;
            plaza.rectTransform.sizeDelta = hi - lo;
            var c = new Color(0.45f, 0.45f, 0.45f);
            var corners = new[] { lo, new Vector2(hi.x, lo.y), hi, new Vector2(lo.x, hi.y) };
            for (int i = 0; i < 4; i++) SetLine(Line(_dots, c, 3f), corners[i], corners[(i + 1) % 4]);
            var keep = UiKit.Image(_dots, "Keep", null, new Color(0.5f, 0.48f, 0.45f), false);
            keep.rectTransform.anchorMin = keep.rectTransform.anchorMax = keep.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            keep.rectTransform.anchoredPosition = (lo + hi) * 0.5f;
            keep.rectTransform.sizeDelta = (hi - lo) * 0.18f;
        }

        /// <summary>작전판 월드 → 미니맵 안 좌표(가운데 0).</summary>
        Vector2 Map(Vector3 w)
        {
            float u = (w.x - _min.x) / Mathf.Max(0.01f, _max.x - _min.x), v = (w.z - _min.z) / Mathf.Max(0.01f, _max.z - _min.z);
            return new Vector2((Mathf.Clamp01(u) - 0.5f) * _size, (Mathf.Clamp01(v) - 0.5f) * _size);
        }

        Vector3 Unmap(Vector2 p) => new Vector3(Mathf.Lerp(_min.x, _max.x, p.x / _size + 0.5f), 0f, Mathf.Lerp(_min.z, _max.z, p.y / _size + 0.5f));

        public bool Visible
        {
            get => gameObject.activeSelf;
            set { if (gameObject.activeSelf != value) gameObject.SetActive(value); }
        }

        public void BeginFrame()
        {
            Refresh();
            _used = 0;
            _textUsed = 0;
        }

        /// <summary>점 하나(부대). 교전은 Glyph로.</summary>
        public void Mark(Vector3 world, Color color, float size = 9f)
        {
            Image img;
            if (_used < _pool.Count) img = _pool[_used];
            else
            {
                img = UiKit.Image(_marks, "Dot", OmenView.Dot(), color, false);
                img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                _pool.Add(img);
            }
            _used++;
            if (!img.gameObject.activeSelf) img.gameObject.SetActive(true);
            img.color = color;
            img.rectTransform.anchoredPosition = Map(world);
            img.rectTransform.sizeDelta = new Vector2(size, size);
            img.transform.SetAsLastSibling();
        }

        /// <summary>글자 표시(⚔ 교전 등).</summary>
        public void Glyph(Vector3 world, string glyph, Color color, int fontSize = 16)
        {
            Text t;
            if (_textUsed < _textPool.Count) t = _textPool[_textUsed];
            else
            {
                t = UiKit.Text(_marks, "Glyph", fontSize, color, TextAnchor.MiddleCenter, FontStyle.Bold);
                t.rectTransform.anchorMin = t.rectTransform.anchorMax = t.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                t.rectTransform.sizeDelta = new Vector2(30f, 24f);
                t.horizontalOverflow = HorizontalWrapMode.Overflow;
                t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.8f);
                _textPool.Add(t);
            }
            _textUsed++;
            if (!t.gameObject.activeSelf) t.gameObject.SetActive(true);
            t.text = glyph;
            t.color = color;
            t.fontSize = fontSize;
            t.rectTransform.anchoredPosition = Map(world) + new Vector2(0f, 10f);
            t.transform.SetAsLastSibling();
        }

        /// <summary>남은 표시를 숨기고, 카메라가 보는 땅 범위를 흰 사각으로 그린다(cam이 null이면 안 그림).</summary>
        public void EndFrame(Camera cam, int allies, int enemies)
        {
            for (int i = _used; i < _pool.Count; i++) if (_pool[i].gameObject.activeSelf) _pool[i].gameObject.SetActive(false);
            for (int i = _textUsed; i < _textPool.Count; i++) if (_textPool[i].gameObject.activeSelf) _textPool[i].gameObject.SetActive(false);
            _count.text = $"<color=#5a9bff>아군 {allies}</color>  <color=#f2554a>적 {enemies}</color>";
            bool on = cam != null && cam.enabled;
            if (_view.gameObject.activeSelf != on) _view.gameObject.SetActive(on);
            if (!on) return;
            var ground = new Plane(Vector3.up, new Vector3(0f, _board.MinBound.y, 0f));
            var pts = new Vector2[4];
            var vp = new[] { new Vector3(0f, 0f), new Vector3(1f, 0f), new Vector3(1f, 1f), new Vector3(0f, 1f) };
            for (int i = 0; i < 4; i++)
            {
                var ray = cam.ViewportPointToRay(vp[i]);
                Vector3 hit;
                if (ground.Raycast(ray, out float d) && d < 2000f) hit = ray.GetPoint(d);
                else hit = ray.origin + new Vector3(ray.direction.x, 0f, ray.direction.z).normalized * 400f; // 하늘을 보는 모서리: 멀리
                pts[i] = Map(hit);
            }
            for (int i = 0; i < 4; i++) SetLine(_viewLines[i], pts[i], pts[(i + 1) % 4]);
        }

        static Image Line(Transform parent, Color c, float width)
        {
            var img = UiKit.Image(parent, "Line", null, c, false);
            img.rectTransform.anchorMin = img.rectTransform.anchorMax = img.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            img.rectTransform.sizeDelta = new Vector2(1f, width);
            return img;
        }

        static void SetLine(Image line, Vector2 a, Vector2 b)
        {
            var d = b - a;
            var rt = line.rectTransform;
            rt.anchoredPosition = (a + b) * 0.5f;
            rt.sizeDelta = new Vector2(d.magnitude, rt.sizeDelta.y);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        public void OnPointerClick(PointerEventData e)
        {
            if (Clicked == null) return;
            if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(_map, e.position, e.pressEventCamera, out var local)) return;
            if (Mathf.Abs(local.x) > _size * 0.5f || Mathf.Abs(local.y) > _size * 0.5f) return;
            Clicked(Unmap(local));
        }
    }

    /// <summary>
    /// 화면 밖 주변 적 표시: 카메라에 안 보이는 적 부대를 화면 가장자리 화살표 + 이름·거리로 알린다(가까운 순 최대 Max개).
    /// 주인(작전판 화면)이 매 프레임 Begin → Enemy… → End로 부른다.
    /// </summary>
    public sealed class OffscreenArrows
    {
        const int Max = 6;
        const float Margin = 60f;
        readonly RectTransform _root;
        readonly List<(RectTransform rt, Text arrow, Text label)> _pool = new List<(RectTransform, Text, Text)>();
        readonly List<(Vector3 world, string name, float dist)> _pending = new List<(Vector3, string, float)>();

        public OffscreenArrows(Transform parent)
        {
            _root = UiKit.Rect("Offscreen Enemies", parent);
            _root.Fill();
        }

        public bool Visible
        {
            get => !Gone && _root.gameObject.activeSelf;
            set { if (!Gone && _root.gameObject.activeSelf != value) _root.gameObject.SetActive(value); }
        }

        public void Begin() => _pending.Clear();
        bool Gone => _root == null; // 화면이 지워지면 함께 없어진다

        /// <summary>적 부대 하나. 화면 안에 있으면 End에서 건너뛴다.</summary>
        public void Enemy(Vector3 world, string name, Vector3 from) => _pending.Add((world, name, Vector3.Distance(new Vector3(world.x, 0f, world.z), new Vector3(from.x, 0f, from.z))));

        public void End(Camera cam)
        {
            if (Gone) return;
            int used = 0;
            if (cam != null && cam.enabled)
            {
                var size = _root.rect.size;
                _pending.Sort((a, b) => a.dist.CompareTo(b.dist));
                foreach (var (world, name, dist) in _pending)
                {
                    if (used >= Max) break;
                    var vp = cam.WorldToViewportPoint(world);
                    bool behind = vp.z < 0f;
                    if (!behind && vp.x > 0.02f && vp.x < 0.98f && vp.y > 0.02f && vp.y < 0.98f) continue; // 보인다
                    var dir = new Vector2(vp.x - 0.5f, vp.y - 0.5f);
                    if (behind) dir = -dir;
                    if (dir.sqrMagnitude < 1e-6f) dir = Vector2.down;
                    // 화면 가장자리(여백 Margin)로 밀어낸다
                    float hx = size.x * 0.5f - Margin, hy = size.y * 0.5f - Margin;
                    var px = new Vector2(dir.x * size.x, dir.y * size.y);
                    float k = Mathf.Min(hx / Mathf.Max(0.001f, Mathf.Abs(px.x)), hy / Mathf.Max(0.001f, Mathf.Abs(px.y)));
                    var at = px * k;
                    var item = Get(used++);
                    item.rt.anchoredPosition = at;
                    item.arrow.rectTransform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(px.y, px.x) * Mathf.Rad2Deg - 90f);
                    item.label.text = $"{name} · {dist:0}";
                    item.label.rectTransform.anchoredPosition = -px.normalized * 34f;
                }
            }
            for (int i = used; i < _pool.Count; i++) if (_pool[i].rt.gameObject.activeSelf) _pool[i].rt.gameObject.SetActive(false);
        }

        (RectTransform rt, Text arrow, Text label) Get(int i)
        {
            while (_pool.Count <= i)
            {
                var rt = UiKit.Rect("Enemy Arrow", _root);
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
                rt.sizeDelta = new Vector2(40f, 40f);
                var arrow = UiKit.Text(rt, "Arrow", 34, BoardMinimap.Enemy, TextAnchor.MiddleCenter, FontStyle.Bold);
                arrow.rectTransform.Place(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
                arrow.text = "▲";
                arrow.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                var label = UiKit.Text(rt, "Label", 15, Color.white, TextAnchor.MiddleCenter, FontStyle.Bold);
                label.rectTransform.anchorMin = label.rectTransform.anchorMax = label.rectTransform.pivot = new Vector2(0.5f, 0.5f);
                label.rectTransform.sizeDelta = new Vector2(220f, 22f);
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.85f);
                _pool.Add((rt, arrow, label));
            }
            var p = _pool[i];
            if (!p.rt.gameObject.activeSelf) p.rt.gameObject.SetActive(true);
            return p;
        }
    }
}
