using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Characters;
using Talehold.Sim.Core;
using UnityEngine;

namespace Talehold.Tests
{
    public class CharacterGenerationTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static ArchetypeDef Archetype(string id) => _data.Archetypes.First(a => a.Id == id);

        static string Summary(Character c) =>
            $"{c.Id}|{c.ArchetypeId}|{string.Join(",", Enumerable.Range(0, 6).Select(i => c.Stats[(StatId)i]))}" +
            $"|{string.Join(",", Enumerable.Range(0, 6).Select(i => c.PotentialStats[(StatId)i]))}|{c.Potential}" +
            $"|{string.Join(",", c.Skills.Select(s => $"{s.Id}:{s.Level}:{s.Interest}"))}" +
            $"|{string.Join(",", c.Traits)}|{string.Join(",", c.Values)}|{c.Loyalty}|{c.JobId}";

        [Test]
        public void Generate_SameSeedSameCharacter()
        {
            var gen = new CharacterGenerator(_data);
            var a = gen.Generate(new CharacterId(1), Archetype("garon"), new Pcg32(7, 5));
            var b = gen.Generate(new CharacterId(1), Archetype("garon"), new Pcg32(7, 5));
            Assert.AreEqual(Summary(a), Summary(b));
        }

        [Test]
        public void Generate_PreservesTheAuthoredGenderAcrossSeeds()
        {
            var gen = new CharacterGenerator(_data);
            Assert.AreEqual(GenderIds.Male, Archetype("garon").Gender);
            Assert.AreEqual(GenderIds.Female, Archetype("mira").Gender);
            foreach (var archetype in _data.Archetypes)
            {
                Assert.IsTrue(GenderIds.IsValid(archetype.Gender), archetype.Id);
                var first = gen.Generate(new CharacterId(1), archetype, new Pcg32(7, 5));
                var second = gen.Generate(new CharacterId(1), archetype, new Pcg32(12, 5));
                Assert.AreEqual(archetype.Gender, first.GenderId);
                Assert.AreEqual(archetype.Gender, second.GenderId);
            }
        }

        [Test]
        public void Generate_RespectsVariationRules()
        {
            var gen = new CharacterGenerator(_data);
            var g = _data.Balance.Generation;
            var traits = _data.Traits.ToDictionary(t => t.Id);
            var rng = new Pcg32(123, 5);

            for (int n = 0; n < 500; n++)
            {
                foreach (var archetype in _data.Archetypes)
                {
                    var c = gen.Generate(new CharacterId(1), archetype, rng);

                    Assert.AreEqual(archetype.CoreTrait, c.CoreTrait);
                    Assert.That(c.Traits.Count, Is.InRange(2, 3), "핵심 + 추가 1~2개");
                    CollectionAssert.AllItemsAreUnique(c.Traits);
                    foreach (var t in c.Traits)
                    {
                        Assert.IsTrue(traits[t].Generated);
                        Assert.IsFalse(archetype.BannedTraits.Contains(t) && t != archetype.CoreTrait);
                        Assert.IsFalse(c.Traits.Contains(traits[t].Opposite ?? ""), $"{t}와 상반 특성이 함께 뽑힘");
                    }

                    for (int i = 0; i < 6; i++)
                    {
                        var s = (StatId)i;
                        Assert.That(c.Stats[s], Is.InRange(g.StatMin, g.StatMax));
                        Assert.That(c.PotentialStats[s], Is.InRange(c.Stats[s], g.StatMax));
                    }

                    Assert.AreEqual(g.ValuePointsTotal, c.Values.Sum());
                    Assert.IsTrue(c.Values.All(v => v >= 0 && v <= g.ValueMax));
                    Assert.AreEqual(1, c.Skills.Count(s => s.Interest == InterestLevel.Passion));
                    Assert.AreEqual(2, c.Skills.Count(s => s.Interest == InterestLevel.Interest));
                    Assert.That(c.Loyalty, Is.InRange(0, 100));
                    Assert.AreEqual(archetype.DefaultJob, c.JobId);
                }
            }
        }

        [Test]
        public void Generate_ExceptionalPotentialMeetsHeroCapabilityTotal()
        {
            var gen = new CharacterGenerator(_data);
            var pia = Archetype("pia");
            var forced = new ArchetypeDef
            {
                Id = pia.Id, Name = pia.Name, Race = pia.Race, Age = pia.Age, CoreTrait = pia.CoreTrait,
                BaseStats = pia.BaseStats, BaseSkills = pia.BaseSkills, DefaultJob = pia.DefaultJob,
                TraitPool = pia.TraitPool, BannedTraits = pia.BannedTraits, ValueBias = pia.ValueBias,
                Potential = "exceptional",
            };

            var rng = new Pcg32(9, 5);
            for (int n = 0; n < 200; n++)
            {
                var c = gen.Generate(new CharacterId(1), forced, rng);
                Assert.AreEqual(PotentialGrade.Exceptional, c.Potential);
                Assert.GreaterOrEqual(c.PotentialStats.Total, _data.Balance.Generation.ExceptionalMinPotentialTotal);
                Assert.Less(c.Stats.Total, c.PotentialStats.Total, "아이는 지금은 약하고 자라면서 강해진다");
            }
        }

        [Test]
        public void Generate_PotentialGradeFollowsAgeChances()
        {
            var gen = new CharacterGenerator(_data);
            var rng = new Pcg32(2026, 5);
            int exceptional = 0;
            const int n = 4000;
            for (int i = 0; i < n; i++)
                if (gen.Generate(new CharacterId(1), Archetype("pia"), rng).Potential == PotentialGrade.Exceptional)
                    exceptional++;

            Assert.That(exceptional / (double)n, Is.EqualTo(0.25).Within(0.03), "아이의 비범 확률 25%");

            int elderExceptional = 0;
            for (int i = 0; i < 500; i++)
                if (gen.Generate(new CharacterId(1), Archetype("oswald"), rng).Potential == PotentialGrade.Exceptional)
                    elderExceptional++;
            Assert.AreEqual(0, elderExceptional, "노인은 비범이 나오지 않는다");
        }

        [Test]
        public void RepresentativeField_PicksHighestSkill()
        {
            var gen = new CharacterGenerator(_data);
            var c = gen.Generate(new CharacterId(1), Archetype("hanel"), new Pcg32(1, 5));
            Assert.AreEqual("healing", gen.RepresentativeField(c).Id, "치유 4로 시작하는 하넬의 대표 분야");
        }

        [Test]
        public void Roster_DrawsDistinctArchetypesAndLimitsRerolls()
        {
            var rng = new Pcg32(77, 5);
            var roster = StartingRoster.Draw(_data, rng);

            Assert.AreEqual(8, roster.Candidates.Count);
            CollectionAssert.AllItemsAreUnique(roster.Candidates.Select(a => a.Id));

            var before = roster.Candidates[3].Id;
            Assert.IsTrue(roster.Reroll(3, rng));
            Assert.AreNotEqual(before, roster.Candidates[3].Id);
            CollectionAssert.AllItemsAreUnique(roster.Candidates.Select(a => a.Id));

            Assert.IsTrue(roster.Reroll(0, rng));
            Assert.AreEqual(0, roster.RerollsLeft);
            Assert.IsFalse(roster.Reroll(1, rng), "다시 뽑기는 2번까지");
        }

        [Test]
        public void FullCastPreviewIncludesEveryResidentAndStartsWithAllSixRaces()
        {
            var roster = StartingRoster.AllResidents(_data);
            CollectionAssert.AreEquivalent(_data.Archetypes.Select(a => a.Id), roster.Candidates.Select(a => a.Id));
            CollectionAssert.AreEquivalent(_data.Races.Select(r => r.Id),
                roster.Candidates.Take(_data.Races.Count).Select(a => a.Race));
        }

        [Test]
        public void GaronPreviewSeedDrawsGaronAndGrukFirst()
        {
            var rng = new Rng(12354UL)[RngStream.Generation];
            var roster = StartingRoster.Draw(_data, rng);
            CollectionAssert.AreEqual(new[] { "garon", "gruk" }, roster.Candidates.Take(2).Select(a => a.Id));
        }

        [Test]
        public void Roster_CreatesCharactersWithSequentialIds()
        {
            var world = new World(5UL);
            var rng = world.Rng[RngStream.Generation];
            var roster = StartingRoster.Draw(_data, rng);
            var characters = roster.CreateCharacters(new CharacterGenerator(_data), world.Ids, rng);

            CollectionAssert.AreEqual(Enumerable.Range(1, 8).Select(i => new CharacterId(i)), characters.Select(c => c.Id));
            CollectionAssert.AreEqual(roster.Candidates.Select(a => a.Id), characters.Select(c => c.ArchetypeId));
        }

        [Test]
        public void Roster_SameSeedSameRun()
        {
            string Run(ulong seed)
            {
                var world = new World(seed);
                var rng = world.Rng[RngStream.Generation];
                var roster = StartingRoster.Draw(_data, rng);
                roster.Reroll(2, rng);
                return string.Join("\n", roster.CreateCharacters(new CharacterGenerator(_data), world.Ids, rng).Select(Summary));
            }

            Assert.AreEqual(Run(31), Run(31));
            Assert.AreNotEqual(Run(31), Run(32));
        }
    }
}
