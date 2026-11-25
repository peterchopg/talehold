using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEditor;
using UnityEngine;

namespace Talehold.Tools.Editor
{
    /// <summary>
    /// 배치 편집기 (09 9.0.12): Main3D를 Play한 채 장면 뷰에서 가구를 끌어 옮기고(이동 도구 W),
    /// 칸에 맞춰 facilities.json에 저장한다. 가구 종류 높이·모델 방향 보정은 view3d.json에 저장한다.
    /// </summary>
    public sealed class PlacementEditorWindow : EditorWindow
    {
        [MenuItem("Talehold/Main3D/배치 편집기")]
        static void Open() => GetWindow<PlacementEditorWindow>("배치 편집기");

        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");
        static string FacilitiesPath => Path.Combine(DataDir, "facilities.json");
        static string View3dPath => Path.Combine(DataDir, "view3d.json");

        bool _snap = true, _interiorsOpen;
        Vector2 _scroll;
        string _message = "";
        MessageType _messageType = MessageType.None;
        // 이번 Play에서 바꾼 높이(가구 종류 → 높이)와 방향 보정(모델 → 더한 각도)
        readonly Dictionary<string, float> _heights = new Dictionary<string, float>();
        readonly Dictionary<string, float> _yawAdds = new Dictionary<string, float>();

        void OnEnable() => EditorApplication.update += Tick;
        void OnDisable() => EditorApplication.update -= Tick;

        void Tick()
        {
            if (!Application.isPlaying) return;
            if (_snap)
                foreach (var go in Selection.gameObjects)
                {
                    var h = go.GetComponentInParent<PlacementHandle>();
                    if (h != null && h.Movable && !Mathf.Approximately((h.transform.position - Snapped(h)).sqrMagnitude, 0f)) h.Snap();
                }
            Repaint();
        }

        static Vector3 Snapped(PlacementHandle h)
        {
            var d = h.TileDelta;
            return h.originalPosition + new Vector3(d.x, 0f, -d.y);
        }

        static PlacementHandle[] Handles() => Object.FindObjectsByType<PlacementHandle>(FindObjectsInactive.Include, FindObjectsSortMode.None);

        void OnGUI()
        {
            EditorGUILayout.HelpBox("Main3D 장면을 Play한 뒤, 장면 뷰에서 가구를 골라 이동 도구(W)로 끌어 옮기세요. 저장하지 않으면 Play를 끌 때 사라집니다.\n" +
                                    "시설 가구 위치는 Sim 규칙(자리·길)이라 저장 뒤 Play를 다시 시작해야 주민이 새 자리를 씁니다.", MessageType.Info);
            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("지금은 Play 중이 아닙니다.", MessageType.Warning);
                return;
            }
            var map = Object.FindFirstObjectByType<Main3DMap>();
            if (map == null) { EditorGUILayout.HelpBox("Main3D 지도가 없습니다(Main3D 장면인지 확인).", MessageType.Warning); return; }

            using (new EditorGUILayout.HorizontalScope())
            {
                _snap = EditorGUILayout.ToggleLeft("격자 맞춤(칸 단위)", _snap, GUILayout.Width(150));
                if (GUILayout.Button(_interiorsOpen ? "실내 모두 닫기" : "실내 모두 열기"))
                {
                    _interiorsOpen = !_interiorsOpen;
                    foreach (var p in map.InteriorPlaces.ToList()) map.SetOpen(p, _interiorsOpen);
                }
            }

            var all = Handles();
            SelectedPanel(all);
            EditorGUILayout.Space();

            var moved = all.Where(h => h.Movable && h.TileDelta != Vector2Int.zero).OrderBy(h => h.source).ToList();
            EditorGUILayout.LabelField($"옮긴 가구 {moved.Count}개 · 바꾼 높이 {_heights.Count}종 · 방향 보정 {_yawAdds.Count}종", EditorStyles.boldLabel);
            _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.MaxHeight(220));
            foreach (var h in moved)
            {
                var d = h.TileDelta;
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField($"{h.place} · {h.type}  ({h.tileX},{h.tileY}) → ({h.tileX + d.x},{h.tileY + d.y})");
                    if (GUILayout.Button("되돌리기", GUILayout.Width(70))) { h.transform.position = h.originalPosition; }
                    if (GUILayout.Button("고르기", GUILayout.Width(55))) Selection.activeGameObject = h.gameObject;
                }
            }
            EditorGUILayout.EndScrollView();

            using (new EditorGUI.DisabledScope(moved.Count == 0 && _heights.Count == 0 && _yawAdds.Count == 0))
                if (GUILayout.Button("데이터에 저장", GUILayout.Height(30))) Save(moved);
            if (!string.IsNullOrEmpty(_message)) EditorGUILayout.HelpBox(_message, _messageType);
        }

        void SelectedPanel(PlacementHandle[] all)
        {
            var sel = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponentInParent<PlacementHandle>() : null;
            if (sel == null) { EditorGUILayout.LabelField("고른 가구 없음 (장면 뷰에서 가구를 클릭)"); return; }
            EditorGUILayout.LabelField("고른 가구", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"{sel.type} · {sel.place} · 칸 ({sel.tileX},{sel.tileY}) · 모델 {sel.model}");
            EditorGUILayout.LabelField("출처", sel.source ?? "-");
            if (!sel.Movable) EditorGUILayout.HelpBox("자동 꾸밈·맵 가구는 아직 저장하지 않습니다(2차).", MessageType.None);

            // 높이: 같은 종류 전부에 바로 적용
            float cur = _heights.TryGetValue(sel.type, out var hv) ? hv : sel.originalHeight;
            float next = EditorGUILayout.Slider($"'{sel.type}' 높이(유닛)", cur, 0.1f, 6f);
            if (!Mathf.Approximately(next, cur))
            {
                _heights[sel.type] = next;
                foreach (var h in all.Where(x => x.type == sel.type && x.originalHeight > 0f))
                    h.transform.localScale = h.originalScale * (next / h.originalHeight);
            }
            // 모델 방향 보정: 같은 모델 전부를 90°씩
            using (new EditorGUILayout.HorizontalScope())
            {
                float add = _yawAdds.TryGetValue(sel.model, out var y) ? y : 0f;
                EditorGUILayout.LabelField($"'{sel.model}' 방향 보정 +{add}°");
                foreach (var step in new[] { -90f, 90f })
                    if (GUILayout.Button(step > 0 ? "↻ 90°" : "↺ 90°", GUILayout.Width(60)))
                    {
                        _yawAdds[sel.model] = Mathf.Repeat(add + step, 360f);
                        foreach (var h in all.Where(x => x.model == sel.model)) h.transform.Rotate(0f, step, 0f, Space.World);
                    }
            }
        }

        void Save(List<PlacementHandle> moved)
        {
            var log = new List<string>();
            string facBefore = File.ReadAllText(FacilitiesPath), facText = facBefore;
            string viewBefore = File.ReadAllText(View3dPath), viewText = viewBefore;
            var world = Object.FindFirstObjectByType<Main3DBootstrap>()?.Runner?.World;

            foreach (var h in moved)
            {
                if (!PlacementEdits.ParseFacility(h.source, out var fac, out _, out _)) continue;
                var entry = world?.Map?.Facilities?.Find(fac);
                int offX = entry?.Offset.X ?? 0, offY = entry?.Offset.Y ?? 0; // 옮긴 시설이면 정의 좌표 = 칸 − 옮긴 만큼
                var d = h.TileDelta;
                int ox = h.tileX - offX, oy = h.tileY - offY;
                int n = PlacementEdits.MoveFacilityFurniture(ref facText, fac, h.type, ox, oy, ox + d.x, oy + d.y);
                log.Add(n > 0 ? $"{fac} {h.type} ({ox},{oy})→({ox + d.x},{oy + d.y}): 레벨 {n}곳" : $"못 찾음: {fac} {h.type} ({ox},{oy})");
            }
            foreach (var kv in _heights)
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "furnitureHeights", kv.Key, kv.Value) ? $"높이 {kv.Key} = {kv.Value:0.##}" : $"높이 목록 없음: {kv.Key}");
            foreach (var kv in _yawAdds)
            {
                float baseYaw = PlacementEdits.GetKeyValue(viewText, "modelYawFix", kv.Key, 0f);
                float yaw = Mathf.Repeat(baseYaw + kv.Value, 360f);
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "modelYawFix", kv.Key, yaw) ? $"방향 보정 {kv.Key} = {yaw}°" : $"방향 목록 없음: {kv.Key}");
            }

            File.WriteAllText(FacilitiesPath, facText);
            File.WriteAllText(View3dPath, viewText);
            // 데이터 검사 (15.3 자리·겹침·걸을 수 있는 칸): 오류면 되돌린다
            var result = DataLoader.LoadAll(DataDir);
            if (!result.IsValid)
            {
                File.WriteAllText(FacilitiesPath, facBefore);
                File.WriteAllText(View3dPath, viewBefore);
                _messageType = MessageType.Error;
                _message = "데이터 검사에 걸려 저장을 되돌렸습니다:\n" + string.Join("\n", result.Errors.Take(8).Select(e => e.ToString()));
                return;
            }
            foreach (var h in moved)
            {
                var d = h.TileDelta; // 저장한 자리를 새 기준으로
                h.tileX += d.x; h.tileY += d.y;
                h.originalPosition = h.transform.position;
            }
            foreach (var h in Handles())
                if (_heights.TryGetValue(h.type, out var nh) && h.originalHeight > 0f) { h.originalScale = h.transform.localScale; h.originalHeight = nh; }
            _heights.Clear();
            _yawAdds.Clear();
            _messageType = MessageType.Info;
            _message = "저장했습니다. 시설 가구는 Play를 다시 시작하면 주민이 새 자리를 씁니다. 저장 뒤 EditMode 테스트를 돌려 주세요.\n" + string.Join("\n", log);
            Debug.Log("[배치 편집기] " + string.Join(" / ", log));
        }
    }
}
