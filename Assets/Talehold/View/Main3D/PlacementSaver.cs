using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Talehold.Data;
using UnityEngine;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 배치 편집 저장 (09 9.0.12): 원본 가구 좌표, 공통 모양 보정, 자동 배치의 개별 고정 목록을 쓴다.
    /// 데이터 검사에 걸리면 이번 저장에서 쓴 파일을 복구한다. 에디터에서만 쓴다.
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
            var map = world?.Map?.Def;
            if (map == null) return (false, "현재 지도를 읽을 수 없습니다.");
            var backups = new Dictionary<string, byte[]>();
            try { return SaveFiles(moved, heights, yawAdds, world, all, map, backups); }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                var recovery = Restore(backups);
                return (false, $"배치를 저장할 수 없습니다. {e.Message}{recovery}");
            }
        }

        static (bool ok, string message) SaveFiles(IReadOnlyList<PlacementHandle> moved, IReadOnlyDictionary<string, float> heights,
            IReadOnlyDictionary<string, float> yawAdds, Talehold.Sim.Core.World world, IReadOnlyList<PlacementHandle> all,
            MapDef map, Dictionary<string, byte[]> backups)
        {
            string facPath = Path.Combine(DataDir, "facilities.json"), viewPath = Path.Combine(DataDir, "view3d.json");
            string facBefore = File.ReadAllText(facPath), facText = facBefore;
            string viewBefore = File.ReadAllText(viewPath), viewText = viewBefore;
            string fixedPath = Path.Combine(DataDir, PlacementOverride.FileName);
            string mapPath = Path.Combine(DataDir, "maps", map.Id + ".json");
            JObject fixedRoot = null, authoredMap = null;
            var authoredTargets = new Dictionary<int, Tile>();
            var log = new List<string>();

            foreach (var h in moved)
            {
                var d = h.TileDelta;
                if (h.IsFixed)
                {
                    if (!h.FixedEdit.IsValid || (!h.FixedEdit.Removed && !h.TargetAllowed))
                        return (false, $"{h.type}의 위치나 크기를 확인하세요.");
                    fixedRoot ??= File.Exists(fixedPath) ? JObject.Parse(File.ReadAllText(fixedPath)) : new JObject();
                    var entries = fixedRoot[map.Id] as JObject;
                    if (entries == null) { entries = new JObject(); fixedRoot[map.Id] = entries; }
                    if (h.FixedEdit.IsDefault) entries.Remove(h.source);
                    else entries[h.source] = new JObject
                    {
                        ["dx"] = h.FixedEdit.Dx, ["dy"] = h.FixedEdit.Dy, ["yaw"] = h.FixedEdit.Yaw,
                        ["scale"] = h.FixedEdit.Scale, ["removed"] = h.FixedEdit.Removed
                    };
                    log.Add(h.FixedEdit.Removed ? $"{h.type} 지우기" : $"{h.type} ({h.tileX + d.x},{h.tileY + d.y})");
                    continue;
                }
                if (!PlacementEdits.ParseFacility(h.source, out var fac, out _, out _))
                {
                    authoredMap ??= JObject.Parse(File.ReadAllText(mapPath));
                    if (!int.TryParse(h.source.Substring("map:".Length), out int index) ||
                        !(authoredMap["furniture"] is JArray furniture) || index < 0 || index >= furniture.Count ||
                        !(furniture[index] is JObject prop) || (string)prop["type"] != h.type ||
                        !(prop["pos"] is JArray origin) || origin.Count != 2 || (int)origin[0] != h.tileX || (int)origin[1] != h.tileY)
                        return (false, $"{h.type}의 원래 지도 배치가 바뀌었습니다. Play를 다시 시작하세요.");
                    var target = new Tile(h.tileX + d.x, h.tileY + d.y);
                    if (!map.Grid.IsWalkable(target)) return (false, $"{h.type}: {target}은 걸을 수 있는 지도 칸이어야 합니다.");
                    prop["pos"] = new JArray(target.X, target.Y);
                    authoredTargets.Add(index, target);
                    log.Add($"{h.type} {target}");
                    continue;
                }
                var entry = world.Map.Facilities?.Find(fac);
                int offX = entry?.Offset.X ?? 0, offY = entry?.Offset.Y ?? 0; // 옮긴 시설이면 정의 좌표 = 칸 − 옮긴 만큼
                int ox = h.tileX - offX, oy = h.tileY - offY;
                int n = PlacementEdits.MoveFacilityFurniture(ref facText, fac, h.type, ox, oy, ox + d.x, oy + d.y);
                if (n == 0) return (false, $"{fac} {h.type} ({ox},{oy})의 원래 배치가 바뀌었습니다.");
                log.Add($"{fac} {h.type} ({ox},{oy})→({ox + d.x},{oy + d.y}) 레벨 {n}곳");
            }
            foreach (var kv in heights)
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "furnitureHeights", kv.Key, kv.Value) ? $"높이 {kv.Key} = {kv.Value:0.##}" : $"높이 목록 없음: {kv.Key}");
            foreach (var kv in yawAdds)
            {
                float yaw = Mathf.Repeat(PlacementEdits.GetKeyValue(viewText, "modelYawFix", kv.Key, 0f) + kv.Value, 360f);
                log.Add(PlacementEdits.SetKeyValue(ref viewText, "modelYawFix", kv.Key, yaw) ? $"방향 보정 {kv.Key} = {yaw}°" : $"방향 목록 없음: {kv.Key}");
            }

            if (facText != facBefore) Write(facPath, facText, backups);
            if (viewText != viewBefore) Write(viewPath, viewText, backups);
            if (authoredMap != null) Write(mapPath, authoredMap.ToString(Formatting.Indented) + "\n", backups);
            if (fixedRoot != null) Write(fixedPath, fixedRoot.ToString(Formatting.Indented) + "\n", backups);
            var result = DataLoader.LoadAll(DataDir); // 15.3 자리·겹침·걸을 수 있는 칸
            var loadedMap = result.Data.Maps.Find(m => m.Id == map.Id);
            bool authoredOverlap = authoredTargets.Count != 0 && loadedMap != null &&
                authoredTargets.Any(edit => loadedMap.Furniture.Where((p, i) => i != edit.Key)
                    .Any(p => p.Pos?.Length == 2 && Tile.From(p.Pos) == edit.Value));
            if (!result.IsValid || authoredOverlap)
            {
                var recovery = Restore(backups);
                var errors = authoredOverlap ? "지도 가구가 다른 가구 칸과 겹칩니다." :
                    string.Join("\n", result.Errors.Take(6).Select(e => e.ToString()));
                return (false, "데이터 검사 실패\n" + errors + recovery);
            }
            // 저장한 자리·크기를 새 기준으로
            foreach (var h in moved)
            {
                if (h.IsFixed) { h.CommitFixed(); continue; }
                var d = h.TileDelta;
                h.tileX += d.x; h.tileY += d.y;
                h.originalPosition = h.transform.position;
            }
            foreach (var h in all)
                if (h != null && !h.IsFixed && heights.TryGetValue(h.type, out var nh) && h.originalHeight > 0f)
                { h.originalScale = h.transform.localScale; h.originalHeight = nh; }
            Debug.Log("[배치 편집] " + string.Join(" / ", log));
            return (true, "저장했습니다. 주민이 새 자리를 쓰려면 Play를 다시 시작하세요.\n" + string.Join("\n", log));
        }

        static void Write(string path, string text, Dictionary<string, byte[]> backups)
        {
            backups.Add(path, File.Exists(path) ? File.ReadAllBytes(path) : null);
            File.WriteAllText(path, text);
        }

        static string Restore(Dictionary<string, byte[]> backups)
        {
            var failures = new List<string>();
            foreach (var entry in backups)
            {
                try
                {
                    if (entry.Value == null) File.Delete(entry.Key);
                    else File.WriteAllBytes(entry.Key, entry.Value);
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
                { failures.Add(Path.GetFileName(entry.Key)); }
            }
            return failures.Count == 0 ? "" : "\n복구 실패 파일 " + string.Join(", ", failures);
        }
    }
}
