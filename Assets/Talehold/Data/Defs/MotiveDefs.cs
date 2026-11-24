using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>동기 정의 (04 4.15, motives.json). 효과는 데이터 필드로만 낸다(동기 ID로 분기하지 않는다).</summary>
    public sealed class MotiveDef
    {
        public string Id { get; set; }
        /// <summary>대상 종류: resident(사람) · none(대상 없음).</summary>
        public string Subject { get; set; } = MotiveSubjects.Resident;
        public string Name { get; set; }
        /// <summary>[왜?]·의도 표시 문구 키 ("{0}이(가) 걱정돼서").</summary>
        public string ReasonKey { get; set; }
        public float DecayPerDay { get; set; }
        public List<MotiveSourceDef> Sources { get; set; } = new List<MotiveSourceDef>();
        public MotiveResolveDef Resolve { get; set; } = new MotiveResolveDef();
        public List<MotiveEscalateDef> Escalate { get; set; } = new List<MotiveEscalateDef>();
        /// <summary>행동 가산 (04 4.8 동기 가산): 행동 ID → 점수, 강도/100만큼.</summary>
        public Dictionary<string, float> ActionBonus { get; set; } = new Dictionary<string, float>();
        /// <summary>대상 기울기: 사교 대상 점수·자리 점수에 대상 쪽으로 (+ 다가감, − 피함), 강도/100만큼.</summary>
        public float TargetBias { get; set; }
        /// <summary>그 사람과의 대화 종류 경향 배수 (05 5.3 동기 배수).</summary>
        public Dictionary<string, float> InteractionTendency { get; set; } = new Dictionary<string, float>();
        /// <summary>이 기억을 새로 얻으면 강도가 그만큼 준다 (슬픔 ← 위로받음).</summary>
        public Dictionary<string, float> Relief { get; set; } = new Dictionary<string, float>();
    }

    /// <summary>
    /// 동기가 생기는 계기: 사실(fact = 사실 SubType) 또는 기억(memory = 기억 종류) 중 하나.
    /// 사실이면 who(동기를 갖는 사람)·subject(대상)를 사실의 배우에서 고른다. 기억이면 기억을 가진 사람이 갖고 대상은 기억의 대상.
    /// </summary>
    public sealed class MotiveSourceDef
    {
        public string Fact { get; set; }
        public string Memory { get; set; }
        /// <summary>actor(배우 0) · target(배우 1) · both(두 배우가 서로) · friendsOfActor(배우 0의 친구 이상).</summary>
        public string Who { get; set; } = MotiveWho.Actor;
        /// <summary>actor · target · other(both에서 상대). 대상 없는 동기는 무시.</summary>
        public string SubjectOf { get; set; } = MotiveWho.Actor;
        public float Intensity { get; set; }
    }

    /// <summary>풀림 조건 (04 4.15). 여러 개면 하나라도 참이면 풀린다.</summary>
    public sealed class MotiveResolveDef
    {
        /// <summary>나→대상 호감이 이 값 이상 (정시 판정).</summary>
        public float? AffinityAtLeast { get; set; }
        /// <summary>대상이 다치지 않았다 (정시 판정).</summary>
        public bool SubjectHealthy { get; set; }
        /// <summary>SubjectHealthy와 함께: 대상 스트레스도 이 값 미만이어야 풀린다 (걱정 ← 친구의 한계).</summary>
        public float? SubjectStressBelow { get; set; }
        /// <summary>대상에 대한 이 기억을 새로 얻으면 (대상 없는 동기는 아무 대상).</summary>
        public List<string> Memories { get; set; } = new List<string>();
        /// <summary>내가 배우 0인 이 사실이 기록되면.</summary>
        public List<string> Facts { get; set; } = new List<string>();
    }

    /// <summary>바뀜 (04 4.15): 대상에게 이 사실이 생기면 다른 동기로 바뀐다(강도는 더 큰 쪽).</summary>
    public sealed class MotiveEscalateDef
    {
        public string Fact { get; set; }
        public string Becomes { get; set; }
    }

    public static class MotiveSubjects
    {
        public const string Resident = "resident";
        public const string None = "none";
        public static readonly IReadOnlyList<string> All = new[] { Resident, None };
    }

    public static class MotiveWho
    {
        public const string Actor = "actor";
        public const string Target = "target";
        public const string Both = "both";
        public const string Other = "other";
        public const string FriendsOfActor = "friendsOfActor";
        /// <summary>배우 0과 작업장이 같은 Active 동료 (태업한 동료에게 앙금, 17.3 마음 사다리).</summary>
        public const string CoworkersOfActor = "coworkersOfActor";
        public static readonly IReadOnlyList<string> WhoAll = new[] { Actor, Target, Both, FriendsOfActor, CoworkersOfActor };
        public static readonly IReadOnlyList<string> SubjectAll = new[] { Actor, Target, Other };
    }

    /// <summary>balance.json의 motives 블록 (04 4.15 규칙).</summary>
    public sealed class MotivesBalance
    {
        public int MaxPerCharacter { get; set; } = 3;
        /// <summary>강도가 이 값 이상으로 생기거나 넘으면 MotiveFormed 사실.</summary>
        public float FormedFactAt { get; set; } = 40f;
        public int FormedImportance { get; set; } = 2;
        public int ResolvedImportance { get; set; } = 3;
        public float MaxIntensity { get; set; } = 100f;
        public List<string> FriendLabels { get; set; } = new List<string>();
    }
}
