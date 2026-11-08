using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Events;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>명성과 영웅의 네 조건 (03 3.13 구현 규칙, 3.19 단계 11 일부).</summary>
    public class HeroTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld(ulong seed = 81UL) => NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
        static FameBalance Fame => _data.Balance.Fame;
        static EntryId Fact(World w) => w.Log.Record(w.Clock.Tick, LogType.Outcome, "Test", 3, null).Id;

        /// <summary>근접전을 대표 분야(무용)로, 역량을 갖추게 한다.</summary>
        static void MakeValorous(Character c, float fame)
        {
            foreach (var s in c.Skills) s.Level = 0;
            var melee = c.Skill("melee");
            if (melee == null) { melee = new SkillState("melee", 0); c.Skills.Add(melee); }
            melee.Level = 8;
            for (int i = 0; i < StatBlock.Count; i++) c.Stats[(StatId)i] = 13; // 총합 78
            c.Potential = PotentialGrade.Normal;
            if (fame > 0f) c.FameTrack.Change(new EntryId(1), fame, 0);
        }

        [Test]
        public void DataStoryletAndStringsLoad()
        {
            var s = _data.Storylets.First(x => x.Id == "hero_birth");
            Assert.AreEqual(StoryletTriggers.OnFact, s.Trigger.Type);
            Assert.AreEqual("HeroicMoment", s.Trigger.Fact);
            Assert.IsNotNull(s.Roles[0].ParsedFilter);
            Assert.AreEqual("hold", s.Decision.DefaultChoice, "보류가 기본 (만료 = 보류)");
            foreach (var key in new[] { "log.hero.solo_defense", "log.hero.HeroBorn", "story.hero_birth.prompt", "mood.event.hero_birth" })
                Assert.IsTrue(_data.Strings.Has(key), key);
            Assert.IsTrue(Fame.Known < Fame.Renowned && Fame.Renowned < Fame.Legend);
        }

        [Test]
        public void WaveSurvivorsGainFameWithFactAsCause()
        {
            var w = NewWorld();
            var all = w.Characters.All.OrderBy(c => c.Id.Value).ToList();
            var a = all[0];
            var b = all[1];
            b.Injury = InjuryLevel.Dying;
            var wave = w.Log.Record(w.Clock.Tick, LogType.Battle, "WaveDefended", 4, new[] { a.Id, b.Id });
            Assert.AreEqual(3f, a.Fame, 1e-4, "웨이브 생존 +3");
            Assert.AreEqual(0f, b.Fame, "빈사는 생존자가 아니다");
            Assert.IsTrue(a.FameTrack.Ledger.Items.Any(x => x.Entry == wave.Id), "명성 장부의 원인 = 웨이브 사실");
            Assert.AreSame(a.FameTrack, a.Tracked(LedgerKind.Fame));
        }

        [Test]
        public void CapableNeedsStatTotalAndFieldSkillOrExceptional()
        {
            var w = NewWorld();
            var c = w.Characters.All.First();
            MakeValorous(c, 0f);
            Assert.AreEqual("valor", Heroes.RepresentativeField(_data, c).Id);
            Assert.IsTrue(Heroes.IsCapable(_data, c));
            c.Skill("melee").Level = 6;
            Assert.IsFalse(Heroes.IsCapable(_data, c), "대표 분야 기술 7 미만");
            c.Skill("melee").Level = 8;
            c.Stats[StatId.Str] = 6; // 총합 71
            Assert.IsFalse(Heroes.IsCapable(_data, c), "능력치 총합 72 미만");
            c.Potential = PotentialGrade.Exceptional;
            Assert.IsTrue(Heroes.IsCapable(_data, c), "비범은 처음부터 충족");
            Assert.AreEqual(Heroes.NoMoment, Heroes.MomentDays(w, _data, c));
        }

        /// <summary>북벽에 4명 배치한 런을 전투까지 진행한다 (AftermathTests와 같은 준비).</summary>
        static (World world, BattleSim battle, BattleUnit[] units) InBattle(ulong seed = 51UL)
        {
            var world = NewRun.Create(_data, seed, "first_winter", RunPhase.Life);
            var plan = new DeploymentPlan();
            var four = world.Characters.All.OrderBy(c => c.Id.Value).Take(4).ToList();
            for (int i = 0; i < 4; i++) plan.Add(four[i].Id, "north_wall", i);
            world.Enqueue(new SaveDeploymentCommand(plan));
            world.Run.NextWaveTick = world.Clock.Tick + _data.Balance.Battle.AlertMinutes + 1;
            while (world.Run.Phase != RunPhase.WaveAlert) world.Tick();
            world.Enqueue(new ConfirmDeploymentCommand());
            while (world.Run.Phase != RunPhase.Battle) world.Tick();
            var units = four.Select(c => world.Battle.Unit(UnitKey.Resident(c.Id))).ToArray();
            return (world, world.Battle, units);
        }

        static void EndWithVictory(World world, BattleSim battle)
        {
            var e = battle.AddEnemy(Tile.From(world.Map.Def.Approaches["north"][1]), new CombatProfile { MaxHp = 1f, BaseSpeed = 0.01f, Weapon = _data.Weapons.Weapon("sword") });
            e.Hp = 0f;
            e.Down = true;
            world.Tick();
            Assert.IsTrue(battle.Over);
        }

        [Test]
        public void LastStandingSquadmateWithThreeKillsGetsHeroicMoment()
        {
            var (world, battle, u) = InBattle();
            foreach (var x in battle.Units.Where(x => x.Key.Side == BattleSide.Resident)) x.Kills = 0;
            for (int i = 0; i < 3; i++) { u[i].Hp = 0f; u[i].Down = true; }
            u[3].Kills = 3;
            var hero = u[3].Character;
            float before = hero.Fame;
            long firstId = world.Ids.Entries.Last;

            EndWithVictory(world, battle);
            var moment = world.Log.Permanent.Where(e => e.Id.Value > firstId).Single(e => e.SubType == "HeroicMoment");
            CollectionAssert.AreEqual(new[] { hero.Id }, moment.Actors);
            Assert.AreEqual(LogType.Hero, moment.Type);
            Assert.AreEqual(4, moment.Importance);
            Assert.IsTrue((moment.Flags & LogFlags.Heroic) != 0);
            var wave = world.Log.Permanent.Last(e => e.SubType == "WaveDefended");
            Assert.AreEqual(wave.Id, moment.Causes.Single().Entry, "원인 = 웨이브 결과");
            Assert.AreEqual("valor", hero.LastMoment.Field);
            Assert.AreEqual(moment.Id, hero.LastMoment.Fact);
            Assert.AreEqual(before + 3f + 3 * Fame.PerKill + 10f, hero.Fame, 1e-3, "생존 +3, 처치 3×2, 순간 +10");
        }

        [Test]
        public void TwoKillsOrNotAloneIsNoMoment()
        {
            var (world, battle, u) = InBattle();
            foreach (var x in battle.Units.Where(x => x.Key.Side == BattleSide.Resident)) x.Kills = 0;
            for (int i = 0; i < 2; i++) { u[i].Hp = 0f; u[i].Down = true; }
            u[2].Kills = 5; // 둘이 서 있으면 혼자가 아니다
            u[3].Kills = 5;
            long firstId = world.Ids.Entries.Last;
            EndWithVictory(world, battle);
            Assert.IsFalse(world.Log.Permanent.Any(e => e.Id.Value > firstId && e.SubType == "HeroicMoment"));
        }

        static PendingDecision OpenHeroBirth(World w, Character c)
        {
            Heroes.RecordMoment(w, c, "valor", "solo_defense", Fact(w), "3");
            for (int i = 0; i < 3; i++) w.Tick();
            return w.Decisions.Items.FirstOrDefault(d => d.Storylet.Id == "hero_birth");
        }

        [Test]
        public void HeroBirthOpensOnlyWhenConditionsOneToThreeHold()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            MakeValorous(c, 40f); // 순간 +10 → 50 < 60
            Assert.IsNull(OpenHeroBirth(w, c), "명성 60 미만");

            var w2 = NewWorld();
            var c2 = w2.Characters.All.OrderBy(x => x.Id.Value).First();
            MakeValorous(c2, 55f);
            c2.Skill("melee").Level = 5;
            Assert.IsNull(OpenHeroBirth(w2, c2), "역량 부족");

            var w3 = NewWorld();
            var c3 = w3.Characters.All.OrderBy(x => x.Id.Value).First();
            MakeValorous(c3, 55f);
            var d = OpenHeroBirth(w3, c3);
            Assert.IsNotNull(d, "1~3 충족 → 영웅 탄생 사건");
            Assert.AreSame(c3, d.Roles["hero"]);
            var fact = w3.Log.Get(d.Fact);
            Assert.IsTrue(fact.Causes.Any(x => x.Kind == CauseKind.Trigger && x.Entry == c3.LastMoment.Fact), "계기 = 영웅의 순간");
            Assert.IsTrue(fact.Causes.Any(x => x.Kind == CauseKind.Condition), "배경 = 명성 장부 상위 기여자");
        }

        [Test]
        public void GrantMakesHeroWithBornFact()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            MakeValorous(c, 55f);
            var d = OpenHeroBirth(w, c);
            w.Enqueue(new ChooseDecisionCommand(d.Id, "grant"));
            w.Tick();
            Assert.IsTrue(c.IsHero);
            var born = w.Log.Permanent.Single(e => e.SubType == "HeroBorn");
            Assert.AreEqual(5, born.Importance);
            var choice = w.Log.Permanent.Last(e => e.SubType == "ChooseDecision");
            Assert.AreEqual(choice.Id, born.Causes.Single().Entry, "원인 = 성주의 선택");
            Assert.IsNull(OpenHeroBirth(w, c), "이미 영웅이면 다시 열리지 않는다");
        }

        [Test]
        public void HoldHurtsAndWaitsSevenDays()
        {
            var w = NewWorld();
            var c = w.Characters.All.OrderBy(x => x.Id.Value).First();
            MakeValorous(c, 55f);
            var d = OpenHeroBirth(w, c);
            float loyalty = c.Loyalty;
            w.Enqueue(new ChooseDecisionCommand(d.Id, "hold"));
            w.Tick();
            Assert.IsFalse(c.IsHero);
            Assert.IsTrue(c.Memories.Has("WishDenied"));
            Assert.IsTrue(c.MoodFactors.Items.Any(m => m.DefId == "event.hero_birth" && m.Value == -10), "인정받지 못함 −10");
            Assert.Less(c.Loyalty, loyalty);
            Assert.IsNull(OpenHeroBirth(w, c), "7일 대기");
        }
    }
}
