using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Talehold.Data
{
    /// <summary>
    /// 알려진 사실 종류 (17.4 검사기 1판, F1). 사실의 SubType으로 날 수 있는 이름의 합이다.
    /// ① interactions.json의 종류 ID ② 스토리렛 ID ③ 코드가 Log.Record로 내는 이름(아래 손 목록)
    /// ④ 데이터에서 코드가 만드는 이름(사실을 남기는 행동 ID, 문턱 사실 Stress{값}·LoyaltyBelow{값}).
    /// 결정(PM 2026-12-05, 사용자 승인 전). 뒤에 24장의 인용 목록 검사(citeKinds)도 이 표를 쓴다.
    /// </summary>
    public static class FactKinds
    {
        /// <summary>
        /// ③ 코드 사실 이름. 시스템(폴더)별로 손으로 적는다.
        /// Log.Record 셋째 인자의 문자열 리터럴은 EditMode 테스트가 소스를 훑어 이 표와 맞춘다(FactKindsTests).
        /// 상수·변수·감싼 함수(Record(w, …, "X"))·열거형으로 오는 이름은 훑기가 못 본다. 여기 손으로 적고, 코드를 바꿀 때 함께 고친다.
        /// 시험은 코드 → 표 방향만 본다. 코드가 더는 내지 않는 이름이 표에 남아도 실패하지 않는다(1판의 한계).
        /// 전투 쪽(Combat)은 전투 담당 코드에서 읽어 적기만 한다.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> CodeBySystem = new SortedDictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["AI"] = new[]
            {
                "Shirked", "MotiveEased", "StressRelieved", "Treated",
                "Deserted", // Desertion.Kind
            },
            ["Characters"] = new[]
            {
                "HeroicMoment", "HeroBorn", "TraitChanged",
                "MotiveFormed", "MotiveResolved", // MotiveSystem.FormedKind·ResolvedKind
                "SkillUp", // SkillGrowth.SkillUpKind
            },
            ["Combat"] = new[] // 전투 담당 영역. 읽어서 적기만 한다
            {
                "FoughtTogether", "WaveDefended", "WaveFallen", "Looted", "TreasuryLooted", "Rescue",
                "InjuryLight", "InjurySevere", "InjuryDying", // "Injury" + InjuryLevel
                "Death", "DiedOfWounds", "ScoutMissing", // Aftermath.Kill(…, subType)
                "WoundEased", "WoundFestering", "Recovered", "GearIssued", "ScoutDepart", "ScoutReport",
                "CourageRose", "CourageFailed", // BattleMoments sub
                "PermanentInjury", // PermanentInjury.Kind
                "EmergencyOrder", "MoveSquad", "SetEngagement", "TargetEnemy", // BattleCommand.Kind (타입 이름 − Command)
            },
            ["Commands"] = new[] // World.cs: Command.LogSubType (타입 이름 − Command). 사실을 남기지 않는 Command(중요도 0)도 함께 적는다
            {
                "Acknowledge", "AssignJob", "CancelTimberContract", "ChooseDecision", "ClearScenery", "ConfirmDeployment",
                "DebugMove", "HoldOccasion", "ImproveHaulTools", "OrderBuild", "OrderHerbSearch", "OrderMoveFacility", "OrderOutdoorGather",
                "OrderStockpile", "OrderTerrainWork", "OrderTimberSearch", "OrderUpgrade", "PostTimberContract",
                "SaveDeployment", "SetFarmPreference", "SetGatherArea", "SetPolicy",
            },
            ["Economy"] = new[]
            {
                "Broke", "BrokeOngoing", "BrokeEnded", // BrokeWatch.Kind·Ongoing·Ended
                "DailyStockSales", "DailyTax", "DailyPayroll", "TreasuryLow", "WageArrearsStarted", "ArrearsPaid",
                "FarmTill", "FarmPlant", "FarmWater", "FarmHarvest", "FarmWithered", // "Farm" + FarmWork·WitheredKind
                "Hauled", "JobRequested", "StallOwner",
                "StockpileBought", // StockpileOrders.BoughtKind
                // 성 밖 채집 (OutdoorGathering: Record·Finish·ContractFact로 넘긴다)
                "OutdoorGatherOrdered", "OutdoorGatherShiftStarted", "OutdoorGatherHarvested", "OutdoorGatherCollected",
                "OutdoorGatherDelivered", "OutdoorGatherConsigned", "OutdoorGatherInterrupted", "OutdoorGatherHerbsLost",
                "TimberContractPosted", "TimberContractAccepted", "TimberContractDelivered",
                "TimberContractCompleted", "TimberContractCancelled", "TimberContractFailed", // "TimberContract" + TimberContractStatus
                // 지형 작업 (TerrainWork: Record·Stop·Environment로 넘긴다)
                "TerrainWorkOrdered", "TerrainWorkInterrupted", "TerrainMaterialPickedUp", "TerrainMaterialDelivered",
                "TerrainCargoSetDown", "TerrainCargoRecovered",
                "CaveCracksObserved", "CaveMiningShookGallery", "CaveOreMined", "CaveOreDelivered", "CaveReinforced", "CaveReopened",
                "CAVE_GALLERY_CLOSED",
                "CoastAnchorageFound", "CoastDeparted", "CoastDockBuilt", "CoastReturned", "CoastStrongWind", "CoastWindCalmed",
                "COAST_RETURN_LATE",
                "FordCargoPickedUp", "FordCargoDelivered", "FordDetour", "FordWaterRose", "FordWaterFell", "FordRetreated",
                "FORD_CARGO_STRANDED",
                // 목재·약초 찾기 (TimberSearch: Record로 넘긴다)
                "TimberSearchOrdered", "TimberSearchFailed", "TimberSearchInterrupted", "TimberFound", "TimberStocked",
                "HerbSearchOrdered", "HerbSearchFailed", "HerbSearchInterrupted", "HerbFound", "HerbStocked",
                "HaulToolsImproved", "OutdoorSoundTimber", "OutdoorRockHerb", "HerbUsed",
            },
            ["Events"] = new[] { "DecisionExpired", "ChooseDecision" },
            ["Fortress"] = new[]
            {
                "FacilityBusy", "FacilityQuiet", "FacilityGrowthBlocked", "FacilityGrew", "FacilityShrank",
                "FacilityMoveOrdered", "FacilityOrdered", "FacilityMoved", "FacilityBuilt", "SceneryCleared", "SeatTaken",
                "FacilityUnlocked", // FacilityUnlocks.UnlockedKind
            },
            ["Lord"] = new[] // 24장 성주의 짬과 자리 (Sim/Lord). 상수로 넘겨 훑기가 못 본다
            {
                "AttentionRefilled", // LordState.RefilledKind
                "ConcernHeard", // Occasions.ConcernKind (24.6 근심 고르기, 단계 3)
                "OccasionCancelled", // Occasions.CancelledKind
                "OccasionHeld", // Occasions.HeldKind (24.18 단계 1b)
            },
            ["Phases"] = new[] // RunState: RunPhase 이름
            {
                "Prologue", "Life", "WaveAlert", "Muster", "Battle", "BattleResult", "Ending", "Fallen", "Chronicle", "Over",
            },
            ["Social"] = new[]
            {
                "ObservedInjury", "SocialContext", "Backstory", "LabelChanged",
                "WorkedTogetherTrust", // PassiveInteractions.WorkedTogetherTrust
            },
        };

        /// <summary>③ 코드 사실 이름 전부 (서수 순, 겹침 없음).</summary>
        public static IReadOnlyList<string> Code =>
            CodeBySystem.Values.SelectMany(v => v).Distinct(StringComparer.Ordinal).OrderBy(n => n, StringComparer.Ordinal).ToList();

        /// <summary>①~④의 합. data의 상호작용·스토리렛·행동·문턱 수치를 읽는다.</summary>
        public static SortedSet<string> Known(GameData data)
        {
            var set = new SortedSet<string>(Code, StringComparer.Ordinal);
            if (data == null) return set;
            foreach (var i in data.Interactions) if (!string.IsNullOrEmpty(i.Id)) set.Add(i.Id); // ①
            foreach (var s in data.Storylets) if (!string.IsNullOrEmpty(s.Id)) set.Add(s.Id); // ②
            foreach (var a in data.Actions) if (a.LogImportance > 0 && !string.IsNullOrEmpty(a.Id)) set.Add(a.Id); // ④ DecisionSystem
            var t = data.Balance?.Log?.Thresholds; // ④ ThresholdSystem: 접두 + 경계값(정수 꼴)
            if (t != null)
            {
                foreach (var v in t.Stress ?? Array.Empty<float>()) set.Add("Stress" + v.ToString("0", CultureInfo.InvariantCulture));
                foreach (var v in t.LoyaltyBelow ?? Array.Empty<float>()) set.Add("LoyaltyBelow" + v.ToString("0", CultureInfo.InvariantCulture));
            }
            return set;
        }
    }
}
