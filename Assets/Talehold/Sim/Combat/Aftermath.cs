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
            var dyingFacts = new Dictionary<int, EntryId>();
            foreach (var u in residents)
            {
                var c = u.Character;
                InjuryLevel level = u.Down ? InjuryLevel.Dying
                    : u.HpRatio < b.SevereHpRatio ? InjuryLevel.Severe
                    : u.DamageTaken >= u.Profile.MaxHp * b.LightDamageRatio ? InjuryLevel.Light
                    : InjuryLevel.None;
                if (level == InjuryLevel.None || level <= c.Injury) continue;
                var injury = Injure(world, data, c, level);
                if (level == InjuryLevel.Dying) dyingFacts[c.Id.Value] = injury.Id;
            }

            // 2. 기억: 구원·쓰러짐 목격·버려짐 (06 6.11 구현 규칙)
            Memories(world, battle, data, dyingFacts);
            BattleMoments.Record(world, battle, dyingFacts); // 교전 씬 판정 사실 (06 6.15)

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
                if (amount > 0 && eco.Burn(eco.Treasury, amount))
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

        static void Memories(World world, BattleSim battle, GameData data, Dictionary<int, EntryId> dyingFacts)
        {
            var b = data.Balance.Battle.Aftermath;
            var mb = data.Balance.Memory;
            long now = world.Clock.Tick;
            foreach (var (rescuerId, rescuedId, heroic) in battle.Rescues)
            {
                var rescuer = world.Characters.Get(rescuerId);
                var rescued = world.Characters.Get(rescuedId);
                if (rescuer == null || rescued == null) continue;
                var fact = world.Log.Record(now, LogType.Battle, "Rescue", 3, new[] { rescuerId, rescuedId }, null,
                    heroic ? LogFlags.Heroic : LogFlags.None, "log.battle.Rescue", rescuer.Name, rescued.Name);
                var saved = data.Memory("Saved");
                var savedBy = data.Memory("SavedBy");
                if (saved != null) rescuer.Memories.Add(world, saved, rescuedId, fact.Id, mb);
                if (savedBy != null) rescued.Memories.Add(world, savedBy, rescuerId, fact.Id, mb);
                var r = world.Relations.Get(rescuedId, rescuerId);
                r?.AddAffinity(fact.Id, b.RescueAffinity, now);
                r?.AddTrust(fact.Id, b.RescueTrust, now);
                if (heroic) Heroes.RecordMoment(world, rescuer, data.Heroes.RescueField, "rescue", fact.Id, rescued.Name); // 영웅의 순간 (03 3.13)
            }

            var abandoned = data.Memory("Abandoned");
            foreach (var (downId, witnesses, fleers) in battle.ResidentDowns)
            {
                var down = world.Characters.Get(downId);
                if (down == null || !dyingFacts.TryGetValue(downId.Value, out var dyingFact)) continue;
                down.DownWitnesses.Clear();
                down.DownWitnesses.AddRange(witnesses); // 사망하면 WitnessedDeath
                if (abandoned != null)
                    foreach (var f in fleers.Distinct().OrderBy(x => x.Value))
                        down.Memories.Add(world, abandoned, f, dyingFact, mb);
            }
        }

        /// <summary>부상을 남긴다. 빈사면 치료 시한, 경상·중상이면 회복 시각.</summary>
        public static LogEntry Injure(World world, GameData data, Character c, InjuryLevel level, IEnumerable<CauseCandidate> causes = null)
        {
            var b = data.Balance.Battle.Aftermath;
            long now = world.Clock.Tick;
            c.Injury = level;
            c.InjuryUntil = level == InjuryLevel.Dying ? now + (long)(b.DyingHours * SimClock.MinutesPerHour)
                : now + (long)(level == InjuryLevel.Severe ? b.SevereDays : b.LightDays) * SimClock.MinutesPerDay;
            c.InjuryTreated = false; // 새 부상은 치료받지 않은 상태 (04 단계 9b)
            c.TreatedFact = default;
            c.ComplicationPending = false;
            c.InjuryChecks = 0;
            c.InjuryCheckAt = now + SimClock.MinutesPerDay; // 미치료 중상의 첫 사망 판정 (03 3.9)
            if (level == InjuryLevel.Dying && c.Action != null && !c.Action.Completed) { c.Action.Completed = true; c.Move.Clear(); }
            var fact = world.Log.Record(now, LogType.StateChange, "Injury" + level, 3, new[] { c.Id }, causes, textKey: "log.injury.Injury" + level, textArgs: c.Name);
            c.InjuryFact = fact.Id;
            return fact;
        }

        public static void Kill(World world, GameData data, Character c, string subType, IEnumerable<CauseCandidate> causes = null)
        {
            c.Status = CharacterStatus.Dead;
            c.Injury = InjuryLevel.None;
            var fact = world.Log.Record(world.Clock.Tick, LogType.Death, subType, 4, new[] { c.Id }, causes, textKey: "log.death." + subType, textArgs: c.Name);
            MemoryDecay.FriendDied(world, data, c, fact.Id); // 친구들의 기억 (03 3.12)
            var witnessed = data.Memory("WitnessedDeath"); // 쓰러짐을 본 주민들 (06 6.11)
            if (witnessed != null)
            {
                var labels = data.Balance.Memory.FriendLabels;
                foreach (var id in c.DownWitnesses.Distinct().OrderBy(x => x.Value))
                {
                    var w = world.Characters.Get(id);
                    if (w == null || w.Status != CharacterStatus.Active) continue;
                    var label = world.Relations.Get(w.Id, c.Id)?.Label;
                    w.Memories.Add(world, witnessed, c.Id, fact.Id, data.Balance.Memory, label != null && labels.Contains(label));
                }
            }
            c.DownWitnesses.Clear();
        }
    }

    /// <summary>
    /// 부상 경과 (06 6.11, 03 3.9, 정시 단계, 2026-11-24 단계 9b):
    /// 빈사 — 시한까지 누가 치료를 시작하지 않으면 사망(치료 중이면 시한이 멈춘다).
    /// 중상 — 미치료면 매일 사망 판정(살면 "상처가 덧남", severeUntreatedDays를 버티면 경상), 치료했으면 고비 판정 한 번 뒤 회복.
    /// 경상 — 회복 시각에 낫는다. 판정은 Combat 스트림, ID 순.
    /// </summary>
    public sealed class InjurySystem : ITickSystem
    {
        readonly GameData _data;
        public InjurySystem(GameData data) => _data = data;

        public void Tick(World world)
        {
            long now = world.Clock.Tick;
            var b = _data.Balance.Battle.Aftermath;
            var t = _data.Balance.Treatment;
            var rng = world.Rng[RngStream.Combat];
            foreach (var c in world.Characters.All.Where(c => c.Injury != InjuryLevel.None && c.Status != CharacterStatus.Dead).OrderBy(c => c.Id.Value).ToList())
            {
                var injuryCause = c.InjuryFact.IsValid ? new[] { new CauseCandidate(c.InjuryFact, CauseKind.Trigger, 1f) } : null;
                if (c.Injury == InjuryLevel.Dying)
                {
                    if (now < c.InjuryUntil || AI.Treatment.BeingTreated(world, c)) continue; // 치료 중이면 시한이 멈춘다
                    Aftermath.Kill(world, _data, c, "Death", injuryCause);
                    continue;
                }
                if (c.Injury == InjuryLevel.Severe && now >= c.InjuryCheckAt && (!c.InjuryTreated || c.ComplicationPending))
                {
                    if (!c.InjuryTreated)
                    {
                        // 치료받지 못한 중상: 매일 사망 판정 (03 3.9)
                        if (rng.Chance(t.SevereUntreatedDailyDeath)) { Aftermath.Kill(world, _data, c, "DiedOfWounds", injuryCause); continue; }
                        c.InjuryChecks++;
                        if (c.InjuryChecks == 1) PermanentInjury.Roll(world, _data, c, t.PermanentSevereUntreated, c.InjuryFact); // 24시간 미치료 (03 3.9)
                        if (c.InjuryChecks >= t.SevereUntreatedDays)
                        {
                            c.Injury = InjuryLevel.Light; // 버텨 냈다
                            c.InjuryUntil = now + (long)b.LightDays * SimClock.MinutesPerDay;
                            world.Log.Record(now, LogType.StateChange, "WoundEased", 2, new[] { c.Id }, injuryCause, textKey: "log.injury.WoundEased", textArgs: c.Name);
                            continue;
                        }
                        c.InjuryCheckAt = now + SimClock.MinutesPerDay;
                        c.InjuryUntil = Math.Max(c.InjuryUntil, c.InjuryCheckAt); // 치료 전에는 낫지 않는다
                        world.Log.Record(now, LogType.StateChange, "WoundFestering", 3, new[] { c.Id }, injuryCause, textKey: "log.injury.WoundFestering", textArgs: c.Name);
                        continue;
                    }
                    // 치료받은 중상: 고비 한 번 (03 3.9)
                    c.ComplicationPending = false;
                    if (rng.Chance(AI.Treatment.ComplicationChance(t, c.TreatedSkill)))
                    {
                        var causes = c.TreatedFact.IsValid ? new[] { new CauseCandidate(c.InjuryFact, CauseKind.Trigger, 1f), new CauseCandidate(c.TreatedFact, CauseKind.Condition, 0.5f) } : injuryCause;
                        Aftermath.Kill(world, _data, c, "DiedOfWounds", causes);
                        continue;
                    }
                }
                if (now < c.InjuryUntil || (c.Injury == InjuryLevel.Severe && !c.InjuryTreated)) continue;
                c.Injury = InjuryLevel.None;
                c.InjuryTreated = false;
                world.Log.Record(now, LogType.StateChange, "Recovered", 2, new[] { c.Id }, textKey: "log.injury.Recovered", textArgs: c.Name);
            }
        }
    }
}
