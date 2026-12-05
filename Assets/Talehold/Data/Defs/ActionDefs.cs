using System.Collections.Generic;

namespace Talehold.Data
{
    // 행동 정의 (docs/spec/04-ai-behavior.md 4.6, 4.7, 4.13). 선택 로직은 데이터, 실행 로직은 코드.

    public static class ActionCategories
    {
        public const string Life = "life";
        public const string Breakdown = "breakdown";
        public const string Battle = "battle";
        /// <summary>이야기 장면 (17.13): 점수 경쟁 없이 스토리렛이 배역에게 잠깐 시키는 행동.</summary>
        public const string Scene = "scene";

        public static readonly IReadOnlyList<string> All = new[] { Life, Breakdown, Battle, Scene };
    }

    public static class TargetSelectors
    {
        public const string Social = "social";
        /// <summary>도움이 필요한 부상자 (04 4.6 단계 9a, L8 돕기).</summary>
        public const string Help = "help";
        /// <summary>가까이 있는 가장 싫은 사람 (04 4.6 단계 9a, X3 폭발).</summary>
        public const string Outburst = "outburst";
        /// <summary>그 행동에 가산을 주는 가장 강한 동기의 대상 (04 4.6 L13·L15, 단계 12).</summary>
        public const string Motive = "motive";
        /// <summary>치료할 환자: 빈사 또는 의무실에서 기다리는 미치료 부상자 (04 4.6 단계 9b, L10).</summary>
        public const string Patient = "patient";

        public static readonly IReadOnlyList<string> All = new[] { Social, Help, Outburst, Motive, Patient };
    }

    public static class ActionTargets
    {
        public const string Resident = "resident";
        public const string Ally = "ally";
        public const string Enemy = "enemy";

        public static readonly IReadOnlyList<string> All = new[] { Resident, Ally, Enemy };
    }

    /// <summary>실행 종류 (04 4.13 exec).</summary>
    public static class ExecKinds
    {
        public const string Stay = "stay";
        public const string Timed = "timed";
        public const string Wander = "wander";
        /// <summary>대상에게 가서 상호작용 (05 5.3 구현 규칙). 시간은 상호작용이 정한다.</summary>
        public const string Interact = "interact";
        /// <summary>대상 곁(targets.followDistance)으로 가서 durationMinutes 동안 머문다. 대상이 멀어지면 따라간다 (L13 찾아가기).</summary>
        public const string Follow = "follow";
        /// <summary>환자 곁으로 가서 치료 시간(03 3.9) 동안 치료한다 (L10, 04 단계 9b).</summary>
        public const string Treat = "treat";
        /// <summary>더미에서 짐을 집어 내려놓는 곳으로 나른다 (L16, 20.4 2단계). 시간은 걸음이 정한다.</summary>
        public const string Haul = "haul";
        /// <summary>성문(성문 구역의 fallback 칸)까지 걸어가 요새를 떠난다 (X4 탈영, 04 단계 9c). 시간은 걸음이 정한다.</summary>
        public const string Desert = "desert";

        public static readonly IReadOnlyList<string> All = new[] { Stay, Timed, Wander, Interact, Follow, Treat, Haul, Desert };
    }

    /// <summary>전투 행동의 실행 종류 (04 4.7 구현 규칙). 행동 ID가 아니라 이 값으로 실행을 나눈다.</summary>
    public static class BattleExecKinds
    {
        public const string Hold = "hold";
        public const string Engage = "engage";
        public const string Rescue = "rescue";
        public const string Approach = "approach";
        public const string Retreat = "retreat";
        public const string Flee = "flee";
        public const string Charge = "charge";
        public const string Freeze = "freeze";
        public const string MoveZone = "moveZone";

        public static readonly IReadOnlyList<string> All = new[] { Hold, Engage, Rescue, Approach, Retreat, Flee, Charge, Freeze, MoveZone };
    }

    /// <summary>exec.place의 특별한 값. 그 밖의 값은 시설 ID(맵 workplaces 키).</summary>
    public static class ExecPlaces
    {
        public const string Here = "here";
        public const string Workplace = "workplace";
        /// <summary>행동 대상(동기의 대상)의 직무 작업장. 없으면 제자리 (L15 추모: 고인이 일하던 곳).</summary>
        public const string SubjectWorkplace = "subjectWorkplace";
        /// <summary>
        /// 그 사람이 참석자인 Gathering·Held 성주의 자리의 장소 시설 (24.4, 04 S18). 자리는 자리 진행이 막힌 자리에서 쥐어 준다.
        /// 끝도 자리 진행이 정하므로 restore를 쓸 수 있다.
        /// </summary>
        public const string Occasion = "occasion";
    }

    /// <summary>Sim의 Activity 열거형 이름과 같다(테스트가 일치를 확인한다).</summary>
    public static class ActivityIds
    {
        public static readonly IReadOnlyList<string> All = new[] { "Idle", "Working", "Training", "Eating", "Resting", "Socializing", "Sleeping", "Battle", "Vending", "Shopping" };
    }

    public sealed class ExecDef
    {
        public string FarmTask { get; set; }
        public string Kind { get; set; }
        /// <summary>스트레스를 덜 때 남길 사실 문구 키. 없으면 장소 문구(log.action.StressRelieved). 있으면 마음의 짐을 문구와 원인으로 쓴다 (17.2 N1).</summary>
        public string ReliefKey { get; set; }
        /// <summary>완료 때 행동 대상에 대한 동기 강도를 줄인다: 동기 ID → 양 (L15 추모: 슬픔 −5).</summary>
        public Dictionary<string, float> MotiveRelief { get; set; } = new Dictionary<string, float>();
        /// <summary>interact에서 종류 추첨 없이 할 상호작용 ID (04 4.6 단계 9a, 05 5.3 정해진 상호작용).</summary>
        public string Interaction { get; set; }
        /// <summary>follow를 마칠 때 대상과 할 상호작용 ID (L13 찾아가기 → 위로, 2026-11-30). 조건·쿨다운이 맞을 때만.</summary>
        public string FinishInteraction { get; set; }
        public string Place { get; set; } = ExecPlaces.Here;
        public string Activity { get; set; } = "Idle";
        public int DurationMinutes { get; set; }
        public int Radius { get; set; }
        /// <summary>완료할 때 채우는 욕구 (욕구 ID → 양).</summary>
        public Dictionary<string, float> Restore { get; set; } = new Dictionary<string, float>();
        /// <summary>완료할 때의 소비 (13.7). "meal"이면 식사 방법 순서로 먹고, 굶으면 restore를 적용하지 않는다.</summary>
        public string Consume { get; set; }
        /// <summary>완료할 때 줄이는 스트레스 (16.5 단계 8, 사당 기도). 사실을 남기고 그 사실을 원인으로 바꾼다.</summary>
        public float StressRelief { get; set; }
        /// <summary>직무에 침상 시설(jobs.json beds)이 있고 지어져 빈 자리가 있으면 place 대신 그곳으로 간다 (16.5 단계 8c).</summary>
        public bool JobBeds { get; set; }
        /// <summary>수행하려면 손에 들 도구(가구 holds의 item). 시작할 때 남은 걸이에 들러 꺼낸다 (20.3 1b단계).</summary>
        public string Tool { get; set; }
        /// <summary>도구를 빌릴 수 있을 때까지 도착지에서 대기한다.</summary>
        public bool RequireTool { get; set; }
        /// <summary>오늘 좌판 주인이면 자기 노점의 이 활동 자리로 간다 (13.6 장터 단계 15, L17 좌판 서기).</summary>
        public bool OwnStall { get; set; }
        /// <summary>완료할 때 가공 직무의 재료를 stalls.shopInputHours시간치 산다 (13.6 장보기 단계 15, L18 재료 장보기).</summary>
        public bool BuyInput { get; set; }
        /// <summary>쓸 식사 방법이 날식량이고 이 장소에 이 활동의 빈 자리가 있으면 place 대신 그곳에서 먹는다 (13.6 장보기 단계 15).</summary>
        public string RawMealPlace { get; set; }
        /// <summary>
        /// 끝날 때 이 식사 방법(economy.json mealMethods의 method)과 같은 질로 센다: 그 방법의 기분 요인을 붙인다.
        /// 재고·지갑은 쓰지 않는다(성주의 식탁 S18, 13.7·24.5).
        /// </summary>
        public string MealAs { get; set; }
    }

    public static class ExecConsumes
    {
        public const string Meal = "meal";
    }

    /// <summary>곡선 ID (04 4.5).</summary>
    public static class CurveIds
    {
        public const string Linear = "linear";
        public const string Quadratic = "quadratic";
        public const string Sqrt = "sqrt";
        public const string Inverse = "inverse";
        public const string Step = "step";
        public const string Logistic = "logistic";
        public const string Range = "range";

        public static readonly IReadOnlyList<string> All = new[] { Linear, Quadratic, Sqrt, Inverse, Step, Logistic, Range };
    }

    /// <summary>고려 요소 입력 이름 (04 4.4). 모두 0~1로 정규화된 값이다.</summary>
    public static class InputIds
    {
        public const string Interest = "self.interest";
        public const string Skill = "self.skill";

        /// <summary>arg가 필요한 입력. arg는 기술 ID 또는 ArgJob · ArgTraining.</summary>
        public static readonly IReadOnlyList<string> WithSkillArg = new[] { Interest, Skill };
        /// <summary>arg가 동기 ID인 입력: 그 동기의 가장 큰 강도/100 (04 4.15 단계 12).</summary>
        public const string Motive = "self.motive";
        public const string ArgJob = "job";
        public const string ArgTraining = "training";

        public static readonly IReadOnlyList<string> All = new[]
        {
            "self.need.hunger", "self.need.sleep", "self.need.recreation", "self.need.social",
            "self.fatigue", "self.hpRatio", "self.injury", "self.mood", "self.stress", "self.fear",
            "self.loyalty", "self.wallet", "self.arrears", Interest, Skill,
            "schedule.work", "schedule.train", "schedule.meal", "schedule.free", "schedule.sleep",
            "target.affinity", "target.trust", "target.respect", "target.danger", "target.stress",
            "target.mood", "target.injury", "target.threat", "target.score", "target.need",
            "distance", "zone.threat", "battle.momentum", "self.burden", Motive,
        };
    }

    /// <summary>기억 타입 (08 8.6 정식 ID 표). 코드의 enum과 같은 이름.</summary>
    /// <summary>관계 가산 축 (04 4.8).</summary>
    public static class RelationAxes
    {
        public static readonly IReadOnlyList<string> All = new[] { "affinity", "trust", "respect" };
    }

    public sealed class ConsiderationDef
    {
        public string Input { get; set; }
        public string Curve { get; set; }
        /// <summary>입력 인자. self.interest · self.skill의 기술 (기술 ID, job, training).</summary>
        public string Arg { get; set; }
        /// <summary>range 곡선의 최솟값.</summary>
        public float? Min { get; set; }
        /// <summary>step 곡선의 기준값.</summary>
        public float? Threshold { get; set; }
        /// <summary>logistic 곡선의 중심 m과 기울기 k.</summary>
        public float? Mid { get; set; }
        public float? Steepness { get; set; }
    }

    /// <summary>actions.json 항목. 특성 배수는 traits.json의 actionMultipliers에 있다.</summary>
    public sealed class ActionDef
    {
        public string Id { get; set; }
        public string Category { get; set; }
        /// <summary>후보 조건. 05 5.7 DSL 조건식. 모두 참이어야 후보.</summary>
        public List<string> Gate { get; set; } = new List<string>();

        /// <summary>Gate를 파싱한 식. 검증기가 로드 직후 채운다(파싱에 실패한 식이 있으면 비어 있다).</summary>
        [Newtonsoft.Json.JsonIgnore] public List<Dsl.DslExpr> ParsedGate { get; set; } = new List<Dsl.DslExpr>();
        public string Target { get; set; }
        public float Base { get; set; }
        public List<ConsiderationDef> Considerations { get; set; } = new List<ConsiderationDef>();
        public Dictionary<string, float> RelationBonus { get; set; } = new Dictionary<string, float>();
        /// <summary>기억 유형 → 가산 (× 기억 강도/100).</summary>
        public Dictionary<string, float> MemoryBonus { get; set; } = new Dictionary<string, float>();
        /// <summary>가치관 → 단계당 가산.</summary>
        public Dictionary<string, float> ValueBonus { get; set; } = new Dictionary<string, float>();
        /// <summary>최소 지속 시간(게임분). null이면 행동이 끝날 때까지.</summary>
        public int? MinCommitMinutes { get; set; }
        public string LabelKey { get; set; }
        /// <summary>대상 선택기 (04 4.8). 대상이 있는 행동은 선택기가 있어야 후보가 된다. 예: social.</summary>
        public string TargetSelector { get; set; }
        /// <summary>근무 시간에 골라도 태업이 아니다 (04 4.9: 치료받기·치료하기).</summary>
        public bool ShirkExempt { get; set; }

        /// <summary>의미 있는 결정의 중요도 (04 4.10). 0이면 결정 사실을 남기지 않는다.</summary>
        public int LogImportance { get; set; }

        /// <summary>실행 (04 4.13). 없으면 아직 실행이 없어 후보에서 빠진다.</summary>
        public ExecDef Exec { get; set; }
        /// <summary>전투 행동 실행 종류 (BattleExecKinds). 없으면 아직 실행이 없어 후보에서 빠진다(B3 능력·B10 구역 이동).</summary>
        public string BattleExec { get; set; }

        /// <summary>수행 중 동작 (09 9.18.3). View만 읽는다.</summary>
        public string Motion { get; set; }
        /// <summary>동작을 다른 정의에서 가져온다 (MotionSources). 있으면 Motion보다 먼저.</summary>
        public string MotionFrom { get; set; }
        /// <summary>가는 길 동작. 없으면 보통 걸음.</summary>
        public string MoveMotion { get; set; }
    }

    /// <summary>balance.json의 ai 블록 (04 4.2, 4.3, 4.11).</summary>
    /// <summary>대상 선택기 수치 (04 4.6 단계 9a, balance.ai.targets).</summary>
    public sealed class AiTargetsBalance
    {
        public float HelpRadius { get; set; } = 8f;
        public float HelpAffinityWeight { get; set; } = 0.5f;
        public float OutburstRadius { get; set; } = 4f;
        /// <summary>폭발 대상의 근거 (17.2 N2): 나→대상 호감이 이 값 이하이거나, 대상에 대한 아래 기억이 있어야 한다.</summary>
        public float OutburstBasisAffinity { get; set; } = -20f;
        public List<string> OutburstBasisMemories { get; set; } = new List<string>();
        /// <summary>동기 선택기: 이 강도 이상인 동기의 대상만 (04 4.6 L13 "강도 30 이상").</summary>
        public float MotiveActionMin { get; set; } = 30f;
        /// <summary>동기 선택기의 distance 입력 기준 거리.</summary>
        public float MotiveRange { get; set; } = 30f;
        /// <summary>찾아가기(follow)에서 머무는 거리.</summary>
        public float FollowDistance { get; set; } = 3f;
    }

    public sealed class AiBalance
    {
        public AiTargetsBalance Targets { get; set; } = new AiTargetsBalance();
        public float Momentum { get; set; } = 8f;
        /// <summary>노이즈는 ±이 값의 균등분포 (AI 스트림).</summary>
        public float NoiseAmplitude { get; set; } = 3f;
        /// <summary>입력 self.arrears = 밀린 급여 일수 / 이 값, 최대 1 (04 4.4).</summary>
        public float ArrearsInputDays { get; set; } = 7f;
        /// <summary>1·2위 차이가 이 값 미만이면 점수 비례로 고른다.</summary>
        public float NearTieMargin { get; set; } = 5f;
        public int ReevaluateMinutes { get; set; } = 30;
        public float ScoreMin { get; set; } = 0f;
        public float ScoreMax { get; set; } = 100f;
        public int TraceBufferSize { get; set; } = 20;

        /// <summary>요인 분해에서 고려 요소의 비교 기준 입력 ("평소였다면", 04 4.11).</summary>
        public float FactorReferenceInput { get; set; } = 0.5f;

        /// <summary>self.skill 입력 정규화: 기술 레벨 / 이 값 (04 4.4).</summary>
        public float SkillInputMax { get; set; } = 10f;
        /// <summary>self.interest 입력: [없음, 흥미, 열정] (04 4.4).</summary>
        public float[] InterestInputs { get; set; } = { 0f, 0.5f, 1f };
    }
}
