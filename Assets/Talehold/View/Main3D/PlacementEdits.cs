using System.Globalization;
using System.Text.RegularExpressions;

namespace Talehold.View.Main3D
{
    /// <summary>
    /// 배치 편집기의 데이터 고쳐 쓰기 (09 9.0.12). 파일 모양(줄바꿈·들여쓰기)을 지키려고 JSON을 다시 쓰지 않고
    /// 해당 부분만 바꾼다. 순수 함수라 EditMode로 시험한다.
    /// </summary>
    public static class PlacementEdits
    {
        /// <summary>출처 facility:시설:레벨:순서를 나눈다. 시설 가구가 아니면 false.</summary>
        public static bool ParseFacility(string source, out string facility, out int level, out int index)
        {
            facility = null; level = 0; index = -1;
            if (source == null || !source.StartsWith("facility:")) return false;
            var parts = source.Split(':');
            if (parts.Length != 4) return false;
            facility = parts[1];
            return int.TryParse(parts[2], out level) && int.TryParse(parts[3], out index);
        }

        /// <summary>
        /// facilities.json에서 시설 facility의 같은 종류·같은 자리 가구를 모든 레벨에서 (nx, ny)로 옮긴다.
        /// 시설은 한 줄에 하나(`"id": "시설"`이 든 줄)다. 바꾼 개수를 돌려준다(0이면 못 찾음).
        /// </summary>
        public static int MoveFacilityFurniture(ref string json, string facility, string type, int ox, int oy, int nx, int ny)
        {
            var lines = json.Split('\n');
            var idPattern = new Regex("\"id\"\\s*:\\s*\"" + Regex.Escape(facility) + "\"");
            var item = new Regex("(\\{\\s*\"type\"\\s*:\\s*\"" + Regex.Escape(type) + "\"\\s*,\\s*\"pos\"\\s*:\\s*\\[)\\s*" + ox + "\\s*,\\s*" + oy + "\\s*(\\])");
            int count = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                if (!idPattern.IsMatch(lines[i])) continue;
                lines[i] = item.Replace(lines[i], m => { count++; return m.Groups[1].Value + nx + ", " + ny + m.Groups[2].Value; });
                break;
            }
            if (count > 0) json = string.Join("\n", lines);
            return count;
        }

        /// <summary>
        /// view3d.json의 키·값 목록(listName: [{"key": .., "value": ..}])에서 key의 값을 바꾼다. 없으면 목록 맨 앞에 넣는다.
        /// 목록이 없으면 false.
        /// </summary>
        public static bool SetKeyValue(ref string json, string listName, string key, float value)
        {
            string v = value.ToString("0.###", CultureInfo.InvariantCulture);
            var list = new Regex("\"" + Regex.Escape(listName) + "\"\\s*:\\s*\\[");
            var lm = list.Match(json);
            if (!lm.Success) return false;
            int start = lm.Index + lm.Length;
            int end = MatchingBracket(json, start - 1);
            if (end < 0) return false;
            var entry = new Regex("(\"key\"\\s*:\\s*\"" + Regex.Escape(key) + "\"\\s*,\\s*\"value\"\\s*:\\s*)(-?[0-9.]+)");
            var section = json.Substring(start, end - start);
            var em = entry.Match(section);
            if (em.Success)
            {
                int at = start + em.Groups[2].Index;
                json = json.Substring(0, at) + v + json.Substring(at + em.Groups[2].Length);
                return true;
            }
            json = json.Substring(0, start) + "\n    {\n      \"key\": \"" + key + "\",\n      \"value\": " + v + "\n    }," + json.Substring(start);
            return true;
        }

        /// <summary>view3d.json 키·값 목록에서 key의 값. 없으면 fallback.</summary>
        public static float GetKeyValue(string json, string listName, string key, float fallback)
        {
            var lm = new Regex("\"" + Regex.Escape(listName) + "\"\\s*:\\s*\\[").Match(json);
            if (!lm.Success) return fallback;
            int start = lm.Index + lm.Length, end = MatchingBracket(json, start - 1);
            if (end < 0) return fallback;
            var em = new Regex("\"key\"\\s*:\\s*\"" + Regex.Escape(key) + "\"\\s*,\\s*\"value\"\\s*:\\s*(-?[0-9.]+)").Match(json.Substring(start, end - start));
            return em.Success && float.TryParse(em.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var f) ? f : fallback;
        }

        static int MatchingBracket(string s, int open)
        {
            int depth = 0;
            bool str = false;
            for (int i = open; i < s.Length; i++)
            {
                char c = s[i];
                if (str) { if (c == '\\') i++; else if (c == '"') str = false; continue; }
                if (c == '"') str = true;
                else if (c == '[') depth++;
                else if (c == ']' && --depth == 0) return i;
            }
            return -1;
        }
    }
}
