using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>도구·무기 각도 그림 하나 (09 9.18.11).</summary>
    public sealed class ToolAngleDef
    {
        /// <summary>Resources/Pixel2D/Tools 안의 그림 이름.</summary>
        public string Sprite { get; set; }
        /// <summary>그림 안의 쥐는 점 [x, y] (왼쪽 위 원점, px).</summary>
        public int[] Grip { get; set; }
    }

    /// <summary>손에 얹는 도구·무기 (09 9.18.11). 무기는 무기 ID와 같은 ID.</summary>
    public sealed class ToolDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>기준 키 인물용 길이(px).</summary>
        public int Length { get; set; }
        /// <summary>각도 0 위 · 1 앞 · 2 앞 아래 45°. 그림이 아직 없으면 빈 목록.</summary>
        public List<ToolAngleDef> Angles { get; set; } = new List<ToolAngleDef>();
    }

    /// <summary>tools.json 루트.</summary>
    public sealed class ToolsDef
    {
        /// <summary>도구 길이의 기준이 되는 인물 키(px).</summary>
        public int ReferenceHeight { get; set; } = 43;
        public List<ToolDef> Tools { get; set; } = new List<ToolDef>();

        public ToolDef Tool(string id) => id == null ? null : Tools.Find(t => t.Id == id);
    }

    /// <summary>동작의 tool 특별 값.</summary>
    public static class ToolSlots
    {
        /// <summary>그 주민이 지금 든 무기.</summary>
        public const string Weapon = "weapon";
    }

    /// <summary>무기를 쓰는 동사 (09 9.18.11).</summary>
    public static class WeaponVerbs
    {
        public const string Swing = "swing";
        public const string Thrust = "thrust";
        public const string Shoot = "shoot";
        public static readonly IReadOnlyList<string> All = new[] { Swing, Thrust, Shoot };
    }

    /// <summary>시트 한 칸의 손 기준점 (09 9.18.11).</summary>
    public sealed class AnchorDef
    {
        public int Row { get; set; }
        public int Col { get; set; }
        /// <summary>칸 안의 손 점 [x, y].</summary>
        public int[] Hand { get; set; }
        /// <summary>도구 위에 다시 그릴 주먹 영역 [x, y, w, h].</summary>
        public int[] Fist { get; set; }
        /// <summary>도구 각도 0·1·2.</summary>
        public int Angle { get; set; }
        /// <summary>도구를 몸 뒤에 그린다(뒷모습).</summary>
        public bool Behind { get; set; }
    }

    /// <summary>anchors/{원형 ID}.json: 시트 ID → 손을 쓰는 칸들.</summary>
    public sealed class CharacterAnchorsDef
    {
        /// <summary>파일 이름에서 정한다.</summary>
        [Newtonsoft.Json.JsonIgnore] public string Id { get; set; }
        /// <summary>도구 그림 사본 접미사(작은 인물용, 예: "child" → hammer_a0_child). 없으면 기본 그림.</summary>
        public string ToolSet { get; set; }
        public Dictionary<string, List<AnchorDef>> Sheets { get; set; } = new Dictionary<string, List<AnchorDef>>();

        public AnchorDef At(string sheet, int row, int col)
        {
            if (sheet == null || !Sheets.TryGetValue(sheet, out var list)) return null;
            foreach (var a in list) if (a.Row == row && a.Col == col) return a;
            return null;
        }
    }
}
