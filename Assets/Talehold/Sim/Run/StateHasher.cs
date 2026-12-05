using System.Linq;
using System;
using System.Text;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Run
{
    /// <summary>
    /// 상태 해시 (08 8.5). 저장(8.8)이 생기기 전까지는 Sim 상태를 정해진 순서의 텍스트로 쓰고
    /// 그 UTF-8 바이트의 FNV-1a 64비트 해시를 낸다. 실수는 비트 그대로(16진) 쓴다.
    /// </summary>
    public static class StateHasher
    {
        public static ulong Hash(World world) => Fnv1a64(Encoding.UTF8.GetBytes(Dump(world)));

        public static string HashText(World world) => Hash(world).ToString("x16");

        /// <summary>정규 덤프. 디버그 비교에도 쓴다(두 런의 덤프를 diff).</summary>
        public static string Dump(World world)
        {
            var sb = new StringBuilder();
            sb.Append("tick ").Append(world.Clock.Tick).Append(" phase ").Append(world.Run.Phase)
              .Append(" debug ").Append(world.Run.DebugUsed).Append('\n');

            foreach (RngStream s in Enum.GetValues(typeof(RngStream)))
            {
                var (state, inc) = world.Rng[s].Snapshot;
                sb.Append("rng ").Append(s).Append(' ').Append(state.ToString("x16")).Append(' ').Append(inc.ToString("x16")).Append('\n');
            }
            if (world.Map?.Def.OldGrowth is { } oldGrowth)
            {
                sb.Append("terrain ").Append(oldGrowth.Version).Append(' ').Append(oldGrowth.Variant).Append(' ')
                    .Append(string.Join("x", oldGrowth.Size)).Append(' ').Append(oldGrowth.Walkable).Append('\n');
                sb.Append("terrain clear ").Append(oldGrowth.WorkClearRadius).Append(' ').Append(oldGrowth.TrailClearRadius).Append('\n');
                foreach (var site in oldGrowth.Areas)
                    sb.Append("terrain site ").Append(site.Id).Append(' ').Append(Tile.From(site.Access)).Append(' ')
                        .Append(string.Join(" ", site.Trees.Select(Tile.From))).Append('\n');
                sb.Append("terrain trail ").Append(string.Join(" ", oldGrowth.Trails.Select(Tile.From))).Append('\n');
                sb.Append("terrain herb ").Append(string.Join(" ", oldGrowth.Herbs.Select(Tile.From))).Append('\n');
                sb.Append("terrain ridge ").Append(string.Join(" ", oldGrowth.Ridge.Select(Tile.From))).Append('\n');
            }
            if (world.Map?.Def.Terrain is { } terrain)
            {
                sb.Append("region ").Append(terrain.Version).Append(' ').Append(terrain.Id).Append(' ').Append(terrain.Variant).Append(' ')
                    .Append(string.Join("x", terrain.Size)).Append(' ').Append(terrain.Walkable).Append('\n');
                sb.Append("region rules ").Append(terrain.TrailClearRadius).Append(' ').Append(terrain.ClosureFeature).Append(' ')
                    .Append(terrain.AlternateFeature).Append(' ').AppendJoin(',', terrain.BuiltFacilities).Append(' ')
                    .AppendJoin(',', terrain.FoodSources).Append('\n');
                sb.Append("region wall ").AppendJoin(' ', terrain.Walls.Select(Tile.From)).Append('\n');
                sb.Append("region rock ").AppendJoin(' ', terrain.Rocks.Select(Tile.From)).Append('\n');
                sb.Append("region approach south ").AppendJoin(' ', terrain.SouthApproach.Select(Tile.From)).Append('\n');
                foreach (var trail in terrain.Trails)
                    sb.Append("region trail ").AppendJoin(' ', trail.Select(Tile.From)).Append('\n');
                foreach (var feature in terrain.Features)
                    sb.Append("region ground ").Append(feature.Kind).Append(' ').Append(feature.Walkable).Append(' ')
                        .Append(BitConverter.SingleToInt32Bits(feature.Height).ToString("x8")).Append(' ')
                        .AppendJoin(' ', feature.Tiles.Select(Tile.From)).Append('\n');
                foreach (var site in terrain.Sites)
                    sb.Append("region site ").Append(site.Id).Append(' ').Append(Tile.From(site.Access)).Append(' ')
                        .Append(site.ResourceKind).Append(' ').Append(site.ResourceFeature).Append(' ')
                        .AppendJoin(' ', site.Resources.Select(Tile.From)).Append('\n');
            }
            world.TerrainWork?.AppendHash(sb);
            var ids = world.Ids;
            sb.Append("ids ").Append(ids.Characters.Last).Append(' ').Append(ids.Entries.Last).Append(' ')
              .Append(ids.Memories.Last).Append(' ').Append(ids.Enemies.Last).Append(' ').Append(ids.Lots.Last).Append('\n');

            if (world.Farm != null)
            {
                sb.Append("farm preference ").Append(world.Farm.PreferredCrop).Append(' ').Append(world.Farm.PreferenceFact.Value).Append('\n');
                foreach (var seed in world.Farm.Seeds)
                    sb.Append("farm seed ").Append(seed.Key).Append(' ').Append(seed.Value).Append('\n');
                foreach (var kv in world.Farm.Plots.OrderBy(p => p.Key.Y).ThenBy(p => p.Key.X))
                {
                    var plot = kv.Value;
                    sb.Append("farm plot ").Append(kv.Key.X).Append(',').Append(kv.Key.Y).Append(' ')
                      .Append(plot.Soil).Append(' ').Append(plot.Crop).Append(' ').Append(plot.Growth).Append(' ')
                      .Append(plot.Moisture).Append(' ').Append(plot.LastFact.Value).Append('\n');
                }
            }
            foreach (var c in world.Characters.All)
            {
                Character(sb, c);
                foreach (var m in c.Memories.Items) // 기억 (03 3.12)
                    sb.Append("mem ").Append(c.Id.Value).Append(' ').Append(m.Id.Value).Append(' ').Append(m.Type).Append(' ').Append(m.Subject?.Value ?? 0)
                      .Append(' ').Append(m.Emotion).Append(' ').Append(F(m.Strength)).Append(m.IsCore ? " core" : "").Append(' ').Append(m.CauseEntry.Value).Append('\n');
                if (c.Fame > 0f || c.IsHero || c.LastMoment != null) // 명성·영웅 (03 3.13), 없으면 덤프 그대로
                    sb.Append("fame ").Append(c.Id.Value).Append(' ').Append(F(c.Fame)).Append(c.IsHero ? " hero" : "")
                      .Append(' ').Append(c.LastMoment?.Tick ?? -1).Append(' ').Append(c.LastMoment?.Field).Append(' ').Append(c.LastMoment?.Fact.Value ?? 0).Append('\n');
                if (c.DownWitnesses.Count > 0) // 쓰러짐 목격자 (06 6.11), 없으면 덤프 그대로
                    sb.Append("witness ").Append(c.Id.Value).Append(' ').Append(string.Join(",", c.DownWitnesses.Select(x => x.Value))).Append('\n');
                foreach (var kv in c.TraitEvidenceUsed) // 특성 규칙에 쓴 증거 (03 3.10), 없으면 덤프 그대로
                    sb.Append("evidence ").Append(c.Id.Value).Append(' ').Append(kv.Key).Append(' ').Append(string.Join(",", kv.Value)).Append('\n');
                foreach (var kv in c.TraitStreaks) // 특성 변화 연속 일수 (03 3.10), 없으면 덤프 그대로
                    sb.Append("streak ").Append(c.Id.Value).Append(' ').Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');
                foreach (var m in c.Motives.Items) // 동기 (04 4.15): 종류·대상·강도·시작일
                    sb.Append("motive ").Append(c.Id.Value).Append(' ').Append(m.Type).Append(' ').Append(m.Subject?.Value ?? 0).Append(' ').Append(F(m.Intensity)).Append(' ').Append(m.SinceDay).Append(m.Announced ? " a" : "").Append('\n');
                if (c.Injury != InjuryLevel.None) sb.Append("injury ").Append(c.Id.Value).Append(' ').Append(c.Injury).Append(' ').Append(c.InjuryUntil).Append(c.InjuryTreated ? " treated " : " ").Append(c.InjuryCheckAt).Append(' ').Append(c.InjuryChecks).Append(c.ComplicationPending ? " pending" : "").Append('\n'); // 없으면 덤프 그대로
            }

            if (world.Map != null) // 시작과 다른 시설 레벨 (16.5 단계 4)
                foreach (var f in world.Map.Facilities.All)
                {
                    if (f.Level != f.Def.StartLevel) sb.Append("facility ").Append(f.Def.Id).Append(' ').Append(f.Level).Append('\n');
                    if (f.Offset != default) sb.Append("facility-location ").Append(f.Def.Id).Append(' ').Append(f.Offset).Append('\n');
                    if (f.Unlocked != f.Def.StartsUnlocked) sb.Append("facility-unlocked ").Append(f.Def.Id).Append('\n'); // 열림 (23.5)
                }
            if (world.Map != null) // 수요 성장 (16.7 단계 7)
            {
                foreach (var f in world.Map.Facilities.All)
                    if (f.Def.Demand != null)
                        sb.Append("demand ").Append(f.Def.Id).Append(' ').Append(f.BusyDays).Append(' ').Append(f.QuietDays).Append(' ').Append(f.TurnedAwayCount).Append('\n');
                sb.Append("sales");
                foreach (var v in world.Map.Facilities.SalesDays) sb.Append(' ').Append(v);
                sb.Append('\n');
            }
            if (world.Map != null) // 공사 줄 (16.6 단계 5)
                foreach (var q in world.Map.Facilities.Queue)
                {
                    sb.Append("construction ").Append(q.Def.Id).Append(' ').Append(q.TargetLevel).Append(' ').Append(q.WorkMinutes.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture));
                    if (q.MaterialNeeded > 0) sb.Append(" material ").Append(q.MaterialDelivered).Append('/').Append(q.MaterialNeeded); // 받은 자재 (20.4 3단계)
                    sb.Append('\n');
                    if (q.PlacementOffset.HasValue)
                        sb.Append(q.IsMove ? "construction-relocating " : "construction-location ").Append(q.Def.Id).Append(' ').Append(q.PlacementOffset.Value).Append('\n');
                }
            if (world.Map != null) // 쥔 자리 (15.3)
                foreach (var seat in world.Map.Seats.All)
                    if (seat.Occupant.HasValue) sb.Append("seat ").Append(seat.Index).Append(' ').Append(seat.Occupant.Value.Value).Append('\n');
            if (world.Map != null) // 단골 기록 (15.3)
                foreach (var h in world.Map.Seats.Habits)
                    sb.Append("habit ").Append(h.Who.Value).Append(' ').Append(h.Activity).Append(' ').Append(h.Place).Append(' ').Append(h.Tile)
                      .Append(' ').Append(h.Furniture).Append(' ').Append(h.Uses).Append(' ').Append(h.LeftTick).Append('\n');

            foreach (var kv in world.Policies.All) sb.Append("policy ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n'); // 정책 (13.9)
            var econ = world.Economy;
            if (world.Map != null)
                foreach (var tile in world.Map.ClearedResources.OrderBy(t => t.Y).ThenBy(t => t.X))
                    sb.Append("scenery-cleared ").Append(tile).Append('\n');
            if (econ != null)
            {
                sb.Append("treasury ").Append(econ.Treasury.Balance).Append(" taxToday ").Append(econ.TaxToday)
                  .Append(" taxRate ").Append(F(econ.TaxRate)).Append(" stockSales ").Append(econ.StockSalesToday).Append(" stock ").Append(econ.Stockpile.Food).Append(',').Append(econ.Stockpile.Material);
                foreach (var goods in econ.Stockpile.Goods)
                    sb.Append(" goods ").Append(goods.Key).Append('=').Append(goods.Value);
                foreach (var x in econ.Treasury.Ledger.Items) sb.Append(" [").Append(x.Entry.Value).Append(' ').Append(F(x.Delta)).Append(']');
                sb.Append('\n');
                sb.Append("low ").Append(econ.TreasuryLowActive).Append(' ').Append(econ.TreasuryLowFact.Value).Append('\n');
                if (world.Timber is { } timber && (timber.Worker.HasValue || timber.Stock > 0 || timber.Improved))
                    sb.Append("timber ").Append(timber.Worker?.Value ?? 0).Append(' ').Append(timber.Progress).Append(' ')
                        .Append(timber.Stock).Append(' ').Append(timber.Improved).Append(' ').Append(timber.Cause.Value)
                        .Append(' ').Append(timber.Destination?.X).Append(',').Append(timber.Destination?.Y).Append('\n');
                if (world.Timber is { } herbs && (herbs.SearchingHerbs || herbs.HerbStock > 0))
                {
                    sb.Append("herbs ").Append(herbs.HerbSite?.X).Append(',').Append(herbs.HerbSite?.Y)
                        .Append(' ').Append(herbs.StoredTimberFact.Value);
                    if (herbs.HerbPatch is Tile patch) sb.Append(' ').Append(patch);
                    foreach (var lot in herbs.HerbLots) sb.Append(' ').Append(lot.Value);
                    sb.Append('\n');
                }
                if (world.Outdoor is { } gathering)
                {
                    if (gathering.Contract is { } contract)
                        sb.Append("timber contract ").Append(contract.AreaId).Append(' ').Append(contract.Quantity).Append(' ')
                            .Append(contract.UnitPrice).Append(' ').Append(contract.Delivered).Append(' ').Append(contract.Escrow)
                            .Append(' ').Append(contract.Status).Append(' ').Append(contract.Worker?.Value).Append(' ')
                            .Append(contract.Cause.Value).Append(' ').Append(gathering.ContractTrip).Append(' ')
                            .Append(contract.WaitingTargetReason).Append(' ').Append(contract.FailureReason).Append('\n');
                    if (gathering.Contract != null && gathering.Contract.Kind != MapScenery.TreeKind) sb.Append("contract kind ").Append(gathering.Contract.Kind).Append('\n');
                    if (gathering.PreferredArea != null) sb.Append("gather area ").Append(gathering.PreferredArea).Append('\n');
                    foreach (var work in gathering.Active)
                        sb.Append("outdoor ").Append(work.Worker.Value).Append(' ').Append(work.Resource).Append(' ')
                            .Append(work.Stand).Append(' ').Append(work.Kind).Append(' ').Append(work.Progress).Append(' ')
                            .Append(work.Load).Append(' ').Append(work.Cause.Value).Append(' ').Append(work.AreaId).Append(' ')
                            .Append(work.Rallying).Append(' ').Append(work.RepeatArea).Append(' ').Append(work.RoutineTrip).Append(' ')
                            .Append(work.ContractTrip).Append(' ').Append(work.DepartedAt).Append(' ')
                            .Append(work.OutboundTiles).Append(' ').Append(work.InboundTiles).Append(work.Recalled ? " recalled" : "").Append('\n'); // 참일 때만 붙여 앞선 해시를 지킨다
                    foreach (var pile in gathering.LeftAtStump)
                        sb.Append("outdoor stump ").Append(pile.Key).Append(' ').Append(pile.Value).Append('\n');
                    foreach (var fruit in gathering.FruitTrees)
                        sb.Append("outdoor fruit ").Append(fruit.Key).Append(' ').Append(gathering.FruitAt(world, fruit.Key)).Append('\n');
                    foreach (var trip in gathering.Trips)
                        sb.Append("outdoor trip ").Append(trip.AreaId).Append(' ').Append(trip.OutboundTiles).Append(' ')
                            .Append(trip.InboundTiles).Append(' ').Append(trip.Minutes).Append(' ').Append(trip.Amount).Append(' ')
                            .Append(trip.DeliveredAt).Append(' ').Append(trip.Item).Append('\n');
                }
                foreach (var r in econ.Arrears)
                    sb.Append("arrears ").Append(r.Who.Value).Append(' ').Append(r.Amount).Append(' ').Append(r.SinceDay).Append(' ').Append(r.StartFact.Value).Append('\n');
                sb.Append("stalls ").Append(econ.Stalls.ChosenTick);
                foreach (var o in econ.Stalls.Owners) sb.Append(' ').Append(o.Furniture).Append(':').Append(o.Owner.Value).Append('x').Append(o.Stock).Append('@').Append(o.Fact.Value);
                sb.Append('\n');
                foreach (var l in econ.Canteen.Lots)
                    sb.Append("kitchen ").Append(l.Id.Value).Append(' ').Append(l.Owner.Value).Append(' ')
                        .Append(l.Quantity).Append(' ').Append(l.DepositTick).Append('\n');
                foreach (var l in econ.Market.Lots)
                    sb.Append("lot ").Append(l.Id.Value).Append(' ').Append(l.Item).Append(' ').Append(l.Owner.Value).Append(' ')
                      .Append(l.Quantity).Append(' ').Append(l.DepositTick).Append('\n');
            }

            foreach (var r in world.Relations.All)
            {
                sb.Append("rel ").Append(r.From.Value).Append(' ').Append(r.To.Value).Append(' ').Append(r.Label ?? "-")
                  .Append(' ').Append(r.LastInteractionTick).Append('\n');
                Tracked(sb, "aff", r.Affinity);
                Tracked(sb, "trust", r.Trust);
                Tracked(sb, "respect", r.Respect);
            }

            var fm = world.Metrics;
            sb.Append("metrics ").Append(fm.ComputedTick).Append(' ').Append(F(fm.Mood)).Append(' ').Append(F(fm.Cohesion))
              .Append(' ').Append(F(fm.Support)).Append(' ').Append(F(fm.RaceTension)).Append('\n');
            foreach (var kv in world.Interactions.LastTicks) sb.Append("ilast ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');
            foreach (var kv in world.Interactions.TodayCounts) sb.Append("itoday ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');
            foreach (var kv in world.Interactions.WorkedNear) sb.Append("inear ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');
            foreach (var kv in world.Interactions.InjuryObservations)
                sb.Append("iseen ").Append(kv.Key.Observer).Append(' ').Append(kv.Key.Subject).Append(' ')
                    .Append(kv.Value.Level).Append(' ').Append(kv.Value.Fact.Value).Append('\n');
            foreach (var kv in world.Lines.All) sb.Append("line ").Append(kv.Key).Append(' ').Append(kv.Value).Append('\n');

            foreach (var e in world.Log.Permanent) Entry(sb, e);
            foreach (var e in world.Log.Volatile) Entry(sb, e);
            if (world.Options.Tutorial) sb.Append("options tutorial").Append('\n'); // 런 옵션, 꺼져 있으면 덤프 그대로
            var teller = world.Storyteller; // 스토리텔러 (05 5.7)
            sb.Append("teller ").Append(F(teller.Tension)).Append(' ').Append(teller.LastMeaningful).Append(' ')
              .Append(teller.LastWaveEnd ?? -1).Append(' ').Append(teller.LastDecision ?? -1).Append('\n');
            foreach (var d in world.Decisions.Items) // 대기 중인 결정 (05 5.7)
                sb.Append("decision ").Append(d.Id).Append(' ').Append(d.Storylet.Id).Append(' ').Append(d.Fact.Value).Append(' ').Append(d.ExpiresAt).Append('\n');
            if (world.Haul != null) // 산출 더미 (20.4 2단계)
                foreach (var (facility, lots) in world.Haul.Piles)
                    sb.Append("pile ").Append(facility).Append(string.Concat(lots.Select(l => " " + l.Owner.Value + "x" + l.Quantity + "@" + l.Fact.Value + "/" + l.Tick))).Append('\n');
            foreach (var w in world.Waves)
                sb.Append("wave ").Append(w.Def.Id).Append(' ').Append(w.Tick).Append(' ').Append(string.Join(",", w.Approaches)).Append(' ')
                  .Append(string.Join(",", w.Units.Select(u => u.Enemy + "@" + u.Approach))).Append(w.Fought ? " fought" : "").Append('\n');
            foreach (var r in world.Reports.Values)
                sb.Append("report ").Append(r.Wave).Append(' ').Append(r.Scout.Value).Append(' ').Append(r.MainApproach).Append(' ').Append(r.Size).Append('\n');
            if (world.DamagedFacilities.Count > 0) sb.Append("damaged ").Append(string.Join(",", world.DamagedFacilities)).Append('\n'); // 없으면 덤프가 그대로
            world.StoryletLedger.AppendHash(sb); // 스토리렛 장부 (05 5.7, 08 8.5), 맨 끝에 덧붙임. 비어 있으면 덤프 그대로
            AppendLord(sb, world); // 성주의 짬·자리 기록·막은 자리·약속 장부 머리 (24.14), 맨 끝에 덧붙임
            return sb.ToString();
        }

        /// <summary>
        /// 24.14 해시: 짬과 ID 순번, 자리 기록 전부(OccasionId 순), 막은 자리, 약속 장부 머리.
        /// 단계 1a에는 막은 자리와 약속이 없어 머리만 쓴다(단계 1b·4에서 채운다).
        /// </summary>
        static void AppendLord(StringBuilder sb, World world)
        {
            sb.Append("lord attention ").Append(world.Lord.Attention)
              .Append(" occasions ").Append(world.Ids.Occasions.Last).Append(" promises ").Append(world.Ids.Promises.Last).Append('\n');
            sb.Append("occasions\n");
            foreach (var r in world.Occasions.All)
            {
                sb.Append("occasion ").Append(r.Id.Value).Append(' ').Append(r.Kind).Append(' ').Append(r.Option ?? "-")
                  .Append(" guests ").Append(string.Join(",", r.Participants.Select(p => p.Value)))
                  .Append(" facility ").Append(r.Facility ?? "-").Append(" cite ").Append(r.Cite.Value)
                  .Append(" promise ").Append(r.Promise ?? "-").Append(" subject ").Append(r.Subject?.Value ?? 0)
                  .Append(" place ").Append(r.Place ?? "-").Append(' ').Append(r.Status)
                  .Append(" booked ").Append(r.BookedTick).Append(" day ").Append(r.Day).Append(" held ").Append(r.HeldTick)
                  .Append(" paid ").Append(r.AttentionPaid).Append(',').Append(r.FoodPaid).Append(',').Append(r.DrinkPaid).Append(',').Append(r.SilverPaid)
                  .Append(r.RewardPaid > 0 ? " reward " + r.RewardPaid.ToString(System.Globalization.CultureInfo.InvariantCulture) : "") // 상 (24.6): 준 자리만 줄이 바뀐다
                  .Append(" furniture ").Append(string.Join(",", r.Furniture)).Append(" fact ").Append(r.CommandFact.Value)
                  .Append(" gather ").Append(r.GatherTick).Append(" heldFact ").Append(r.HeldFact.Value).Append(r.BaseApplied ? " base" : "")
                  .Append(" dropped ").Append(string.Join(",", r.Dropped.Select(p => p.Value)))
                  .Append(" left ").Append(string.Join(",", r.Left.Select(p => p.Value))).Append('\n'); // 단계 1b 진행 (24.4)
            }
            sb.Append("reserved-seats\n");
            if (world.Map != null)
                foreach (var s in world.Map.Seats.All) // 막힌 자리: 자리 번호·가구 번호·OccasionId, 자리 번호 순 (15.3, 24.14)
                    if (s.ReservedFor.HasValue)
                        sb.Append("seat ").Append(s.Index).Append(' ').Append(s.FurnitureIndex).Append(' ').Append(s.ReservedFor.Value.Value).Append('\n');
            sb.Append("promises kept 0 broken 0\n");
        }

        static void Character(StringBuilder sb, Character c)
        {
            sb.Append("char ").Append(c.Id.Value).Append(' ').Append(c.ArchetypeId).Append(' ').Append(c.Status)
              .Append(" gender ").Append(c.GenderId)
              .Append(" job ").Append(c.JobId).Append(" train ").Append(c.TrainingSkill)
              .Append(" pos ").Append(c.Position.X).Append(',').Append(c.Position.Y)
              .Append(" act ").Append(c.Activity).Append(" mood ").Append(c.Mood)
              .Append(" fat ").Append(F(c.Fatigue)).Append(" needs");
            foreach (var n in c.Needs) sb.Append(' ').Append(F(n));
            sb.Append(" traits ").Append(string.Join(",", c.Traits))
              .Append(" wallet ").Append(c.Wallet.Balance).Append(" jobAt ").Append(c.JobChangedTick).Append(" prevJob ").Append(c.PreviousJobId ?? "-").Append(' ').Append(c.PreviousJobDays).Append(' ').Append(c.JobChangeFact.Value).Append(" shirk ").Append(c.LastShirkDay).Append(" busy ").Append(c.BusyUntilTick).Append(" prod ").Append(F(c.ProductionProgress)).Append(' ').Append(F(c.InputCredit)).Append('\n');
            if (c.RequestedJob != null) sb.Append("requested ").Append(c.RequestedJob).Append(c.RequestsFoodAccess ? " food" : " pay").Append('\n');

            var m = c.Move;
            sb.Append(" move ").Append(m.Moving).Append(' ').Append(m.Next).Append(' ').Append(F(m.Progress));
            if (m.ClearingPassage || m.Waiting > 0 || m.PauseAt.HasValue || m.BlockedGoal.HasValue)
                sb.Append(" traffic ").Append(m.ClearingPassage).Append(' ').Append(m.Waiting).Append(' ')
                    .Append(m.PauseAt).Append(' ').Append(m.PauseTicks).Append(' ').Append(m.BlockedGoal).Append(' ').Append(m.RetryTick);
            if (m.Path != null)
                foreach (var t in m.Path) sb.Append(' ').Append(t.X).Append(',').Append(t.Y);
            sb.Append('\n');

            var a = c.Action;
            if (a != null)
                sb.Append(" action ").Append(a.Def.Id).Append(' ').Append(a.StartTick).Append(' ').Append(a.PerformStartTick)
                  .Append(' ').Append(a.NextReevalTick).Append(' ').Append(a.Completed).Append(' ').Append(a.DecisionFact.Value).Append('\n');
            if (c.Carrying != null)
                sb.Append(" cargo ").Append(c.Carrying.Item).Append(string.Concat(c.Carrying.Lots.Select(l => " " + l.Owner.Value + "x" + l.Quantity + "@" + l.Fact.Value))).Append('\n');
            if (a?.HerbTreatment == true && !a.Completed) sb.Append(" herb-treatment");
            if (a?.Haul is Economy.HaulTask haul)
                sb.Append(" haul ").Append(haul.From ?? "-").Append(' ').Append(haul.Pile.X).Append(',').Append(haul.Pile.Y).Append(' ').Append(haul.Dropoff.X).Append(',').Append(haul.Dropoff.Y)
                  .Append(' ').Append(a.HaulPhase).Append(' ').Append(a.HaulUntil).Append(' ').Append(a.HaulMoves).Append('\n');
            if (c.Tool != null) sb.Append(" tool ").Append(c.Tool.Item).Append(' ').Append(c.Tool.Rack.X).Append(',').Append(c.Tool.Rack.Y).Append('\n');
            if (a?.Errand != null)
                sb.Append(" errand ").Append(a.Errand.Kind).Append(' ').Append(a.Errand.Rack.X).Append(',').Append(a.Errand.Rack.Y)
                  .Append(' ').Append(a.ErrandUntil).Append(' ').Append(a.ThenTo.HasValue ? a.ThenTo.Value.X + "," + a.ThenTo.Value.Y : "-").Append('\n');
            if (a?.FarmTask is Economy.FarmTask task)
                sb.Append(" farm action ").Append(task.Work).Append(' ').Append(task.Plot.X).Append(',').Append(task.Plot.Y)
                  .Append(' ').Append(task.Stand.X).Append(',').Append(task.Stand.Y).Append(' ').Append(task.Crop).Append('\n');

            foreach (var f in c.MoodFactors.Items)
                sb.Append(" factor ").Append(f.DefId).Append(' ').Append(f.Value).Append(' ').Append(f.ExpiresAt?.ToString() ?? "-")
                  .Append(' ').Append(f.StackKey).Append(' ').Append(f.Source.Value).Append('\n');

            Tracked(sb, "loyalty", c.LoyaltyTrack);
            Tracked(sb, "stress", c.StressTrack);
        }

        static void Tracked(StringBuilder sb, string name, TrackedValue t)
        {
            sb.Append(' ').Append(name).Append(' ').Append(F(t.Value));
            foreach (var x in t.Ledger.Items)
                sb.Append(" [").Append(x.Entry.Value).Append(' ').Append(F(x.Delta)).Append(' ').Append(x.Tick).Append(' ').Append(x.Core).Append(']');
            sb.Append('\n');
        }

        static void Entry(StringBuilder sb, LogEntry e)
        {
            sb.Append("fact ").Append(e.Id.Value).Append(' ').Append(e.Tick).Append(' ').Append(e.Type).Append(' ').Append(e.SubType)
              .Append(' ').Append(e.Importance).Append(' ').Append(e.Tier).Append(' ').Append((int)e.Flags).Append(" actors");
            foreach (var a in e.Actors) sb.Append(' ').Append(a.Value);
            sb.Append(" causes");
            foreach (var c in e.Causes) sb.Append(' ').Append(c.Entry.Value).Append(':').Append(c.Kind).Append(':').Append(F(c.Share));
            if (e.LineId != null) sb.Append(" line ").Append(e.LineId);
            if (e.LineTopicTextKey != null) sb.Append(" topic ").Append(e.LineTopicTextKey);
            if (e.ArcId != null) sb.Append(" arc ").Append(e.ArcId).Append(' ').Append(e.ArcStep); // 줄기가 없는 사실은 덤프 그대로
            sb.Append('\n');
        }

        /// <summary>실수의 비트 그대로 (반올림 차이를 숨기지 않는다).</summary>
        static string F(float v) => BitConverter.SingleToInt32Bits(v).ToString("x8");

        public static ulong Fnv1a64(byte[] bytes)
        {
            const ulong offset = 14695981039346656037UL;
            const ulong prime = 1099511628211UL;
            ulong h = offset;
            foreach (byte b in bytes)
            {
                h ^= b;
                h *= prime;
            }
            return h;
        }
    }
}
