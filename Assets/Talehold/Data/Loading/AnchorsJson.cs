using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace Talehold.Data
{
    /// <summary>
    /// anchors/{원형}.json 쓰기 (09 9.18.11 구현 규칙 단계 ③). 사람이 읽고 비교하기 쉽게:
    /// 시트는 이름 순, 칸은 줄·칸 순, 한 칸 한 줄. JsonData로 다시 읽을 수 있다.
    /// </summary>
    public static class AnchorsJson
    {
        public static string Write(CharacterAnchorsDef def)
        {
            var sb = new StringBuilder();
            sb.Append("{\n");
            if (!string.IsNullOrEmpty(def.ToolSet)) sb.Append("  \"toolSet\": \"").Append(def.ToolSet).Append("\",\n");
            sb.Append("  \"sheets\": {");
            var sheets = def.Sheets.Where(s => s.Value.Count > 0).OrderBy(s => s.Key, StringComparer.Ordinal).ToList();
            for (int i = 0; i < sheets.Count; i++)
            {
                sb.Append(i == 0 ? "\n" : ",\n");
                sb.Append("    \"").Append(sheets[i].Key).Append("\": [\n");
                var cells = sheets[i].Value.OrderBy(a => a.Row).ThenBy(a => a.Col).ToList();
                for (int k = 0; k < cells.Count; k++)
                {
                    var a = cells[k];
                    sb.Append("      {\"row\": ").Append(a.Row).Append(", \"col\": ").Append(a.Col)
                      .Append(", \"hand\": [").Append(a.Hand[0]).Append(", ").Append(a.Hand[1]).Append(']')
                      .Append(", \"fist\": [").Append(string.Join(", ", a.Fist)).Append(']')
                      .Append(", \"angle\": ").Append(a.Angle)
                      .Append(", \"behind\": ").Append(a.Behind ? "true" : "false").Append('}');
                    sb.Append(k < cells.Count - 1 ? ",\n" : "\n");
                }
                sb.Append("    ]");
            }
            sb.Append(sheets.Count > 0 ? "\n  }\n" : "}\n");
            sb.Append("}\n");
            return sb.ToString();
        }

        /// <summary>손 점 둘레 size×size 주먹 영역(칸 안으로 자름).</summary>
        public static int[] FistAround(int x, int y, int cellW, int cellH, int size = 6)
        {
            int half = size / 2;
            int x0 = Math.Max(0, Math.Min(cellW - 1, x - half)), y0 = Math.Max(0, Math.Min(cellH - 1, y - half));
            int x1 = Math.Min(cellW, x - half + size), y1 = Math.Min(cellH, y - half + size);
            return new[] { x0, y0, Math.Max(1, x1 - x0), Math.Max(1, y1 - y0) };
        }

        /// <summary>칸의 기준점을 넣거나 바꾼다. 같은 칸이 있으면 바꾼다.</summary>
        public static void Set(CharacterAnchorsDef def, string sheet, AnchorDef anchor)
        {
            if (!def.Sheets.TryGetValue(sheet, out var list)) def.Sheets[sheet] = list = new List<AnchorDef>();
            list.RemoveAll(a => a.Row == anchor.Row && a.Col == anchor.Col);
            list.Add(anchor);
        }

        public static void Remove(CharacterAnchorsDef def, string sheet, int row, int col)
        {
            if (def.Sheets.TryGetValue(sheet, out var list)) list.RemoveAll(a => a.Row == row && a.Col == col);
        }
    }
}
