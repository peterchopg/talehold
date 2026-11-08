using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Economy;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>
    /// 전투 여파 1차 (06 6.11 구현 규칙): 부상 → 함께 싸움 → 웨이브 결과·약탈·금고·스트레스.
    /// 사망 확정과 회복은 InjurySystem(정시 단계)이 한다.
    /// </summary>
    public static class Aftermath
    {
        public static void Run(World world, BattleSim battle, GameData data)
        {
            var b = data.Balance.Battle.Aftermath;
            long now = world.Clock.Tick;
            var residents = battle.Units.Where(u => u.Key.Side == BattleSide.Resident && u.Character != null)
                                        .OrderBy(u => u.Character.Id.Value).ToList();

            // 전투 유닛이었던 주민은 그 자리에서 생활을 잇는다
            foreach (var u in residents)
            {
                if (!world.Map.Grid.IsWalkable(u.Tile)) continue;
                u.Character.Position = u.Tile;
                u.Character.Move.Clear();
            }

            // 1. 부상 판정
            foreach (var u in residents)
            {
                var c = u.Character;
                InjuryLevel level = u.Down ? InjuryLevel.Dying
                    : u.HpRatio < b.SevereHpRatio ? InjuryLevel.Severe
                    : u.DamageTaken >= u.Profile.MaxHp * b.LightDamageRatio ? InjuryLevel.Light
                    : InjuryLevel.None;
                if (level == InjuryLevel.None || level <= c.Injury) continue;
                Injure(world, data, c, level);
            }

            // 3. 함께 싸움: 끝까지 남은 분대원끼리 신뢰
            foreach (var squad in battle.Squads.OrderBy(s => s.Zone, StringComparer.Ordinal))
            {
                var standing = battle.Members(squad.Zone).Where(u => !u.Down && u.Character != null).Select(u => u.Character).OrderBy(c => c.Id.Value).ToList();
                if (standing.Count < 2) continue;
                var fact = world.Log.Record(now, LogType.Battle, "FoughtTogether", 2, standing.Select(c => c.Id).ToArray(), textKey: "log.battle.FoughtTogether");
                var fought = data.Memory("FoughtTogether");
                foreach (var a in standing)
                    foreach (var o in standing)
                    {
                        if (a == o) continue;
                        world.Relations.Get(a.Id, o.Id)?.AddTrust(fact.Id, b.FoughtTogetherTrust, now);
                        if (fought != null) a.Memories.Add(world, fought, o.Id, fact.Id, data.Balance.Memory);
                    }
            }

            // 5. 웨이브 결과 · 약탈 · 금고 · 스트레스
            int kills = battle.Units.Count(u => u.Enemy != null && u.Down && !u.Escaped);
            int fallen = residents.Count(u => u.Down);
            bool defended = battle.Outcome == BattleOutcome.Defended;
            var wave = world.Log.Record(now, LogType.Battle, defended ? "WaveDefended" : "WaveFallen", 4, residents.Select(u => u.Character.Id).ToArray(),
                textKey: defended ? "log.battle.WaveDefended" : "log.battle.WaveFallen", textArgs: new[] { kills.ToString(), fallen.ToString() });

            Heroes.AfterBattle(world, battle, data, wave); // 처치 명성·영웅의 순간 (03 3.13)

            if (battle.LootLost.Count > 0)
            {
                int food = Lost(battle, "stockpile:food") + Lost(battle, "market:food");
                int material = Lost(battle, "stockpile:material") + Lost(battle, "market:material");
                world.Log.Record(now, LogType.Battle, "Looted", 3, null, new[] { new CauseCandidate(wave.Id, CauseKind.Trigger, 1f) },
                    textKey: "log.battle.Looted", textArgs: new[] { food.ToString(), material.ToString() });
            }

            var eco = world.Economy;
            float keepRatio = world.Map.Def.Keep.Hp <= 0 ? 1f : battle.KeepHp / world.Map.Def.Keep.Hp;
            if (eco != null && keepRatio < b.TreasuryLossBelow)
            {
                int amount = (int)Math.Floor(eco.Treasury.Balance * b.TreasuryLoss);
                if (amount > 0 && Silver.Burn(eco.Treasury, amount))
                {
                    var fact = world.Log.Record(now, LogType.Economy, "TreasuryLooted", 3, null, new[] { new CauseCandidate(wave.Id, CauseKind.Trigger, 1f) },
                        textKey: "log.battle.TreasuryLooted", textArgs: amount.ToString());
                    eco.Treasury.Ledger.Add(fact.Id, -amount, now);
                }
            }

            foreach (var u in residents)
            {
                float stress = u.MaxFear * b.FearStress;
                if (stress > 0f) u.Character.StressTrack.Change(wave.Id, stress, now);
            }
        }

        static int Lost(BattleSim battle, string key) => battle.LootLost.TryGetValue(key, out var n) ? n : 0;

        /// <summary>부상을 남긴다. 빈사면 치료 시한, 경상·중상이면 회복 시각.</summary>
        public static void Injure(World world, GameData data, Character c, InjuryLevel level, IEnumerable<CauseCandidate> causes = null)
        {
            var b = data.Balance.Battle.Aftermath;
            long now = world.Clock.Tick;
            c.Injury = level;
            c.InjuryUntil = level == InjuryLevel.Dying ? now + (long)(b.DyingHours * SimClock.MinutesPerHour)
                : now + (long)(level == InjuryLevel.Severe ? b.SevereDays : b.LightDays) * SimClock.MinutesPerDay;
            world.Log.Record(now, LogType.StateChange, "Injury" + level, 3, new[] { c.Id }, causes, textKey: "log.injury.Injury" + level, textArgs: c.Name);
        }

        public static void Kill(World world, GameData data, Character c, string subType)
        {
            c.Status = CharacterStatus.Dead;
            c.Injury = InjuryLevel.None;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Death, subType, 4, new[] { c.Id }, textKey: "log.death." + subType, textArgs: c.Name);
            MemoryDecay.FriendDied(world, data, c, fact.Id); // 친구들의 기억 (03 3.12)
        }
    }

    /// <summary>
    /// 부상 경과 (06 6.11 구현 규칙, 정시 단계): 빈사 시한 → 치료(치유 기술 주민이 있으면) 또는 사망, 경상·중상 회복.
    /// </summary>
    public sealed class InjurySystem : ITickSystem
    {
        readonly GameData _data;
        public InjurySystem(GameData data) => _data = data;

        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            var b = _data.Balance.Battle.Aftermath;
            foreach (var c in world.Characters.All.Where(c => c.Injury != InjuryLevel.None && c.Status != CharacterStatus.Dead).OrderBy(c => c.Id.Value).ToList())
            {
                if (now < c.InjuryUntil) continue;
                if (c.Injury == InjuryLevel.Dying)
                {
                    bool healer = world.Characters.All.Any(o => o != c && o.Status == CharacterStatus.Active && o.Injury < InjuryLevel.Severe
                                                                && (o.Skill(b.TreatSkill)?.Level ?? 0) >= 1);
                    if (healer)
                    {
                        c.Injury = InjuryLevel.Severe;
                        c.InjuryUntil = now + (long)b.SevereDays * SimClock.MinutesPerDay;
                        world.Log.Record(now, LogType.StateChange, "Treated", 3, new[] { c.Id }, textKey: "log.injury.Treated", textArgs: c.Name);
                    }
                    else Aftermath.Kill(world, _data, c, "Death");
                    continue;
                }
                c.Injury = InjuryLevel.None;
                world.Log.Record(now, LogType.StateChange, "Recovered", 2, new[] { c.Id }, textKey: "log.injury.Recovered", textArgs: c.Name);
            }
        }
    }
}
