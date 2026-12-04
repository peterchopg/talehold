using System.Collections.Generic;
using System.Linq;

namespace Talehold.View.BattleProto.Trial
{
    // 시험의 장(방법 A) 샌드박스 설정. StreamingAssets/Proto/trial.json에서 읽고, 없으면 CreateDefault()를 쓴다.
    // 프로토 전용 규칙이다. Talehold Sim·명세의 전투 규칙과 별개다.
    // 목록 필드는 빈 목록으로 시작한다(JSON이 기본값 위에 덧붙지 않게). 기본값은 CreateDefault에서만 채운다.

    /// <summary>직업군 하나. 거리 단위는 m(전장 길이 40m), 시간은 초.</summary>
    public sealed class TrialClassDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>front · back · air. 행군 대열과 적의 표적 고르기에 쓴다.</summary>
        public string Row { get; set; }
        public float Hp { get; set; }
        public float Atk { get; set; }
        public float Def { get; set; }
        public float Range { get; set; }
        public float Speed { get; set; }
        /// <summary>공격 간격(초).</summary>
        public float Cooldown { get; set; }
        /// <summary>표적 고르기: nearest · backline · cluster · weakest.</summary>
        public string Targeting { get; set; }
        /// <summary>고유 능력: taunt · cleave · volley · heal · dive · summon · hymn · ambush · bomb · aegis · entangle · charge.</summary>
        public string Ability { get; set; }
        /// <summary>능력 주기(초). 0이면 패시브.</summary>
        public float AbilityCooldown { get; set; }
        /// <summary>능력 세기(피해·회복량 등, 능력마다 뜻이 다르다).</summary>
        public float AbilityPower { get; set; }
        /// <summary>금속 갑옷(낙뢰 표적 가중치).</summary>
        public bool Metal { get; set; }
        /// <summary>무거움(싱크홀 낙하 가중치).</summary>
        public bool Heavy { get; set; }
        /// <summary>프로토 화면에서 빌려 쓸 주민 모델(적·의용병용).</summary>
        public string Model { get; set; }
        /// <summary>주민 배정 점수: 능력치·기술·직무·특성 ID → 가중치.</summary>
        public Dictionary<string, float> Affinity { get; set; } = new Dictionary<string, float>();
    }

    /// <summary>특성 하나. 효과는 TrialSim이 Id로 찾는다(프로토 전용, 특성마다 규칙이 다르다).</summary>
    public sealed class TrialTraitDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
    }

    public sealed class TrialWeatherDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        /// <summary>바뀔 때 이 날씨가 뽑힐 가중치.</summary>
        public float Weight { get; set; }
        public float RangedAccuracy { get; set; }
        public float RangeMultiplier { get; set; } = 1f;
        public float FlyerSpeed { get; set; } = 1f;
        public float HealMultiplier { get; set; } = 1f;
        public float BombFizzle { get; set; }
        public float RogueCrit { get; set; }
        public float FleeMultiplier { get; set; } = 1f;
        /// <summary>날씨에 맞는 대사 줄 키.</summary>
        public string Line { get; set; }
    }

    /// <summary>재앙·돌발 이벤트. 날씨마다 발생 가중치가 다르다.</summary>
    public sealed class TrialEventDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public Dictionary<string, float> WeatherWeight { get; set; } = new Dictionary<string, float>();
    }

    public sealed class TrialEnemyDef
    {
        public string Name { get; set; }
        public string Class { get; set; }
    }

    public sealed class TrialDefenseDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public int Cost { get; set; }
    }

    /// <summary>대사 한 묶음: 계기(trigger) → 여러 줄. {0} 말하는 사람, {1} 상대.</summary>
    public sealed class TrialLineDef
    {
        public string Trigger { get; set; }
        /// <summary>이 직업·특성일 때만(비우면 누구나). 직업이 특성보다 먼저 맞는다.</summary>
        public string Only { get; set; }
        public List<string> Lines { get; set; } = new List<string>();
    }

    /// <summary>분대 전략(전투 전 선택). 상성: Beats에 적힌 전략을 상대로 이긴다.</summary>
    public sealed class TrialStrategyDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        /// <summary>이 전략에 상성 우위인 상대 전략 ID.</summary>
        public string Beats { get; set; }
        /// <summary>공격 보정(+0.2 = +20%). RangedAtk는 원거리(사거리 2.5m 초과)에만 더한다.</summary>
        public float Atk { get; set; }
        public float RangedAtk { get; set; }
        /// <summary>받는 피해 배율.</summary>
        public float Taken { get; set; } = 1f;
        public float Speed { get; set; } = 1f;
        public float Heal { get; set; } = 1f;
        /// <summary>원거리 사거리 +m.</summary>
        public float Range { get; set; }
        public float Morale { get; set; }
        /// <summary>시작 6초 은신.</summary>
        public bool Stealth { get; set; }
        /// <summary>돌발 사건 룰렛에서 '방어' 칸 가중치 +.</summary>
        public float WheelSuccess { get; set; }
        /// <summary>적이 고를 때: 분대에 이 직업이 한 명 있을 때마다 가중치 +1.</summary>
        public List<string> Prefer { get; set; } = new List<string>();
    }

    /// <summary>
    /// 돌발 사건(전투 중 창). Bad/Good 효과: hurt(피해, 최대 체력 비율) · stun(기절 초) · weaken(공격 −) · rage(공격 +) · mend(회복) · rally(사기) · spawn(적 증원 수).
    /// Bad는 우리에게 불리하게, Good은 우리에게 유리하게 쓴다. Counters: "class:id" · "trait:id"(인원수만큼, 최대 3) · "defense:id" · "weather:id" · "strategy:id" · "bond:friends" → 방어 가중치(음수면 실패 쪽).
    /// </summary>
    public sealed class TrialIncidentDef
    {
        /// <summary>방어 판정 장치: roulette(룰렛) · slot(슬롯 머신). 비우면 SlotShare 확률로 고른다.</summary>
        public string Device { get; set; }
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public Dictionary<string, float> WeatherWeight { get; set; } = new Dictionary<string, float>();
        public string Bad { get; set; }
        public float BadPower { get; set; }
        public float BadSeconds { get; set; }
        public string BadText { get; set; }
        public string Good { get; set; }
        public float GoodPower { get; set; }
        public float GoodSeconds { get; set; }
        public string GoodText { get; set; }
        public Dictionary<string, float> Counters { get; set; } = new Dictionary<string, float>();
    }

    /// <summary>룰렛 칸. BadScale·GoodScale: 사건의 나쁜·좋은 효과를 몇 배로 적용하나.</summary>
    public sealed class TrialOutcomeDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public float Weight { get; set; }
        public float BadScale { get; set; }
        public float GoodScale { get; set; }
    }

    /// <summary>
    /// 운명 효과 하나(전투 시작 카드·주사위). target: ally · enemy. kind: atk(공격 ±) · taken(받는 피해 ±) · morale(사기 ±) · heal(최대 체력 비율 회복) · hurt(최대 체력 비율 피해) · stun(기절 초).
    /// seconds: atk·taken이 얼마나 가나(전투 시작부터).
    /// </summary>
    public sealed class TrialOmenEffect
    {
        public string Target { get; set; } = "ally";
        public string Kind { get; set; }
        public float Power { get; set; }
        public float Seconds { get; set; }
    }

    /// <summary>운명의 카드 한 장. tone: good · bad · mixed (카드 앞면 색).</summary>
    public sealed class TrialOmenCardDef
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public string Tone { get; set; } = "good";
        public float Weight { get; set; } = 1f;
        public List<TrialOmenEffect> Effects { get; set; } = new List<TrialOmenEffect>();
    }

    /// <summary>기세 주사위 합계 구간 하나 (min~max).</summary>
    public sealed class TrialDiceBand
    {
        public int Min { get; set; }
        public int Max { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
        public List<TrialOmenEffect> Effects { get; set; } = new List<TrialOmenEffect>();
    }

    public sealed class TrialConfig
    {
        // 전장
        public float ArenaLength { get; set; } = 40f;
        public float ArenaDepth { get; set; } = 6f;
        public float StepSeconds { get; set; } = 0.05f;
        public float TimeLimit { get; set; } = 150f;
        /// <summary>분대가 적 분대와 이만큼 가까워지면 각자 싸운다.</summary>
        public float EngageDistance { get; set; } = 7f;

        // 전투 공식
        public float DefenseFactor { get; set; } = 0.5f;
        public float DamageSpread { get; set; } = 0.1f;
        public float BaseAccuracy { get; set; } = 0.92f;
        public float FlyerTakenFromRanged { get; set; } = 1.3f;
        public float LevelStat { get; set; } = 0.08f;
        public float EnemyLevelScale { get; set; } = 0.08f;
        /// <summary>모든 유닛 체력 배율 (전투 길이 조절).</summary>
        public float HpScale { get; set; } = 1.7f;
        /// <summary>적 분대 수 = 기본 + 시험 레벨 / 나눔 (최대 4).</summary>
        public int EnemySquadsBase { get; set; } = 1;
        public int EnemySquadsDivisor { get; set; } = 2;
        public float MoraleStart { get; set; } = 60f;
        public float MoralePerFriend { get; set; } = 10f;

        // 날씨·이벤트
        public float WeatherInterval { get; set; } = 10f;
        public float WeatherChangeChance { get; set; } = 0.45f;
        public float EventInterval { get; set; } = 8f;
        public float EventChance { get; set; } = 0.4f;
        /// <summary>특성 판정(겁쟁이 도주·광폭화) 간격(초).</summary>
        public float TraitCheckInterval { get; set; } = 1f;

        // 이벤트 세부
        public int LightningStrikesMin { get; set; } = 2;
        public int LightningStrikesMax { get; set; } = 3;
        public float LightningRodWeight { get; set; } = 4f;
        public float MetalWeight { get; set; } = 1.5f;
        public float FlyerLightningWeight { get; set; } = 1.6f;
        public float RodChargeChance { get; set; } = 0.55f;
        public float LightningDamage { get; set; } = 32f;
        public float SinkholeRadius { get; set; } = 2.6f;
        public float SinkholeFallChance { get; set; } = 0.55f;
        public float HeavyFallMultiplier { get; set; } = 1.5f;
        public float MadnessChance { get; set; } = 0.5f;
        public float CowardFleeOnMadness { get; set; } = 0.6f;
        public float ConfuseChance { get; set; } = 0.12f;
        public float SupplyHeal { get; set; } = 0.25f;
        public float SiegeTrapChance { get; set; } = 0.45f;
        /// <summary>한 전투에서 공성 돌격 상한. 넘으면 다른 재앙으로 바뀐다.</summary>
        public int SiegeMax { get; set; } = 2;

        // 특성 세부
        public float CowardFleeChance { get; set; } = 0.12f;
        public float CowardHpThreshold { get; set; } = 0.4f;
        public float FriendFleeMultiplier { get; set; } = 0.7f;
        public float BardFleeMultiplier { get; set; } = 0.5f;
        public float BerserkHpThreshold { get; set; } = 0.35f;
        public float BerserkAtk { get; set; } = 0.8f;
        public float GamblerJackpot { get; set; } = 0.25f;
        public float GamblerBackfire { get; set; } = 0.08f;
        public float StormKinAtk { get; set; } = 0.25f;

        // 정산
        public int StartGold { get; set; } = 300;
        public int WinGold { get; set; } = 160;
        public int WinGoldPerLevel { get; set; } = 40;
        public int LoseGold { get; set; } = 60;
        public int XpKill { get; set; } = 12;
        public int XpSurvive { get; set; } = 20;
        public int XpWin { get; set; } = 30;
        public int XpPerLevel { get; set; } = 60;
        public int RecruitCost { get; set; } = 120;
        public int FortressUpgradeCost { get; set; } = 200;
        public int MaxFortressLevel { get; set; } = 5;
        public float FortressHpPerLevel { get; set; } = 0.05f;
        public float OvercomeChance { get; set; } = 0.25f;
        public float GainRodChance { get; set; } = 0.3f;
        public float GainCowardChance { get; set; } = 0.2f;
        public int SquadSize { get; set; } = 4;

        // 전략·돌발 사건 (전투 전 전략 선택, 선전포고, 전투 중 룰렛)
        public float CounterAtk { get; set; } = 0.15f;
        public float CounteredAtk { get; set; } = -0.1f;
        public float CounterWheel { get; set; } = 1f;
        public bool IncidentsEnabled { get; set; } = true;
        public float IncidentFirst { get; set; } = 12f;
        public float IncidentInterval { get; set; } = 14f;
        public float IncidentChance { get; set; } = 0.55f;
        public int IncidentMax { get; set; } = 3;
        /// <summary>참이면 돌발 사건 판정이 끝날 때까지 전투가 멈춘다(옛 방식). 거짓이면 판정 창이 옆에 뜨고 전투는 계속된다.</summary>
        public bool IncidentPausesBattle { get; set; }
        /// <summary>전투가 계속될 때 판정을 기다리는 시간(전투 초). 지나면 화면이 자동으로 돌린다.</summary>
        public float IncidentDecisionSeconds { get; set; } = 12f;
        /// <summary>방어 가중치 v(양수) → 방어 +v, 대성공 +v×이 값. 음수면 실패 +|v|, 대실패 +|v|×이 값.</summary>
        public float WheelEdgeShare { get; set; } = 0.5f;
        public float GamblerWheel { get; set; } = 1f;
        /// <summary>돌발 사건의 장치를 정하지 않았을 때 슬롯 머신이 나올 확률(나머지는 룰렛).</summary>
        public float SlotShare { get; set; } = 0.5f;

        // 전투 시작: 운명의 카드(뽑을 장 수 중 하나 고르기) + 기세 주사위
        public int OmenDrawCount { get; set; } = 3;
        public int DiceCount { get; set; } = 2;
        public int DiceSides { get; set; } = 6;
        /// <summary>과적재 도박이 있으면 주사위를 하나 더 굴려 높은 DiceCount개를 쓴다.</summary>
        public int GamblerExtraDice { get; set; } = 1;
        /// <summary>
        /// 필살기 컷신: 육성한 주민(의용병·적·소환수 제외)의 UltimateEvery번째 능력 발동마다 카메라를 당기고 삽화 + 기술 이름 + 외침 컷신을 띄운다.
        /// 기술 이름은 "능력_변형"(예: volley_mage)을 먼저, 없으면 능력 ID로 찾는다. 외침은 대사 트리거 "cutin_능력"(없으면 "cutin").
        /// </summary>
        public bool CutInEnabled { get; set; } = true;
        public Dictionary<string, string> SkillNames { get; set; } = new Dictionary<string, string>();
        /// <summary>필살기 컷신 사이 최소 간격(전투 초).</summary>
        public float CutInGap { get; set; } = 10f;
        /// <summary>한 인물의 능력 발동 몇 번째마다 필살기 컷신인가(3이면 3·6·9번째).</summary>
        public int UltimateEvery { get; set; } = 3;
        /// <summary>컷신 동안 전투 속도 배율(0이면 멈춤).</summary>
        public float CutInSlowMo { get; set; } = 0f;
        /// <summary>컷신 길이(실제 초).</summary>
        public float CutInSeconds { get; set; } = 2.6f;

        public string SkillName(string ability, string variant) =>
            variant != null && SkillNames.TryGetValue(ability + "_" + variant, out var v) ? v : SkillNames.TryGetValue(ability ?? "", out var n) ? n : ability;
        public List<TrialOmenCardDef> OmenCards { get; set; } = new List<TrialOmenCardDef>();
        public List<TrialDiceBand> DiceBands { get; set; } = new List<TrialDiceBand>();
        /// <summary>요새 레벨(1부터) → 분대 수.</summary>
        public List<int> SquadsByLevel { get; set; } = new List<int>();

        public List<TrialClassDef> Classes { get; set; } = new List<TrialClassDef>();
        public List<TrialTraitDef> Traits { get; set; } = new List<TrialTraitDef>();
        /// <summary>Talehold 특성 ID → 프로토 특성 ID.</summary>
        public Dictionary<string, string> TraitMap { get; set; } = new Dictionary<string, string>();
        /// <summary>Talehold 특성에서 오지 않는 프로토 특성과 붙을 확률(주민마다 시드로 고정).</summary>
        public Dictionary<string, float> ExtraTraitChance { get; set; } = new Dictionary<string, float>();
        public List<TrialWeatherDef> Weathers { get; set; } = new List<TrialWeatherDef>();
        public List<TrialEventDef> Events { get; set; } = new List<TrialEventDef>();
        public List<TrialEnemyDef> Enemies { get; set; } = new List<TrialEnemyDef>();
        public List<TrialDefenseDef> Defenses { get; set; } = new List<TrialDefenseDef>();
        public List<TrialLineDef> Lines { get; set; } = new List<TrialLineDef>();
        public List<TrialStrategyDef> Strategies { get; set; } = new List<TrialStrategyDef>();
        public List<TrialIncidentDef> Incidents { get; set; } = new List<TrialIncidentDef>();
        public List<TrialOutcomeDef> Outcomes { get; set; } = new List<TrialOutcomeDef>();

        public TrialClassDef Class(string id) => Classes.Find(c => c.Id == id);
        public TrialWeatherDef Weather(string id) => Weathers.Find(w => w.Id == id);
        public string TraitName(string id) => Traits.Find(t => t.Id == id)?.Name ?? id;
        public TrialStrategyDef Strategy(string id) => Strategies.Find(t => t.Id == id);

        /// <summary>예전 trial.json에 새 목록(전략·돌발 사건·룰렛·대사)이 없으면 기본값으로 채운다.</summary>
        public TrialConfig EnsureDefaults()
        {
            var d = CreateDefault();
            if (Strategies.Count == 0) Strategies.AddRange(d.Strategies);
            if (Incidents.Count == 0) Incidents.AddRange(d.Incidents);
            if (Outcomes.Count == 0) Outcomes.AddRange(d.Outcomes);
            if (OmenCards.Count == 0) OmenCards.AddRange(d.OmenCards);
            if (DiceBands.Count == 0) DiceBands.AddRange(d.DiceBands);
            if (SkillNames == null) SkillNames = new Dictionary<string, string>();
            foreach (var kv in d.SkillNames) if (!SkillNames.ContainsKey(kv.Key)) SkillNames[kv.Key] = kv.Value;
            foreach (var trig in d.Lines.Select(l => l.Trigger).Distinct().ToList())
                if (!Lines.Any(l => l.Trigger == trig)) Lines.AddRange(d.Lines.Where(l => l.Trigger == trig));
            return this;
        }

        static Dictionary<string, float> A(params object[] kv)
        {
            var d = new Dictionary<string, float>();
            for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = System.Convert.ToSingle(kv[i + 1]);
            return d;
        }

        static TrialClassDef C(string id, string name, string row, float hp, float atk, float def, float range, float speed, float cd,
            string targeting, string ability, float abilityCd, float power, string model, Dictionary<string, float> affinity, bool metal = false, bool heavy = false) =>
            new TrialClassDef
            {
                Id = id, Name = name, Row = row, Hp = hp, Atk = atk, Def = def, Range = range, Speed = speed, Cooldown = cd,
                Targeting = targeting, Ability = ability, AbilityCooldown = abilityCd, AbilityPower = power, Model = model,
                Affinity = affinity, Metal = metal, Heavy = heavy,
            };

        static TrialOmenEffect Fx(string target, string kind, float power, float seconds) => new TrialOmenEffect { Target = target, Kind = kind, Power = power, Seconds = seconds };
        static TrialOmenCardDef Card(string id, string name, string desc, string tone, float weight, params TrialOmenEffect[] fx) =>
            new TrialOmenCardDef { Id = id, Name = name, Description = desc, Tone = tone, Weight = weight, Effects = new List<TrialOmenEffect>(fx) };
        static TrialDiceBand Band(int min, int max, string name, string desc, params TrialOmenEffect[] fx) =>
            new TrialDiceBand { Min = min, Max = max, Name = name, Description = desc, Effects = new List<TrialOmenEffect>(fx) };

        static TrialLineDef L(string trigger, string only, params string[] lines) => new TrialLineDef { Trigger = trigger, Only = only, Lines = new List<string>(lines) };

        public static TrialConfig CreateDefault()
        {
            var c = new TrialConfig();
            c.SquadsByLevel.AddRange(new[] { 2, 3, 3, 4, 4 });
            c.Classes.AddRange(new[]
            {
                C("tank", "방패병", "front", 230, 11, 10, 1.2f, 1.2f, 1.2f, "nearest", "taunt", 0, 4f, "gruk", A("str", 1, "wil", 1, "melee", 2, "job:knight", 4, "job:soldier", 3, "trait:brave", 3), metal: true, heavy: true),
                C("warrior", "전사", "front", 150, 21, 5, 1.2f, 1.6f, 0.9f, "nearest", "cleave", 0, 0.35f, "garon", A("str", 2, "melee", 3, "job:soldier", 4, "trait:berserker", 4)),
                C("ranged", "궁수·마법사", "back", 95, 16, 2, 8f, 1.4f, 1.1f, "nearest", "volley", 3.3f, 1.6f, "riel", A("agi", 1, "int", 1, "ranged", 4, "magic", 3, "job:scout", 3)),
                C("healer", "사제", "back", 90, 7, 2, 7f, 1.3f, 1.5f, "weakest", "heal", 1.6f, 16f, "mira", A("wil", 1, "healing", 5, "job:healer", 6, "trait:kind", 2)),
                C("flyer", "그리핀 기수", "air", 120, 17, 3, 1.3f, 3.4f, 0.9f, "backline", "dive", 0, 1.6f, "pia", A("agi", 2, "dex", 1, "job:scout", 2, "trait:open_minded", 1)),
                C("summoner", "네크로맨서", "back", 85, 9, 2, 7f, 1.2f, 1.6f, "nearest", "summon", 8f, 3f, "oswald", A("int", 2, "magic", 4, "trait:cynic", 3, "trait:war_trauma", 2)),
                C("bard", "음유시인", "back", 100, 8, 3, 6f, 1.4f, 1.3f, "nearest", "hymn", 10f, 10f, "hanel", A("cha", 3, "command", 2, "job:innkeeper", 5, "trait:drunkard", 1)),
                C("rogue", "암살자", "front", 105, 19, 3, 1.1f, 2.6f, 0.8f, "backline", "ambush", 0, 2.5f, "ella", A("agi", 2, "dex", 2, "job:gatherer", 3, "trait:rebel", 2, "trait:sharp_tongue", 2)),
                C("engineer", "공병·연금술사", "back", 105, 10, 4, 7f, 1.3f, 1.4f, "cluster", "bomb", 3f, 18f, "bron", A("dex", 1, "int", 1, "craft", 4, "job:smith", 5, "job:carpenter", 4, "job:laborer", 3)),
                C("paladin", "성기사", "front", 190, 15, 8, 1.2f, 1.3f, 1.1f, "nearest", "aegis", 9f, 20f, "albert", A("wil", 2, "cha", 1, "melee", 1, "healing", 1, "trait:honorable", 4, "trait:loyal", 3), metal: true, heavy: true),
                C("druid", "드루이드", "back", 100, 9, 3, 7f, 1.3f, 1.4f, "cluster", "entangle", 9f, 2.5f, "thor", A("wil", 1, "farming", 4, "job:farmer", 5, "trait:humble", 2)),
                C("lancer", "창기병·드래곤 나이트", "front", 160, 18, 6, 1.6f, 2.0f, 1.0f, "nearest", "charge", 11f, 2.2f, "cedric", A("str", 1, "agi", 1, "command", 2, "job:knight", 4, "trait:proud", 2), metal: true),
            });
            c.Traits.AddRange(new[]
            {
                new TrialTraitDef { Id = "rod", Name = "피뢰침 체질", Description = "낙뢰 표적이 될 확률 ×4. 맞으면 감전되거나 오히려 충전된다." },
                new TrialTraitDef { Id = "coward", Name = "겁쟁이", Description = "체력이 낮거나 분대원이 쓰러지면 도주 판정. 친구가 곁에 있으면 덜 도망친다." },
                new TrialTraitDef { Id = "berserk", Name = "광폭화", Description = "체력이 낮아지면 공격력이 크게 오르고 방어가 무너진다. 광기 파동에 반드시 반응." },
                new TrialTraitDef { Id = "gambler", Name = "과적재 도박", Description = "능력이 가끔 대박(×2.5) 나거나 자기에게 터진다." },
                new TrialTraitDef { Id = "brave", Name = "용맹", Description = "도주·혼란에 걸리지 않고 곁의 아군 사기를 올린다." },
                new TrialTraitDef { Id = "stormkin", Name = "폭풍 친화", Description = "폭우·강풍 속에서 공격력 +25%." },
                new TrialTraitDef { Id = "lucky", Name = "행운아", Description = "나쁜 이벤트 결과를 한 번 다시 굴린다." },
            });
            foreach (var kv in new[] { ("coward", "coward"), ("brave", "brave"), ("overcomer", "brave"), ("berserker", "berserk"), ("drunkard", "gambler"), ("war_trauma", "coward") })
                c.TraitMap[kv.Item1] = kv.Item2;
            c.ExtraTraitChance["rod"] = 0.2f;
            c.ExtraTraitChance["gambler"] = 0.12f;
            c.ExtraTraitChance["stormkin"] = 0.15f;
            c.ExtraTraitChance["lucky"] = 0.12f;
            c.Weathers.AddRange(new[]
            {
                new TrialWeatherDef { Id = "clear", Name = "맑음", Weight = 3f, Line = "weather_clear" },
                new TrialWeatherDef { Id = "rain", Name = "폭우", Weight = 2f, RangedAccuracy = -0.12f, HealMultiplier = 1f, BombFizzle = 0.4f, Line = "weather_rain" },
                new TrialWeatherDef { Id = "wind", Name = "강풍", Weight = 1.5f, RangedAccuracy = -0.18f, FlyerSpeed = 0.6f, Line = "weather_wind" },
                new TrialWeatherDef { Id = "fog", Name = "짙은 안개", Weight = 1.5f, RangedAccuracy = -0.1f, RangeMultiplier = 0.7f, RogueCrit = 0.25f, FleeMultiplier = 1.5f, Line = "weather_fog" },
            });
            c.Events.AddRange(new[]
            {
                new TrialEventDef { Id = "lightning", Name = "낙뢰 폭풍", WeatherWeight = A("clear", 0.3, "rain", 2.5, "wind", 1.2, "fog", 0.6) },
                new TrialEventDef { Id = "sinkhole", Name = "지반 침하", WeatherWeight = A("clear", 1, "rain", 1.8, "wind", 0.8, "fog", 1) },
                new TrialEventDef { Id = "pulse", Name = "보급/광기 파동", WeatherWeight = A("clear", 1.3, "rain", 0.8, "wind", 1, "fog", 1.6) },
                new TrialEventDef { Id = "siege", Name = "공성 돌격", WeatherWeight = A("clear", 1, "rain", 0.7, "wind", 1, "fog", 1.4) },
                new TrialEventDef { Id = "gust", Name = "돌풍", WeatherWeight = A("clear", 0.2, "rain", 0.5, "wind", 3, "fog", 0.2) },
            });
            c.Enemies.AddRange(new[]
            {
                new TrialEnemyDef { Name = "트롤 방패꾼", Class = "tank" }, new TrialEnemyDef { Name = "오크 전사", Class = "warrior" },
                new TrialEnemyDef { Name = "고블린 궁수", Class = "ranged" }, new TrialEnemyDef { Name = "오크 주술사", Class = "healer" },
                new TrialEnemyDef { Name = "하피", Class = "flyer" }, new TrialEnemyDef { Name = "해골 술사", Class = "summoner" },
                new TrialEnemyDef { Name = "북잡이", Class = "bard" }, new TrialEnemyDef { Name = "고블린 자객", Class = "rogue" },
                new TrialEnemyDef { Name = "폭탄광", Class = "engineer" }, new TrialEnemyDef { Name = "타락 기사", Class = "paladin" },
                new TrialEnemyDef { Name = "늪 주술사", Class = "druid" }, new TrialEnemyDef { Name = "늑대 기수", Class = "lancer" },
            });
            c.Defenses.AddRange(new[]
            {
                new TrialDefenseDef { Id = "wall", Name = "성벽 보강", Description = "전열 아군 체력 +20%", Cost = 120 },
                new TrialDefenseDef { Id = "ballista", Name = "노포", Description = "6초마다 체력이 가장 많은 적에게 35 피해", Cost = 150 },
                new TrialDefenseDef { Id = "tower", Name = "망루", Description = "원거리 사거리 +2m, 명중 +10%", Cost = 110 },
                new TrialDefenseDef { Id = "shrine", Name = "제단", Description = "아군 전원 초당 체력 2 회복", Cost = 140 },
                new TrialDefenseDef { Id = "traps", Name = "함정 지대", Description = "아군 진영 앞을 처음 밟는 적에게 25 피해·2초 묶임", Cost = 100 },
            });
            c.Lines.AddRange(new[]
            {
                L("start", null, "가자!", "시험의 장이다. 물러서지 마라!", "요새를 위하여!"),
                L("start", "tank", "내 뒤에 서!", "방패 올려!"),
                L("start", "bard", "자, 박자 맞춰서!"),
                L("start", "coward", "저, 정말 싸워야 해…?"),
                L("kill", null, "하나 쓰러뜨렸다!", "다음!", "{1}, 끝이다."),
                L("kill", "rogue", "그림자에서 왔지."),
                L("kill", "berserk", "더! 더 와라!"),
                L("allyDown", null, "{1}!", "안 돼, {1}!", "{1}의 원수를 갚겠다!"),
                L("lowHp", null, "윽… 아직이야.", "버틸 수 있어…"),
                L("flee", "coward", "난 못 해! 도망칠래!", "살려 줘!"),
                L("rally", null, "돌아왔어… 같이 싸울게.", "미안, 다시 싸울게!"),
                L("rage", "berserk", "으아아아! 다 부숴 버리겠다!", "피, 피를 보자!"),
                L("heal", "healer", "버텨요, {1}!", "빛이여, {1}를 지켜 주소서."),
                L("summon", "summoner", "일어나라, 망자여.", "뼈의 군단이여!"),
                L("hymn", "bard", "노래가 끝나기 전엔 안 쓰러져!", "♪ 요새의 노래를!"),
                L("bomb", "engineer", "불붙인다, 피해!", "이번 건 좀 셀걸!"),
                L("jackpot", "gambler", "대박이다!", "봤냐, 이게 도박이야!"),
                L("backfire", "gambler", "으악, 이게 왜 나한테…!", "망했다…!"),
                L("charge", "lancer", "돌격!", "길을 열어라!"),
                L("dive", "flyer", "하늘에서 간다!", "후열을 노려라!"),
                L("entangle", "druid", "땅이여, 붙잡아라.", "뿌리가 너희를 묶는다."),
                L("aegis", "paladin", "빛의 가호를!", "아직 쓰러질 때가 아니다."),
                L("struck", null, "끄악! 번개가…!", "몸이 저려…!"),
                L("charged", "rod", "번개가… 내 안에서 끓는다!", "하하, 힘이 넘쳐!"),
                L("fall", null, "땅이 꺼진다!", "으아악, 발밑이!"),
                L("confused", null, "어, 여긴 어디지…?", "누가 적이야?!"),
                L("supply", null, "보급이다! 살았다!", "물자가 왔다!"),
                L("madness", null, "머리가… 이상해…", "무슨 소리가 들려…"),
                L("siege", null, "공성추다! 막아!", "뒤에서 더 온다!"),
                L("gust", "flyer", "바람이… 날개가 안 버텨!"),
                L("weather_rain", null, "비다. 활시위가 젖겠군.", "빗소리에 발소리가 묻힌다."),
                L("weather_wind", null, "바람이 거세다. 화살이 흔들려.", "날개 단 놈들, 조심해!"),
                L("weather_fog", null, "안개… 아무것도 안 보여.", "그림자 조심해."),
                L("weather_clear", null, "하늘이 갰다!", "잘 보인다, 겨눠!"),
                L("victory", null, "이겼다!", "시험을 통과했다!"),
                L("defeat", null, "물러나라… 다음엔 꼭.", "여기까지인가…"),
                // 선전포고와 전투 전 대화 ({0} 말하는 사람, {1} 상대)
                L("declare", null, "나는 {0}. 너희 요새는 오늘 무너진다!", "항복하라, {1}. 아니면 시체로 남을 것이다.", "이 땅은 우리 것이다. 칼을 뽑아라!", "겁쟁이들의 요새여, 문을 열어라!"),
                L("declare", "paladin", "빛은 이미 너희를 버렸다, {1}.", "타락한 맹세의 무게를 느껴 보아라."),
                L("declare", "summoner", "죽음은 끝이 아니지. 너희도 곧 알게 될 것이다.", "오늘 밤, 내 군단이 늘어나겠군."),
                L("declare", "lancer", "늑대들이 굶주렸다. 길을 비켜라!", "한 번의 돌격으로 끝내 주마."),
                L("declare", "tank", "내 방패를 넘을 수 있다면 넘어 봐라!"),
                L("reply", null, "{1}, 요새의 문은 열리지 않는다!", "오늘 쓰러지는 건 너희다.", "말이 많군. 칼로 대답하지."),
                L("reply", "coward", "그, 그래도 우린 안 물러나… 아마도.", "누, 누가 무섭대?!"),
                L("reply", "brave", "물러설 곳은 없다. 그러니 앞으로 간다!", "{1}, 네 이름은 오늘로 끝이다."),
                L("reply", "bard", "좋아, 오늘의 노래 제목은 '{1}의 몰락'이다!"),
                L("reply", "gambler", "내 전 재산을 우리 승리에 걸지!"),
                L("reply", "berserk", "말은 됐고, 피나 보자!"),
                L("strategy_assault", null, "정면으로 밀어붙인다! 돌격!", "망설이지 마라, 앞으로!"),
                L("strategy_shield", null, "방패를 맞대라. 한 발짝도 내주지 마!", "대열을 지켜라, 버티면 이긴다!"),
                L("strategy_flank", null, "놈들 옆구리로 돈다. 소리 내지 마.", "그림자처럼 움직여."),
                L("strategy_volley", null, "활과 지팡이를 앞으로! 일제 사격 준비!", "내가 신호하면 쏴라!"),
                L("strategy_hold", null, "서두르지 마라. 오래 버티는 쪽이 이긴다.", "숨 고르고, 서로를 지켜."),
                L("enemy_countered", null, "뭐?! 우리 진형을 읽었나!", "젠장, 대열을 바꿔라!"),
                L("enemy_counter", null, "흐흐, 그럴 줄 알았지.", "뻔한 수다!"),
                L("banter", null, "{1}, 끝나면 한잔하자.", "{1}, 등 뒤는 맡길게.", "{1}, 이번엔 내가 더 많이 쓰러뜨린다."),
                L("banter_reply", null, "약속이다, {1}.", "너나 조심해, {1}.", "흥, 두고 보자고."),
                L("pre_coward", "coward", "저, 정말 이 싸움 해야 돼…?", "다, 다리가 떨려…"),
                L("pre_reassure", null, "{1}, 내 옆에만 있어.", "괜찮아, {1}. 같이 살아서 돌아가자."),
                // 돌발 사건 룰렛 결과
                L("incident_great", null, "역으로 당해 봐라!", "기회다, 몰아쳐!"),
                L("incident_good", null, "막아냈다!", "휴, 운이 좋았어!"),
                L("incident_bad", null, "크윽… 당했다!", "이럴 수가!"),
                L("incident_disaster", null, "최악이야…!", "모두 흩어져!"),
                L("omen_good", null, "좋은 징조다!", "오늘은 운이 따른다."),
                L("cutin", null, "지금이다!", "여기서 끝낸다!", "내 차례다!"),
                L("cutin_volley", null, "한 발도 놓치지 않는다!", "쏴라, 쏴!"),
                L("cutin_heal", null, "아직 쓰러지면 안 돼!", "버텨, 내가 있잖아!"),
                L("cutin_summon", null, "일어나라, 망자들이여!", "내 부름에 답하라!"),
                L("cutin_hymn", null, "모두 노래를 들어라!", "목소리를 높여라!"),
                L("cutin_bomb", null, "다들 엎드려!", "불꽃놀이 시간이다!"),
                L("cutin_aegis", null, "내 뒤로 숨어!", "아무도 지나가지 못한다!"),
                L("cutin_entangle", null, "땅이여, 붙잡아라!", "움직이지 마!"),
                L("cutin_charge", null, "길을 열어라!", "돌격—!"),
                L("omen_bad", null, "불길한데…", "기분 탓이겠지…"),
                L("reroll", "lucky", "잠깐, 한 번 더!", "행운의 여신이여, 한 번만 더!"),
            });
            c.Strategies.AddRange(new[]
            {
                new TrialStrategyDef { Id = "assault", Name = "정면 돌격", Description = "공격 +20% · 이동 +25% · 받는 피해 +10%. 일제 사격에 강하고 방진에 약하다.", Beats = "volley", Atk = 0.2f, Taken = 1.1f, Speed = 1.25f, Prefer = new List<string> { "warrior", "lancer" } },
                new TrialStrategyDef { Id = "shield", Name = "방진", Description = "받는 피해 −25% · 이동 −25% · 공격 −5%. 정면 돌격에 강하고 우회 기습에 약하다.", Beats = "assault", Atk = -0.05f, Taken = 0.75f, Speed = 0.75f, Prefer = new List<string> { "tank", "paladin" } },
                new TrialStrategyDef { Id = "flank", Name = "우회 기습", Description = "시작 6초 은신 · 공격 +10% · 이동 +10%. 방진에 강하고 일제 사격에 약하다.", Beats = "shield", Atk = 0.1f, Speed = 1.1f, Stealth = true, Prefer = new List<string> { "rogue", "flyer" } },
                new TrialStrategyDef { Id = "volley", Name = "일제 사격", Description = "원거리 공격 +25% · 사거리 +1.5m · 근접 공격 −10%. 우회 기습에 강하고 정면 돌격에 약하다.", Beats = "flank", Atk = -0.1f, RangedAtk = 0.35f, Range = 1.5f, Prefer = new List<string> { "ranged", "engineer" } },
                new TrialStrategyDef { Id = "hold", Name = "지구전", Description = "회복 +40% · 사기 +15 · 돌발 사건 방어 확률 상승. 상성 없음.", Heal = 1.4f, Morale = 15f, WheelSuccess = 1.5f, Prefer = new List<string> { "healer", "druid", "bard" } },
            });
            c.Outcomes.AddRange(new[]
            {
                new TrialOutcomeDef { Id = "great", Name = "대성공", Weight = 1f, BadScale = 0f, GoodScale = 1f },
                new TrialOutcomeDef { Id = "success", Name = "방어 성공", Weight = 3f, BadScale = 0f, GoodScale = 0f },
                new TrialOutcomeDef { Id = "partial", Name = "일부 피해", Weight = 2f, BadScale = 0.5f, GoodScale = 0f },
                new TrialOutcomeDef { Id = "fail", Name = "실패", Weight = 3f, BadScale = 1f, GoodScale = 0f },
                new TrialOutcomeDef { Id = "disaster", Name = "대실패", Weight = 1f, BadScale = 1.6f, GoodScale = 0f },
            });
            c.Incidents.AddRange(new[]
            {
                new TrialIncidentDef { Id = "arrows", Name = "매복 화살비", Description = "숲에서 화살이 비처럼 쏟아진다!", WeatherWeight = A("clear", 1.4, "rain", 0.8, "wind", 0.6, "fog", 1.2),
                    Bad = "hurt", BadPower = 0.22f, BadText = "화살비에 분대가 꿰뚫렸다", Good = "hurt", GoodPower = 0.12f, GoodText = "방패로 받아내고 숲으로 반격 사격",
                    Counters = A("class:tank", 1.5, "class:paladin", 1.5, "defense:tower", 1, "strategy:shield", 2, "strategy:assault", -1, "weather:wind", 1, "weather:fog", -1) },
                new TrialIncidentDef { Id = "reinforce", Name = "적 증원", Description = "북소리와 함께 적 증원이 언덕을 넘어온다!", WeatherWeight = A("clear", 1, "rain", 0.8, "wind", 1, "fog", 1.5),
                    Bad = "spawn", BadPower = 3f, BadText = "적 증원이 합류했다", Good = "hurt", GoodPower = 0.15f, GoodText = "증원이 함정 지대에 걸려 흩어졌다",
                    Counters = A("class:engineer", 2, "defense:traps", 2, "defense:ballista", 1, "class:flyer", 1, "strategy:flank", 1, "weather:fog", -1) },
                new TrialIncidentDef { Id = "desertion", Name = "탈영 조짐", Description = "겁에 질린 병사들이 자꾸 뒤를 돌아본다…", WeatherWeight = A("clear", 0.8, "rain", 1.3, "wind", 1, "fog", 1.6),
                    Bad = "rally", BadPower = 25f, BadText = "사기가 꺾이고 겁쟁이들이 흔들린다", Good = "rally", GoodPower = 15f, GoodSeconds = 15f, GoodText = "서로를 다잡아 오히려 사기가 올랐다",
                    Counters = A("class:bard", 2.5, "trait:brave", 1.5, "trait:coward", -1, "bond:friends", 1, "strategy:hold", 1) },
                new TrialIncidentDef { Id = "miasma", Name = "독 안개", Description = "늪에서 보랏빛 독기가 피어오른다.", WeatherWeight = A("clear", 0.7, "rain", 1.2, "wind", 0.5, "fog", 2),
                    Bad = "weaken", BadPower = 0.3f, BadSeconds = 12f, BadText = "독기에 팔다리가 무거워졌다", Good = "mend", GoodPower = 0.2f, GoodText = "해독 주문이 오히려 상처까지 아물게 했다",
                    Counters = A("class:healer", 2, "class:druid", 2, "weather:wind", 2, "weather:fog", -1, "strategy:hold", 1) },
                new TrialIncidentDef { Id = "fire", Name = "화공", Description = "적이 기름 항아리를 던져 불을 질렀다!", WeatherWeight = A("clear", 1.3, "rain", 0.5, "wind", 1.6, "fog", 0.7),
                    Bad = "hurt", BadPower = 0.3f, BadText = "불길이 대열을 휩쓸었다", Good = "hurt", GoodPower = 0.15f, GoodText = "바람이 바뀌어 불길이 적에게 번졌다",
                    Counters = A("weather:rain", 3, "weather:wind", -1.5, "class:druid", 1, "class:engineer", 1, "strategy:flank", 1, "strategy:shield", -1) },
                new TrialIncidentDef { Id = "champion", Name = "적 용사의 일기토", Description = "적 용사가 앞으로 나와 결투를 청한다!", WeatherWeight = A("clear", 1.2, "rain", 1, "wind", 1, "fog", 0.8),
                    Bad = "rage", BadPower = 0.35f, BadSeconds = 15f, BadText = "결투에 져서 적의 기세가 하늘을 찌른다", Good = "stun", GoodPower = 2.5f, GoodText = "우리 용사가 이겨 적이 얼어붙었다",
                    Counters = A("class:warrior", 1.5, "class:lancer", 1.5, "class:paladin", 1, "trait:berserk", 1, "trait:brave", 1, "strategy:assault", 1.5, "trait:coward", -0.5) },
            });
            foreach (var (k, v) in new[]
            {
                ("volley", "일제 사격"), ("volley_mage", "화염구"), ("heal", "치유의 손길"), ("summon", "망자 소환"), ("hymn", "전장의 찬가"),
                ("bomb", "화약 폭탄"), ("aegis", "수호의 방벽"), ("entangle", "덩굴 속박"), ("charge", "돌격 창"), ("charge_dragon", "용의 숨결"),
                ("taunt", "도발"), ("cleave", "회전 베기"), ("dive", "급강하"), ("ambush", "기습"),
            }) c.SkillNames[k] = v;
            c.OmenCards.AddRange(new[]
            {
                Card("dawn_march", "새벽의 진군", "해 뜨기 전에 진을 쳤다. 첫 돌격이 날카롭다.", "good", 1f, Fx("ally", "atk", 0.15f, 20f)),
                Card("blessed_shield", "축복받은 방패", "사제가 밤새 방패에 기도를 새겼다.", "good", 1f, Fx("ally", "taken", -0.2f, 25f)),
                Card("supply_cart", "보급 마차", "늦게 도착한 마차에 약초와 빵이 가득하다.", "good", 1f, Fx("ally", "heal", 0.25f, 0f)),
                Card("first_strike", "선제 기습", "정찰대가 적 진영에 불화살을 먼저 날렸다.", "good", 0.9f, Fx("enemy", "hurt", 0.1f, 0f)),
                Card("crows", "까마귀 떼", "까마귀가 진영 위를 맴돈다. 불길하다.", "bad", 0.7f, Fx("ally", "morale", -15f, 0f)),
                Card("cursed_blades", "저주받은 칼날", "적의 칼날이 검게 빛난다.", "bad", 0.7f, Fx("enemy", "atk", 0.15f, 20f)),
                Card("dust_storm", "흙먼지 폭풍", "모래바람이 양쪽 모두를 덮친다.", "mixed", 0.8f, Fx("enemy", "stun", 1.5f, 0f), Fx("ally", "atk", -0.1f, 10f)),
                Card("war_drums", "전쟁의 북소리", "양쪽 진영에서 북소리가 울린다.", "mixed", 0.8f, Fx("ally", "morale", 20f, 0f), Fx("enemy", "morale", 10f, 0f)),
            });
            c.DiceBands.AddRange(new[]
            {
                Band(2, 3, "대흉", "발이 얼어붙는다.", Fx("ally", "morale", -20f, 0f), Fx("ally", "atk", -0.1f, 15f)),
                Band(4, 5, "흉", "어딘가 기운이 없다.", Fx("ally", "morale", -10f, 0f)),
                Band(6, 8, "평", "평소와 같다."),
                Band(9, 10, "길", "기세가 오른다!", Fx("ally", "morale", 10f, 0f), Fx("ally", "atk", 0.08f, 15f)),
                Band(11, 12, "대길", "하늘이 돕는다!", Fx("ally", "atk", 0.15f, 20f), Fx("ally", "heal", 0.1f, 0f)),
            });
            return c;
        }
    }
}
