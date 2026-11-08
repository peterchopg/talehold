using System.Linq;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Log;

namespace Talehold.Sim.Characters
{
    /// <summary>
    /// 명성과 영웅의 네 조건 (03 3.13 구현 규칙, W6 1차). 영웅 탄생 사건 자체는 스토리렛 hero_birth(데이터)다.
    /// </summary>
    public static class Heroes
    {
        /// <summary>대표 분야: 분야 기술 레벨 최고 → 관심도 → heroes.json 순서.</summary>
        public static HeroFieldDef RepresentativeField(GameData data, Character c)
        {
            HeroFieldDef best = null;
            int bestLevel = -1, bestInterest = -1;
            foreach (var field in data.Heroes.Fields)
            {
                var top = TopSkill(c, field);
                if (top == null) continue;
                if (top.Level > bestLevel || (top.Level == bestLevel && (int)top.Interest > bestInterest))
                {
                    best = field;
                    bestLevel = top.Level;
                    bestInterest = (int)top.Interest;
                }
            }
            return best;
        }

        static SkillState TopSkill(Character c, HeroFieldDef field)
        {
            SkillState top = null;
            foreach (var sid in field.Skills)
            {
                var s = c.Skill(sid);
                if (s != null && (top == null || s.Level > top.Level || (s.Level == top.Level && s.Interest > top.Interest)))
                    top = s;
            }
            return top;
        }

        /// <summary>조건 1 역량: 능력치 총합과 대표 분야 기술, 또는 잠재력 비범.</summary>
        public static bool IsCapable(GameData data, Character c)
        {
            if (c.Potential == PotentialGrade.Exceptional) return true;
            var field = RepresentativeField(data, c);
            if (field == null) return false;
            return c.Stats.Total >= data.Heroes.CapableStatTotal && TopSkill(c, field).Level >= data.Heroes.CapableFieldSkill;
        }

        /// <summary>대표 분야의 마지막 영웅의 순간 이후 일수. 없으면 9999.</summary>
        public static double MomentDays(World world, GameData data, Character c)
        {
            var m = c.LastMoment;
            if (m == null || m.Field != RepresentativeField(data, c)?.Id) return NoMoment;
            return (world.Clock.Tick - m.Tick) / (double)SimClock.MinutesPerDay;
        }

        public const double NoMoment = 9999;

        /// <summary>명성 출처: 사실이 기록될 때 (balance.fame.sources).</summary>
        public static void ObserveFame(World world, GameData data, LogEntry e)
        {
            var b = data.Balance.Fame;
            if (e.Actors == null) return;
            foreach (var src in b.Sources)
            {
                if (src.Fact != e.SubType) continue;
                foreach (var id in e.Actors.OrderBy(a => a.Value))
                {
                    var c = world.Characters.Get(id);
                    if (c == null) continue;
                    if (src.Who == FameWho.Survivors && (c.Status != CharacterStatus.Active || c.Injury == InjuryLevel.Dying)) continue;
                    if (src.Who == FameWho.First && id != e.Actors[0]) continue;
                    c.FameTrack.Change(e.Id, src.Amount, e.Tick);
                }
            }
        }

        /// <summary>여파: 처치 명성, 혼자 남은 방어 순간. 원인 = 웨이브 결과 사실.</summary>
        public static void AfterBattle(World world, BattleSim battle, GameData data, LogEntry wave)
        {
            long now = world.Clock.Tick;
            var b = data.Balance.Fame;
            foreach (var u in battle.Units.Where(u => u.Key.Side == BattleSide.Resident && u.Character != null && u.Kills > 0).OrderBy(u => u.Character.Id.Value))
                u.Character.FameTrack.Change(wave.Id, u.Kills * b.PerKill, now);

            if (battle.Outcome != BattleOutcome.Defended) return;
            var solo = data.Heroes.SoloDefense;
                        foreach (var squad in battle.Squads.OrderBy(s => s.Zone, System.StringComparer.Ordinal))
            {
                var members = battle.Members(squad.Zone).Where(u => u.Character != null).ToList();
                if (members.Count < solo.MinSquad) continue;
                var standing = members.Where(u => !u.Down).ToList();
                if (standing.Count != 1 || standing[0].Kills < solo.MinKills) continue;
                RecordMoment(world, standing[0].Character, solo.Field, "solo_defense", wave.Id, standing[0].Kills.ToString());
            }
        }

        /// <summary>영웅의 순간 사실을 남기고 주민의 마지막 순간을 바꾼다.</summary>
        public static LogEntry RecordMoment(World world, Character c, string field, string kind, EntryId cause, params string[] args)
        {
            long now = world.Clock.Tick;
            var fact = world.Log.Record(now, LogType.Hero, "HeroicMoment", 4, new[] { c.Id },
                new[] { new CauseCandidate(cause, CauseKind.Trigger, 1f) }, LogFlags.Heroic,
                "log.hero." + kind, new[] { c.Name }.Concat(args).ToArray());
            c.LastMoment = new HeroicMomentRecord(now, field, fact.Id);
            return fact;
        }

        /// <summary>칭호 수여 (효과 makeHero). 원인 = 선택 사실.</summary>
        public static void MakeHero(World world, Character c, EntryId cause)
        {
            if (c.IsHero) return;
            c.IsHero = true;
            world.Log.Record(world.Clock.Tick, LogType.Hero, "HeroBorn", 5, new[] { c.Id },
                new[] { new CauseCandidate(cause, CauseKind.Command, 1f) }, LogFlags.None, "log.hero.HeroBorn", c.Name);
        }
    }
}
