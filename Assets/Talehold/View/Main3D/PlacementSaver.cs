using System.Collections.Generic;
using System.IO;
using System.Linq;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 배치 편집 저장 (09 9.0.12): 옮긴 시설 가구 → facilities.json, 종류 높이·모델 방향 보정 → view3d.json.
    /// 저장 뒤 데이터 검사에 걸리면 되돌린다. 에디터에서만 쓴다(빌드의 StreamingAssets는 프로젝트가 아니다).
    /// </summary>
    public static class PlacementSaver
    {
        static string DataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        public static bool CanSave => Application.isEditor;

        /// <summary>저장하고 결과 문구를 돌려준다. ok = 저장됨.</summary>
        public static (bool ok, string message) Save(IReadOnlyList<PlacementHandle> moved, IReadOnlyDictionary<string, float> heights,
            IReadOnlyDictionary<string, float> yawAdds, Talehold.Sim.Core.World world, IReadOnlyList<PlacementHandle> all)
        {
            if (!CanSave) return (false, "에디터에서만 저장할 수 있습니다.");
            string facPath = Path.Combine(DataDir, "facilities.json"), viewPath = Path.Combine(DataDir, "view3d.json");
            string facBefore = File.ReadAllText(facPath), facText = facBefore;
            string viewBefore = File.ReadAllText(viewPath), viewText = viewBefore;
            var log = new List<string>();

            foreach (var h in moved)
            {
                if (!PlacementEdits.ParseFacility(h.source, out var fac, out _, out _)) continue;
                var entry = world?.Map?.Facilities?.Find(fac);
                int offX = entry?.Offset.X ?? 0, offY = entry?.Offset.Y ?? 0; // 옮긴 시설이면 정의 좌표 = 칸 − 옮긴 만큼
                var d = h.TileDelta;
                int ox = h.tileX - offX, oy = h.tileY - offY;
                int n = PlacementEdits.MoveFacilityFurniture(ref facText, fac, h.type, ox, oy, ox + d.x, oy + d.y);
                log.Add(n > 0 ? $"{fac} {h.type} ({ox},{oy})→({ox + d.x},{oy + d.y}) 레벨 {n}곳" : $"못 찾음: {fac} {h.type} ({ox},{oy})");
            }
            foreach (var kv in heights)
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "furnitureHeights", kv.Key, kv.Value) ? $"높이 {kv.Key} = {kv.Value:0.##}" : $"높이 목록 없음: {kv.Key}");
            foreach (var kv in yawAdds)
            {
                float yaw = Mathf.Repeat(PlacementEdits.GetKeyValue(viewText, "modelYawFix", kv.Key, 0f) + kv.Value, 360f);
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "modelYawFix", kv.Key, yaw) ? $"방향 보정 {kv.Key} = {yaw}°" : $"방향 목록 없음: {kv.Key}");
            }

            File.WriteAllText(facPath, facText);
            File.WriteAllText(viewPath, viewText);
            var result = DataLoader.LoadAll(DataDir); // 15.3 자리·겹침·걸을 수 있는 칸
            if (!result.IsValid)
            {
                File.WriteAllText(facPath, facBefore);
                File.WriteAllText(viewPath, viewBefore);
                return (false, "데이터 검사에 걸려 되돌렸습니다:\n" + string.Join("\n", result.Errors.Take(6).Select(e => e.ToString())));
            }
            // 저장한 자리·크기를 새 기준으로
            foreach (var h in moved)
            {
                var d = h.TileDelta;
                h.tileX += d.x; h.tileY += d.y;
                h.originalPosition = h.transform.position;
            }
            foreach (var h in all)
                if (heights.TryGetValue(h.type, out var nh) && h.originalHeight > 0f) { h.originalScale = h.transform.localScale; h.originalHeight = nh; }
            Debug.Log("[배치 편집] " + string.Join(" / ", log));
            return (true, "저장했습니다. 주민이 새 자리를 쓰려면 Play를 다시 시작하세요.\n" + string.Join("\n", log));
        }
    }
}
