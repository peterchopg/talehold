using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Art;
using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 손 위치 고르기 (09 9.18.11 구현 규칙 단계 ③). 메뉴 Talehold/Art/Anchor Picker.
    /// 원형·시트를 고르고, 칸을 골라 손 점·주먹 영역·각도·몸 뒤를 정해 anchors/{원형}.json에 저장한다.
    /// </summary>
    public sealed class AnchorPickerWindow : EditorWindow
    {
        const int Zoom = 8, GridZoom = 2;
        GameData _data;
        string[] _archetypes = new string[0], _sheets = new string[0], _tools = new string[0];
        int _archetype, _sheet, _tool;
        int _row, _col;
        CharacterAnchorsDef _anchors;
        Texture2D _tex;
        Color32[] _pixels;
        Color _skin = new Color32(154, 143, 76, 255);
        int _tol = 45;
        bool _eyedropper;
        Vector2Int? _dragFrom, _dragTo;
        string _status = "";
        bool _dirty;
        Vector2 _scroll;

        int CellW => _data?.Balance?.World3d?.Residents?.CellW ?? 32;
        int CellH => _data?.Balance?.World3d?.Residents?.CellH ?? 48;
        int Columns => _data?.Balance?.World3d?.Residents?.Columns ?? 8;
        int Rows => _data != null && _sheets.Length > 0 && _data.Motions.Sheets.TryGetValue(_sheets[_sheet], out var s) ? s.Rows : 1;
        string Archetype => _archetypes.Length > 0 ? _archetypes[_archetype] : null;
        string Sheet => _sheets.Length > 0 ? _sheets[_sheet] : null;
        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        [MenuItem("Talehold/Art/Anchor Picker")]
        static void Open() => GetWindow<AnchorPickerWindow>("손 위치 고르기");

        void OnEnable() => Reload();

        void Reload()
        {
            var result = DataLoader.LoadAll(DataDir);
            _data = result.Data;
            _archetypes = _data.Archetypes.Select(a => a.Id).ToArray();
            _sheets = _data.Motions.Sheets.Keys.OrderBy(k => k, System.StringComparer.Ordinal).ToArray();
            _tools = new[] { "(없음)" }.Concat(_data.Tools.Tools.Where(t => t.Angles.Count == 3).Select(t => t.Id)).ToArray();
            int work = System.Array.IndexOf(_sheets, "work");
            if (work >= 0 && _sheet == 0) _sheet = work;
            LoadCharacter();
            _status = result.IsValid ? "데이터를 읽었습니다." : "데이터 오류:\n" + string.Join("\n", result.Errors.Take(5));
        }

        void LoadCharacter()
        {
            var id = Archetype;
            if (id == null) return;
            _anchors = _data.Anchors.TryGetValue(id, out var a) ? a : new CharacterAnchorsDef { Id = id };
            if (ColorUtility.TryParseHtmlString("#" + EditorPrefs.GetString("Talehold.AnchorSkin." + id, ""), out var c)) _skin = c;
            LoadSheet();
            _dirty = false;
        }

        void LoadSheet()
        {
            _tex = ArtRegistry.Current != null ? ArtRegistry.Current.CharacterSheet(Archetype, Sheet) : null;
            _pixels = _tex != null && _tex.isReadable ? _tex.GetPixels32() : null;
        }

        void OnGUI()
        {
            if (_data == null) { Reload(); return; }
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            EditorGUI.BeginChangeCheck();
            int a = EditorGUILayout.Popup("원형", _archetype, _archetypes);
            int s = EditorGUILayout.Popup("시트", _sheet, _sheets);
            if (EditorGUI.EndChangeCheck())
            {
                if (_dirty && !EditorUtility.DisplayDialog("저장하지 않음", "바꾼 기준점을 저장하지 않았습니다. 버릴까요?", "버린다", "취소")) return;
                bool charChanged = a != _archetype;
                _archetype = a; _sheet = s; _row = 0; _col = 0;
                if (charChanged) LoadCharacter(); else LoadSheet();
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                var skin = EditorGUILayout.ColorField("피부색", _skin);
                if (skin != _skin) { _skin = skin; SaveSkin(); }
                _eyedropper = GUILayout.Toggle(_eyedropper, "스포이트", "Button", GUILayout.Width(70));
                _tol = EditorGUILayout.IntSlider(_tol, 10, 80, GUILayout.Width(200));
            }
            _tool = EditorGUILayout.Popup("미리보기 도구", _tool, _tools);

            if (_tex == null) { EditorGUILayout.HelpBox($"{Archetype}의 '{Sheet}' 시트가 등록부에 없습니다.", MessageType.Info); EditorGUILayout.EndScrollView(); return; }
            if (_pixels == null) { EditorGUILayout.HelpBox("시트를 읽을 수 없습니다(Read/Write 꺼짐).", MessageType.Warning); }

            DrawGrid();
            GUILayout.Space(8);
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawCell();
                GUILayout.Space(8);
                using (new EditorGUILayout.VerticalScope()) DrawControls();
            }
            EditorGUILayout.HelpBox(_status, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        void SaveSkin() => EditorPrefs.SetString("Talehold.AnchorSkin." + Archetype, ColorUtility.ToHtmlStringRGB(_skin));

        Rect CellTexCoords(int row, int col) => new Rect(col / (float)Columns, 1f - (row + 1) / (float)Rows, 1f / Columns, 1f / Rows);

        void DrawGrid()
        {
            var r = GUILayoutUtility.GetRect(Columns * CellW * GridZoom, Rows * CellH * GridZoom, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(r, new Color(0.27f, 0.31f, 0.24f));
            GUI.DrawTexture(r, _tex, ScaleMode.StretchToFill);
            for (int row = 0; row < Rows; row++)
                for (int col = 0; col < Columns; col++)
                {
                    var c = new Rect(r.x + col * CellW * GridZoom, r.y + row * CellH * GridZoom, CellW * GridZoom, CellH * GridZoom);
                    bool has = _anchors.At(Sheet, row, col) != null;
                    var color = row == _row && col == _col ? Color.yellow : has ? Color.green : new Color(1f, 1f, 1f, 0.15f);
                    Outline(c, color);
                    if (Event.current.type == EventType.MouseDown && c.Contains(Event.current.mousePosition))
                    {
                        _row = row; _col = col; _dragFrom = _dragTo = null;
                        Event.current.Use();
                        Repaint();
                    }
                }
        }

        void DrawCell()
        {
            var r = GUILayoutUtility.GetRect(CellW * Zoom, CellH * Zoom, GUILayout.ExpandWidth(false));
            EditorGUI.DrawRect(r, new Color(0.27f, 0.31f, 0.24f));
            var anchor = _anchors.At(Sheet, _row, _col);
            var tool = _tool > 0 ? _data.Tools.Tool(_tools[_tool]) : null;
            if (anchor != null && tool != null && anchor.Behind) DrawTool(r, tool, anchor);
            GUI.DrawTextureWithTexCoords(r, _tex, CellTexCoords(_row, _col));
            if (anchor != null && tool != null && !anchor.Behind)
            {
                DrawTool(r, tool, anchor);
                var f = anchor.Fist; // 주먹을 도구 위로 (게임과 같다)
                var fr = new Rect(r.x + f[0] * Zoom, r.y + f[1] * Zoom, f[2] * Zoom, f[3] * Zoom);
                var tc = CellTexCoords(_row, _col);
                GUI.DrawTextureWithTexCoords(fr, _tex, new Rect(tc.x + f[0] / (float)CellW * tc.width, tc.y + (1f - (f[1] + f[3]) / (float)CellH) * tc.height,
                    f[2] / (float)CellW * tc.width, f[3] / (float)CellH * tc.height));
            }

            // 손 후보
            if (_pixels != null)
            {
                var blobs = HandCandidates.Find(_pixels, _tex.width, _tex.height, _col, _row, CellW, CellH, _skin, _tol);
                for (int i = 0; i < blobs.Count && i < 6; i++)
                {
                    var b = blobs[i];
                    var br = new Rect(r.x + b.X * Zoom, r.y + b.Y * Zoom, Zoom, Zoom);
                    Outline(br, i == 0 ? new Color(1f, 1f, 1f, 0.4f) : new Color(1f, 0.85f, 0.2f));
                    GUI.Label(new Rect(br.x + Zoom, br.y - 4, 30, 16), (i + 1).ToString(), EditorStyles.whiteMiniLabel);
                }
            }
            if (anchor != null)
            {
                var f = anchor.Fist;
                Outline(new Rect(r.x + f[0] * Zoom, r.y + f[1] * Zoom, f[2] * Zoom, f[3] * Zoom), Color.cyan);
                EditorGUI.DrawRect(new Rect(r.x + anchor.Hand[0] * Zoom, r.y + anchor.Hand[1] * Zoom, Zoom, Zoom), new Color(1f, 0.2f, 0.2f, 0.8f));
            }
            if (_dragFrom.HasValue && _dragTo.HasValue)
            {
                var a = _dragFrom.Value; var b2 = _dragTo.Value;
                Outline(new Rect(r.x + Mathf.Min(a.x, b2.x) * Zoom, r.y + Mathf.Min(a.y, b2.y) * Zoom, (Mathf.Abs(a.x - b2.x) + 1) * Zoom, (Mathf.Abs(a.y - b2.y) + 1) * Zoom), Color.cyan);
            }
            HandleCellMouse(r);
        }

        void DrawTool(Rect cell, ToolDef tool, AnchorDef anchor)
        {
            var angle = tool.Angles[anchor.Angle];
            var sprite = Resources.Load<Sprite>("Pixel2D/Tools/" + ToolOverlayName(angle)) ?? Resources.Load<Sprite>("Pixel2D/Tools/" + angle.Sprite);
            if (sprite == null) return;
            var tr = sprite.textureRect;
            var t = sprite.texture;
            var at = new Rect(cell.x + (anchor.Hand[0] - angle.Grip[0]) * Zoom, cell.y + (anchor.Hand[1] - angle.Grip[1]) * Zoom, tr.width * Zoom, tr.height * Zoom);
            GUI.DrawTextureWithTexCoords(at, t, new Rect(tr.x / t.width, tr.y / t.height, tr.width / t.width, tr.height / t.height));
        }

        string ToolOverlayName(ToolAngleDef angle) => string.IsNullOrEmpty(_anchors.ToolSet) ? angle.Sprite : angle.Sprite + "_" + _anchors.ToolSet;

        void HandleCellMouse(Rect r)
        {
            var e = Event.current;
            if (!r.Contains(e.mousePosition) && e.type != EventType.MouseUp) return;
            var px = new Vector2Int(Mathf.Clamp((int)((e.mousePosition.x - r.x) / Zoom), 0, CellW - 1), Mathf.Clamp((int)((e.mousePosition.y - r.y) / Zoom), 0, CellH - 1));
            switch (e.type)
            {
                case EventType.MouseDown when e.button == 0:
                    if (_eyedropper && _pixels != null)
                    {
                        _skin = HandCandidates.PixelAt(_pixels, _tex.width, _tex.height, _col, _row, CellW, CellH, px.x, px.y);
                        _eyedropper = false;
                        SaveSkin();
                        e.Use();
                        break;
                    }
                    _dragFrom = _dragTo = px;
                    e.Use();
                    break;
                case EventType.MouseDrag when _dragFrom.HasValue:
                    _dragTo = px;
                    e.Use();
                    Repaint();
                    break;
                case EventType.MouseUp when _dragFrom.HasValue:
                    var a = _dragFrom.Value; var b = _dragTo ?? a;
                    _dragFrom = _dragTo = null;
                    var cur = _anchors.At(Sheet, _row, _col);
                    if (a == b) SetHand(a.x, a.y, null);
                    else
                    {
                        var fist = new[] { Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Abs(a.x - b.x) + 1, Mathf.Abs(a.y - b.y) + 1 };
                        var hand = cur != null && cur.Hand[0] >= fist[0] && cur.Hand[1] >= fist[1] && cur.Hand[0] < fist[0] + fist[2] && cur.Hand[1] < fist[1] + fist[3]
                            ? cur.Hand : new[] { fist[0] + fist[2] / 2, fist[1] + fist[3] / 2 };
                        SetHand(hand[0], hand[1], fist);
                    }
                    e.Use();
                    break;
            }
        }

        /// <summary>손 점(과 주먹 영역)을 정한다. 새 칸이면 그 줄 바로 앞 칸의 각도·몸 뒤를 따른다.</summary>
        void SetHand(int x, int y, int[] fist)
        {
            var cur = _anchors.At(Sheet, _row, _col);
            var prev = _anchors.At(Sheet, _row, _col - 1);
            AnchorsJson.Set(_anchors, Sheet, new AnchorDef
            {
                Row = _row, Col = _col, Hand = new[] { x, y },
                Fist = fist ?? AnchorsJson.FistAround(x, y, CellW, CellH),
                Angle = cur?.Angle ?? prev?.Angle ?? 0,
                Behind = cur?.Behind ?? prev?.Behind ?? false,
            });
            _dirty = true;
            Repaint();
        }

        void DrawControls()
        {
            var anchor = _anchors.At(Sheet, _row, _col);
            EditorGUILayout.LabelField($"칸 (줄 {_row}, 칸 {_col})", EditorStyles.boldLabel);
            if (anchor == null) EditorGUILayout.LabelField("기준점 없음. 큰 칸을 클릭(손 점)하거나 끌어서(주먹 영역) 정합니다.", EditorStyles.wordWrappedLabel);
            else
            {
                EditorGUILayout.LabelField($"손 [{anchor.Hand[0]}, {anchor.Hand[1]}]  주먹 [{string.Join(", ", anchor.Fist)}]");
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("각도", GUILayout.Width(40));
                    for (int i = 0; i < 3; i++)
                        if (GUILayout.Toggle(anchor.Angle == i, new[] { "위", "앞", "앞 아래" }[i], "Button")) { if (anchor.Angle != i) { anchor.Angle = i; _dirty = true; } }
                }
                bool behind = GUILayout.Toggle(anchor.Behind, "몸 뒤에 그리기 (뒷모습)");
                if (behind != anchor.Behind) { anchor.Behind = behind; _dirty = true; }
                if (GUILayout.Button("이 칸 기준점 지우기")) { AnchorsJson.Remove(_anchors, Sheet, _row, _col); _dirty = true; }
            }

            if (_pixels != null)
            {
                var blobs = HandCandidates.Find(_pixels, _tex.width, _tex.height, _col, _row, CellW, CellH, _skin, _tol);
                GUILayout.Space(6);
                EditorGUILayout.LabelField("손 후보 (1은 대개 얼굴)", EditorStyles.miniBoldLabel);
                for (int i = 0; i < blobs.Count && i < 6; i++)
                    if (GUILayout.Button($"{i + 1}: [{blobs[i].X}, {blobs[i].Y}] 크기 {blobs[i].Size}")) SetHand(blobs[i].X, blobs[i].Y, null);
            }

            GUILayout.Space(10);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("◀ 이전 칸")) Step(-1);
                if (GUILayout.Button("다음 칸 ▶")) Step(1);
            }
            GUILayout.Space(10);
            GUI.enabled = _dirty;
            if (GUILayout.Button(_dirty ? "저장 *" : "저장", GUILayout.Height(28))) Save();
            GUI.enabled = true;
            if (GUILayout.Button("다시 읽기")) { if (!_dirty || EditorUtility.DisplayDialog("다시 읽기", "저장하지 않은 기준점을 버릴까요?", "버린다", "취소")) Reload(); }
        }

        void Step(int d)
        {
            int i = _row * Columns + _col + d;
            int n = Rows * Columns;
            i = (i % n + n) % n;
            _row = i / Columns; _col = i % Columns;
        }

        void Save()
        {
            var path = Path.Combine(DataDir, "anchors", Archetype + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, AnchorsJson.Write(_anchors));
            AssetDatabase.Refresh();
            _dirty = false;
            var id = Archetype;
            var result = DataLoader.LoadAll(DataDir);
            var errs = result.Errors.Where(e => e.ToString().Contains("anchors/" + id)).ToList();
            _status = errs.Count == 0 ? $"저장했습니다: anchors/{id}.json (검증 통과)" : "저장했지만 검증 오류:\n" + string.Join("\n", errs);
            _data = result.Data;
            _anchors = _data.Anchors.TryGetValue(id, out var a) ? a : _anchors;
        }

        static void Outline(Rect r, Color c)
        {
            EditorGUI.DrawRect(new Rect(r.x, r.y, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.yMax - 1, r.width, 1), c);
            EditorGUI.DrawRect(new Rect(r.x, r.y, 1, r.height), c);
            EditorGUI.DrawRect(new Rect(r.xMax - 1, r.y, 1, r.height), c);
        }
    }
}
