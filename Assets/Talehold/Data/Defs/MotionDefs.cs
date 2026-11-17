using System.Collections.Generic;

namespace Talehold.Data
{
    // 주민 동작 (docs/spec/09-art-audio.md 9.18). View만 읽는다. Sim은 동작을 모른다.

    public static class MotionHolds
    {
        public const string None = "none";
        public const string Tool = "tool";
        public const string Weapon = "weapon";

        public static readonly IReadOnlyList<string> All = new[] { None, Tool, Weapon };
    }

    /// <summary>actions.json motionFrom: 동작을 행동이 아니라 다른 정의에서 가져온다.</summary>
    public static class MotionSources
    {
        /// <summary>직무의 workMotion.</summary>
        public const string Job = "job";
        /// <summary>훈련 기술의 trainMotion.</summary>
        public const string TrainSkill = "trainSkill";

        public static readonly IReadOnlyList<string> All = new[] { Job, TrainSkill };
    }

    public sealed class MotionCellDef
    {
        public int Row { get; set; }
        public int Col { get; set; }
    }

    public sealed class MotionSheetDef
    {
        /// <summary>파일 이름 꼬리: Characters/{id}/{id}{suffix}.png</summary>
        public string Suffix { get; set; }
        public int Rows { get; set; }
    }

    public sealed class MotionDef
    {
        public string Id { get; set; }
        public string Sheet { get; set; }
        /// <summary>앞 3/4 줄의 첫 칸.</summary>
        public MotionCellDef Front { get; set; }
        /// <summary>뒤 3/4 줄의 첫 칸. 없으면 앞 줄을 쓴다.</summary>
        public MotionCellDef Back { get; set; }
        public int Frames { get; set; }
        public float Fps { get; set; }
        public bool Loop { get; set; } = true;
        /// <summary>1회 동작에서 맞는 칸(0부터). 없으면 −1.</summary>
        public int HitFrame { get; set; } = -1;
        public string Holds { get; set; } = MotionHolds.None;
        /// <summary>손에 얹는 도구 ID, 또는 "weapon"(든 무기). 없으면 얹지 않는다 (09 9.18.11).</summary>
        public string Tool { get; set; }
        public string Fallback { get; set; }
        /// <summary>그림 없이 이 동작의 칸을 쓴다(run·tremble).</summary>
        public string Like { get; set; }
        public float FpsMul { get; set; } = 1f;
        /// <summary>좌우 흔들림(렌더 칸).</summary>
        public float Jitter { get; set; }
    }

    public sealed class MotionDefaultsDef
    {
        public string Idle { get; set; } = "idle";
        public string Walk { get; set; } = "walk";
        public string InjuredWalk { get; set; } = "limp";
        public string Down { get; set; } = "fall";
        /// <summary>쓰러지기가 끝난 뒤 누운 자세.</summary>
        public string Lying { get; set; } = "lie";
        public string Hurt { get; set; } = "hurt";
    }

    /// <summary>motions.json forced의 키 (04 4.6.1 M1·M2).</summary>
    public static class ForcedMotionKeys
    {
        public const string Muster = "muster";
        public const string Evacuate = "evacuate";

        public static readonly IReadOnlyList<string> All = new[] { Muster, Evacuate };
    }

    public sealed class ForcedMotionDef
    {
        public string Move { get; set; }
        public string Stay { get; set; }
    }

    /// <summary>motions.json 전체.</summary>
    public sealed class MotionsDef
    {
        public Dictionary<string, MotionSheetDef> Sheets { get; set; } = new Dictionary<string, MotionSheetDef>();
        public MotionDefaultsDef Defaults { get; set; } = new MotionDefaultsDef();
        /// <summary>이 부상 단계(경상 1) 이상이면 걸음이 Defaults.InjuredWalk.</summary>
        public int InjuredWalkFrom { get; set; } = 1;
        /// <summary>강제 행동 → 가는 길·도착 동작 (04 4.6.1).</summary>
        public Dictionary<string, ForcedMotionDef> Forced { get; set; } = new Dictionary<string, ForcedMotionDef>();
        /// <summary>감정 ID(03 3.9) → 대기 동작.</summary>
        public Dictionary<string, string> EmotionIdles { get; set; } = new Dictionary<string, string>();
        public List<MotionDef> Motions { get; set; } = new List<MotionDef>();

        public MotionDef Motion(string id)
        {
            if (id == null) return null;
            for (int i = 0; i < Motions.Count; i++) if (Motions[i].Id == id) return Motions[i];
            return null;
        }
    }
}
