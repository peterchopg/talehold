using System;
using System.Collections.Generic;
using Talehold.Data;
using Talehold.Sim.Core;

namespace Talehold.Sim.Characters
{
    // 캐릭터 데이터 모델 (docs/spec/03-characters.md 3.3). 이번 단계는 생성에 필요한 부분만 둔다.
    // 욕구·기분·기억·관계·경제 상태는 각 시스템을 구현할 때 추가한다.

    public enum StatId { Str = 0, Agi = 1, Int = 2, Wil = 3, Cha = 4, Dex = 5 }

    public enum InterestLevel { None = 0, Interest = 1, Passion = 2 }

    public enum PotentialGrade { Normal = 0, Gifted = 1, Exceptional = 2 }

    public enum CharacterStatus { Active, Away, Dead, Deserted, Exiled }

    /// <summary>손에 든 도구 (20.3 1b단계): 도구 종류와 꺼낸 걸이 가구 칸.</summary>
    public sealed class ToolHold
    {
        public string Item { get; }
        public Tile Rack { get; }
        public ToolHold(string item, Tile rack) { Item = item; Rack = rack; }
    }

    /// <summary>
    /// 지금 하는 일의 종류. 욕구·피로 변화가 이것으로 정해진다 (03 3.9).
    /// 행동 시스템(04)이 행동을 시작할 때 설정한다.
    /// </summary>
    /// <summary>부상 정도 (03 3.9). 순서가 곧 심각도.</summary>
    public enum InjuryLevel { None = 0, Light = 1, Severe = 2, Dying = 3 }

    public enum Activity { Idle, Working, Training, Eating, Resting, Socializing, Sleeping, Battle, Vending, Shopping }

    /// <summary>능력치 6개 묶음. 순서는 08 8.6 정식 ID 표(str, agi, int, wil, cha, dex).</summary>
    public sealed class StatBlock
    {
        public const int Count = 6;

        readonly int[] _values = new int[Count];

        public int this[StatId stat]
        {
            get => _values[(int)stat];
            set => _values[(int)stat] = value;
        }

        public int Total
        {
            get
            {
                int sum = 0;
                foreach (var v in _values) sum += v;
                return sum;
            }
        }

        public StatBlock Clone()
        {
            var copy = new StatBlock();
            Array.Copy(_values, copy._values, Count);
            return copy;
        }

        public static StatId Parse(string id)
        {
            for (int i = 0; i < FixedIds.Stats.Count; i++)
                if (FixedIds.Stats[i] == id) return (StatId)i;
            throw new ArgumentException($"Unknown stat id '{id}'", nameof(id));
        }

        public static string IdOf(StatId stat) => FixedIds.Stats[(int)stat];
    }

    public sealed class SkillState
    {
        public string Id { get; }
        public int Level { get; set; }
        public float Xp { get; set; }
        public InterestLevel Interest { get; set; }

        public SkillState(string id, int level)
        {
            Id = id;
            Level = level;
        }
    }

    /// <summary>영웅의 순간 기록: 시각·분야·사실 (03 3.13 구현 규칙).</summary>
    public sealed class HeroicMomentRecord
    {
        public long Tick { get; }
        public string Field { get; }
        public EntryId Fact { get; }

        public HeroicMomentRecord(long tick, string field, EntryId fact)
        {
            Tick = tick;
            Field = field;
            Fact = fact;
        }
    }

    public sealed class Character
    {
        public CharacterId Id { get; }
        public string ArchetypeId { get; }
        public string Name { get; }
        public string RaceId { get; }
        public string AgeId { get; }
        public string GenderId { get; }

        public StatBlock Stats { get; } = new StatBlock();
        /// <summary>잠재 능력치. 숨김 값 (03 3.7).</summary>
        public StatBlock PotentialStats { get; } = new StatBlock();
        public PotentialGrade Potential { get; set; }

        /// <summary>skills.json 순서.</summary>
        public List<SkillState> Skills { get; } = new List<SkillState>();

        /// <summary>첫 번째가 핵심 특성.</summary>
        public List<string> Traits { get; } = new List<string>();

        /// <summary>가치관 0~3. FixedIds.Values 순서.</summary>
        public int[] Values { get; } = new int[FixedIds.Values.Count];

        /// <summary>충성 0~100. 출처 추적 값: 사실 ID를 받는 API로만 바꾼다 (12.6).</summary>
        public Log.TrackedValue LoyaltyTrack { get; }
        public float Loyalty => LoyaltyTrack.Value;

        public string JobId { get; set; }

        /// <summary>훈련 방침 (SetTraining, 02 2.4). null이면 훈련 칸이 없다.</summary>
        public string TrainingSkill { get; set; }

        /// <summary>손에 든 도구와 꺼낸 걸이 칸 (20.3 1b단계). 없으면 null.</summary>
        public ToolHold Tool { get; set; }

        /// <summary>손에 든 짐 (20.4 2단계). 없으면 null.</summary>
        public Economy.Cargo Carrying { get; set; }

        public CharacterStatus Status { get; set; } = CharacterStatus.Active;

        // ---- 상태 (03 3.9) ----

        public const float NeedMax = 100f;

        /// <summary>욕구 0~100, 높을수록 충족. NeedIds.All 순서.</summary>
        public float[] Needs { get; } = { NeedMax, NeedMax, NeedMax, NeedMax };

        /// <summary>피로 0~100.</summary>
        public float Fatigue { get; set; }

        public Activity Activity { get; set; } = Activity.Idle;

        public MoodFactorList MoodFactors { get; } = new MoodFactorList();

        /// <summary>기분 요인 합 (-100~100). 상태 시스템이 매 틱 갱신한다.</summary>
        public int Mood { get; set; }

        /// <summary>스트레스 0~100. 출처 추적 값 (12.6).</summary>
        public Log.TrackedValue StressTrack { get; }
        public float Stress => StressTrack.Value;

        /// <summary>장부 종류(Log.LedgerKind)로 추적 값을 찾는다. 없으면 null.</summary>
        public Log.TrackedValue Tracked(int ledgerKind)
        {
            switch (ledgerKind)
            {
                case Log.LedgerKind.Loyalty: return LoyaltyTrack;
                case Log.LedgerKind.Stress: return StressTrack;
                case Log.LedgerKind.Fame: return FameTrack;
                default: return null;
            }
        }

        // ---- 위치 (08 8.4) ----

        /// <summary>지금 서 있는 칸. 이동 중이면 떠나 온 칸.</summary>
        public Tile Position { get; set; }

        public Fortress.MoveState Move { get; } = new Fortress.MoveState();

        // ---- 경제 (13) ----

        /// <summary>개인 지갑 (은화). 이동은 Economy.Silver를 거친다.</summary>
        public Economy.Account Wallet { get; } = new Economy.Account("wallet");

        /// <summary>기억 (03 3.12).</summary>
        public MemoryList Memories { get; } = new MemoryList();
        /// <summary>동기 (04 4.15): 강도 순 최대 3개.</summary>
        public MotiveList Motives { get; } = new MotiveList();

        /// <summary>부상 (06 6.11 구현 규칙). 빈사면 InjuryUntil이 치료 시한, 그 밖은 회복 시각.</summary>
        public InjuryLevel Injury { get; internal set; }
        public long InjuryUntil { get; internal set; }
        /// <summary>지금 부상의 사실과 치료 (03 3.9, 04 단계 9b). 중상: InjuryCheckAt = 다음 사망 판정(미치료 매일·치료 뒤 고비).</summary>
        public Core.EntryId InjuryFact { get; internal set; }
        public bool InjuryTreated { get; internal set; }
        public Core.EntryId TreatedFact { get; internal set; }
        public long InjuryCheckAt { get; internal set; }
        public int InjuryChecks { get; internal set; }
        public int TreatedSkill { get; internal set; }
        public bool ComplicationPending { get; internal set; }
        /// <summary>치료할 수 있는 사람이 마지막으로 알아챈 빈사 사실 (04 단계 9b 긴급 인터럽트, 새 빈사마다 한 번).</summary>
        public int PatientAlertSeen { get; internal set; }

        /// <summary>생산 진행도 (13.5). 근무 구간이 끝날 때 정수만큼 확정한다.</summary>
        public float ProductionProgress { get; internal set; }

        /// <summary>가공 직무가 이미 사 둔 재료 몫.</summary>
        public float InputCredit { get; internal set; }

        /// <summary>마지막으로 직무가 바뀐 틱 (13.4 적응·잦은 변경). 런 시작 직무는 −1.</summary>
        public long JobChangedTick { get; internal set; } = -1;
        /// <summary>직전 직무와 그 직무를 한 날수, 직무를 바꾼 사실 (04 4.9 직무 불만 "떼임"·출처).</summary>
        public string PreviousJobId { get; internal set; }
        public int PreviousJobDays { get; internal set; }
        public Core.EntryId JobChangeFact { get; internal set; }
        /// <summary>마지막으로 태업 사실을 남긴 날 (하루 한 번, 04 4.9). 없으면 −1.</summary>
        public int LastShirkDay { get; internal set; } = -1;
        /// <summary>성주가 직무 보드에서 승인할 수 있는 현재의 생활 직무 요청.</summary>
        public string RequestedJob { get; internal set; }
        public bool RequestsFoodAccess { get; internal set; }

        /// <summary>빈털터리 시작 사실 (13.11, 17.14). 없으면 빈털터리가 아니다.</summary>
        public Core.EntryId BrokeOnset { get; internal set; }
        public long BrokeSinceTick { get; internal set; } = -1;
        /// <summary>마지막으로 알린 때(시작 또는 N일째).</summary>
        public long BrokeNoticeTick { get; internal set; } = -1;
        /// <summary>먹을 방법이 다시 생긴 첫 틱. 끊기면 −1.</summary>
        public long BrokeRecoveredTick { get; internal set; } = -1;

        // ---- 행동 (04) ----

        /// <summary>진행 중인 행동. 결정 시스템이 시작하고 행동 진행 단계가 수행·완료한다.</summary>
        public AI.ActionState Action { get; set; }

        /// <summary>상호작용으로 묶여 있는 마지막 틱 (05 5.3). 이 시각 전에는 결정하지 않는다. −1이면 묶이지 않음.</summary>
        public long BusyUntilTick { get; internal set; } = -1;

        /// <summary>최근 DecisionTrace (04 4.11). 첫 결정 때 만든다.</summary>
        public AI.DecisionTraceBuffer Traces { get; set; }

        public float Need(string needId)
        {
            for (int i = 0; i < NeedIds.All.Count; i++)
                if (NeedIds.All[i] == needId) return Needs[i];
            throw new ArgumentException($"Unknown need id '{needId}'", nameof(needId));
        }

        /// <param name="log">장부 크기·규칙. 없으면 명세 기본값(LogBalance 기본).</param>
        public Character(CharacterId id, string archetypeId, string name, string raceId, string ageId,
            LogBalance log = null, string genderId = GenderIds.Unspecified)
        {
            Id = id;
            ArchetypeId = archetypeId;
            Name = name;
            RaceId = raceId;
            AgeId = ageId;
            GenderId = genderId ?? GenderIds.Unspecified;
            log = log ?? new LogBalance();
            LoyaltyTrack = new Log.TrackedValue(0f, 100f, log.LedgerSizes["loyalty"], log);
            StressTrack = new Log.TrackedValue(0f, 100f, log.LedgerSizes["stress"], log);
            FameTrack = new Log.TrackedValue(0f, float.MaxValue, log.LedgerSizes.TryGetValue("fame", out int fame) ? fame : log.LedgerSizes["loyalty"], log);
        }

        // ---- 명성과 영웅 (03 3.13) ----

        /// <summary>명성 0 이상. 출처 추적 값 (12.6).</summary>
        public Log.TrackedValue FameTrack { get; }
        public float Fame => FameTrack.Value;
        /// <summary>칭호를 받아 영웅이 되었는가.</summary>
        public bool IsHero { get; internal set; }
        /// <summary>마지막 영웅의 순간. 없으면 null.</summary>
        public HeroicMomentRecord LastMoment { get; internal set; }

        /// <summary>빈사로 쓰러질 때 본 주민들. 사망하면 WitnessedDeath, 치료되면 지운다 (06 6.11).</summary>
        public List<CharacterId> DownWitnesses { get; } = new List<CharacterId>();

        public string CoreTrait => Traits.Count > 0 ? Traits[0] : null;

        public bool HasTrait(string traitId) => Traits.Contains(traitId);

        /// <summary>특성 변화 규칙의 연속 일수 (03 3.10 구현 규칙). 규칙 ID → 일수, 0이면 없다.</summary>
        public SortedDictionary<string, int> TraitStreaks { get; } = new SortedDictionary<string, int>(StringComparer.Ordinal);

        /// <summary>규칙 ID → 그 규칙에 이미 쓴 증거 사실 ID (03 3.10 구현 규칙).</summary>
        public SortedDictionary<string, SortedSet<int>> TraitEvidenceUsed { get; } = new SortedDictionary<string, SortedSet<int>>(StringComparer.Ordinal);

        public SkillState Skill(string skillId)
        {
            foreach (var skill in Skills)
                if (skill.Id == skillId) return skill;
            return null;
        }

        public int ValueOf(string valueId)
        {
            for (int i = 0; i < FixedIds.Values.Count; i++)
                if (FixedIds.Values[i] == valueId) return Values[i];
            throw new ArgumentException($"Unknown value id '{valueId}'", nameof(valueId));
        }
    }
}
