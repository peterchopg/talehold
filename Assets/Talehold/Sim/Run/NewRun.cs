using System;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.AI;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Fortress;

namespace Talehold.Sim.Run
{
    /// <summary>
    /// 새 런의 World를 만든다: 맵, 틱 시스템, 시작 주민 배치.
    /// 런 준비 화면(StartRun, 07 7.11, 22.6)이 같은 인자로 미리보기 세계를 만들고, [부임한다]에서 다시 부른다.
    /// 다시 뽑기는 RunOptions.Rerolls(카드 번호 순서)로 받는다.
    /// </summary>
    public static class NewRun
    {
        /// <param name="campaignId">붙일 캠페인(02 2.6). 없으면 웨이브가 없다(시스템 테스트·골든 시드).</param>
        /// <summary>시작 재고 (13 시작 재고): 창고 식량·자재, 시장 위탁 식량(주인 = 시작 농부들, ID 순 균등).</summary>
        static void StartStock(World world, GameData data)
        {
            var eco = world.Economy;
            var def = data.Economy;
            bool fastTest = world.Options.TestWorkTicks > 0;
            eco.Stockpile.Food += fastTest ? Math.Max(1000, def.StartStockpile.Food) : def.StartStockpile.Food;
            eco.Stockpile.Material += fastTest ? Math.Max(1000, def.StartStockpile.Material) : def.StartStockpile.Material;
            int food = fastTest ? Math.Max(1000, def.StartMarketFood) : def.StartMarketFood;
            if (food <= 0) return;
            var farmers = world.Characters.All.Where(c => c.Status == CharacterStatus.Active && data.Job(c.JobId ?? JobKinds.None)?.Output?.Item == ItemIds.Food).OrderBy(c => c.Id.Value).ToList();
            if (farmers.Count == 0) { eco.Market.Deposit(world, Market.Fortress, ItemIds.Food, food); return; } // 농부가 없으면 요새가 위탁 (13 시작 재고)
            for (int i = 0; i < farmers.Count; i++)
            {
                int share = food / farmers.Count + (i < food % farmers.Count ? 1 : 0);
                if (share > 0) eco.Market.Deposit(world, farmers[i].Id, ItemIds.Food, share);
            }
        }

        public static World Create(GameData data, ulong seed, string mapId, RunPhase initialPhase = RunPhase.Prologue, string campaignId = null, RunOptions options = null)
        {
            var map = data.Map(mapId) ?? throw new ArgumentException($"맵 '{mapId}'가 없습니다", nameof(mapId));

            var world = new World(seed, (long)data.Balance.StartHour * SimClock.MinutesPerHour, initialPhase, data.Balance.Log);
            var prebuilt = options?.PrebuiltFacilities;
            var terrain = RegionalTerrain.Create(world, data, map, campaignId, options) ??
                          OldGrowthTerrain.Create(world, data, map, campaignId, options);
            if (terrain != null) world.AttachMap(terrain);
            else
            {
                if (prebuilt != null) // 시험용 시작 시설도 풍경(나무) 전에 맵에 합친다
                {
                    map = map.CloneForRun();
                    MapComposer.Compose(map, data.FacilitiesOf(mapId), f => prebuilt.Contains(f.Id) ? Math.Max(1, f.StartLevel) : f.StartLevel);
                }
                world.AttachMap(map, data.Furniture, data.FacilitiesOf(mapId), data.Balance.PlaceholderArt);
            }
            world.Options = options ?? new RunOptions(); // 튜토리얼 등 (07 7.13)
            if (prebuilt != null) FacilityOrders.Prebuild(world, prebuilt);
            world.Haul = new HaulSystem(data); // 산출 더미와 나르기 (20.4 2단계)
            if (data.Economy.Crops.Count > 0 && world.Map.Facilities.Find(data.Economy.Farm.Facility) != null)
            {
                world.Farm = new FarmSystem(data);
                world.Farm.Register(world);
                world.Pipeline.Register(TickStage.Decay, world.Farm);
            }
            world.Setup = new Save.RunSetup { Seed = seed, Map = mapId, Campaign = campaignId, StartPhase = initialPhase, Tutorial = world.Options.Tutorial,
                LordName = world.Options.LordName, Rerolls = world.Options.Rerolls?.ToList() ?? new System.Collections.Generic.List<int>(), PrebuiltFacilities = prebuilt?.ToList() }; // 저장 (08 8.8)

            world.Pipeline.Register(TickStage.Decay, new CharacterStateSystem(data));
            var relations = new Social.RelationSystem(data);
            var interactions = new Social.InteractionSystem(data, relations);
            world.Pipeline.Register(TickStage.ActionProgress, new LifeActionSystem(data, interactions));
            var passive = new Social.PassiveInteractionSystem(data, interactions);
            if (world.Farm != null) world.Farm.Collaboration = passive; // 밭 작업의 협업 계수 (13.5 2026-12-01)
            world.Production = new ProductionSystem(data, passive);
            world.Pipeline.Register(TickStage.ActionProgress, world.Production); // 근무 구간 끝의 산출 확정 (13.5)
            world.Pipeline.Register(TickStage.ActionProgress, new FacilityConstructionSystem(data)); // 행동 진행 끝: 공사·완공 (16.9)
            world.Pipeline.Register(TickStage.Decisions, new DecisionSystem(data, interactions));
            world.Pipeline.Register(TickStage.Thresholds, new Log.ThresholdSystem(data));
            var movement = new MovementSystem(data);
            world.Pipeline.Register(TickStage.Movement, movement);
            world.Pipeline.Register(TickStage.Hourly, passive); // 작업장 수동 상호작용 (05 5.4)
            world.Pipeline.Register(TickStage.Hourly, new Characters.SkillGrowthSystem(data, passive)); // 기술 경험치 (03 3.8 구현 규칙), 수동 상호작용 다음
            var metrics = new Social.FortressMetricsSystem(data);
            world.Pipeline.Register(TickStage.Hourly, metrics); // 요새 지표, 그 시간의 상호작용 뒤 (05 5.6)
            var decisions = new Events.DecisionSystem(data);
            new Events.StoryletSystem(data, decisions).Register(world); // 스토리렛 (05 5.7): 지표 다음 정시, onFact는 틱 9
            decisions.Register(world); // 성주 결정: ChooseDecision, 기한 만료(정시)
            movement.RegisterCommands(world);
            world.Pipeline.Register(TickStage.PhaseTransition, new Combat.WaveScheduleSystem(data)); // 다음 웨이브·정찰 (배치보다 먼저)
            new Combat.DeploymentSystem(data).Register(world); // 배치·집결·전투 시작 (06 6.5)
            world.Pipeline.Register(TickStage.Hourly, new Combat.InjurySystem(data)); // 빈사 시한·회복 (06 6.11)
            world.AftermathRunner = (w, battle) => Combat.Aftermath.Run(w, battle, data);

            var rng = world.Rng[RngStream.Generation];
            var roster = world.Options.PreviewAllResidents ? StartingRoster.AllResidents(data) : StartingRoster.Draw(data, rng);
            foreach (int card in world.Options.Rerolls ?? Array.Empty<int>())
                if (!roster.Reroll(card)) throw new ArgumentException($"카드 {card}번을 다시 뽑을 수 없습니다", nameof(options));
            var characters = roster.CreateCharacters(new CharacterGenerator(data), world.Ids, rng);
            var spots = world.Map.NearbyWalkable(world.Map.NearestWalkable(world.Map.Spawn) ?? world.Map.Spawn, characters.Count); // 시작 칸에 분수가 있으면 막혀 있다 (15.3)
            for (int i = 0; i < characters.Count; i++)
            {
                characters[i].Position = spots[i % spots.Count];
                world.Characters.Add(characters[i]);
            }

            // 경제 (13): 런 시작 자금과 주민 지갑. 외부에서 들어오는 돈이라 Mint. 지갑은 CharacterId 순, Generation 스트림.
            var economy = new EconomyState(data.Economy, data.Balance.Log, job => data.Job(job)?.Kind);
            world.AttachEconomy(economy);
            if (data.Economy.TimberSearch != null)
                world.Timber = new TimberSearch(world, data);
            if (data.Economy.OutdoorGathering != null)
            {
                world.Outdoor = new OutdoorGathering(world, data);
                world.Pipeline.Register(TickStage.ActionProgress, world.Outdoor);
            }
            if (data.Terrains?.Work != null && world.Map.Def.Terrain != null)
            {
                world.TerrainWork = new TerrainWork(world, data);
                world.Pipeline.Register(TickStage.ActionProgress, world.TerrainWork);
            }
            ClearSceneryCommand.Register(world, data.Economy);
            int treasury = world.Options.TestWorkTicks > 0 ? Math.Max(10000, data.Economy.StartTreasury) : data.Economy.StartTreasury;
            economy.Mint(economy.Treasury, treasury);
            var payroll = new Payroll(data);
            world.Daily.At(data.Economy.PayHour, 0, "payroll", payroll.Run); // 급여 (13.8)
            world.Daily.At(data.Economy.Stalls.ChooseHour, 0, "market-stalls", w => w.Economy.Stalls.Choose(w)); // 좌판 주인 (13.6 장터)
            BrokeWatch.Register(world, data); // 빈털터리 사실 (13.11)
            JobAssignment.RegisterCommands(world, data);
            JobAssignment.FallBackStartJobs(world, data); // 일터 없는 시작 직무 → 기본 일 (02 2.5, 23.4)
            Policies.RegisterCommands(world, data); // 정책 (13.9): 기본값, SetPolicy
            StockpileOrders.RegisterCommands(world, data); // 비축 구매 (13.9, 07 7.11 OrderStockpile)
            FacilityOrders.RegisterCommands(world, data); // 시설 건설·강화 (16.6)

            // 관계 (05 5.1, 5.2): 첫인상 → 시작 템플릿(사연 사실) → 시작 라벨(사실 없음). 매일 00:00 감쇠·라벨.
            relations.CreateFirstImpressions(world);
            relations.ApplyStartingTemplates(world);
            relations.InitializeLabels(world);
            relations.Register(world); // 인연 (05 5.1): 함께 겪은 일의 사실이 기록되는 그 자리에서
            world.Daily.At(0, 0, "memories", w => Characters.MemoryDecay.Run(w, data)); // 기억 감쇠 (03 3.12), 관계 라벨보다 먼저
            world.Daily.At(0, 0, "relations", relations.DailyUpdate);
            world.Log.Recorded += e => Characters.Heroes.ObserveFame(world, data, e); // 명성 출처 (03 3.13)
            var traitRules = new Characters.TraitRuleSystem(data);
            world.Daily.At(0, 0, "trait-rules", traitRules.Run); // 특성 변화 (03 3.10)
            world.Daily.At(0, 0, "interactions-day", w => w.Interactions.ResetDay()); // 쌍별 하루 상한 (05 5.3)
            world.Daily.At(0, 0, "facility-demand", new FacilityDemandSystem(data).Run); // 수요 성장 (16.7)
            var unlocks = new FacilityUnlockSystem(data);
            unlocks.Register(world); // 시설 열림 (23.5): 06:00, 사실 종류 세기
            new Lord.LordSystem(data, interactions).Register(world); // 성주의 짬·자리 (24.3·24.4): 06:00 시설 열림 판정 뒤, 단계 전환 걸이, HoldOccasion, 자리 진행(4단계 끝)·바탕 효과(9단계)
            new Characters.MotiveSystem(data).Register(world); // 동기 (04 4.15): 생김은 사실·기억 기록 순간, 감쇠 00:00, 풀림 정시
            long lineWindow = (long)(data.Balance.Lines.RepeatWindowHours * SimClock.MinutesPerHour);
            world.Daily.At(0, 0, "lines-prune", w => w.Lines.PruneBefore(w.Clock.Tick - lineWindow)); // 대사 중복 창 (05 5.9)
            foreach (var c in world.Characters.All)
                world.Economy.Mint(c.Wallet, rng.Range(data.Economy.StartWallet.Min, data.Economy.StartWallet.Max + 1));
            StartStock(world, data); // 시작 창고·시장 재고 (02 2.5, 13 시작 재고)
            metrics.Compute(world); // 첫 정시 전에도 화면이 읽을 값
            unlocks.Run(world); // 데려온 사람으로 열리는 시설은 처음부터 (23.5, 22.6)
            if (campaignId != null)
            {
                var campaign = data.Campaign(campaignId) ?? throw new ArgumentException($"캠페인 '{campaignId}'가 없습니다", nameof(campaignId));
                world.Waves.AddRange(Combat.Waves.Roll(data, campaign, world.Rng[RngStream.Combat])); // 모든 웨이브 구성을 미리 (06 6.9)
                if (!campaign.HasFinal) // 최종전이 없는 캠페인(데모)은 days일 24:00에 연대기로 (02 2.6 구현 규칙)
                    world.Daily.At(0, 0, "campaign-end", w =>
                    {
                        if (w.Clock.Day > campaign.Days && w.Run.Phase == RunPhase.Life) w.Run.TransitionTo(w, RunPhase.Chronicle);
                    });
            }
            return world;
        }
    }
}
