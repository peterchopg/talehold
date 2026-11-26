using System;
using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Combat
{
    /// <summary>판정 보정치 하나와 그 출처 (06 6.15). 화면은 출처마다 한 줄씩 보여 준다.</summary>
    public sealed class MomentModifier
    {
        /// <summary>출처 종류: relation · trait · will · fear · memory · motive.</summary>
        public string Kind { get; }
        /// <summary>출처 ID: 관계 라벨·특성·기억·동기 ID. 의지·공포는 null.</summary>
        public string Id { get; }
        public int Value { get; }
        /// <summary>그 보정치를 만든 사실(기억·동기의 원인). 없으면 무효 ID.</summary>
        public EntryId Source { get; }

        public MomentModifier(string kind, string id, int value, EntryId source = default)
        {
            Kind = kind;
            Id = id;
            Value = value;
            Source = source;
        }

        public override string ToString() => Kind + (Id == null ? "" : ":" + Id) + (Value >= 0 ? "+" : "") + Value;
    }

    public static class MomentKinds
    {
        public const string Courage = "courage";
    }

    /// <summary>
    /// 교전 씬 판정 한 번 (06 6.15). 결과는 Sim이 Combat 스트림으로 먼저 정한다.
    /// View는 이 값을 읽어 주사위가 Roll에서 멈추도록 연출만 한다.
    /// </summary>
    public sealed class BattleMoment
    {
        /// <summary>이 전투에서 몇 번째 판정인가 (0부터).</summary>
        public int Index { get; internal set; }
        public string Kind { get; internal set; }
        public long Step { get; internal set; }
        /// <summary>판정하는 사람 (교전 씬의 주인공).</summary>
        public CharacterId Actor { get; internal set; }
        /// <summary>판정의 계기가 된 사람 (쓰러진 친구).</summary>
        public CharacterId Target { get; internal set; }
        public int Dice { get; internal set; }
        /// <summary>주사위 눈 (1~Dice).</summary>
        public int Roll { get; internal set; }
        public IReadOnlyList<MomentModifier> Modifiers { get; internal set; }
        public int ModifierTotal => Modifiers.Sum(m => m.Value);
        public int Total => Roll + ModifierTotal;
        public int Dc { get; internal set; }
        public bool Success { get; internal set; }
        /// <summary>눈이 Dice(대성공)거나 1(대실패).</summary>
        public bool Critical { get; internal set; }
        public float FearBefore { get; internal set; }
        public float FearAfter { get; internal set; }
    }

    /// <summary>
    /// 교전 씬 판정 (06 6.15, Fear 단계에서 BattleFear 다음). 1차는 용기 판정 하나:
    /// 겁먹은 주민 옆에서 친구가 쓰러지면 d20 + 육성에서 온 보정치로 돌아설지 정한다.
    /// </summary>
    public sealed class BattleMoments : IBattleSystem
    {
        public void Step(BattleSim battle)
        {
            var st = battle.Balance.Stage;
            if (st == null || !st.Enabled || battle.World == null || battle.DownedThisStep.Count == 0) return;
            if (battle.Moments.Count >= st.MaxPerBattle) return;
            if (battle.Moments.Count > 0 && battle.StepCount - battle.Moments[battle.Moments.Count - 1].Step < battle.StepsFor(st.CooldownSeconds)) return;

            var c = st.Courage;
            float range = battle.Balance.Fear.AllyDownRange;
            foreach (var downKey in battle.DownedThisStep)
            {
                var down = battle.Unit(downKey);
                if (down?.Character == null) continue;
                foreach (var w in battle.Units) // 유닛 순서 = CharacterId 순
                {
                    if (w == down || w.Key.Side != BattleSide.Resident || w.Down || w.Character == null || w.Zone == null) continue;
                    if (w.FearStage < c.MinFearStage || w.Fear < c.MinFear) continue;
                    if (Vec2.Distance(w.Position, down.Position) > range) continue;
                    if (battle.Moments.Any(m => m.Actor == w.Character.Id)) continue; // 한 사람당 전투에 한 번
                    var label = battle.World.Relations.Get(w.Character.Id, down.Character.Id)?.Label;
                    bool friend = label != null && c.LabelBonus.ContainsKey(label);
                    bool squadmate = c.SquadTriggers && w.Zone == down.Zone;
                    if (!friend && !squadmate) continue;

                    Courage(battle, w, down, label);
                    return; // 한 스텝에 하나. 다음 판정은 간격 뒤
                }
            }
        }

        /// <summary>용기 판정을 굴리고 공포에 반영한 뒤 BattleSim.Moments에 남긴다.</summary>
        internal static BattleMoment Courage(BattleSim battle, BattleUnit w, BattleUnit down, string label)
        {
            var c = battle.Balance.Stage.Courage;
            var mods = CourageModifiers(battle, w, down, label);
            int roll = battle.Rng.Range(1, c.Dice + 1); // Combat 스트림 한 번
            int total = roll + mods.Sum(m => m.Value);
            bool success = roll == c.Dice || (roll != 1 && total >= c.Dc);
            var moment = new BattleMoment
            {
                Index = battle.Moments.Count,
                Kind = MomentKinds.Courage,
                Step = battle.StepCount,
                Actor = w.Character.Id,
                Target = down.Character.Id,
                Dice = c.Dice,
                Roll = roll,
                Modifiers = mods,
                Dc = c.Dc,
                Success = success,
                Critical = roll == c.Dice || roll == 1,
                FearBefore = w.Fear,
            };

            if (success) w.Fear = roll == c.Dice ? 0f : Math.Max(0f, w.Fear - c.SuccessFearDrop);
            else w.Fear = Math.Min(100f, w.Fear + (roll == 1 ? c.CritFailFear : c.FailFear));
            if (w.Fear > w.MaxFear) w.MaxFear = w.Fear;
            w.FearStage = BattleFear.StageOf(battle.Balance.Fear, w.Fear);
            w.Agitated = w.FearStage >= 1;
            w.Interrupt = true; // 바뀐 공포로 행동을 다시 고른다
            moment.FearAfter = w.Fear;

            battle.Moments.Add(moment);
            return moment;
        }

        /// <summary>
        /// 용기 판정 보정치 (06 6.15 표). 값이 0인 항은 뺀다. 순서: 관계 → 특성(가진 순) → 의지 → 공포 → 기억 → 동기(ID 순).
        /// 특성 ID로 분기하지 않고 특성 정의의 fearGainMultiplier를 쓴다.
        /// </summary>
        public static List<MomentModifier> CourageModifiers(BattleSim battle, BattleUnit w, BattleUnit down, string label) =>
            CourageModifiers(battle.Data, battle.Balance.Stage.Courage, w.Character, down.Character, w.Profile.Stat("wil"), w.Fear, label);

        /// <summary>전투 유닛 없이 계산한다 (교전 씬 미리보기도 같은 규칙을 쓴다). 상태를 바꾸지 않는다.</summary>
        public static List<MomentModifier> CourageModifiers(GameData data, CourageCheckBalance c, Character ch, Character down, int wil, float fear, string label)
        {
            var list = new List<MomentModifier>();
            void Add(string kind, string id, int value, EntryId source = default)
            {
                if (value != 0) list.Add(new MomentModifier(kind, id, value, source));
            }

            if (label != null && c.LabelBonus.TryGetValue(label, out var rel)) Add("relation", label, rel);

            if (ch != null && data != null)
                foreach (var t in ch.Traits)
                {
                    var def = data.Traits.Find(x => x.Id == t);
                    if (def == null) continue;
                    Add("trait", t, (int)MathF.Round((1f - def.FearGainMultiplier) * c.TraitFearScale, MidpointRounding.AwayFromZero));
                }

            if (c.WilDivisor > 0) Add("will", null, (int)Math.Floor((wil - c.WilBase) / (double)c.WilDivisor));
            if (c.FearDivisor > 0f) Add("fear", null, -(int)Math.Floor(fear / c.FearDivisor));

            if (ch != null && down != null)
            {
                var about = down.Id;
                foreach (var kv in c.MemoryBonus.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    var mem = ch.Memories.About(about).FirstOrDefault(m => m.Type == kv.Key);
                    if (mem != null) Add("memory", kv.Key, kv.Value, mem.CauseEntry);
                }
                foreach (var kv in c.MotiveBonus.OrderBy(k => k.Key, StringComparer.Ordinal))
                {
                    var motive = ch.Motives.Find(kv.Key, about) ?? ch.Motives.Find(kv.Key, null);
                    if (motive != null) Add("motive", kv.Key, kv.Value, motive.CauseEntry);
                }
            }
            return list;
        }

        /// <summary>여파(06 6.11 2단계 뒤): 판정마다 CourageRose·CourageFailed 사실(둘 다 중요도 3, 실패도 이야기). 원인은 쓰러진 사람의 빈사 사실.</summary>
        public static void Record(World world, BattleSim battle, Dictionary<int, EntryId> dyingFacts)
        {
            long now = world.Clock.Tick;
            foreach (var m in battle.Moments)
            {
                if (m.Kind != MomentKinds.Courage) continue;
                var actor = world.Characters.Get(m.Actor);
                var target = world.Characters.Get(m.Target);
                if (actor == null || target == null) continue;
                var causes = dyingFacts != null && dyingFacts.TryGetValue(m.Target.Value, out var dying)
                    ? new[] { new CauseCandidate(dying, CauseKind.Trigger, 1f) }
                    : null;
                string sub = m.Success ? "CourageRose" : "CourageFailed";
                world.Log.Record(now, LogType.Battle, sub, 3, new[] { m.Actor, m.Target }, causes,
                    m.Success && m.Critical ? LogFlags.Heroic : LogFlags.None, "log.battle." + sub,
                    actor.Name, target.Name, m.Roll.ToString(), m.Total.ToString(), m.Dc.ToString());
            }
        }
    }
}
