using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using UnityEngine;

namespace Talehold.Tests
{
    public class DataLoaderTests
    {
        static string RealDataDir => Path.Combine(Application.streamingAssetsPath, "Data");

        string _dir;

        [SetUp]
        public void SetUp()
        {
            _dir = Path.Combine(Path.GetTempPath(), "talehold-data-" + System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_dir);
        }

        [TearDown]
        public void TearDown()
        {
            if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
        }

        /// <summary>실제 데이터를 임시 폴더에 복사한다. 테스트는 그중 한 파일만 바꿔 쓴다.</summary>
        void CopyRealData()
        {
            foreach (var file in Directory.GetFiles(RealDataDir, "*.json", SearchOption.AllDirectories))
            {
                var target = Path.Combine(_dir, file.Substring(RealDataDir.Length + 1));
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                File.Copy(file, target);
            }
        }

        void Write(string name, string json) => File.WriteAllText(Path.Combine(_dir, name), json);

        string ErrorsOf(DataLoadResult result) => string.Join("\n", result.Errors.Select(e => e.ToString()));

        /// <summary>조건 줄에서 daysSince('kind') >= n의 n. 그 꼴이 없으면 -1.</summary>
        static int DaysAtLeast(string line, string kind)
        {
            var m = System.Text.RegularExpressions.Regex.Match(line, @"daysSince\('" + kind + @"'\)\s*>=\s*(\d+)");
            return m.Success ? int.Parse(m.Groups[1].Value) : -1;
        }

        [Test]
        public void DataIntegrity_StreamingAssetsLoadWithoutErrors()
        {
            var result = DataLoader.LoadAll(RealDataDir);
            Assert.IsTrue(result.IsValid, ErrorsOf(result));
            Assert.AreEqual(270f, result.Data.Balance.SecondsPerGameDay);
            Assert.AreEqual(14, result.Data.Archetypes.Count);
            CollectionAssert.AreEquivalent(result.Data.Races.Select(r => r.Id),
                result.Data.Archetypes.Select(a => a.Race).Distinct());
        }

        /// <summary>
        /// 죽음의 세 갈래 (05 5.7, 2026-12-05): 실제 데이터가 셋을 읽는지. 애도는 셋, 장례는 정찰 실종을 뺀 둘.
        /// 슬픔·걱정→슬픔·사당·"죽음 뒤 며칠" 조건도 셋을 다 읽는다.
        /// </summary>
        [Test]
        public void DataIntegrity_DeathReactions_ReadAllThreeDeaths()
        {
            var result = DataLoader.LoadAll(RealDataDir);
            Assert.IsTrue(result.IsValid, ErrorsOf(result));
            var d = result.Data;
            var three = new[] { "Death", "DiedOfWounds", "ScoutMissing" };
            CollectionAssert.AreEquivalent(three, d.Storylets.Single(s => s.Id == "mourning").Trigger.AllFacts.ToList(), "애도");
            CollectionAssert.AreEquivalent(new[] { "Death", "DiedOfWounds" }, d.Storylets.Single(s => s.Id == "funeral").Trigger.AllFacts.ToList(),
                "장례: 돌아오지 않은 사람은 묻을 수 없다");
            var grief = d.Motive("grief");
            foreach (var k in three)
            {
                Assert.AreEqual(1, grief.Sources.Count(x => x.Fact == k), $"슬픔 계기 {k}");
                Assert.AreEqual(grief.Sources.Single(x => x.Fact == "Death").Intensity, grief.Sources.Single(x => x.Fact == k).Intensity, $"{k}: Death와 같은 강도");
                Assert.AreEqual(1, d.Motive("worry").Escalate.Count(x => x.Fact == k && x.Becomes == "grief"), $"걱정 → 슬픔 {k}");
                foreach (var id in new[] { "feast_proposal", "bonfire" })
                {
                    // 셋이 같은 줄에 같은 꼴(>= n)과 같은 n으로 적혔는지. 그 꼴의 동작은 DeathReactionTests.DaysSince_* 가 본다
                    var line = d.Storylets.Single(s => s.Id == id).Conditions.SingleOrDefault(c => c.Contains("daysSince('Death')"));
                    Assert.IsNotNull(line, $"{id}: 죽음 뒤 며칠 조건");
                    Assert.Greater(DaysAtLeast(line, "Death"), 0, $"{id}: daysSince('Death') >= n 꼴");
                    Assert.AreEqual(DaysAtLeast(line, "Death"), DaysAtLeast(line, k), $"{id}: {k} 뒤 며칠이 Death와 같은 n");
                }
            }
            var shrine = d.FacilitiesOf("first_winter").Single(f => f.Id == "shrine").Unlock.Single(u => u.Type == UnlockTypes.Fact);
            CollectionAssert.AreEquivalent(three, shrine.FactKinds.ToList(), "사당 열림");
        }

        [Test]
        public void Loader_MissingRequiredFileIsAnError()
        {
            CopyRealData();
            File.Delete(Path.Combine(_dir, "traits.json"));
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Source == "traits.json"), ErrorsOf(result));
        }

        [Test]
        public void Loader_ParseErrorIsCollectedNotThrown()
        {
            CopyRealData();
            Write("balance.json", "{ \"secondsPerGameDya\": 60 }");
            var result = DataLoader.LoadAll(_dir);
            Assert.IsFalse(result.IsValid);
            StringAssert.Contains("balance.json", result.Errors[0].ToString());
        }

        [Test]
        public void Validator_CollectsAllBalanceErrorsAtOnce()
        {
            CopyRealData();
            var balance = File.ReadAllText(Path.Combine(_dir, "balance.json"))
                .Replace("\"secondsPerGameDay\": 270", "\"secondsPerGameDay\": 10")
                .Replace("\"speedMultipliers\": [1, 2, 4]", "\"speedMultipliers\": [2, 1]")
                .Replace("\"startHour\": 6", "\"startHour\": 30");
            Write("balance.json", balance);
            var result = DataLoader.LoadAll(_dir);
            Assert.AreEqual(3, result.Errors.Count, ErrorsOf(result));
        }

        [Test]
        public void Validator_CatchesOneSidedOpposite()
        {
            CopyRealData();
            var traits = File.ReadAllText(Path.Combine(_dir, "traits.json"))
                .Replace("\"id\": \"brave\", \"name\": \"용맹\", \"opposite\": \"coward\"", "\"id\": \"brave\", \"name\": \"용맹\"");
            Write("traits.json", traits);
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Message.Contains("coward") && e.Message.Contains("서로")), ErrorsOf(result));
        }

        [Test]
        public void Validator_CatchesAsymmetricCompat()
        {
            CopyRealData();
            var traits = File.ReadAllText(Path.Combine(_dir, "traits.json"))
                .Replace("\"compat\": { \"coward\": 5 }", "\"compat\": { \"coward\": 3 }");
            Write("traits.json", traits);
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Message.Contains("대칭")), ErrorsOf(result));
        }

        [Test]
        public void Validator_CatchesUnknownIdsInArchetype()
        {
            CopyRealData();
            var archetypes = File.ReadAllText(Path.Combine(_dir, "archetypes.json"))
                .Replace("\"coreTrait\": \"coward\"", "\"coreTrait\": \"cowardly\"")
                .Replace("\"race\": \"orc\", \"age\": \"adult\", \"gender\": \"male\", \"coreTrait\": \"cowardly\"", "\"race\": \"goblin\", \"age\": \"adult\", \"gender\": \"male\", \"coreTrait\": \"cowardly\"");
            Write("archetypes.json", archetypes);
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Message.Contains("cowardly")), ErrorsOf(result));
            Assert.IsTrue(result.Errors.Any(e => e.Message.Contains("goblin")), ErrorsOf(result));
        }

        [Test]
        public void Loader_MissingMapsFolderIsAnError()
        {
            CopyRealData();
            Directory.Delete(Path.Combine(_dir, "maps"), true);
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Source == "maps"), ErrorsOf(result));
        }

        [Test]
        public void Loader_MapIdMustMatchFileName()
        {
            CopyRealData();
            var path = Path.Combine(_dir, "maps", "first_winter.json");
            File.Move(path, Path.Combine(_dir, "maps", "second_winter.json"));
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.Errors.Any(e => e.Source == "maps/second_winter.json" && e.Message.Contains("first_winter")), ErrorsOf(result));
        }

        [Test]
        public void LoadOrder_RegisteredNamesFollowSpecOrder()
        {
            var order = DataLoader.LoadOrder.ToList();
            var registered = DataLoader.RegisteredNames.ToList();
            var indexes = registered.Select(name => order.IndexOf(name)).ToList();
            CollectionAssert.AllItemsAreUnique(DataLoader.LoadOrder);
            CollectionAssert.IsOrdered(indexes);
            Assert.AreEqual("balance.json", order[0]);
        }
    }
}
