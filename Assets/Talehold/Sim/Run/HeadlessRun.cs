using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Run
{
    /// <summary>성주 대신 Command를 보내는 봇 (08 8.9). View와 같은 경로(World.Enqueue)만 쓴다.</summary>
    public interface IBot
    {
        string Name { get; }
        /// <summary>매 틱 시작 전에 불린다. 판단 시각(06:00, 경보)인지는 봇이 본다.</summary>
        void BeforeTick(World world);
    }

    /// <summary>방치: 아무 Command도 보내지 않는다. 하한선.</summary>
    public sealed class IdleBot : IBot
    {
        public string Name => "idle";

        /// <summary>규칙 6 (idle): urgent만 기본 선택(시계가 멈추지 않게), request는 만료.</summary>
        public void BeforeTick(World world)
        {
            foreach (var d in world.Decisions.Items.Where(d => d.Urgent).ToList())
                world.Enqueue(new Events.ChooseDecisionCommand(d.Id, d.Storylet.Decision.DefaultChoice));
        }
    }

    /// <summary>
    /// 기본 봇 (08 8.9 basic). 매일 06:00에 규칙을 위에서부터 판단해 Command를 보낸다.
    /// 지금 켜진 규칙: 1 식량(농부 수), 2 군인(병사 2명). 나머지는 그 Command가 생길 때 켠다.
    /// 직무 ID는 봇의 운영 방침이다(게임 규칙 코드가 아니다).
    /// </summary>
    public sealed class BasicBot : IBot
    {
        const string Farmer = "farmer", Soldier = "soldier", Knight = "knight", None = "none", Gatherer = "gatherer";
        const int SoldiersWanted = 2;
        const string Laborer = "laborer", Handyman = "handyman";
        /// <summary>짓는 순서 (봇의 운영 방침): 식량 → 군사 → 저장 → 나머지.</summary>
        static readonly string[] BuildOrder = { "farm", "training_ground", "infirmary", "smithy", "storehouse", "tavern", "workshop", "shrine", "barracks", "armory" };

        /// <summary>인부가 없으면 무직 → 채집꾼 순으로 한 명을 인부로.</summary>
        static void EnsureLaborer(World world, List<Character> people, HashSet<CharacterId> assigned)
        {
            if (people.Any(c => c.JobId == Laborer)) return;
            var pick = people.Where(c => c.JobId == null || c.JobId == None).OrderBy(c => c.Id.Value).FirstOrDefault()
                ?? people.Where(c => c.JobId == Gatherer).OrderBy(c => c.Id.Value).FirstOrDefault();
            if (pick == null) return;
            world.Enqueue(new Economy.AssignJobCommand(pick.Id, Laborer));
            assigned.Add(pick.Id);
        }
        const int DecisionMinute = 6 * SimClock.MinutesPerHour;

        readonly GameData _data;
        readonly float _farmerDailyEstimate;

        public string Name => "basic";

        public BasicBot(GameData data)
        {
            _data = data;
            // 농부 1인 하루 산출 추정 = 시간당 산출 × 기본 일과 근무 시간 × 기술 5의 계수(1.0).
            var p = data.Economy.Production;
            float workHours = data.Schedule.Variants[data.Schedule.DefaultVariant]
                .Where(b => b.Slot == SlotIds.Work).Sum(b => b.To - b.From);
            _farmerDailyEstimate = data.Job(Farmer).Output.PerHour * workHours * (p.SkillFactorBase + 5 * p.SkillFactorPerLevel);
        }

        readonly HashSet<int> _considered = new HashSet<int>();

        public void BeforeTick(World world)
        {
            Decide(world);
            if (world.Run.Phase == RunPhase.Battle) { Battle(world); return; }
            if (world.Run.Phase != RunPhase.Life || world.Clock.MinuteOfDay != DecisionMinute) return;
            var people = world.Characters.Present().Where(c => c.Status == CharacterStatus.Active).ToList();
            var assigned = new HashSet<CharacterId>();

            // 규칙 0 (2026-12-01, 23.4; 2026-12-02 단계 8): 짓는 순서에서 열렸고 아직 없는 첫 시설을 견본 자리에 짓는다(공사 줄이 빌 때).
            // 자재만 모자라면 모자란 만큼 비축 구매(13.9)를 하고 다음 날 다시 본다. 다른 사유(은화·선행 시설·막힘)면 다음 시설로.
            if (world.Map?.Facilities != null && world.Map.Facilities.Queue.Count == 0)
                foreach (var id in BuildOrder)
                {
                    var e = world.Map.Facilities.Find(id);
                    if (e == null || e.Level != 0 || !e.Unlocked) continue;
                    string why = Fortress.FacilityOrders.Check(world, id, true);
                    if (why == null)
                    {
                        EnsureLaborer(world, people, assigned);
                        world.Enqueue(new Fortress.OrderBuildCommand(id));
                        break;
                    }
                    if (why == "err.no_material")
                    {
                        int short_ = e.Def.Level(1).Cost.Material - world.Economy.Stockpile.Material;
                        if (Economy.StockpileOrders.Check(world, ItemIds.Material, short_) == null)
                            world.Enqueue(new Economy.OrderStockpileCommand(ItemIds.Material, short_));
                        // 자재를 내는 채집꾼이 없으면 한 명 둔다 (무직 → 잡역 → 인부 아닌 생업 순, 근력 높은 사람)
                        if (!people.Any(c => c.JobId == Gatherer))
                        {
                            var pick = people.Where(c => !assigned.Contains(c.Id) && c.JobId != Farmer && c.JobId != Soldier && c.JobId != Knight && c.JobId != Laborer)
                                .OrderBy(c => c.JobId == null || c.JobId == None ? 0 : c.JobId == Handyman ? 1 : 2).ThenBy(c => c.Id.Value).FirstOrDefault();
                            if (pick != null) { world.Enqueue(new Economy.AssignJobCommand(pick.Id, Gatherer)); assigned.Add(pick.Id); }
                        }
                        break;
                    }
                }

            // 규칙 1: 필요한 농부 수 = ceil(인구 × 하루 식사 수 / 추정치). 무직 → 채집꾼 → 생업 직무 순, 농업이 높은 사람부터.
            int need = (int)Math.Ceiling(people.Count * _data.Economy.MealsPerDay / _farmerDailyEstimate);
            if (world.Economy != null && world.Economy.Market.Stock(ItemIds.Food) < people.Count * _data.Economy.MealsPerDay) need++; // 시장 식량이 하루치 미만이면 한 명 더 (8.9 규칙 1)
            int farmers = people.Count(c => c.JobId == Farmer);
            foreach (var c in people.Where(c => c.JobId != Farmer && IsFarmCandidate(c) && !KeepGatherer(people, c))
                         .OrderBy(FarmGroup).ThenByDescending(c => c.Skill("farming")?.Level ?? 0).ThenBy(c => c.Id.Value))
            {
                if (farmers >= need) break;
                if (world.Map?.Facilities != null && !world.Map.Facilities.HasRoom(world, _data, Farmer)) break; // 밭 정원 (16.5 단계 4)
                world.Enqueue(new Economy.AssignJobCommand(c.Id, Farmer));
                assigned.Add(c.Id);
                farmers++;
            }

            // 규칙 2: 병사 2명 유지(근접전 + 사격이 가장 높은 주민). 기사·농부는 건드리지 않는다.
            int soldiers = people.Count(c => c.JobId == Soldier);
            foreach (var c in people.Where(c => c.JobId != Soldier && c.JobId != Knight && c.JobId != Farmer && !assigned.Contains(c.Id))
                         .OrderByDescending(c => (c.Skill("melee")?.Level ?? 0) + (c.Skill("ranged")?.Level ?? 0)).ThenBy(c => c.Id.Value))
            {
                if (soldiers >= SoldiersWanted) break;
                world.Enqueue(new Economy.AssignJobCommand(c.Id, Soldier));
                soldiers++;
            }
        }

        /// <summary>
        /// 규칙 6 (08 8.9 v2): 선택지별 주민 반응 합. urgent는 가장 큰 것, request는 가장 큰 것이 0 이상이면 고르고 아니면 만료.
        /// 같은 결정은 한 번만 본다.
        /// </summary>
        void Decide(World world)
        {
            foreach (var d in world.Decisions.Items.ToList())
            {
                if (!_considered.Add(d.Id)) continue;
                var people = world.Characters.All.Where(c => c.Status == CharacterStatus.Active).ToList();
                var best = d.Storylet.Decision.Choices
                    .Select(ch => (ch, sum: people.Sum(c => Events.DecisionSystem.Reaction(c, ch))))
                    .OrderByDescending(x => x.sum).First();
                if (d.Urgent || best.sum >= 0) world.Enqueue(new Events.ChooseDecisionCommand(d.Id, best.ch.Id));
            }
        }

        /// <summary>
        /// 규칙 8 (08 8.9): 적이 성벽을 넘거나 성 안에 들어오면, 노리는 적이 없는 성벽·성문 분대를 예비대(성채 앞)로 옮긴다.
        /// 긴급 명령은 쓰지 않는다.
        /// </summary>
        static void Battle(World world)
        {
            var battle = world.Battle;
            if (battle == null || battle.Over) return;
            var live = battle.Units.Where(u => u.Enemy != null && !u.Down && !u.Escaped && u.Enemy.State != Combat.EnemyState.Retreat).ToList();
            bool breached = live.Any(u => u.Enemy.State == Combat.EnemyState.OnWall || u.Enemy.State == Combat.EnemyState.Inside || u.Enemy.State == Combat.EnemyState.Loot);
            if (!breached) return;
            var reserve = world.Map.Def.Zones.FirstOrDefault(z => z.Kind == ZoneKinds.Reserve);
            if (reserve == null) return;
            foreach (var squad in battle.Squads.Where(s => s.Zone != reserve.Id).OrderBy(s => s.Zone, StringComparer.Ordinal).ToList())
            {
                if (live.Any(u => u.Enemy.Zone == squad.Zone && u.Enemy.State != Combat.EnemyState.Inside && u.Enemy.State != Combat.EnemyState.Loot)) continue;
                if (!battle.Members(squad.Zone).Any(u => !u.Down)) continue;
                battle.Enqueue(new Combat.MoveSquadCommand(squad.Zone, reserve.Id));
            }
        }

        bool IsFarmCandidate(Character c)
        {
            string job = c.JobId ?? None;
            return job == None || job == Gatherer || _data.Job(job)?.Kind == JobKinds.Livelihood;
        }

        /// <summary>마지막 채집꾼은 농부로 돌리지 않는다 (자재 수입, 23.10 단계 8).</summary>
        static bool KeepGatherer(List<Character> people, Character c) =>
            c.JobId == Gatherer && people.Count(x => x.JobId == Gatherer) <= 1;

        int FarmGroup(Character c)
        {
            string job = c.JobId ?? None;
            return job == None ? 0 : job == Gatherer ? 1 : 2;
        }
    }

    /// <summary>
    /// 공사 봇 (08 8.9, 20.4 3단계 측정용): 기본 봇에 더해 둘째 날 06:00에 대장간 강화를 주문하고, 무직(없으면 ID가 가장 큰 비농부·비병사) 한 명을 인부로 둔다.
    /// 시설·직무 ID는 봇의 운영 방침이다.
    /// </summary>
    public sealed class BuilderBot : IBot
    {
        const string Target = "smithy", Laborer = "laborer";
        readonly BasicBot _basic;
        bool _ordered;
        public string Name => "builder";
        public BuilderBot(GameData data) { _basic = new BasicBot(data); }

        public void BeforeTick(World world)
        {
            _basic.BeforeTick(world);
            if (_ordered || world.Run.Phase != RunPhase.Life || world.Clock.Day < 2 || world.Clock.MinuteOfDay != 6 * SimClock.MinutesPerHour + 1) return;
            _ordered = true;
            var people = world.Characters.Present().Where(c => c.Status == CharacterStatus.Active).ToList();
            if (!people.Any(c => c.JobId == Laborer))
            {
                var pick = people.Where(c => c.JobId == null || c.JobId == "none").OrderBy(c => c.Id.Value).FirstOrDefault()
                    ?? people.Where(c => c.JobId != "farmer" && c.JobId != "soldier" && c.JobId != "knight").OrderByDescending(c => c.Id.Value).FirstOrDefault();
                if (pick != null) world.Enqueue(new Economy.AssignJobCommand(pick.Id, Laborer));
            }
            world.Enqueue(new Fortress.OrderUpgradeCommand(Target));
        }
    }

    public static class Bots
    {
        public static IBot Create(string name, GameData data)
        {
            switch (name)
            {
                case "idle": return new IdleBot();
                case "basic": return new BasicBot(data);
                case "builder": return new BuilderBot(data);
                case LeverAllBot.BotName: return new LeverAllBot(data);
                default: throw new ArgumentException($"알 수 없는 봇 '{name}' (idle, basic, builder, lever_all)", nameof(name));
            }
        }
    }

    /// <summary>시드 하나의 결과 (08 8.9 v1 지표).</summary>
    public sealed class RunMetrics
    {
        public ulong Seed;
        public int Days;
        public string Bot;
        public string FinalPhase;
        public string StateHash;
        public int Residents;
        /// <summary>행동 ID → 주민·분 합. "-"는 행동 없음. 키 서수 순.</summary>
        public SortedDictionary<string, long> ActionMinutes = new SortedDictionary<string, long>(StringComparer.Ordinal);
        /// <summary>욕구별(NeedIds 순서) 위급 상태였던 주민·분.</summary>
        public long[] CriticalNeedMinutes = new long[NeedIds.All.Count];
        public double StressAverage;
        public float StressMax;
        public SortedDictionary<string, int> FactsByType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int ImportantFacts;
        /// <summary>중요도 3+ 스토리렛 사실 (05 5.7 목표 밀도).</summary>
        public int StoryletEvents;
        /// <summary>열린 결정 수.</summary>
        public int DecisionsOpened;

        // 전투·이야기 (08 8.9 v2)
        public string Campaign = "-";
        public int EndDay;
        public int WavesFought;
        /// <summary>함락된 웨이브 번호(1부터). 없으면 −1.</summary>
        public int FallWave = -1;
        public int Deaths;
        /// <summary>탈영 (04 단계 9c).</summary>
        public int Desertions;
        /// <summary>동기 지표 (04 4.16 단계 13): 문턱(40)을 넘어 사실로 남은 동기와 그중 풀린 것, 종류별.</summary>
        public int MotivesFormed;
        public int MotivesResolved;
        public SortedDictionary<string, int> MotivesByType = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public double MotivesPerResident => Residents == 0 ? 0 : (double)MotivesFormed / Residents;
        public double MotiveResolvedShare => MotivesFormed == 0 ? 0 : (double)MotivesResolved / MotivesFormed;
        /// <summary>생활 태업 사실 수 (04 4.9).</summary>
        public int Shirks;
        /// <summary>치료·상처로 죽음·덧남 (04 단계 9b).</summary>
        public int Treatments, WoundDeaths, WoundFestering;
        /// <summary>공사 (20.4 3단계): 완공 수, 주문 → 완공 시간 합(시간), 맨 앞 공사가 자재를 기다린 분.</summary>
        public int BuildsDone;
        public double BuildHours;
        public long MaterialWaitMinutes;
        public double BuildHoursAverage => BuildsDone == 0 ? 0 : BuildHours / BuildsDone;
        /// <summary>스트레스 예산 실측 (18.4 단계 2): 기분 요인별 켜진 분(주민·분), 평균 기분, 하루 스트레스의 기분 몫·사건 몫(오름·내림).</summary>
        public SortedDictionary<string, long> MoodFactorMinutes = new SortedDictionary<string, long>(StringComparer.Ordinal);
        public long ResidentMinutes;
        public double MoodSum;
        public double StressFromMood, StressDirectUp, StressDirectDown;
        public double MoodAverage => ResidentMinutes == 0 ? 0 : MoodSum / ResidentMinutes;
        double PerResidentDay(double v) => ResidentMinutes == 0 ? 0 : v / (ResidentMinutes / (double)SimClock.MinutesPerDay);
        public double StressFromMoodPerDay => PerResidentDay(StressFromMood);
        public double StressDirectUpPerDay => PerResidentDay(StressDirectUp);
        public double StressDirectDownPerDay => PerResidentDay(StressDirectDown);
        public double MoodFactorShare(string id) => ResidentMinutes == 0 ? 0 : (MoodFactorMinutes.TryGetValue(id, out var v) ? v : 0) / (double)ResidentMinutes;
        public int Injuries;
        public int Battles;
        public double BattleSecondsAverage;
        public int Refusals;
        public int Rescues;
        public int HeroicMoments;
        public int HeroesBorn;
        public int TraitChanges;
        public double StoryletsPerDay => Days == 0 ? 0 : (double)StoryletEvents / Days;
        public double DecisionsPerFourDays => Days == 0 ? 0 : DecisionsOpened * 4.0 / Days;
        public SortedDictionary<string, int> Decisions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int ThresholdFacts;
        /// <summary>상호작용 종류별 횟수 (05 5.3). interactions.json에 있는 종류만 센다 (08 8.9, 2026-12-05).</summary>
        public SortedDictionary<string, int> Interactions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>단골 자리 마찰 사실 수 (15.3). 사실 종류는 Interaction이지만 상호작용으로 세지 않는다 (08 8.9, 2026-12-05).</summary>
        public int SeatTaken;
        /// <summary>친구 비율을 재는 날 (08 8.9, 2026-12-05): 그날 23:59에 잰다.</summary>
        public static readonly int[] FriendDays = { 4, 10, 20, 30 };
        /// <summary>FriendDays마다 친구(자기→상대 친구 이상)가 1명 이상인 주민 비율. 그날까지 가지 못했으면 −1.</summary>
        public double[] FriendShareByDay = { -1, -1, -1, -1 };
        /// <summary>끝날 때 단짝(자기→상대)이 있는 주민 비율. 주민이 없으면 −1.</summary>
        public double BestFriendShareEnd = -1;
        /// <summary>대사(05 5.9)를 고르지 못해 아이콘만 뜬 상호작용 비율. 대사 표가 모자라면 커진다.</summary>
        public int InteractionCount;
        public int SilentInteractions;
        public double SilentShare => InteractionCount == 0 ? 0 : (double)SilentInteractions / InteractionCount;
        /// <summary>걷고 있던 주민·분 (생활 이동이 일과를 얼마나 먹는지).</summary>
        public long WalkingMinutes;

        public double WalkingShare
        {
            get
            {
                long total = ActionMinutes.Values.Sum();
                return total == 0 ? 0 : (double)WalkingMinutes / total;
            }
        }

        // 요새 지표 (05 5.6): 매 정시 캐시 값의 평균.
        public double CohesionAverage;
        public double SupportAverage;
        public double RaceTensionAverage;

        // 경제 (13.13)
        /// <summary>첫 급여 체불일. 없으면 −1.</summary>
        public int FirstArrearsDay = -1;
        /// <summary>빈털터리(지갑 &lt; 식사 가격) 주민 수의 하루 평균 (매일 00:00 표본).</summary>
        public double BrokeAverage;
        /// <summary>은화 총량이 시작과 달랐던 날 수 (보존 위반, 0이어야 한다).</summary>
        public int ConservationViolationDays;
        /// <summary>70일 시점 식량(시장). 70일 미만이면 −1.</summary>
        public int FoodDay70 = -1;
        public int TreasuryEnd;
        public SortedDictionary<string, int> MealsByMethod = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public double ImportantPerDay => Days == 0 ? 0 : (double)ImportantFacts / Days;

        // 성주의 손잡이 (24.15, 08 8.9 "성주의 손잡이 지표", 단계 1c). LeverMetrics가 채운다.
        /// <summary>처리된 HoldOccasion 명령 수와 받은 수, 처리기가 거절한 키별 수.</summary>
        public int OccasionsSent, OccasionsAccepted;
        public SortedDictionary<string, int> OccasionRejects = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>봇이 Check 거절·손님 모자람으로 보내지 않은 수 (lever_all만).</summary>
        public SortedDictionary<string, int> BotSkips = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>받은 자리의 짬 합, 접혀 돌려받은 짬 합, 돈 날 수(시계 기준).</summary>
        public int AttentionSpent, AttentionRefunded;
        public double DaysRun;
        public double AttentionSpentPerDay => DaysRun <= 0 ? 0 : (AttentionSpent - AttentionRefunded) / DaysRun;
        /// <summary>종류별 차려진 수·접힌 수 (OccasionsByKind).</summary>
        public SortedDictionary<string, int> OccasionsHeld = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public SortedDictionary<string, int> OccasionsCancelled = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>접힘의 까닭별 수 (wave_alert·place_changed·place_unusable·below_min·timeout).</summary>
        public SortedDictionary<string, int> FoldReasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>빠진 손님(drop:까닭)·기다림 한도로 접힌 자리에서 오지 못한 손님(late:상태)의 수.</summary>
        public SortedDictionary<string, int> AbsentReasons = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>자리 사건(onOccasion 스토리렛) ID별 수.</summary>
        public SortedDictionary<string, int> OccasionEvents = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public int OccasionEventTotal => OccasionEvents.Values.Sum();
        public double OccasionEventRepeat => OccasionEventTotal == 0 ? 0 : (OccasionEventTotal - OccasionEvents.Count) / (double)OccasionEventTotal;
        /// <summary>식탁의 대화(원인에 OccasionHeld)와 그 악화의 종류별 수. 실패는 "종류.fail". Hostile은 차려지기 직전 사이가 나쁜 쌍이었던 것만.</summary>
        public SortedDictionary<string, int> TableTalk = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public SortedDictionary<string, int> TableTalkHostile = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>끝까지 간 식탁, 차려진 뒤 자리를 뜬 손님, 모이는 동안 빠진 손님.</summary>
        public int TablesDone, GuestsLeft, GuestsDropped;
        /// <summary>차려진 뒤 자리를 뜬 손님이 그 틱에 하던 행동 ID별 수 (끝난 행동이면 "-"). 측정용 열쇠로만 쓴다.</summary>
        public SortedDictionary<string, int> LeftActions = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>DinnersToFriend: 닿은 쌍마다 함께 앉은 식탁 수, 닿지 못한 쌍 수.</summary>
        public List<int> DinnersToFriend = new List<int>();
        public int DinnersToFriendUnreached;
        public double DinnersToFriendMedian
        {
            get
            {
                if (DinnersToFriend.Count == 0) return -1;
                var v = DinnersToFriend.OrderBy(x => x).ToList();
                return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2.0;
            }
        }
        /// <summary>HostileDinnerSplit: 사이가 나쁜 쌍을 앉힌 끝난 식탁에서 두 방향 호감 합이 오른·내린·그대로인 수.</summary>
        public int HostileUp, HostileDown, HostileSame;
        /// <summary>자리 장소 시설의 레벨이 처음 오른 날 (CanteenGrowDay). 오르지 않았으면 키가 없다(값 −1로 미리 넣는다).</summary>
        public SortedDictionary<string, int> PlaceGrowDay = new SortedDictionary<string, int>(StringComparer.Ordinal);

        // 부름 (24.6, 24.15, 단계 3). LeverMetrics가 채운다.
        /// <summary>갈래가 있는 자리의 차려진 수, "종류.갈래" 키.</summary>
        public SortedDictionary<string, int> OptionsHeld = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>인용이 필요한 갈래의 잠김 표본: 날마다 lord.attentionHour:00에 Active 주민마다 잰 수와 인용 후보가 없어 잠긴 수, "종류.갈래" 키.</summary>
        public SortedDictionary<string, int> CiteChecks = new SortedDictionary<string, int>(StringComparer.Ordinal);
        public SortedDictionary<string, int> CiteLocked = new SortedDictionary<string, int>(StringComparer.Ordinal);
        /// <summary>MeritOpenResidents: 날마다 상 갈래(silver &gt; 0)가 하나라도 열린(인용 후보가 있는) Active 주민 수의 합과 잰 날 수.</summary>
        public int MeritOpenSum, MeritSamples;
        public double MeritOpenResidents => MeritSamples == 0 ? 0 : MeritOpenSum / (double)MeritSamples;
        /// <summary>준 상(은화)의 합, 상의 은화 흐름 위반 수(금고 장부의 차려짐 사실 몫 ≠ −준 상 합).</summary>
        public int RewardSilver, SilverFlowViolations;
        /// <summary>근심 사실(ConcernHeard) 수와 근심의 출처별 수(기분 요인 ID, 아니면 출처 사실의 종류).</summary>
        public int ConcernsHeard;
        public SortedDictionary<string, int> ConcernSources = new SortedDictionary<string, int>(StringComparer.Ordinal);

        public double ActionShare(string action)
        {
            long total = ActionMinutes.Values.Sum();
            return total == 0 ? 0 : ActionMinutes.TryGetValue(action, out var m) ? (double)m / total : 0;
        }
    }

    /// <summary>
    /// 헤드리스 러너 핵심 (08 8.9). 화면 없이 새 런을 생활 단계로 시작해 D일 돌리고 지표를 모은다.
    /// 순수 C#이라 EditMode 테스트(골든 시드)와 에디터 진입점이 같은 코드를 쓴다.
    /// </summary>
    public static class HeadlessRun
    {
        public const string DefaultMap = "first_winter";

        public static World Create(GameData data, ulong seed, string mapId = DefaultMap) =>
            NewRun.Create(data, seed, mapId, RunPhase.Life);

        /// <param name="onFact">사실이 기록될 때마다 불린다(사건 실측, 18.5). 상태를 바꾸지 않는다.</param>
        public static RunMetrics Run(GameData data, ulong seed, int days, IBot bot, string mapId = DefaultMap, string campaignId = null,
            Action<LogEntry> onFact = null)
        {
            var world = NewRun.Create(data, seed, mapId, RunPhase.Life, campaignId);
            var m = new RunMetrics { Seed = seed, Days = days, Bot = bot.Name, Residents = world.Characters.All.Count, Campaign = campaignId ?? "-" };
            var lever = new LeverMetrics(data, world, m); // 성주의 손잡이 지표 (24.15, 단계 1c). 읽기만 한다.

            world.Events.Subscribe(batch =>
            {
                foreach (var e in batch.OfType<FactRecorded>().Select(f => f.Entry))
                {
                    onFact?.Invoke(e);
                    lever.OnFact(world, e);
                    Increment(m.FactsByType, e.Type.ToString());
                    if (e.Importance >= 3) m.ImportantFacts++;
                    if (e.Type == LogType.Storylet && e.Importance >= 3) m.StoryletEvents++;
                    if (e.Type == LogType.Storylet && data.Storylets.Find(s => s.Id == e.SubType)?.Decision != null) m.DecisionsOpened++;
                    if (e.Type == LogType.Decision) Increment(m.Decisions, e.SubType);
                    if (e.Type == LogType.Threshold) m.ThresholdFacts++;
                    switch (e.SubType) // 전투·이야기 지표 (08 8.9 v2)
                    {
                        case "WaveDefended": m.WavesFought++; break;
                        case "WaveFallen": m.WavesFought++; m.FallWave = m.WavesFought; break;
                        case "Rescue": m.Rescues++; break;
                        case "HeroicMoment": m.HeroicMoments++; break;
                        case "HeroBorn": m.HeroesBorn++; break;
                        case "TraitChanged": m.TraitChanges++; break;
                    }
                    if (e.Type == LogType.Death) m.Deaths++;
                    if (e.SubType == AI.Desertion.Kind) m.Desertions++;
                    if (e.SubType == Characters.MotiveSystem.FormedKind)
                    {
                        m.MotivesFormed++;
                        string key = e.TextKey ?? "";
                        Increment(m.MotivesByType, key.Substring(key.LastIndexOf('.') + 1)); // log.motive.formed.{종류}
                    }
                    if (e.SubType == Characters.MotiveSystem.ResolvedKind) m.MotivesResolved++;
                    if (e.SubType == "Shirked") m.Shirks++;
                    if (e.SubType == "Treated") m.Treatments++;
                    if (e.SubType == "FacilityBuilt" && e.Causes.Count > 0)
                    {
                        var order = world.Log.Get(e.Causes[0].Entry);
                        m.BuildsDone++;
                        if (order != null) m.BuildHours += (e.Tick - order.Tick) / (double)SimClock.MinutesPerHour;
                    }
                    if (e.SubType == "DiedOfWounds") m.WoundDeaths++;
                    if (e.SubType == "WoundFestering") m.WoundFestering++;
                    if (e.Type == LogType.StateChange && e.SubType.StartsWith("Injury", StringComparison.Ordinal)) m.Injuries++;
                    CountInteraction(m, data, e);
                }
            });

            float critical = data.Balance.State.CriticalNeedBelow;
            double stressSum = 0;
            long stressSamples = 0;
            long endClock = world.Clock.Tick + (long)days * SimClock.MinutesPerDay; // 시계 기준 (전투 스텝은 20에 1분)
            long lastClock = -1;
            Combat.BattleSim lastBattle = null;
            double battleSeconds = 0;
            long brokeSum = 0;
            int brokeSamples = 0;
            double cohesionSum = 0, supportSum = 0, tensionSum = 0;
            var stateModel = new Characters.CharacterStateSystem(data); // 기분 몫 계산용 (18.4)
            var lastStress = new Dictionary<CharacterId, float>();
            long metricSamples = 0;
            while (world.Clock.Tick < endClock && !Ended(world.Run.Phase))
            {
                if (world.Run.Phase == RunPhase.WaveAlert) world.Enqueue(new ConfirmDeploymentCommand()); // 러너의 일 (08 8.9 v2)
                if (world.Run.Phase == RunPhase.BattleResult) world.Enqueue(new AcknowledgeCommand());
                bot.BeforeTick(world);
                world.Tick();
                lever.AfterTick(world);

                var battle = world.Battle;
                if (battle != null && battle.Over && battle != lastBattle)
                {
                    lastBattle = battle;
                    m.Battles++;
                    battleSeconds += battle.Time;
                    m.Refusals += battle.Refusals.Count;
                }
                if (world.Clock.Tick == lastClock) continue; // 생활 지표는 시계가 움직인 틱에만
                var queue = world.Map?.Facilities?.Queue;
                if (queue != null && queue.Count > 0 && queue[0].WaitingMaterial) m.MaterialWaitMinutes++;
                lastClock = world.Clock.Tick;

                SampleFriends(m, world, data);

                if (world.Clock.Minute == 0 && world.Metrics.ComputedTick == world.Clock.Tick)
                {
                    cohesionSum += world.Metrics.Cohesion;
                    supportSum += world.Metrics.Support;
                    tensionSum += world.Metrics.RaceTension;
                    metricSamples++;
                }

                var econ = world.Economy;
                if (econ != null && world.Clock.MinuteOfDay == 0)
                {
                    if (!econ.Conserved(world)) m.ConservationViolationDays++; // 들어오고 나간 은화를 뺀 보존 (13.13)
                    int mealPrice = econ.Price(world, ItemIds.Meal);
                    brokeSum += world.Characters.Present().Count(c => c.Wallet.Balance < mealPrice);
                    brokeSamples++;
                    if (world.Clock.Day == 70) m.FoodDay70 = econ.Market.Stock(ItemIds.Food) + econ.Stockpile.Food;
                }

                foreach (var c in world.Characters.Present())
                {
                    if (c.Status != CharacterStatus.Active) continue;
                    string action = c.Action == null || c.Action.Completed ? "-" : c.Action.Def.Id;
                    m.ActionMinutes[action] = (m.ActionMinutes.TryGetValue(action, out var v) ? v : 0) + 1;
                    if (c.Move.Moving) m.WalkingMinutes++;
                    for (int i = 0; i < c.Needs.Length; i++)
                        if (c.Needs[i] < critical) m.CriticalNeedMinutes[i]++;
                    stressSum += c.Stress;
                    stressSamples++;
                    // 스트레스 예산 실측 (18.4 단계 2): 지난 분 대비 변화 = 기분 몫(공식) + 사건 몫(나머지)
                    m.ResidentMinutes++;
                    m.MoodSum += c.Mood;
                    string seen = "";
                    foreach (var f in c.MoodFactors.Items)
                        if (seen.IndexOf("|" + f.DefId + "|", StringComparison.Ordinal) < 0) { seen += "|" + f.DefId + "|"; Increment64(m.MoodFactorMinutes, f.DefId); }
                    if (lastStress.TryGetValue(c.Id, out float before))
                    {
                        float moodPart = stateModel.MoodStressPerMinute(c);
                        float clamped = Math.Max(-before, Math.Min(100f - before, moodPart));
                        float direct = c.Stress - before - clamped;
                        m.StressFromMood += clamped;
                        if (direct > 0) m.StressDirectUp += direct; else m.StressDirectDown += direct;
                    }
                    lastStress[c.Id] = c.Stress;
                    if (c.Stress > m.StressMax) m.StressMax = c.Stress;
                }
            }

            m.StressAverage = stressSamples == 0 ? 0 : stressSum / stressSamples;
            if (metricSamples > 0)
            {
                m.CohesionAverage = cohesionSum / metricSamples;
                m.SupportAverage = supportSum / metricSamples;
                m.RaceTensionAverage = tensionSum / metricSamples;
            }
            if (world.Economy != null)
            {
                m.BrokeAverage = brokeSamples == 0 ? 0 : (double)brokeSum / brokeSamples;
                m.FirstArrearsDay = world.Economy.FirstArrearsDay ?? -1;
                m.TreasuryEnd = world.Economy.Treasury.Balance;
                foreach (var pair in world.Economy.MealsByMethod) m.MealsByMethod[pair.Key] = pair.Value;
                foreach (var pair in world.Economy.Consumed) m.MealsByMethod["consumed_" + pair.Key] = pair.Value;
            }
            m.BattleSecondsAverage = m.Battles == 0 ? 0 : battleSeconds / m.Battles;
            m.BestFriendShareEnd = FriendShares(world, data).best;
            lever.Finish(world);
            if (bot is LeverAllBot leverBot) foreach (var pair in leverBot.Skips) m.BotSkips[pair.Key] = pair.Value;
            m.EndDay = world.Clock.Day;
            m.FinalPhase = world.Run.Phase.ToString();
            m.StateHash = StateHasher.HashText(world);
            return m;
        }

        /// <summary>
        /// 상호작용 수 (08 8.9, 2026-12-05): interactions.json에 있는 종류만 상호작용으로 센다.
        /// 단골 자리 마찰(SeatTaken)은 사실 종류가 Interaction이어도 따로 센다.
        /// </summary>
        public static void CountInteraction(RunMetrics m, GameData data, LogEntry e)
        {
            if (e.Type != LogType.Interaction) return;
            if (data.Interaction(e.SubType) != null)
            {
                Increment(m.Interactions, e.SubType);
                m.InteractionCount++;
                if (e.LineId == null) m.SilentInteractions++;
            }
            else if (e.SubType == Fortress.SeatMap.SeatTakenKind) m.SeatTaken++;
        }

        /// <summary>날별 친구 비율 (08 8.9, 2026-12-05): FriendDays의 그날 23:59 틱이면 잰다.</summary>
        public static void SampleFriends(RunMetrics m, World world, GameData data)
        {
            if (world.Clock.MinuteOfDay != SimClock.MinutesPerDay - 1) return;
            int at = Array.IndexOf(RunMetrics.FriendDays, world.Clock.Day);
            if (at >= 0) m.FriendShareByDay[at] = FriendShares(world, data).friend;
        }

        /// <summary>단짝 라벨 ID (지표의 운영 기준, 05 5.1 관계 라벨).</summary>
        public const string BestFriendLabel = "best_friend";

        /// <summary>
        /// 친구 지표 (08 8.9, 2026-12-05): 활동 중인 주민 가운데 자기→상대 라벨이 친구 이상(seats.friendLabels)인 상대가 요새에 1명 이상인 비율,
        /// 단짝인 상대가 1명 이상인 비율. 주민이 없으면 (−1, −1). no_friends 기분 요인과 같이 지금 요새에 있는 상대만 센다.
        /// </summary>
        public static (double friend, double best) FriendShares(World world, GameData data)
        {
            var labels = data.Balance.Seats.FriendLabels;
            int people = 0, withFriend = 0, withBest = 0;
            foreach (var c in world.Characters.Present())
            {
                if (c.Status != CharacterStatus.Active) continue;
                people++;
                bool friend = false, best = false;
                foreach (var o in world.Characters.Present())
                {
                    if (o == c) continue;
                    string label = world.Relations.Get(c.Id, o.Id)?.Label;
                    if (label == null) continue;
                    if (labels.Contains(label)) friend = true;
                    if (label == BestFriendLabel) best = true;
                }
                if (friend) withFriend++;
                if (best) withBest++;
            }
            return people == 0 ? (-1, -1) : ((double)withFriend / people, (double)withBest / people);
        }

        static void Increment64(SortedDictionary<string, long> d, string key) => d[key] = (d.TryGetValue(key, out var v) ? v : 0) + 1;

        static bool Ended(RunPhase p) => p == RunPhase.Fallen || p == RunPhase.Ending || p == RunPhase.Chronicle || p == RunPhase.Over;

        static void Increment(SortedDictionary<string, int> d, string key) => d[key] = (d.TryGetValue(key, out var v) ? v : 0) + 1;

        // ---------- 출력 (08 8.9) ----------

        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        /// <summary>runs.csv. 행동·사실 열은 모든 런에 나온 키의 합집합(서수 순).</summary>
        public static string Csv(IReadOnlyList<RunMetrics> runs)
        {
            var actions = runs.SelectMany(r => r.ActionMinutes.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var facts = runs.SelectMany(r => r.FactsByType.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var decisions = runs.SelectMany(r => r.Decisions.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();

            var sb = new StringBuilder();
            var meals = runs.SelectMany(r => r.MealsByMethod.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal).ToList();
            var header = new List<string> { "seed", "bot", "days", "residents", "final_phase", "state_hash", "stress_avg", "stress_max", "important_per_day", "threshold_facts",
                "first_arrears_day", "broke_avg", "conservation_violation_days", "food_day70", "treasury_end", "walking_share",
                "campaign", "end_day", "waves_fought", "fall_wave", "deaths", "injuries", "battle_seconds_avg", "refusals", "rescues", "heroic_moments", "heroes_born", "trait_changes",
                "motives_formed", "motives_resolved", "motives_per_resident", "motive_resolved_share", "shirks" };
            header.AddRange(NeedIds.All.Select(n => "critical_min_" + n));
            header.AddRange(actions.Select(a => "share_" + a));
            header.AddRange(facts.Select(f => "facts_" + f));
            header.AddRange(decisions.Select(d => "decision_" + d));
            header.AddRange(meals.Select(x => "meals_" + x));
            // 2026-12-05 (08 8.9): 있던 칸 뒤 끝에 붙인다. 그날까지 가지 못한 런은 빈칸.
            header.Add("seat_taken");
            header.AddRange(RunMetrics.FriendDays.Select(d => "friend_share_d" + d.ToString(Inv)));
            header.Add("best_friend_share_end");
            // 성주의 손잡이 지표 (08 8.9, 24.15, 단계 1c): 있던 칸 뒤 끝에 붙인다.
            var lever = LeverColumns(runs);
            header.AddRange(new[] { "occ_sent", "occ_accepted", "attention_spent", "attention_refunded", "attention_per_day",
                "occ_event_kinds", "occ_event_repeat", "tables_done", "guests_left", "guests_dropped",
                "d2f_median", "d2f_reached", "d2f_unreached", "hostile_up", "hostile_down", "hostile_same" });
            header.AddRange(lever.Select(c => c.name));
            // 부름 지표 (24.15, 단계 3, 2026-12-06): 있던 칸 뒤 끝에 붙인다.
            var audience = AudienceColumns(runs);
            header.AddRange(new[] { "merit_open_avg", "reward_silver", "silver_flow_violations", "concerns_heard" });
            header.AddRange(audience.Select(c => c.name));
            sb.Append(string.Join(",", header)).Append('\n');

            foreach (var r in runs)
            {
                var row = new List<string>
                {
                    r.Seed.ToString(Inv), r.Bot, r.Days.ToString(Inv), r.Residents.ToString(Inv), r.FinalPhase, r.StateHash,
                    r.StressAverage.ToString("0.###", Inv), r.StressMax.ToString("0.###", Inv), r.ImportantPerDay.ToString("0.###", Inv),
                    r.ThresholdFacts.ToString(Inv),
                    r.FirstArrearsDay.ToString(Inv), r.BrokeAverage.ToString("0.###", Inv), r.ConservationViolationDays.ToString(Inv),
                    r.FoodDay70.ToString(Inv), r.TreasuryEnd.ToString(Inv), r.WalkingShare.ToString("0.####", Inv),
                    r.Campaign, r.EndDay.ToString(Inv), r.WavesFought.ToString(Inv), r.FallWave.ToString(Inv), r.Deaths.ToString(Inv), r.Injuries.ToString(Inv),
                    r.BattleSecondsAverage.ToString("0.#", Inv), r.Refusals.ToString(Inv), r.Rescues.ToString(Inv), r.HeroicMoments.ToString(Inv),
                    r.HeroesBorn.ToString(Inv), r.TraitChanges.ToString(Inv),
                    r.MotivesFormed.ToString(Inv), r.MotivesResolved.ToString(Inv), r.MotivesPerResident.ToString("0.###", Inv),
                    r.MotiveResolvedShare.ToString("0.###", Inv), r.Shirks.ToString(Inv),
                };
                row.AddRange(r.CriticalNeedMinutes.Select(v => v.ToString(Inv)));
                row.AddRange(actions.Select(a => r.ActionShare(a).ToString("0.####", Inv)));
                row.AddRange(facts.Select(f => (r.FactsByType.TryGetValue(f, out var v) ? v : 0).ToString(Inv)));
                row.AddRange(decisions.Select(d => (r.Decisions.TryGetValue(d, out var v) ? v : 0).ToString(Inv)));
                row.AddRange(meals.Select(x => (r.MealsByMethod.TryGetValue(x, out var v) ? v : 0).ToString(Inv)));
                row.Add(r.SeatTaken.ToString(Inv));
                row.AddRange(r.FriendShareByDay.Select(Share));
                row.Add(Share(r.BestFriendShareEnd));
                row.AddRange(new[]
                {
                    r.OccasionsSent.ToString(Inv), r.OccasionsAccepted.ToString(Inv), r.AttentionSpent.ToString(Inv), r.AttentionRefunded.ToString(Inv),
                    r.AttentionSpentPerDay.ToString("0.###", Inv), r.OccasionEvents.Count.ToString(Inv), r.OccasionEventRepeat.ToString("0.###", Inv),
                    r.TablesDone.ToString(Inv), r.GuestsLeft.ToString(Inv), r.GuestsDropped.ToString(Inv),
                    Share(r.DinnersToFriendMedian), r.DinnersToFriend.Count.ToString(Inv), r.DinnersToFriendUnreached.ToString(Inv),
                    r.HostileUp.ToString(Inv), r.HostileDown.ToString(Inv), r.HostileSame.ToString(Inv),
                });
                foreach (var c in lever)
                {
                    int v = c.dict(r).TryGetValue(c.key, out var x) ? x : c.missing;
                    row.Add(v < 0 ? "" : v.ToString(Inv));
                }
                row.AddRange(new[] { r.MeritOpenResidents.ToString("0.###", Inv), r.RewardSilver.ToString(Inv), r.SilverFlowViolations.ToString(Inv), r.ConcernsHeard.ToString(Inv) });
                foreach (var c in audience) row.Add((c.dict(r).TryGetValue(c.key, out var x) ? x : 0).ToString(Inv));
                sb.Append(string.Join(",", row)).Append('\n');
            }
            return sb.ToString();
        }

        /// <summary>
        /// summary.md의 성주의 손잡이 줄 (24.15, 08 8.9). 같은 표에 이어 쓴다. 장소의 첫 성장일은 모든 봇에서, 나머지는 자리 명령이 하나라도 있을 때만.
        /// </summary>
        static void LeverSummary(StringBuilder sb, IReadOnlyList<RunMetrics> runs, Action<string, Func<RunMetrics, double>> row)
        {
            foreach (var place in runs.SelectMany(r => r.PlaceGrowDay.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                var grew = runs.Select(r => r.PlaceGrowDay.TryGetValue(place, out var d) ? d : -1).Where(d => d >= 0).OrderBy(d => d).ToList();
                sb.Append($"| 자리 장소 {place}가 처음 커진 날 (커진 {grew.Count}/{runs.Count}개 런) | {(grew.Count > 0 ? grew.Average().ToString("0.#", Inv) : "-")} | | {(grew.Count > 0 ? grew[0].ToString(Inv) : "-")} | {(grew.Count > 0 ? grew[grew.Count - 1].ToString(Inv) : "-")} |\n");
            }
            if (runs.All(r => r.OccasionsSent == 0 && r.BotSkips.Count == 0)) return;
            row("자리 명령 보냄", r => r.OccasionsSent);
            row("자리 명령 받음", r => r.OccasionsAccepted);
            foreach (var k in runs.SelectMany(r => r.OccasionRejects.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"자리 명령 거절 {k}", r => r.OccasionRejects.TryGetValue(k, out var v) ? v : 0);
            foreach (var k in runs.SelectMany(r => r.BotSkips.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"봇이 보내지 않음 {k}", r => r.BotSkips.TryGetValue(k, out var v) ? v : 0);
            row("하루에 쓴 짬 (쓴 − 돌려받은)", r => r.AttentionSpentPerDay);
            foreach (var k in runs.SelectMany(r => r.OccasionsHeld.Keys.Concat(r.OccasionsCancelled.Keys)).Distinct().OrderBy(x => x, StringComparer.Ordinal))
            {
                row($"자리 {k} 차려짐", r => r.OccasionsHeld.TryGetValue(k, out var v) ? v : 0);
                row($"자리 {k} 접힘", r => r.OccasionsCancelled.TryGetValue(k, out var v) ? v : 0);
            }
            foreach (var k in runs.SelectMany(r => r.FoldReasons.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"접힘 까닭 {k}", r => r.FoldReasons.TryGetValue(k, out var v) ? v : 0);
            foreach (var k in runs.SelectMany(r => r.AbsentReasons.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"빠지거나 못 온 손님 {k}", r => r.AbsentReasons.TryGetValue(k, out var v) ? v : 0);
            row("끝까지 간 식탁", r => r.TablesDone);
            row("차려진 뒤 자리를 뜬 손님", r => r.GuestsLeft);
            foreach (var k in runs.SelectMany(r => r.LeftActions.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"자리를 뜬 손님이 하던 행동 {k}", r => r.LeftActions.TryGetValue(k, out var v) ? v : 0);
            row("모이는 동안 빠진 손님", r => r.GuestsDropped);
            foreach (var k in runs.SelectMany(r => r.OccasionEvents.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"자리 사건 {k}", r => r.OccasionEvents.TryGetValue(k, out var v) ? v : 0);
            row("자리 사건 가짓수", r => r.OccasionEvents.Count);
            row("자리 사건 반복률", r => r.OccasionEventRepeat);
            foreach (var k in runs.SelectMany(r => r.TableTalk.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"식탁의 대화 {k} (런 합)", r => r.TableTalk.TryGetValue(k, out var v) ? v : 0);
            foreach (var k in runs.SelectMany(r => r.TableTalkHostile.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"식탁의 대화 {k} 가운데 사이 나쁜 쌍", r => r.TableTalkHostile.TryGetValue(k, out var v) ? v : 0);
            var d2f = runs.SelectMany(r => r.DinnersToFriend).OrderBy(x => x).ToList();
            double d2fMedian = d2f.Count == 0 ? -1 : d2f.Count % 2 == 1 ? d2f[d2f.Count / 2] : (d2f[d2f.Count / 2 - 1] + d2f[d2f.Count / 2]) / 2.0;
            sb.Append($"| 친구까지 함께 앉은 식탁 수 (모든 런의 닿은 쌍 {d2f.Count}개, 닿지 못한 쌍 {runs.Sum(r => r.DinnersToFriendUnreached)}개) | {(d2f.Count > 0 ? d2f.Average().ToString("0.###", Inv) : "-")} | {(d2f.Count > 0 ? d2fMedian.ToString("0.###", Inv) : "-")} | {(d2f.Count > 0 ? d2f[0].ToString(Inv) : "-")} | {(d2f.Count > 0 ? d2f[d2f.Count - 1].ToString(Inv) : "-")} |\n");
            int up = runs.Sum(r => r.HostileUp), down = runs.Sum(r => r.HostileDown), same = runs.Sum(r => r.HostileSame), all = up + down + same;
            sb.Append($"| 사이 나쁜 쌍을 앉힌 끝난 식탁 {all}개: 오름 · 내림 · 그대로 | {up} ({(all == 0 ? 0 : (double)up / all).ToString("P0", Inv)}) | {down} ({(all == 0 ? 0 : (double)down / all).ToString("P0", Inv)}) | {same} | |\n");
            // 부름 (24.15, 단계 3)
            foreach (var k in runs.SelectMany(r => r.OptionsHeld.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"갈래 {k} 차려짐", r => r.OptionsHeld.TryGetValue(k, out var v) ? v : 0);
            foreach (var k in runs.SelectMany(r => r.CiteChecks.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"갈래 {k} 잠긴 비율 (인용 후보 없음)", r => r.CiteChecks.TryGetValue(k, out var n) && n > 0 ? (r.CiteLocked.TryGetValue(k, out var l) ? l : 0) / (double)n : 0);
            row("상 갈래가 열린 주민 (하루 평균, MeritOpenResidents)", r => r.MeritOpenResidents);
            row("준 상 (은화)", r => r.RewardSilver);
            row("상의 은화 흐름 위반", r => r.SilverFlowViolations);
            row("드러난 근심", r => r.ConcernsHeard);
            foreach (var k in runs.SelectMany(r => r.ConcernSources.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                row($"근심의 출처 {k}", r => r.ConcernSources.TryGetValue(k, out var v) ? v : 0);
        }

        /// <summary>
        /// 성주의 손잡이 지표의 키별 칸 (08 8.9): 칸 이름, 읽을 사전, 키, 없을 때 값(−1이면 빈칸). 모든 런에 나온 키의 합집합(서수 순).
        /// </summary>
        static List<(string name, Func<RunMetrics, SortedDictionary<string, int>> dict, string key, int missing)> LeverColumns(IReadOnlyList<RunMetrics> runs)
        {
            var groups = new (string prefix, Func<RunMetrics, SortedDictionary<string, int>> dict, int missing)[]
            {
                ("occ_reject_", r => r.OccasionRejects, 0), ("occ_bot_skip_", r => r.BotSkips, 0),
                ("occ_held_", r => r.OccasionsHeld, 0), ("occ_cancelled_", r => r.OccasionsCancelled, 0),
                ("occ_fold_", r => r.FoldReasons, 0), ("occ_absent_", r => r.AbsentReasons, 0), ("occ_left_", r => r.LeftActions, 0),("occ_event_", r => r.OccasionEvents, 0),
                ("table_talk_", r => r.TableTalk, 0), ("table_talk_hostile_", r => r.TableTalkHostile, 0), ("place_grow_day_", r => r.PlaceGrowDay, -1),
            };
            var columns = new List<(string, Func<RunMetrics, SortedDictionary<string, int>>, string, int)>();
            foreach (var g in groups)
                foreach (var k in runs.SelectMany(r => g.dict(r).Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                    columns.Add((g.prefix + k, g.dict, k, g.missing));
            return columns;
        }

        /// <summary>부름 지표의 키별 칸 (24.15, 단계 3): 갈래별 차려진 수, 인용 잠김 표본, 근심 출처. 없으면 0.</summary>
        static List<(string name, Func<RunMetrics, SortedDictionary<string, int>> dict, string key)> AudienceColumns(IReadOnlyList<RunMetrics> runs)
        {
            var groups = new (string prefix, Func<RunMetrics, SortedDictionary<string, int>> dict)[]
            {
                ("occ_option_held_", r => r.OptionsHeld), ("occ_cite_checks_", r => r.CiteChecks), ("occ_cite_locked_", r => r.CiteLocked),
                ("concern_source_", r => r.ConcernSources),
            };
            var columns = new List<(string, Func<RunMetrics, SortedDictionary<string, int>>, string)>();
            foreach (var g in groups)
                foreach (var k in runs.SelectMany(r => g.dict(r).Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                    columns.Add((g.prefix + k, g.dict, k));
            return columns;
        }

        /// <summary>비율 칸: 음수(재지 못함)는 빈칸.</summary>
        static string Share(double v) => v < 0 ? "" : v.ToString("0.###", Inv);

        /// <summary>summary.md: 지표별 평균·중앙값·최소·최대.</summary>
        public static string Summary(IReadOnlyList<RunMetrics> runs)
        {
            var sb = new StringBuilder();
            sb.Append("# 헤드리스 결과\n\n");
            if (runs.Count == 0) return sb.Append("런 없음\n").ToString();
            sb.Append($"- 시드 {runs.Count}개 ({runs.Min(r => r.Seed)}~{runs.Max(r => r.Seed)}) · {runs[0].Days}일 · 봇 `{runs[0].Bot}` · 주민 {runs[0].Residents}명\n\n");

            if (runs.Any(r => r.Campaign != "-"))
            {
                sb.Append($"- 캠페인 `{runs[0].Campaign}` · 함락 {runs.Count(r => r.FallWave > 0)}/{runs.Count} · 엔딩 {runs.Count(r => r.FinalPhase == "Ending")}/{runs.Count}\n");
                var falls = runs.Where(r => r.FallWave > 0).GroupBy(r => r.FallWave).OrderBy(g => g.Key).Select(g => $"웨이브 {g.Key}: {g.Count()}");
                sb.Append("- 함락 웨이브 분포: ").Append(string.Join(" · ", falls)).Append("\n\n");
            }
            sb.Append("| 지표 | 평균 | 중앙값 | 최소 | 최대 |\n|------|------|--------|------|------|\n");
            void Row(string name, Func<RunMetrics, double> f)
            {
                var v = runs.Select(f).OrderBy(x => x).ToList();
                double median = v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2;
                sb.Append($"| {name} | {v.Average().ToString("0.###", Inv)} | {median.ToString("0.###", Inv)} | {v[0].ToString("0.###", Inv)} | {v[v.Count - 1].ToString("0.###", Inv)} |\n");
            }

            Row("평균 스트레스", r => r.StressAverage);
            Row("최대 스트레스", r => r.StressMax);
            Row("하루 중요도 3+ 사실", r => r.ImportantPerDay);
            Row("스토리렛 사건/일 (중요도 3+)", r => r.StoryletsPerDay);
            if (runs.Any(r => r.Campaign != "-"))
            {
                Row("끝난 날", r => r.EndDay);
                Row("치른 웨이브", r => r.WavesFought);
                Row("사망", r => r.Deaths);
                Row("탈영", r => r.Desertions);
                Row("부상", r => r.Injuries);
                Row("전투 길이 (초, 평균)", r => r.BattleSecondsAverage);
                Row("명령 거부", r => r.Refusals);
                Row("구원", r => r.Rescues);
                Row("영웅의 순간", r => r.HeroicMoments);
                Row("영웅 탄생", r => r.HeroesBorn);
                Row("특성 변화", r => r.TraitChanges);
            }
            Row("동기 생김/주민 (문턱 40, 04 4.16 단계 13)", r => r.MotivesPerResident);
            Row("풀린 동기 비율", r => r.MotiveResolvedShare);
            foreach (var k in runs.SelectMany(r => r.MotivesByType.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                Row($"동기 {k} (런 합)", r => r.MotivesByType.TryGetValue(k, out var v) ? v : 0);
            Row("생활 태업 (04 4.9)", r => r.Shirks);
            Row("치료 (04 단계 9b)", r => r.Treatments);
            Row("공사 완공 (20.4 3단계)", r => r.BuildsDone);
            Row("주문 → 완공 시간", r => r.BuildHoursAverage);
            Row("자재 기다린 분", r => r.MaterialWaitMinutes);
            Row("상처로 죽음", r => r.WoundDeaths);
            Row("상처가 덧남 (미치료 중상의 날)", r => r.WoundFestering);
            Row("평균 기분 (18.4 스트레스 예산)", r => r.MoodAverage);
            Row("하루 스트레스: 기분 몫", r => r.StressFromMoodPerDay);
            Row("하루 스트레스: 사건 몫 오름", r => r.StressDirectUpPerDay);
            Row("하루 스트레스: 사건 몫 내림", r => r.StressDirectDownPerDay);
            foreach (var k in runs.SelectMany(r => r.MoodFactorMinutes.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                Row($"기분 요인 켜진 비율 {k}", r => r.MoodFactorShare(k));
            Row("결정 사건/4일", r => r.DecisionsPerFourDays);
            Row("임계 사실", r => r.ThresholdFacts);
            Row("걷는 시간 비율", r => r.WalkingShare);
            Row("대사 없는 상호작용 비율", r => r.SilentShare);
            Row("결속도 (정시 평균)", r => r.CohesionAverage);
            Row("성주 지지도 (정시 평균)", r => r.SupportAverage);
            Row("종족 긴장도 (정시 평균)", r => r.RaceTensionAverage);
            foreach (var k in runs.SelectMany(r => r.Interactions.Keys).Distinct().OrderBy(x => x, StringComparer.Ordinal))
                Row($"상호작용 {k} (런 합)", r => r.Interactions.TryGetValue(k, out var v) ? v : 0);
            Row("단골 자리 마찰 SeatTaken (런 합, 상호작용 아님)", r => r.SeatTaken);
            // 날별 친구 비율 (08 8.9, 2026-12-05): 그날까지 간 런만으로 잰다.
            for (int i = 0; i < RunMetrics.FriendDays.Length; i++)
            {
                int idx = i;
                var reached = runs.Where(r => r.FriendShareByDay[idx] >= 0).Select(r => r.FriendShareByDay[idx]).OrderBy(x => x).ToList();
                if (reached.Count == 0) continue;
                double med = reached.Count % 2 == 1 ? reached[reached.Count / 2] : (reached[reached.Count / 2 - 1] + reached[reached.Count / 2]) / 2;
                sb.Append($"| {RunMetrics.FriendDays[idx]}일째 친구 1명 이상인 주민 비율 (그날까지 간 {reached.Count}/{runs.Count}개 런) | {reached.Average().ToString("0.###", Inv)} | {med.ToString("0.###", Inv)} | {reached[0].ToString("0.###", Inv)} | {reached[reached.Count - 1].ToString("0.###", Inv)} |\n");
            }
            if (runs.All(r => r.BestFriendShareEnd >= 0)) Row("끝날 때 단짝이 있는 주민 비율", r => r.BestFriendShareEnd);
            for (int i = 0; i < NeedIds.All.Count; i++)
            {
                int idx = i;
                Row($"위급 {NeedIds.All[i]} (주민·분/일)", r => (double)r.CriticalNeedMinutes[idx] / Math.Max(1, r.Days));
            }
            foreach (var d in runs.SelectMany(r => r.Decisions.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                Row($"결정 {d}", r => r.Decisions.TryGetValue(d, out var v) ? v : 0);

            // 경제 (13.13)
            var arrears = runs.Where(r => r.FirstArrearsDay >= 0).Select(r => r.FirstArrearsDay).ToList();
            sb.Append($"| 첫 급여 체불일 (체불이 난 {arrears.Count}/{runs.Count}개 시드) | {(arrears.Count > 0 ? arrears.Average().ToString("0.#", Inv) : "-")} | | {(arrears.Count > 0 ? arrears.Min().ToString(Inv) : "-")} | {(arrears.Count > 0 ? arrears.Max().ToString(Inv) : "-")} |\n");
            Row("빈털터리 주민 (하루 평균)", r => r.BrokeAverage);
            Row("은화 보존 위반 일수", r => r.ConservationViolationDays);
            Row("마지막 금고", r => r.TreasuryEnd);
            if (runs.All(r => r.FoodDay70 >= 0)) Row("70일 식량", r => r.FoodDay70);
            foreach (var x in runs.SelectMany(r => r.MealsByMethod.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
                Row($"식사 {x} (런 합)", r => r.MealsByMethod.TryGetValue(x, out var v) ? v : 0);

            LeverSummary(sb, runs, Row);

            sb.Append("\n## 행동별 시간 비율\n\n| 행동 | 평균 | 최소 | 최대 |\n|------|------|------|------|\n");
            foreach (var a in runs.SelectMany(r => r.ActionMinutes.Keys).Distinct().OrderBy(k => k, StringComparer.Ordinal))
            {
                var v = runs.Select(r => r.ActionShare(a)).ToList();
                sb.Append($"| {a} | {v.Average():P1} | {v.Min():P1} | {v.Max():P1} |\n");
            }

            var hashes = runs.Select(r => r.StateHash).Distinct().Count();
            sb.Append($"\n- 상태 해시 {hashes}종 (시드마다 달라야 정상)\n");
            return sb.ToString();
        }
    }
}
