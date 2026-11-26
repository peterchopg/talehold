using System.Collections.Generic;
using System.Linq;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;

namespace Talehold.View.Battle
{
    /// <summary>
    /// 교전 씬에 보여 줄 것 (06 6.15). 판정(BattleMoment)을 읽어 문구로 바꾼다. 씬 없이 시험한다.
    /// 결과는 Sim이 이미 정했다. 여기서는 바꾸지 않는다.
    /// </summary>
    public sealed class BattleStageModel
    {
        public sealed class ModifierLine
        {
            public string Label;
            public int Value;
            public string ValueText => (Value >= 0 ? "+" : "−") + System.Math.Abs(Value);
        }

        public CharacterId Actor, Target;
        public string ActorName, TargetName;
        public string ActorArchetype, ActorRace, ActorJob;
        public string TargetArchetype, TargetRace, TargetJob;
        public string Title, Intro, RollLabel, TotalText, ResultText, Line, ContinueLabel;
        public int Dice, Roll, Total, Dc;
        public bool Success, Critical;
        /// <summary>F9 미리보기(Sim과 무관한 연출 확인용).</summary>
        public bool IsPreview;
        public readonly List<ModifierLine> Modifiers = new List<ModifierLine>();

        /// <summary>Sim이 만든 판정을 그대로 보여 준다.</summary>
        public static BattleStageModel Build(World world, GameData data, BattleMoment m) =>
            Make(world, data, m.Kind, m.Actor, m.Target, m.Dice, m.Roll, m.Modifiers, m.Dc, m.Success);

        /// <summary>
        /// 미리보기 (06 6.15 구현 메모): 전투 없이 교전 씬 연출만 확인한다. 보정치는 Sim과 같은 규칙
        /// (BattleMoments.CourageModifiers)으로 계산하고, 눈은 호출한 쪽이 정한다(무작위를 쓰지 않는다).
        /// Sim 상태는 바꾸지 않는다.
        /// </summary>
        public static BattleStageModel Preview(World world, GameData data, Character actor, Character target, float fear, int roll)
        {
            var c = data.Balance.Battle.Stage.Courage;
            var label = world.Relations.Get(actor.Id, target.Id)?.Label;
            var mods = BattleMoments.CourageModifiers(data, c, actor, target, actor.Stats[StatId.Wil], fear, label);
            if (label != null && !c.LabelBonus.ContainsKey(label)) label = null;
            int total = roll + mods.Sum(x => x.Value);
            bool success = roll == c.Dice || (roll != 1 && total >= c.Dc);
            var model = Make(world, data, MomentKinds.Courage, actor.Id, target.Id, c.Dice, roll, mods, c.Dc, success);
            model.IsPreview = true;
            model.Title = data.Strings.Get("stage.preview", model.Title);
            return model;
        }

        /// <summary>미리보기 배역: 겁이 많은(특성 fearGainMultiplier가 가장 큰) 주민과 그가 가장 아끼는 사람.</summary>
        public static (Character actor, Character target) PreviewCast(World world, GameData data)
        {
            var living = world.Characters.All.Where(c => c.Status == CharacterStatus.Active).OrderBy(c => c.Id.Value).ToList();
            if (living.Count < 2) return (null, null);
            float FearMul(Character c) => c.Traits.Aggregate(1f, (m, t) => m * (data.Traits.Find(x => x.Id == t)?.FearGainMultiplier ?? 1f));
            var actor = living.OrderByDescending(FearMul).ThenBy(c => c.Id.Value).First();
            var target = living.Where(c => c != actor)
                .OrderByDescending(c => world.Relations.Get(actor.Id, c.Id)?.Affinity.Value ?? float.MinValue)
                .ThenBy(c => c.Id.Value).First();
            return (actor, target);
        }

        static BattleStageModel Make(World world, GameData data, string kind, CharacterId a, CharacterId t, int dice, int roll,
            IReadOnlyList<MomentModifier> mods, int dc, bool success)
        {
            var s = data.Strings;
            var actor = world?.Characters.Get(a);
            var target = world?.Characters.Get(t);
            string an = actor?.Name ?? a.ToString(), tn = target?.Name ?? t.ToString();
            int total = roll + mods.Sum(x => x.Value);
            bool critical = roll == dice || roll == 1;
            var model = new BattleStageModel
            {
                Actor = a,
                Target = t,
                ActorName = an,
                TargetName = tn,
                ActorArchetype = actor?.ArchetypeId,
                ActorRace = actor?.RaceId,
                ActorJob = actor?.JobId,
                TargetArchetype = target?.ArchetypeId,
                TargetRace = target?.RaceId,
                TargetJob = target?.JobId,
                Title = s.Get("stage." + kind + ".title"),
                Intro = s.Get("stage." + kind + ".intro", an, tn),
                RollLabel = s.Get("stage.roll"),
                Dice = dice,
                Roll = roll,
                Total = total,
                Dc = dc,
                Success = success,
                Critical = critical,
                TotalText = s.Get("stage.total", total.ToString(), dc.ToString()),
                ResultText = s.Get(success ? (critical ? "stage.critSuccess" : "stage.success") : (critical ? "stage.critFail" : "stage.fail")),
                Line = s.Get("stage." + kind + "." + (success ? (critical ? "lineCrit" : "lineSuccess") : (critical ? "lineCritFail" : "lineFail")), an, tn),
                ContinueLabel = s.Get("stage.continue"),
            };
            foreach (var mod in mods)
                model.Modifiers.Add(new ModifierLine { Label = LabelOf(data, mod), Value = mod.Value });
            return model;
        }

        /// <summary>보정치 출처 이름: 관계 라벨·특성·기억·동기 이름, 의지·공포.</summary>
        public static string LabelOf(GameData data, MomentModifier mod)
        {
            var s = data.Strings;
            switch (mod.Kind)
            {
                case "relation": return s.Get("stage.mod.relation", s.Get("relation.label." + mod.Id));
                case "trait": return s.Get("stage.mod.trait", data.Traits.Find(t => t.Id == mod.Id)?.Name ?? mod.Id);
                case "memory": return s.Get("stage.mod.memory", s.Get("memory." + mod.Id));
                case "motive": return s.Get("stage.mod.motive", s.Get("motive." + mod.Id));
                case "will": return s.Get("stage.mod.will");
                case "fear": return s.Get("stage.mod.fear");
                default: return mod.Kind;
            }
        }
    }
}
