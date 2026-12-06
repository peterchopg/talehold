using System.Collections.Generic;

namespace Talehold.Data
{
    /// <summary>
    /// 전역 튜닝값. StreamingAssets/Data/balance.json과 1:1 대응.
    /// </summary>
    public sealed class BalanceDef
    {
        /// <summary>1× 속도에서 게임 하루가 걸리는 실제 초. (docs/spec/02-game-structure.md 2.4)</summary>
        public float SecondsPerGameDay { get; set; } = 270f;

        /// <summary>배속 단계. 일시정지는 별도.</summary>
        public int[] SpeedMultipliers { get; set; } = { 1, 2, 4 };

        /// <summary>런 시작 시각(시).</summary>
        public int StartHour { get; set; } = 6;

        /// <summary>캐릭터 생성 규칙 (03 3.4, 3.7).</summary>
        public GenerationBalance Generation { get; set; } = new GenerationBalance();

        /// <summary>욕구·피로·기분·스트레스 (03 3.9).</summary>
        public StateBalance State { get; set; } = new StateBalance();

        /// <summary>생활 이동 (03 3.7, 08 8.4).</summary>
        public MovementBalance Movement { get; set; } = new MovementBalance();

        /// <summary>Utility AI 점수·선택 (04 4.2, 4.3).</summary>
        public AiBalance Ai { get; set; } = new AiBalance();

        /// <summary>관계 (05 5.1, 5.2).</summary>
        public RelationsBalance Relations { get; set; } = new RelationsBalance();

        /// <summary>상호작용 (05 5.3, 04 4.8).</summary>
        public InteractionsBalance Interactions { get; set; } = new InteractionsBalance();

        /// <summary>전투 시뮬레이션 (06 6.6).</summary>
        public BattleBalance Battle { get; set; } = new BattleBalance();

        /// <summary>성주 결정 (05 5.7, 03 3.11).</summary>
        public DecisionsBalance Decisions { get; set; } = new DecisionsBalance();

        /// <summary>명성 (03 3.13 구현 규칙).</summary>
        public FameBalance Fame { get; set; } = new FameBalance();

        /// <summary>스토리텔러 (05 5.7).</summary>
        public StorytellerBalance Storyteller { get; set; } = new StorytellerBalance();

        /// <summary>스토리렛 엔진 (05 5.7).</summary>
        public StoryletsBalance Storylets { get; set; } = new StoryletsBalance();

        /// <summary>기억 (03 3.12).</summary>
        public MemoryBalance Memory { get; set; } = new MemoryBalance();

        /// <summary>캐릭터 정보창 (07 7.8).</summary>
        public InfoBalance Info { get; set; } = new InfoBalance();

        /// <summary>초상화 목록 (07 7.3, 03 3.9).</summary>
        public PortraitsBalance Portraits { get; set; } = new PortraitsBalance();

        /// <summary>그림 에셋 전의 도형 아트 색·높이 (09 9.8 W6 프로그래머 아트).</summary>
        public PlaceholderArtBalance PlaceholderArt { get; set; } = new PlaceholderArtBalance();

        /// <summary>도트 3D 게임 화면 (09 9.17). enabled가 거짓이면 2D 화이트박스를 쓴다.</summary>
        public World3dBalance World3d { get; set; } = new World3dBalance();

        /// <summary>HUD 표시 구간 (07 7.3 W6 UI 2차).</summary>
        public HudBalance Hud { get; set; } = new HudBalance();

        /// <summary>알림 피드 (07 7.3, 7.7).</summary>
        public FeedBalance Feed { get; set; } = new FeedBalance();
        /// <summary>시작 화면 시간 (22.11).</summary>
        public FrontBalance Front { get; set; } = new FrontBalance();
        public SettingsBalance Settings { get; set; } = new SettingsBalance();

        /// <summary>말풍선 표시 (05 5.9).</summary>
        public BubblesBalance Bubbles { get; set; } = new BubblesBalance();

        /// <summary>대사 선택 (05 5.9).</summary>
        public LinesBalance Lines { get; set; } = new LinesBalance();

        /// <summary>수동 상호작용·협업 계수 (05 5.4).</summary>
        public PassiveBalance Passive { get; set; } = new PassiveBalance();
        /// <summary>기술 경험치 (03 3.8 구현 규칙 2026-12-01).</summary>
        public SkillGrowthBalance Skills { get; set; } = new SkillGrowthBalance();

        /// <summary>시설에서 함께 일하는 효과 (16.8).</summary>
        public FacilityBalance Facilities { get; set; } = new FacilityBalance();

        /// <summary>인과 기록 (12).</summary>
        public LogBalance Log { get; set; } = new LogBalance();
        /// <summary>사교적 자리 고르기·단골 자리 (15.3).</summary>
        public SeatsBalance Seats { get; set; } = new SeatsBalance();
        /// <summary>도구 꺼내기·돌려놓기 (20.3 1b단계).</summary>
        public ToolsBalance Tools { get; set; } = new ToolsBalance();
        /// <summary>수확 더미와 나르기 (20.4 2단계).</summary>
        public HaulBalance Haul { get; set; } = new HaulBalance();
        /// <summary>직무 불만과 생활 태업 (04 4.9 생활 명령, 단계 14a).</summary>
        public GrievanceBalance Grievance { get; set; } = new GrievanceBalance();
        /// <summary>치료 (03 3.9, 04 단계 9b).</summary>
        public TreatmentBalance Treatment { get; set; } = new TreatmentBalance();
        /// <summary>탈영 (03 3.17, 04 단계 9c).</summary>
        public DesertionBalance Desertion { get; set; } = new DesertionBalance();
        /// <summary>동기 (04 4.15).</summary>
        public MotivesBalance Motives { get; set; } = new MotivesBalance();
        /// <summary>성주의 짬 (24.3, 24.11).</summary>
        public LordBalance Lord { get; set; } = new LordBalance();
        /// <summary>헤드리스 측정 봇의 운영 방침 (08 8.9, 24.11). 게임 규칙이 아니다.</summary>
        public HeadlessBalance Headless { get; set; } = new HeadlessBalance();
        /// <summary>부름 "듣는다"의 근심 고르기 (24.6, 24.11 listen.*).</summary>
        public ListenBalance Listen { get; set; } = new ListenBalance();
    }

    /// <summary>balance.json의 listen 블록 (24.6 근심 고르기, 24.11). 근심 수는 갈래 효과식 revealConcerns(guest, n)의 n이 정한다.</summary>
    public sealed class ListenBalance
    {
        /// <summary>동기 근심의 점수 = 강도 × 이것.</summary>
        public float MotiveWeight { get; set; } = 0.2f;
        /// <summary>바라는 직무 근심의 점수.</summary>
        public float RequestWeight { get; set; } = 8f;
        /// <summary>근심 기분 요인의 점수 = 기분 값의 절댓값 × 이것.</summary>
        public float FactorWeight { get; set; } = 3f;
    }

    /// <summary>balance.json의 headless 블록 (08 8.9, 24.11).</summary>
    public sealed class HeadlessBalance
    {
        /// <summary>봇 lever_all (24.15).</summary>
        public LeverAllBalance LeverAll { get; set; } = new LeverAllBalance();
    }

    /// <summary>봇 lever_all의 설정 (24.15).</summary>
    public sealed class LeverAllBalance
    {
        /// <summary>짬이 있는 동안 여는 자리 종류의 차례 (occasions.json의 ID). 검증기가 있는지 본다.</summary>
        public List<string> Occasions { get; set; } = new List<string>();
        /// <summary>지표 DinnersToFriend의 낯선 쌍 기준: 두 방향 호감 절댓값이 이것 미만 (08 8.9).</summary>
        public float StrangerAffinity { get; set; } = 10f;
        /// <summary>
        /// 자리 종류별로 봇이 묻는 갈래의 차례 (24.15: 부름은 reward → listen). 차례대로 묻고 Check가 받는 첫 갈래를 연다(무작위 없음).
        /// 없는 종류는 술 갈래 → 갈래 없이 묻는다. 목록이 모두 거절되면 그날은 열지 않는다.
        /// </summary>
        public Dictionary<string, List<string>> Options { get; set; } = new Dictionary<string, List<string>>();
    }

    /// <summary>balance.json의 lord 블록 (24.11). 기본값은 명세의 처음 값.</summary>
    public sealed class LordBalance
    {
        /// <summary>짬 상한. 넘는 몫은 버린다.</summary>
        public int AttentionMax { get; set; } = 6;
        /// <summary>런 시작 짬.</summary>
        public int AttentionStart { get; set; } = 2;
        /// <summary>하루에 차는 짬.</summary>
        public int AttentionPerDay { get; set; } = 2;
        /// <summary>짬이 차는 시각(시). 시설 열림 판정 뒤.</summary>
        public int AttentionHour { get; set; } = 6;
        /// <summary>웨이브 뒤 생활로 돌아올 때 더 차는 짬. 0이면 없다.</summary>
        public int AttentionAfterWave { get; set; } = 1;
        /// <summary>사실 AttentionRefilled의 중요도 (24.12).</summary>
        public int RefilledImportance { get; set; } = 1;
        /// <summary>사실 OccasionCancelled의 중요도 (24.12).</summary>
        public int CancelledImportance { get; set; } = 2;
        /// <summary>사실 OccasionHeld의 중요도 (24.12). 피드에 보여야 하므로 2 이상.</summary>
        public int HeldImportance { get; set; } = 3;
        /// <summary>사실 ConcernHeard의 중요도 (24.12).</summary>
        public int ConcernImportance { get; set; } = 3;
        /// <summary>
        /// 사이가 나쁜 쌍의 관계 라벨 (24.5 손님 고르기 "다툼이 날 수 있다", 24.15 HostileDinnerSplit). 어느 한 방향이라도 이 라벨이면 사이가 나쁜 쌍이다.
        /// </summary>
        public List<string> HostileLabels { get; set; } = new List<string>();
    }

    /// <summary>balance.json의 grievance 블록 (04 4.9 생활 명령과 태업). 기본값은 명세 값.</summary>
    public sealed class GrievanceBalance
    {
        public int MisfitGap { get; set; } = 3;
        public float MisfitPerLevel { get; set; } = 4f;
        public float MisfitMax { get; set; } = 12f;
        public float NoInterest { get; set; } = 3f;
        public int UprootDays { get; set; } = 3;
        public int UprootSkill { get; set; } = 4;
        public float UprootBase { get; set; } = 8f;
        public float OverworkFrom { get; set; } = 70f;
        public float OverworkMax { get; set; } = 10f;
        public float AdaptDays { get; set; } = 4f;
        public float ResistMin { get; set; } = 0.6f;
        public float ResistMax { get; set; } = 2f;
        public float LifeOrderStrength { get; set; } = 15f;
        public float PenaltyWeight { get; set; } = 1f;
        public float ShirkLoyalty { get; set; } = 2f;
        public float DislikedFrom { get; set; } = 8f;
        public string DislikedMoodFactor { get; set; } = "disliked_work";
        public int ShirkImportance { get; set; } = 3;
        /// <summary>근무 시간에 골라도 태업이 아닌 활동 (생리적 필요, 04 4.9 면제 행동).</summary>
        public List<string> ExemptActivities { get; set; } = new List<string>();
        /// <summary>마음의 짐 입력(self.burden)이 1이 되는 크기 (17.2 N1).</summary>
        public float BurdenInputMax { get; set; } = 25f;
    }

    /// <summary>balance.json의 haul 블록 (20.4 2단계): 한 번에 드는 양, 짐 든 걸음 배수, 나르기 점수 요인, 입고 사실 중요도.</summary>
    public sealed class HaulBalance
    {
        public int CarryAmount { get; set; } = 8;
        public float CarrySpeed { get; set; } = 0.8f;
        public float PileWeight { get; set; } = 30f;
        public float NeedFood { get; set; } = 25f;
        public float FarmerBonus { get; set; } = 15f;
        public float CarryingBonus { get; set; } = 60f;
        public float DistanceWeight { get; set; } = 0.3f;
        public float DistanceCapTiles { get; set; } = 40f;
        public int HauledImportance { get; set; } = 1;
        /// <summary>공사 자재 나르기 (20.4 3단계): 한 번에 드는 자재, 남은 자재 비율 점수, 건설 직무 가산.</summary>
        public int MaterialCarry { get; set; } = 10;
        public float SiteNeed { get; set; } = 20f;
        public float BuilderBonus { get; set; } = 20f;
        /// <summary>짐을 든 걸음의 View 동작.</summary>
        public string CarryMotion { get; set; } = "carry";
    }

    /// <summary>balance.json의 tools 블록 (20.3 1b단계): 걸이에서 손을 뻗는 시간(분)과 그동안의 View 동작.</summary>
    public sealed class ToolsBalance
    {
        public int HandleMinutes { get; set; } = 2;
        public string HandleMotion { get; set; } = "reach";
    }

    /// <summary>balance.json의 seats 블록 (15.3 사교적 자리 고르기·단골 자리). 기본값은 명세 값.</summary>
    public sealed class SeatsBalance
    {
        /// <summary>걷는 거리 1칸당 감점.</summary>
        public float DistanceWeight { get; set; } = 0.5f;
        /// <summary>이웃에 앉은 사람의 호감(나→그)/100에 곱하는 무게.</summary>
        public float RelationWeight { get; set; } = 6f;
        /// <summary>동기 항 무게 (04 4.15, 동기 시스템과 함께).</summary>
        public float MotiveWeight { get; set; } = 4f;
        public float HabitBonus { get; set; } = 3f;
        public int HabitUses { get; set; } = 5;
        /// <summary>남이 단골 자리에 앉아 있을 때의 호감 변화.</summary>
        public float FrictionAffinity { get; set; } = -0.5f;
        public List<string> FriendLabels { get; set; } = new List<string> { "friend", "best_friend" };
        public int MournDays { get; set; } = 7;
        public float MournPenalty { get; set; } = 3f;
        public float MournPenaltyFriend { get; set; } = 10f;
        /// <summary>사람 항(관계·단골·떠난 주인)이 붙는 활동. 나머지 자리는 거리만.</summary>
        public List<string> SocialActivities { get; set; } = new List<string> { "Eating", "Resting", "Sleeping" };
    }

    /// <summary>balance.json의 log 블록 (12.5, 12.6, 12.8, 12.12). 기본값은 명세 값.</summary>
    /// <summary>기억 (03 3.12 구현 규칙).</summary>
    public sealed class MemoryBalance
    {
        public float CoreEmotion { get; set; } = 60f;
        public int MaxMemories { get; set; } = 30;
        public float DecayPerDay { get; set; } = 3f;
        public List<string> FriendLabels { get; set; } = new List<string>();
        /// <summary>한 결정에 더하는 기억 가산 최대 개수 (04 4.8).</summary>
        public int MaxBonuses { get; set; } = 2;
        /// <summary>친구가 죽었을 때 FriendDied 기억과 함께 붙이는 기분 요인 ID (03 3.9, 2026-11-30). 없으면 붙이지 않는다.</summary>
        public string FriendDiedMoodFactor { get; set; }
    }

    /// <summary>전투 시뮬레이션 (06 6.6 구현 규칙).</summary>
    public sealed class BattleBalance
    {
        /// <summary>고정 스텝(초).</summary>
        public float StepSeconds { get; set; } = 0.05f;
        /// <summary>웨이브 시각 몇 분 전에 경보(WaveAlert)가 울리는가 (02 2.3).</summary>
        public int AlertMinutes { get; set; } = 120;
        public float UnitRadius { get; set; } = 0.35f;
        /// <summary>주민 전투 이동 속도(타일/초) = SpeedBase + 민첩 × SpeedPerAgi (03 3.7).</summary>
        public float SpeedBase { get; set; } = 1.6f;
        public float SpeedPerAgi { get; set; } = 0.04f;
        public int SeparationPasses { get; set; } = 1;
        /// <summary>이동 중 이만큼 막히면 가까운 경로 칸을 지난 것으로 본다(06 6.6).</summary>
        public float StuckSeconds { get; set; } = 0.5f;
        public HitBalance Hit { get; set; } = new HitBalance();
        public EnemyBalance Enemy { get; set; } = new EnemyBalance();
        public MoraleBalance Morale { get; set; } = new MoraleBalance();
        public LootBalance Loot { get; set; } = new LootBalance();
        public WavesBalance Waves { get; set; } = new WavesBalance();
        public AftermathBalance Aftermath { get; set; } = new AftermathBalance();
        /// <summary>Heroic 표시 (12.9).</summary>
        public HeroicBalance Heroic { get; set; } = new HeroicBalance();
        public ScoutingBalance Scouting { get; set; } = new ScoutingBalance();
        public BattleDecisionBalance Decisions { get; set; } = new BattleDecisionBalance();
        public BattleOrdersBalance Orders { get; set; } = new BattleOrdersBalance();
        public FearBalance Fear { get; set; } = new FearBalance();
        public DamageBalance Damage { get; set; } = new DamageBalance();
        public HpBalance Hp { get; set; } = new HpBalance();
        /// <summary>교전 씬과 판정 연출 (06 6.15).</summary>
        public BattleStageBalance Stage { get; set; } = new BattleStageBalance();
    }

    /// <summary>명중률 (06 6.6 "공격과 피해").</summary>
    public sealed class HitBalance
    {
        public float Base { get; set; } = 0.70f;
        public float PerSkill { get; set; } = 0.04f;
        public float PerAgi { get; set; } = 0.01f;
        public float Agitated { get; set; } = 0.10f;
        public float Cover { get; set; } = 0.20f;
        public float Min { get; set; } = 0.10f;
        public float Max { get; set; } = 0.95f;
        /// <summary>사다리를 오르는 대상을 노릴 때 더하는 명중률.</summary>
        public float Climbing { get; set; } = 0.30f;
    }

    /// <summary>준수 집합 하나: 교전 방침 또는 긴급 명령 (04 4.9 구현 규칙).</summary>
    public sealed class OrderSetDef
    {
        public string Id { get; set; }
        /// <summary>준수로 인정하는 battleExec 종류.</summary>
        public List<string> Compliant { get; set; } = new List<string>();
        /// <summary>행동 ID → 점수 가산 (교전 방침 6.5).</summary>
        public Dictionary<string, float> ScoreBonus { get; set; } = new Dictionary<string, float>();
        /// <summary>대상 아군이 필요한 긴급 명령(구원).</summary>
        public bool NeedsTarget { get; set; }
    }

    /// <summary>전투 명령 (06 6.6 "명령", 04 4.9 구현 규칙).</summary>
    public sealed class BattleOrdersBalance
    {
        public float GeneralStrength { get; set; } = 30f;
        public float EmergencyStrength { get; set; } = 60f;
        public float LeaderPerCommand { get; set; } = 1f;
        public float LeaderMax { get; set; } = 10f;
        public float ObedienceBase { get; set; } = 0.4f;
        public float ObedienceLoyalty { get; set; } = 0.6f;
        public float OrderValuePer { get; set; } = 0.1f;
        public float StateFactorPer { get; set; } = 0.5f;
        public float StateFactorMin { get; set; } = 0.5f;
        public int CommandPoints { get; set; } = 5;
        public float EmergencySeconds { get; set; } = 10f;
        public float TargetBonus { get; set; } = 0.3f;
        public string DefaultEngagement { get; set; } = "flexible";
        public List<string> MoveCompliant { get; set; } = new List<string>();
        public List<OrderSetDef> Engagements { get; set; } = new List<OrderSetDef>();
        public List<OrderSetDef> Emergencies { get; set; } = new List<OrderSetDef>();

        public OrderSetDef Engagement(string id) => Engagements.Find(e => e.Id == id);
        public OrderSetDef Emergency(string id) => Emergencies.Find(e => e.Id == id);
    }

    /// <summary>주민 전투 결정 (04 4.7 구현 규칙).</summary>
    public sealed class BattleDecisionBalance
    {
        public float DecisionSeconds { get; set; } = 0.5f;
        public float SightRange { get; set; } = 8f;
        public float ZoneReach { get; set; } = 4f;
        public float NearZoneExtra { get; set; } = 2f;
        public float ZoneThreatMax { get; set; } = 5f;
        public float DistanceMax { get; set; } = 20f;
        public float ThreatPowerMax { get; set; } = 10f;
        public float SurroundRange { get; set; } = 1.5f;
        public float RescueReach { get; set; } = 1.5f;
    }

    /// <summary>전투 공포 (06 6.7 구현 규칙). 값은 초당.</summary>
    public sealed class FearBalance
    {
        public float PerEnemy { get; set; } = 0.6f;
        public float EnemyRange { get; set; } = 5f;
        public int MaxEnemies { get; set; } = 5;
        public float Injured { get; set; } = 2f;
        public float InjuredHpRatio { get; set; } = 0.7f;
        public float AllyDownRange { get; set; } = 8f;
        public float AllyDown { get; set; } = 10f;
        public Dictionary<string, float> AllyDownByLabel { get; set; } = new Dictionary<string, float>();
        public float Hit { get; set; } = 2f;
        public float DecayBase { get; set; } = 0.5f;
        public float DecayPerWil { get; set; } = 0.05f;
        public float FriendRange { get; set; } = 3f;
        public float PerFriend { get; set; } = 0.5f;
        public List<string> FriendLabels { get; set; } = new List<string>();
        public float CohesionDivisor { get; set; } = 100f;
        public float Momentum { get; set; } = 0.5f;
        /// <summary>동요·공황 직전·붕괴가 시작하는 공포.</summary>
        public float[] Stages { get; set; } = { 40f, 70f, 90f };
    }

    /// <summary>교전 씬과 판정 연출 (06 6.15). 결과는 Sim이 Combat 스트림으로 먼저 정하고 View는 보여 주기만 한다.</summary>
    public sealed class BattleStageBalance
    {
        /// <summary>false면 판정을 만들지 않는다(골든 시드 비교용).</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>전투 한 번에 생기는 판정 상한.</summary>
        public int MaxPerBattle { get; set; } = 3;
        /// <summary>판정 사이 최소 간격(전투 초).</summary>
        public float CooldownSeconds { get; set; } = 15f;
        public CourageCheckBalance Courage { get; set; } = new CourageCheckBalance();
    }

    /// <summary>용기 판정 (06 6.15 "1차 판정"): 겁먹은 주민 옆에서 친구가 쓰러질 때 d20.</summary>
    public sealed class CourageCheckBalance
    {
        public int Dice { get; set; } = 20;
        public int Dc { get; set; } = 11;
        /// <summary>이 공포 단계 이상일 때만 판정한다 (0 = 단계 무관).</summary>
        public int MinFearStage { get; set; } = 0;
        /// <summary>이 공포 이상일 때만 판정한다. 침착한 사람에게는 용기가 필요 없다.</summary>
        public float MinFear { get; set; } = 20f;
        /// <summary>같은 분대(구역) 전우가 쓰러져도 판정한다(관계 보정치 없음).</summary>
        public bool SquadTriggers { get; set; } = true;
        /// <summary>판정하는 사람 → 쓰러진 사람 관계 라벨 → 보정치. 같은 분대가 아니면 여기 있는 라벨일 때만 판정한다.</summary>
        public Dictionary<string, int> LabelBonus { get; set; } = new Dictionary<string, int>();
        /// <summary>특성 보정치 = round((1 − fearGainMultiplier) × 이 값).</summary>
        public float TraitFearScale { get; set; } = 6f;
        public int WilBase { get; set; } = 10;
        public int WilDivisor { get; set; } = 2;
        /// <summary>공포 보정치 = −floor(공포 / 이 값).</summary>
        public float FearDivisor { get; set; } = 25f;
        /// <summary>쓰러진 사람에 대한 기억 종류 → 보정치.</summary>
        public Dictionary<string, int> MemoryBonus { get; set; } = new Dictionary<string, int>();
        /// <summary>동기 종류 → 보정치. 대상이 있는 동기는 대상이 쓰러진 사람일 때만.</summary>
        public Dictionary<string, int> MotiveBonus { get; set; } = new Dictionary<string, int>();
        public float SuccessFearDrop { get; set; } = 40f;
        public float FailFear { get; set; } = 15f;
        public float CritFailFear { get; set; } = 30f;
    }

    /// <summary>탈영 (03 3.17 탈영의 반응, 04 단계 9c 1단계, 2026-11-30).</summary>
    public sealed class DesertionBalance
    {
        /// <summary>'탈영' 사실의 중요도.</summary>
        public int Importance { get; set; } = 4;
        /// <summary>떠난 사람을 이 라벨로 여기던 사람에게 붙이는 기분 요인(떠난 사람마다 쌓임).</summary>
        public string FriendMoodFactor { get; set; }
        public List<string> FriendLabels { get; set; } = new List<string>();
        /// <summary>떠난 사람을 이 라벨로 여기던 사람에게 붙이는 기분 요인.</summary>
        public string EnemyMoodFactor { get; set; }
        public List<string> EnemyLabels { get; set; } = new List<string>();
    }

    /// <summary>치료와 부상 경과 (03 3.9, 04 4.6 단계 9b, 2026-11-24).</summary>
    public sealed class TreatmentBalance
    {
        public string Skill { get; set; } = "healing";
        /// <summary>치료받기(L9)의 장소. 이 장소에서 수행 중인 부상자가 환자다.</summary>
        public string Place { get; set; } = "infirmary";
        /// <summary>치료하는 사람이 환자에게 다가가는 거리(칸). 이 안에서 치료를 시작한다.</summary>
        public float ApproachDistance { get; set; } = 1.5f;
        /// <summary>부상 단계(Light·Severe·Dying) → 기본 치료 시간(분).</summary>
        public Dictionary<string, int> TreatMinutes { get; set; } = new Dictionary<string, int>();
        public float TimeBase { get; set; } = 1.5f;
        public float TimePerSkill { get; set; } = 0.08f;
        public float TimeMin { get; set; } = 0.5f;
        /// <summary>경상을 치료하면 그때부터 이 날수 뒤 회복.</summary>
        public int LightTreatedDays { get; set; } = 1;
        public float SevereUntreatedDailyDeath { get; set; } = 0.3f;
        public int SevereUntreatedDays { get; set; } = 6;
        public float SevereTreatedDeathBase { get; set; } = 0.3f;
        public float SevereTreatedDeathPerSkill { get; set; } = 0.025f;
        public float SevereTreatedDeathMin { get; set; } = 0.05f;
        public float ComplicationHours { get; set; } = 24f;
        /// <summary>영구 부상 (03 3.9): 중상 24시간 미치료 · 빈사에서 살아남 확률, 능력치 감소 범위, 사실 중요도.</summary>
        public float PermanentSevereUntreated { get; set; }
        public float PermanentDyingSurvived { get; set; }
        public int PermanentStatDropMin { get; set; } = 1;
        public int PermanentStatDropMax { get; set; } = 3;
        public int PermanentImportance { get; set; } = 4;
    }

    /// <summary>전투 여파 (06 6.11 구현 규칙).</summary>
    public sealed class AftermathBalance
    {
        public float DyingHours { get; set; } = 6f;
        public float SevereHpRatio { get; set; } = 0.25f;
        public float LightDamageRatio { get; set; } = 0.3f;
        public float FoughtTogetherTrust { get; set; } = 5f;
        public float TreasuryLossBelow { get; set; } = 0.5f;
        public float TreasuryLoss { get; set; } = 0.2f;
        public float FearStress { get; set; } = 0.2f;
        public int LightDays { get; set; } = 2;
        public int SevereDays { get; set; } = 5;
        public string TreatSkill { get; set; } = "healing";
        public float ScoutMissing { get; set; } = 0.03f;
        public float ScoutInjury { get; set; } = 0.1f;
        /// <summary>구원받은 사람 → 구원자 호감·신뢰 (06 6.8).</summary>
        public float RescueAffinity { get; set; } = 20f;
        public float RescueTrust { get; set; } = 15f;
        /// <summary>쓰러짐 목격 거리 (타일).</summary>
        public float WitnessRange { get; set; } = 8f;
        /// <summary>쓰러질 때 이 거리 안에서 도주 중이던 주민 → 버려짐.</summary>
        public float AbandonRange { get; set; } = 4f;
    }

    /// <summary>전투의 Heroic 표시 (12.9): 체력 비율 미만 또는 공포 이상에서 타인을 위한 행동.</summary>
    public sealed class HeroicBalance
    {
        public float HpRatio { get; set; } = 0.3f;
        public float Fear { get; set; } = 70f;
    }

    /// <summary>웨이브 구성·등장 (06 6.9 구현 규칙).</summary>
    public sealed class WavesBalance
    {
        public float MainShare { get; set; } = 0.6f;
        public int GroupMin { get; set; } = 2;
        public int GroupMax { get; set; } = 4;
        public float GroupSeconds { get; set; } = 3f;
    }

    /// <summary>정찰 (06 6.4 구현 규칙).</summary>
    public sealed class ScoutingBalance
    {
        public float Base { get; set; } = 0.3f;
        public float PerSkill { get; set; } = 0.06f;
        public float PerAgi { get; set; } = 0.01f;
        public float Min { get; set; } = 0.3f;
        public float Max { get; set; } = 0.95f;
        public float SizeSpread { get; set; } = 0.5f;
        public float High { get; set; } = 0.8f;
        public float Medium { get; set; } = 0.55f;
        public int DepartDays { get; set; } = 5;
        public int DepartHour { get; set; } = 8;
        public int ReturnDays { get; set; } = 3;
        public int ReturnHour { get; set; } = 18;
        /// <summary>정확도 공식의 max(사격, 지휘) 기술들.</summary>
        public List<string> Skills { get; set; } = new List<string>();
    }

    /// <summary>약탈할 수 있는 시설 하나 (06 6.10 구현 규칙).</summary>
    public sealed class LootFacilityDef
    {
        public string Id { get; set; }
        /// <summary>재고 키: market:품목 또는 stockpile:food·stockpile:material.</summary>
        public List<string> Stocks { get; set; } = new List<string>();
    }

    /// <summary>약탈·파손 (06 6.10).</summary>
    public sealed class LootBalance
    {
        public float Seconds { get; set; } = 10f;
        public float Fraction { get; set; } = 0.1f;
        public float WaveCap { get; set; } = 0.5f;
        public int DamageAfter { get; set; } = 3;
        public List<LootFacilityDef> Facilities { get; set; } = new List<LootFacilityDef>();
    }

    /// <summary>적 사기와 종료 판정 (06 6.9 "적 사기", 02 2.7).</summary>
    public sealed class MoraleBalance
    {
        public float Base { get; set; } = 100f;
        public float PerDeathRatio { get; set; } = 120f;
        /// <summary>이 경과초부터 사기가 초당 PerSecond씩 준다.</summary>
        public float FatigueAfter { get; set; } = 300f;
        public float PerSecond { get; set; } = 0.5f;
        public float RetreatBelow { get; set; } = 30f;
        /// <summary>퇴각한 적이 이 시간 안에 빠지지 못하면 빠진 것으로 본다(길이 막힌 경우).</summary>
        public float RetreatEscapeSeconds { get; set; } = 60f;
        /// <summary>이 체력 비율 미만이면 중상(전투 불가, 03 3.9).</summary>
        public float SevereHpRatio { get; set; } = 0.25f;
    }

    /// <summary>적 상태 기계 (06 6.9 구현 규칙).</summary>
    public sealed class EnemyBalance
    {
        /// <summary>적 능력치(능력치 계수 중립값).</summary>
        public int Stat { get; set; } = 10;
        public float LadderPlaceSeconds { get; set; } = 6f;
        public float ClimbSeconds { get; set; } = 3f;
        public float WallEngageRange { get; set; } = 4f;
        public float WallDescendSeconds { get; set; } = 4f;
        public float InsideEngageRange { get; set; } = 4f;
        public float GateDamage { get; set; } = 2f;
        /// <summary>성채 피해 (06 6.3 성채).</summary>
        public float KeepDamage { get; set; } = 2f;
    }

    /// <summary>피해 (06 6.6).</summary>
    public sealed class DamageBalance
    {
        public float PerSkill { get; set; } = 0.03f;
        public float StatBase { get; set; } = 10f;
        public float Min { get; set; } = 1f;
    }

    /// <summary>주민 최대 체력 = Base + 근력 × PerStr + 의지 × PerWil (03 3.7).</summary>
    public sealed class HpBalance
    {
        public float Base { get; set; } = 40f;
        public float PerStr { get; set; } = 3f;
        public float PerWil { get; set; } = 1f;
    }

    /// <summary>명성 출처 하나: 사실 subType → 명성 (03 3.13 구현 규칙).</summary>
    public sealed class FameSourceDef
    {
        public string Fact { get; set; }
        public float Amount { get; set; }
        /// <summary>actors(배우 전원) 또는 survivors(활동 중이고 빈사가 아닌 배우).</summary>
        public string Who { get; set; } = FameWho.Actors;
    }

    public static class FameWho
    {
        public const string Actors = "actors";
        public const string Survivors = "survivors";
        /// <summary>배우 중 첫 사람 (구원자).</summary>
        public const string First = "first";
    }

    /// <summary>명성 수치 (03 3.13 구현 규칙).</summary>
    /// <summary>기술 경험치 (03 3.8 구현 규칙): 직무·훈련 시간당, 관심도·나이대·교관 계수, 가르침, 레벨 사실.</summary>
    public sealed class SkillGrowthBalance
    {
        public float JobXpPerHour { get; set; } = 3f;
        public float TrainXpPerHour { get; set; } = 4f;
        /// <summary>관심도 없음·흥미·열정 순.</summary>
        public float[] InterestFactors { get; set; } = { 0.5f, 1f, 1.5f };
        public int TeacherGap { get; set; } = 3;
        public float TeacherMultiplier { get; set; } = 1.5f;
        public float TeachXp { get; set; } = 15f;
        /// <summary>다음 레벨까지 = 이 값 × (현재 레벨 + 1).</summary>
        public float XpPerLevelStep { get; set; } = 100f;
        public int MaxLevel { get; set; } = 10;
        public int UpImportance { get; set; } = 2;
        public List<int> MilestoneLevels { get; set; } = new List<int> { 5, 8 };
        public int MilestoneImportance { get; set; } = 3;
    }

    public sealed class FameBalance
    {
        public float Known { get; set; } = 30f;
        public float Renowned { get; set; } = 60f;
        public float Legend { get; set; } = 200f;
        /// <summary>여파: 쓰러뜨린 적 하나당.</summary>
        public float PerKill { get; set; } = 2f;
        public List<FameSourceDef> Sources { get; set; } = new List<FameSourceDef>();
    }

    /// <summary>도트 3D 게임 화면 (09 9.17). 길이는 유닛(1칸 = 1), 각도는 도, 색은 16진.</summary>
    public sealed class World3dBalance
    {
        public bool Enabled { get; set; }
        /// <summary>렌더 텍스처 한 칸의 월드 크기 (타일 32 px = 1유닛과 맞춘다).</summary>
        public float UnitsPerTexel { get; set; } = 0.03125f;
        /// <summary>화면 확대 배율 단계(정수). JSON 목록은 기본값에 덧붙으므로 비워 둔다.</summary>
        public List<int> Scales { get; set; } = new List<int>();
        public int DefaultScale { get; set; } = 3;
        public float Pitch { get; set; } = 30f;
        public float Yaw { get; set; } = 45f;
        public float PanSpeed { get; set; } = 10f;
        public string Background { get; set; } = "2E3B2A";
        public float CastleWallHeight { get; set; } = 1.4f;
        public float TowerHeight { get; set; } = 2.4f;
        public float BuildingHeight { get; set; } = 1.6f;
        /// <summary>나무 소품: 줄기·잎 색, 기준 키(소품 크기 배율을 곱한다).</summary>
        public string TreeTrunk { get; set; } = "6B4A2E";
        public string TreeLeaves { get; set; } = "4E7A36";
        public float TreeHeight { get; set; } = 2.2f;
        /// <summary>면 → 타일 ID (9.16): ground·outside·path·paving·field·castleWall·tower·buildingWall·roof.</summary>
        public Dictionary<string, string> Tiles { get; set; } = new Dictionary<string, string>();
        /// <summary>면 → 곱할 색(16진). 없으면 흰색.</summary>
        public Dictionary<string, string> Tints { get; set; } = new Dictionary<string, string>();
        /// <summary>장소 ID → 바닥 타일·벽 색 (열린 건물, 15.2).</summary>
        public Dictionary<string, World3dPlace> Places { get; set; } = new Dictionary<string, World3dPlace>();
        public World3dLight Light { get; set; } = new World3dLight();
        public World3dResidents Residents { get; set; } = new World3dResidents();
        public World3dOverlay Overlay { get; set; } = new World3dOverlay();
        public World3dWalls Walls { get; set; } = new World3dWalls();
        /// <summary>등각 도트 2D 비교 시험 (09 9.19).</summary>
        public World3dPixel2d Pixel2d { get; set; } = new World3dPixel2d();
        public float Bloom { get; set; } = 0.6f;
        public float BloomThreshold { get; set; } = 0.9f;
        public float Vignette { get; set; } = 0.2f;

        public static readonly string[] Surfaces = { "ground", "outside", "path", "paving", "field", "castleWall", "tower", "buildingWall", "buildingFloor" };
    }

    /// <summary>도트 3D 화면의 주민 판 (09 9.17 2단계).</summary>
    public sealed class World3dResidents
    {
        public int CellW { get; set; } = 32;
        public int CellH { get; set; } = 48;
        public int Columns { get; set; } = 8;
        public int Rows { get; set; } = 2;
        public float WalkFps { get; set; } = 8f;
        public float IdleFps { get; set; } = 1.5f;
        /// <summary>판을 카메라 쪽으로 당기는 거리(유닛).</summary>
        public float Lift { get; set; } = 0.2f;
        /// <summary>좌클릭 선택 반경(렌더 칸).</summary>
        public float PickRadius { get; set; } = 24f;
        public string Ring { get; set; } = "F2C94C";
        /// <summary>보는 방향의 여유: 앞·뒤나 좌우 성분이 이보다 작으면 직전 방향을 유지한다 (09 9.17 방향 규칙).</summary>
        public float FacingHold { get; set; } = 0.3f;
    }

    /// <summary>열린 건물의 벽 (09 9.17 구현 규칙, 15.2). 길이는 유닛.</summary>
    public sealed class World3dWalls
    {
        /// <summary>카메라를 향한 앞벽의 높이.</summary>
        public float Low { get; set; } = 0.3f;
        /// <summary>칸막이(방 사이 벽)의 높이.</summary>
        public float Inner { get; set; } = 0.7f;
    }

    /// <summary>등각 도트 2D 비교 시험 (09 9.19): 그림 이름은 Resources/Pixel2D/{Floors,Blocks,Props}의 파일 이름.</summary>
    public sealed class World3dPixel2d
    {
        public bool Enabled { get; set; }
        /// <summary>3D 타일 ID → 도트 바닥 그림.</summary>
        public Dictionary<string, string> Floors { get; set; } = new Dictionary<string, string>();
        public World3dPixel2dBlocks Blocks { get; set; } = new World3dPixel2dBlocks();
        /// <summary>장소 ID에서 열린 건물 부품 폴더로. 건물 규격이 맞을 때만 사용한다.</summary>
        public Dictionary<string, string> BuildingKits { get; set; } = new Dictionary<string, string>();
        /// <summary>장소 ID별 긴 벽 구간 그림. 없는 장소는 기존 방향별 한 칸 벽을 쓴다.</summary>
        public Dictionary<string, World3dPixel2dFacade> Facades { get; set; } = new Dictionary<string, World3dPixel2dFacade>();
        /// <summary>장소별 앞쪽 기단 부품 시험. 지정한 건물 크기에서만 낮은 앞벽을 대체한다.</summary>
        public Dictionary<string, World3dPixel2dFoundationPreview> FoundationPreviews { get; set; } = new Dictionary<string, World3dPixel2dFoundationPreview>();
        /// <summary>공사·빈 부지·먼지 그림 (16.11 단계 9c).</summary>
        public World3dPixel2dConstruction Construction { get; set; } = new World3dPixel2dConstruction();
        /// <summary>건물이 없는 야외 시설의 장소 ID → 부지 바닥 그림과 테두리 여백.</summary>
        public Dictionary<string, World3dPixel2dSiteFloor> SiteFloors { get; set; } = new Dictionary<string, World3dPixel2dSiteFloor>();
        /// <summary>가구 ID → 도트 가구 그림.</summary>
        public Dictionary<string, string> Props { get; set; } = new Dictionary<string, string>();
        /// <summary>가구 ID → 자리마다 세우는 그림(의자).</summary>
        public Dictionary<string, string> SeatProps { get; set; } = new Dictionary<string, string>();
        public List<string> Trees { get; set; } = new List<string>();
        /// <summary>앞뒤 순서: z = 바닥 점 y × zPerY. 바닥은 floorZ(맨 뒤).</summary>
        public float ZPerY { get; set; } = 0.01f;
        public float FloorZ { get; set; } = 5f;
        /// <summary>가구 기준점을 칸 가운데에서 내리는 거리(유닛).</summary>
        public float PropDrop { get; set; } = 0.25f;
    }

    /// <summary>공사 표시 그림 이름(Resources/Pixel2D/Props). 비어 있으면 그리지 않는다 (16.11 단계 9c).</summary>
    public sealed class World3dPixel2dConstruction
    {
        public string Scaffold { get; set; }
        public string Pile { get; set; }
        public string Barrow { get; set; }
        public string Sign { get; set; }
        public string Dust { get; set; }
        public float DustSeconds { get; set; } = 1.2f;
    }

    public sealed class World3dPixel2dSiteFloor
    {
        public string Sprite { get; set; }
        public int Inset { get; set; }
    }

    public sealed class World3dPixel2dBlocks
    {
        /// <summary>건물 벽을 칸별 블록 대신 방향별 연결 구간(_x, _y)으로 그린다.</summary>
        public bool DirectionalWalls { get; set; }
        public string CastleWall { get; set; }
        public string Tower { get; set; }
        public string High { get; set; }
        /// <summary>열린 건물 뒤벽의 창 있는 높은 벽. 비어 있으면 High를 쓴다.</summary>
        public string HighWindow { get; set; }
        /// <summary>창 사이 벽 칸 수. 0이면 창을 놓지 않는다.</summary>
        public int WindowEvery { get; set; }
        public string Low { get; set; }
        public string Inner { get; set; }
        /// <summary>공사 칸(비계) 블록 그림과 색 (16.11 단계 9b).</summary>
        public string Scaffold { get; set; }
        public string ScaffoldTint { get; set; } = "C8A26A";
    }

    public sealed class World3dPixel2dFacade
    {
        public string HighX { get; set; }
        public string HighY { get; set; }
        public string LowX { get; set; }
        public string LowY { get; set; }
        public string Door { get; set; }
        /// <summary>원본 벽 그림의 등각 길이(칸 수).</summary>
        public float SpanTiles { get; set; } = 3.5f;
        /// <summary>원본 그림 바닥 아래에서 중앙 기단까지의 픽셀.</summary>
        public int BaselinePixels { get; set; } = 24;
        public int DoorBaselinePixels { get; set; } = 5;
        /// <summary>칸막이 서쪽 별채의 뒤벽 높이. 기단은 같은 자리에 둔다.</summary>
        public float AnnexHeightScale { get; set; } = 1f;
        /// <summary>남쪽 현관 증축이 시작하는 첫 행. 이 행이 건물 안에 있을 때만 적용한다.</summary>
        public int PorchStartY { get; set; }
        public string PorchFloor { get; set; }
        public string PorchPost { get; set; }
        public float PorchWallHeightScale { get; set; } = 1f;
        /// <summary>같은 건물의 외관·실내 그림을 Main 화면에서 비교하는 임시 표시 시험.</summary>
        public World3dPixel2dCutaway Cutaway { get; set; }
    }

    public sealed class World3dPixel2dFoundationPreview
    {
        public int RectWidth { get; set; }
        public int RectHeight { get; set; }
        /// <summary>잘라낸 건물 바닥 바깥에 이어서 그릴 기존 지면 타일 ID.</summary>
        public string UnderFloor { get; set; } = "ground_grass";
        /// <summary>바닥 칸 중심에서 벽 기준점까지 내리는 월드 단위 거리.</summary>
        public float AnchorDrop { get; set; } = 0.75f;
        public World3dPixel2dFoundationPiece X { get; set; } = new World3dPixel2dFoundationPiece();
        public World3dPixel2dFoundationPiece Y { get; set; } = new World3dPixel2dFoundationPiece();
        public World3dPixel2dFoundationPiece Corner { get; set; } = new World3dPixel2dFoundationPiece();
        public World3dPixel2dFoundationPiece Threshold { get; set; } = new World3dPixel2dFoundationPiece();
    }

    public sealed class World3dPixel2dFoundationPiece
    {
        public string Sprite { get; set; }
        /// <summary>원본 PNG 좌상단 기준 바닥 접합점 픽셀.</summary>
        public int AnchorX { get; set; }
        public int AnchorY { get; set; }
    }

    public sealed class World3dPixel2dCutaway
    {
        public string Closed { get; set; }
        public string Open { get; set; }
        public int RectWidth { get; set; }
        public int RectHeight { get; set; }
        public float Scale { get; set; } = 1f;
        public float OffsetX { get; set; }
        public float OffsetY { get; set; }
        public float ClosedZ { get; set; }
        public float OpenZ { get; set; }
    }

    /// <summary>장소의 바닥 타일과 벽 색.</summary>
    public sealed class World3dPlace
    {
        public string Floor { get; set; }
        public string Wall { get; set; }
    }

    /// <summary>도트 3D 화면의 말풍선·머리 위 아이콘·이름표 (09 9.17 3단계). 크기는 기준 해상도(1920×1080) 픽셀.</summary>
    public sealed class World3dOverlay
    {
        public int SortingOrder { get; set; } = 100;
        /// <summary>발에서 머리 위 점까지 높이(유닛).</summary>
        public float HeadHeight { get; set; } = 1.9f;
        public float IconSize { get; set; } = 30f;
        public int FontSize { get; set; } = 18;
        public int TitleSize { get; set; } = 14;
        public int NameSize { get; set; } = 16;
        public float Pad { get; set; } = 10f;
        public float IconGap { get; set; } = 8f;
        public float Edge { get; set; } = 3f;
        public float TailWidth { get; set; } = 18f;
        public float TailHeight { get; set; } = 14f;
        public float StackGap { get; set; } = 4f;
        public float EdgeMargin { get; set; } = 16f;
        /// <summary>감정 아이콘이 떠오르는 높이(픽셀).</summary>
        public float EmoteRise { get; set; } = 18f;
    }

    /// <summary>도트 3D 화면의 해·주변광 (09 9.17).</summary>
    public sealed class World3dLight
    {
        public float Pitch { get; set; } = 52f;
        public float Yaw { get; set; } = 20f;
        public float Intensity { get; set; } = 1.15f;
        public float ShadowStrength { get; set; } = 0.65f;
        public string Color { get; set; } = "FFE9C8";
        public string Sky { get; set; } = "9FB2C8";
        public string Equator { get; set; } = "8C8470";
        public string Ground { get; set; } = "4A4436";
    }

    /// <summary>도형 아트 (09 9.8 W6 프로그래머 아트). 색은 16진, 높이는 월드 단위(칸 너비 1).</summary>
    public sealed class PlaceholderArtBalance
    {
        public float WallHeight { get; set; } = 0.35f;
        public float TowerHeight { get; set; } = 0.9f;
        public float BuildingHeight { get; set; } = 0.55f;
        public float RoofHeight { get; set; } = 0.4f;
        public int BuildingReach { get; set; } = 2;
        public int PlazaRadius { get; set; } = 2;
        public int FieldRadius { get; set; } = 2;
        /// <summary>야외 장소 마당 (09 9.0.6 야외 장소, 2026-11-25): 작업장 첫 점 둘레 사각형에 땅 종류와 울타리.</summary>
        public List<YardDef> Yards { get; set; } = new List<YardDef>();
        public string Grass { get; set; } = "7EA35C";
        public string GrassOutside { get; set; } = "5E7A4A";
        public string Path { get; set; } = "B99C6E";
        public string Stone { get; set; } = "A39D90";
        public string Paving { get; set; } = "B8B1A2";
        public string Field { get; set; } = "8C6B45";
        public string Wall { get; set; } = "D9CBB0";
        public string RoofDefault { get; set; } = "9A5B3E";
        public string Enemy { get; set; } = "7E2B27";
        public Dictionary<string, string> Roofs { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Skin { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, string> Jobs { get; set; } = new Dictionary<string, string>();
        public string JobDefault { get; set; } = "8C7A62";

        // 일상 표현 (09 9.8 W6 일상 표현)
        /// <summary>시작 카메라 직교 크기 (광장 중심).</summary>
        public float CameraStartZoom { get; set; } = 6.5f;
        /// <summary>머리카락 색 팔레트(16진). 주민마다 원형 ID로 하나. JSON 목록은 기본값에 덧붙으므로 비워 둔다.</summary>
        public List<string> Hair { get; set; } = new List<string>();
        /// <summary>활동(Character.Activity 이름) → "글자|색".</summary>
        public Dictionary<string, string> ActivityIcons { get; set; } = new Dictionary<string, string>();
        /// <summary>상호작용 ID → "글자|색".</summary>
        public Dictionary<string, string> InteractionEmotes { get; set; } = new Dictionary<string, string>();
        public float EmoteSeconds { get; set; } = 2.5f;

        /// <summary>소품·건물 외관 (09 9.8 W6 소품·건물 외관).</summary>
        public PlaceholderPropsBalance Props { get; set; } = new PlaceholderPropsBalance();

        /// <summary>도형 초상화 표정: 감정 ID(EmotionIds) → 얼굴 수치 (09 9.8 W6 도형 초상화).</summary>
        public Dictionary<string, PortraitExpression> Expressions { get; set; } = new Dictionary<string, PortraitExpression>();

        /// <summary>종족 얼굴 특징: 종족 ID → 수치 (09 9.8 W6 종족 얼굴).</summary>
        public Dictionary<string, RaceLook> Races { get; set; } = new Dictionary<string, RaceLook>();
    }

    /// <summary>종족 얼굴 특징 (09 9.8 W6 종족 얼굴). 기본값 = 둥근 귀, 수염·엄니 없음.</summary>
    public sealed class RaceLook
    {
        /// <summary>뾰족 귀: 0 둥근 귀 ~ 1 길고 뾰족.</summary>
        public float EarPoint { get; set; }
        public bool Beard { get; set; }
        public bool Tusks { get; set; }
        /// <summary>초상화 얼굴 너비 배율.</summary>
        public float FaceWidth { get; set; } = 1f;
        /// <summary>코 크기: 0 작음 ~ 1 큼.</summary>
        public float Nose { get; set; }
        /// <summary>눈썹 굵기 배율.</summary>
        public float Brow { get; set; } = 1f;
    }

    /// <summary>도형 초상화 표정 수치 (09 9.8 W6 도형 초상화).</summary>
    public sealed class PortraitExpression
    {
        /// <summary>입꼬리: -1 처짐 ~ 1 웃음.</summary>
        public float Mouth { get; set; }
        /// <summary>입 벌림 0~1.</summary>
        public float Open { get; set; }
        /// <summary>눈썹 안쪽: -1 찌푸림 ~ 1 올라감.</summary>
        public float Brow { get; set; }
        /// <summary>눈 크기: 0.3 실눈 ~ 1.4 크게 뜸.</summary>
        public float Eyes { get; set; } = 1f;
        public bool Blush { get; set; }
        public bool Tear { get; set; }
        public bool Sweat { get; set; }
    }

    /// <summary>소품 배치와 색 (09 9.8 W6 소품·건물 외관). 목록 기본값은 비워 둔다(JSON 목록은 덧붙는다).</summary>
    /// <summary>야외 장소 마당 하나: 작업장(place) 첫 점에서 가로 ±halfWidth, 세로 ±halfHeight 칸, 땅 종류, 울타리 여부.</summary>
    public sealed class YardDef
    {
        public string Place { get; set; }
        public string Ground { get; set; }
        public int HalfWidth { get; set; }
        public int HalfHeight { get; set; }
        public bool Fence { get; set; }
    }

    public sealed class PlaceholderPropsBalance
    {
        /// <summary>맵 둘레에 이어 그리는 성 밖 풀밭 칸 수.</summary>
        public int Margin { get; set; } = 6;
        public float TreeOutside { get; set; } = 0.3f;
        public float TreeInside { get; set; } = 0.05f;
        /// <summary>성벽·건물·탑에서 나무를 띄우는 칸 수.</summary>
        public int TreeClear { get; set; } = 2;
        public float TreeScaleMin { get; set; } = 0.85f;
        public float TreeScaleMax { get; set; } = 1.2f;
        public int CropsPerTile { get; set; } = 2;
        public int NearRadius { get; set; } = 2;
        /// <summary>장소 ID → 소품 종류 목록(barrel, crate, table, anvil, dummy, sack).</summary>
        public Dictionary<string, List<string>> Near { get; set; } = new Dictionary<string, List<string>>();
        /// <summary>Sim이 막는 마당 소품 종류 (15.3 걸을 수 있는 곳과 막힌 곳). 막기 검사를 통과한 칸만.</summary>
        public List<string> SolidKinds { get; set; } = new List<string>();
        /// <summary>칸 사이 벽이 되는 소품 종류(울타리). 소품의 Dir 변에 벽을 세운다 (15 울타리).</summary>
        public List<string> WallKinds { get; set; } = new List<string>();
        /// <summary>지붕에 굴뚝이 있는 장소 ID.</summary>
        public List<string> Chimneys { get; set; } = new List<string>();
        public string Leaf { get; set; } = "5E8C3E";
        public string LeafDark { get; set; } = "3F6A2E";
        public string Trunk { get; set; } = "6B4A30";
        public string Crop { get; set; } = "8DB255";
        public string Wood { get; set; } = "A9784A";
        public string Iron { get; set; } = "5C5A58";
        public string Straw { get; set; } = "D9B26F";
        public string Water { get; set; } = "6FA8D6";
        public string Flag { get; set; } = "C8463D";
        public string Door { get; set; } = "5A3E2B";
        public string Window { get; set; } = "F2D98A";
    }

    /// <summary>HUD 표시 구간 (07 7.3 W6 UI 2차, 7.4 라벨 + 막대).</summary>
    public sealed class HudBalance
    {
        /// <summary>요새 분위기 라벨 경계(오름차순). 경계 수 + 1개의 라벨 hud.mood.0 …</summary>
        public List<float> MoodBands { get; set; } = new List<float>(); // JSON 목록은 기본값에 덧붙으므로 비워 둔다
        /// <summary>호감 → 하트 수 경계(오름차순). 넘은 경계 수가 하트 수.</summary>
        public List<float> HeartAffinity { get; set; } = new List<float>();
        /// <summary>욕구 막대가 붉어지는 값.</summary>
        public float NeedLow { get; set; } = 30f;
        /// <summary>특성 태그 → 칩 색(16진).</summary>
        public Dictionary<string, string> TraitTagColors { get; set; } = new Dictionary<string, string>();
        public string TraitDefaultColor { get; set; } = "8C7A62";
        /// <summary>최근 소식 칸 수.</summary>
        public int FeedShown { get; set; } = 6;
        /// <summary>카드의 관계 수.</summary>
        public int CardRelations { get; set; } = 3;
        /// <summary>스트레스 라벨 경계(오름차순, 07 7.4). 라벨 hud.stress.0 …</summary>
        public List<float> StressBands { get; set; } = new List<float>();
        /// <summary>충성 라벨 경계(오름차순, 07 7.4). 라벨 hud.loyalty.0 …</summary>
        public List<float> LoyaltyBands { get; set; } = new List<float>();
        /// <summary>장원 HUD 소식 쪽지 수(07 7.3 Main3D 1층).</summary>
        public int ToastShown { get; set; } = 2;
        /// <summary>소식 쪽지가 떠 있는 초(실제 시간).</summary>
        public float ToastSeconds { get; set; } = 7f;
        /// <summary>가운데 알림 쪽지(성 밖 주민 등)를 띄우는 초 (07 7.3).</summary>
        public float NoticeSeconds { get; set; } = 4f;

        /// <summary>자재가 이 아래이고 자재 직무가 비면 자재 쪽지 (07 7.3).</summary>
        public int MaterialLow { get; set; } = 25;

        /// <summary>알림 칸에 띄우는 기록 종류 (07 완공 알림).</summary>
        public List<string> NoticeSubTypes { get; set; } = new List<string>(); // JSON 목록은 기본값에 덧붙으므로 비워 둔다

        /// <summary>성주의 하루 띠와 식탁 고르기 (07 7.17, 24.11).</summary>
        public HudLordBalance Lord { get; set; } = new HudLordBalance();
    }

    /// <summary>성주의 하루 띠와 손님 고르기판의 동작 수치 (07 7.17, 24.11 hud.lord). 배치 좌표는 패널의 코드 상수다.</summary>
    public sealed class HudLordBalance
    {
        /// <summary>손님 고르기판 초상 격자의 열 수.</summary>
        public int PickerColumns { get; set; } = 8;
        /// <summary>띠의 [식탁]이 여는 자리 종류 (occasions.json의 ID). 화면 코드에 종류 ID를 두지 않는다.</summary>
        public string Occasion { get; set; } = "dinner";
        /// <summary>주민 카드의 [부르기]가 여는 자리 종류 (occasions.json의 ID, 24.6 부름). 비우면 [부르기]를 두지 않는다.</summary>
        public string Summon { get; set; }
        /// <summary>부름 판에 보이는 인용 후보 줄 수(최근 먼저).</summary>
        public int CiteRows { get; set; } = 4;
        /// <summary>끝난 자리를 띠에서 비우는 다음 날 시각(시).</summary>
        public int DoneClearHour { get; set; } = 6;
    }

    public sealed class LogBalance
    {
        public int VolatileDays { get; set; } = 7;
        public int VolatileMax { get; set; } = 2000;
        /// <summary>이 중요도 이상은 처음부터 영구.</summary>
        public int PermanentImportance { get; set; } = 3;
        public int MaxCausesStored { get; set; } = 5;
        public int CausesShown { get; set; } = 3;
        public float MinShare { get; set; } = 0.15f;
        /// <summary>성주 우선: 이 비중 이상인 명령은 표시 개수 안에 넣는다.</summary>
        public float PlayerMinShare { get; set; } = 0.10f;
        public float LedgerMinDelta { get; set; } = 0.5f;
        public float HalfLifeDays { get; set; } = 10f;
        /// <summary>추적 값 이름 → 장부 크기 (12.6 표).</summary>
        public Dictionary<string, int> LedgerSizes { get; set; } = new Dictionary<string, int> { ["loyalty"] = 12, ["stress"] = 8, ["fame"] = 12 };
        public ThresholdBalance Thresholds { get; set; } = new ThresholdBalance();
        public int PhaseImportance { get; set; } = 3;
    }

    public sealed class ThresholdBalance
    {
        /// <summary>스트레스가 이 값 이상으로 오르면 사실 (오름차순).</summary>
        public float[] Stress { get; set; } = { 70f, 90f };
        /// <summary>충성이 이 값 미만으로 내려가면 사실 (내림차순).</summary>
        public float[] LoyaltyBelow { get; set; } = { 30f, 20f };
        /// <summary>나오는 값은 들어가는 값보다 이만큼 반대쪽 (12.7 경로 D).</summary>
        public float Hysteresis { get; set; } = 5f;
        public int Importance { get; set; } = 3;
    }

    public sealed class MovementBalance
    {
        /// <summary>생활 이동 속도(타일/게임분) = 기본 + 민첩 × 계수.</summary>
        public float LifeSpeedBase { get; set; } = 0.2f;
        public float LifeSpeedPerAgi { get; set; } = 0.01f;

        /// <summary>대각선 한 칸의 길이(직선 한 칸 = 1).</summary>
        public float DiagonalStepLength { get; set; } = 1.4f;
        /// <summary>사람에 막혀 우회 길을 찾을 때 펼칠 칸 수 상한(15.3). 넘으면 우회를 포기하고 기다린다. 0이면 상한 없음.</summary>
        public int DetourSearchLimit { get; set; }
        /// <summary>막혀 기다린 틱이 이만큼이면 이동을 그만두고 행동을 다시 고른다(15.3).</summary>
        public int BlockedGiveUpTicks { get; set; } = 15;
        /// <summary>마주쳐 비킨 사람이 비킨 칸에서 기다리는 틱 (15 마주쳐 비키기).</summary>
        public int YieldWaitTicks { get; set; } = 3;
    }

    public sealed class GenerationBalance
    {
        public int StartingResidents { get; set; } = 8;
        public int StartingRerolls { get; set; } = 2;
        public int StatMin { get; set; } = 1;
        public int StatMax { get; set; } = 20;
        public int StatJitter { get; set; } = 2;
        public float SecondExtraTraitChance { get; set; } = 0.3f;
        public int PassionCount { get; set; } = 1;
        public int InterestCount { get; set; } = 2;
        public int ValuePointsTotal { get; set; } = 7;
        public int ValueMax { get; set; } = 3;
        public int LoyaltyBase { get; set; } = 50;
        public int LoyaltyJitter { get; set; } = 10;
        public int LoyaltyPerOrder { get; set; } = 3;

        /// <summary>잠재력 등급별 능력치 성장 여지 [최소, 최대] (03 3.7).</summary>
        public Dictionary<string, int[]> PotentialGrowth { get; set; } = new Dictionary<string, int[]>();

        /// <summary>비범 등급이 대표 분야 대표 능력치 2개에 더 받는 여지.</summary>
        public int ExceptionalFieldBonus { get; set; } = 2;

        /// <summary>비범 등급의 잠재 능력치 총합 하한 (영웅 역량 조건, 03 3.13).</summary>
        public int ExceptionalMinPotentialTotal { get; set; } = 72;
    }

    /// <summary>16.8 인원 계수: 1 + collab × (1 − 1/n).</summary>
    public sealed class FacilityBalance
    {
        public float Collab { get; set; } = 0.3f;
        /// <summary>수요 지표 stressed가 세는 스트레스 기준 (16.7 단계 8).</summary>
        public float StressedAt { get; set; } = 60f;
        /// <summary>시설 열림 판정 시각(시)과 FacilityUnlocked 사실 중요도 (23.5).</summary>
        public int UnlockHour { get; set; } = 6;
        public int UnlockImportance { get; set; } = 2;
        /// <summary>이웃 일터: 두 시설 모양 사이 빈 칸 수(체비셰프)가 이 이하 (16.3·23.3).</summary>
        public int NeighborDistance { get; set; } = 4;
    }
}
