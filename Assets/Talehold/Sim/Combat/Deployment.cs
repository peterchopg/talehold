using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Fortress;
using Talehold.Sim.Run;

namespace Talehold.Sim.Combat
{
    /// <summary>배치 한 줄: 주민 · 구역 · 슬롯 번호(−1이면 슬롯 없이 구역만).</summary>
    public readonly struct DeploymentEntry
    {
        public readonly CharacterId Resident;
        public readonly string Zone;
        public readonly int Slot;

        public DeploymentEntry(CharacterId resident, string zone, int slot = -1)
        {
            Resident = resident;
            Zone = zone;
            Slot = slot;
        }
    }

    /// <summary>배치 계획 (06 6.5 구현 규칙). 계획에 없는 주민은 대피한다.</summary>
    public sealed class DeploymentPlan
    {
        public List<DeploymentEntry> Entries { get; } = new List<DeploymentEntry>();
        /// <summary>구역 → 지정 분대장. 없으면 지휘 기술 최고.</summary>
        public SortedDictionary<string, CharacterId> Leaders { get; } = new SortedDictionary<string, CharacterId>(StringComparer.Ordinal);
        /// <summary>구역 → 교전 방침. 없으면 기본 방침.</summary>
        public SortedDictionary<string, string> Engagements { get; } = new SortedDictionary<string, string>(StringComparer.Ordinal);

        public DeploymentPlan Add(CharacterId resident, string zone, int slot = -1)
        {
            Entries.Add(new DeploymentEntry(resident, zone, slot));
            return this;
        }

        public DeploymentEntry? Of(CharacterId resident)
        {
            foreach (var e in Entries) if (e.Resident == resident) return e;
            return null;
        }
    }

    /// <summary>배치 계획을 저장한다 (07 7.11, Life·WaveAlert).</summary>
    public sealed class SaveDeploymentCommand : Command
    {
        public DeploymentPlan Plan { get; }
        public SaveDeploymentCommand(DeploymentPlan plan) => Plan = plan;
    }

    /// <summary>
    /// 배치 계획 → 집결 → 전투 시작 (06 6.5 구현 규칙). 웨이브 시각 경보·전투 진입은 상태 전환 단계(틱 10),
    /// 집결 이동은 의사결정 단계(틱 5)에서 한다.
    /// </summary>
    public sealed class DeploymentSystem : ITickSystem
    {
        readonly GameData _data;

        public DeploymentSystem(GameData data) => _data = data;

        public void Register(World world)
        {
            world.Commands.Register<SaveDeploymentCommand>((w, cmd) =>
            {
                if (w.Run.Phase != RunPhase.Life && w.Run.Phase != RunPhase.WaveAlert) return CommandResult.Reject("err.wrong_phase");
                string error = Validate(w, cmd.Plan);
                if (error != null) return CommandResult.Reject(error);
                w.Deployment = cmd.Plan;
                return CommandResult.Ok();
            });
            world.Run.OnConfirmDeployment = w => { if (w.Deployment == null) w.Deployment = DefaultPlan(w, _data); };
            world.Pipeline.Register(TickStage.Decisions, new MusterStep(_data));
            world.Pipeline.Register(TickStage.PhaseTransition, this);
        }

        /// <summary>상태 전환 (02 2.3): 경보, 전투 시작.</summary>
        public void Tick(World world)
        {
            var wave = world.Run.NextWaveTick;
            if (!wave.HasValue) return;
            long now = world.Clock.Tick;
            if (world.Run.Phase == RunPhase.Life && now >= wave.Value - _data.Balance.Battle.AlertMinutes)
                world.Run.TransitionTo(world, RunPhase.WaveAlert);
            else if (world.Run.Phase == RunPhase.Muster && now >= wave.Value)
            {
                world.Battle = StartBattle(world, _data, world.Deployment ?? DefaultPlan(world, _data));
                world.Run.NextWaveTick = null; // 치른 웨이브 시각을 비운다(생활로 돌아와 다시 경보가 울리지 않게). 캠페인은 일정이 다시 채운다
                var plan = world.Waves.FirstOrDefault(w => !w.Fought && w.Tick == wave.Value);
                if (plan != null)
                {
                    plan.Fought = true;
                    world.Battle.ScheduleWave(plan);
                }
                world.Run.TransitionTo(world, RunPhase.Battle);
            }
        }

        public string Validate(World world, DeploymentPlan plan)
        {
            if (plan == null) return "err.unknown_order";
            var residents = new HashSet<CharacterId>();
            var slots = new HashSet<(string, int)>();
            var engagements = _data.Balance.Battle.Orders;
            foreach (var e in plan.Entries)
            {
                var c = world.Characters.Get(e.Resident);
                if (c == null || !(c.Status == CharacterStatus.Active || c.Status == CharacterStatus.Away)) return "err.no_character";
                var zone = world.Map.Def.Zones.Find(z => z.Id == e.Zone);
                if (zone == null) return "err.unknown_zone";
                if (e.Slot < -1 || e.Slot >= zone.Slots.Count) return "err.bad_slot";
                if (!residents.Add(e.Resident)) return "err.slot_taken";
                if (e.Slot >= 0 && !slots.Add((e.Zone, e.Slot))) return "err.slot_taken";
            }
            foreach (var kv in plan.Engagements)
            {
                if (world.Map.Def.Zones.Find(z => z.Id == kv.Key) == null) return "err.unknown_zone";
                if (engagements.Engagement(kv.Value) == null) return "err.unknown_order";
            }
            foreach (var kv in plan.Leaders)
            {
                var entry = plan.Of(kv.Value);
                if (!entry.HasValue || entry.Value.Zone != kv.Key) return "err.bad_leader";
            }
            return null;
        }

        /// <summary>기본 계획: defaultZone이 있는 직무의 주민을 CharacterId 순으로 그 구역 슬롯에, 넘치면 슬롯 없이.</summary>
        public static DeploymentPlan DefaultPlan(World world, GameData data)
        {
            var plan = new DeploymentPlan();
            var used = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
            {
                var zoneId = c.JobId == null ? null : data.Job(c.JobId)?.DefaultZone;
                var zone = zoneId == null ? null : world.Map.Def.Zones.Find(z => z.Id == zoneId);
                if (zone == null) continue;
                used.TryGetValue(zoneId, out int n);
                plan.Add(c.Id, zoneId, n < zone.Slots.Count ? n : -1);
                used[zoneId] = n + 1;
            }
            return plan;
        }

        /// <summary>전투 시작: 계획의 Active 주민만 유닛으로(지금 자리에서), 구역·슬롯·분대장·방침 적용. 대피자는 유닛이 아니다.</summary>
        public static BattleSim StartBattle(World world, GameData data, DeploymentPlan plan)
        {
            var battle = new BattleSim(world, data);
            foreach (var e in plan.Entries.OrderBy(e => e.Resident.Value))
            {
                var c = world.Characters.Get(e.Resident);
                if (c == null || c.Status != CharacterStatus.Active) continue;
                var u = battle.AddResident(c);
                battle.Assign(u.Key, e.Zone, e.Slot);
            }
            foreach (var kv in plan.Engagements)
                if (battle.Squad(kv.Key) != null) battle.Squad(kv.Key).Engagement = kv.Value;
            foreach (var kv in plan.Leaders)
                if (battle.Squad(kv.Key) != null && battle.Unit(UnitKey.Resident(kv.Value)) != null) battle.SetLeader(kv.Key, UnitKey.Resident(kv.Value));
            return battle;
        }

        /// <summary>집결 목적지: 배치된 주민은 슬롯(없으면 구역 fallback), 대피자는 성채 칸.</summary>
        public static Tile? MusterTarget(World world, DeploymentPlan plan, Character c)
        {
            var entry = plan?.Of(c.Id);
            if (entry.HasValue)
            {
                var zone = world.Map.Def.Zones.Find(z => z.Id == entry.Value.Zone);
                if (zone == null) return null;
                if (entry.Value.Slot >= 0) return Tile.From(zone.Slots[entry.Value.Slot]);
                return zone.Fallback != null ? Tile.From(zone.Fallback) : (Tile?)null;
            }
            return world.Map.Def.Workplaces.TryGetValue("keep", out var keep) && keep.Count > 0 ? Tile.From(keep[0]) : (Tile?)null;
        }

        /// <summary>집결 이동 (Muster, 틱 5). 이미 가고 있거나 도착했으면 그대로.</summary>
        sealed class MusterStep : ITickSystem
        {
            readonly GameData _data;
            public MusterStep(GameData data) => _data = data;

            public void Tick(World world)
            {
                if (world.Run.Phase != RunPhase.Muster) return;
                foreach (var c in world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value))
                {
                    var target = MusterTarget(world, world.Deployment, c);
                    if (!target.HasValue || c.Position == target.Value || c.Move.Destination == target.Value) continue;
                    MovementSystem.StartMove(world, c, target.Value);
                }
            }
        }
    }
}
