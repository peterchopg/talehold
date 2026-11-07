using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using UnityEngine;

namespace Talehold.Tests
{
    public class DataLoaderTests
    {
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

        void WriteBalance(string json) => File.WriteAllText(Path.Combine(_dir, "balance.json"), json);

        [Test]
        public void DataIntegrity_StreamingAssetsLoadWithoutErrors()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            Assert.AreEqual(60f, result.Data.Balance.SecondsPerGameDay);
        }

        [Test]
        public void Loader_ValidFileHasNoErrors()
        {
            WriteBalance("{ \"secondsPerGameDay\": 60, \"speedMultipliers\": [1, 2, 4], \"startHour\": 6 }");
            var result = DataLoader.LoadAll(_dir);
            Assert.IsTrue(result.IsValid);
            Assert.AreEqual(6, result.Data.Balance.StartHour);
        }

        [Test]
        public void Loader_MissingRequiredFileIsAnError()
        {
            var result = DataLoader.LoadAll(_dir);
            Assert.IsFalse(result.IsValid);
            Assert.AreEqual("balance.json", result.Errors[0].Source);
        }

        [Test]
        public void Loader_ParseErrorIsCollectedNotThrown()
        {
            WriteBalance("{ \"secondsPerGameDya\": 60 }");
            var result = DataLoader.LoadAll(_dir);
            Assert.IsFalse(result.IsValid);
            StringAssert.Contains("balance.json", result.Errors[0].ToString());
        }

        [Test]
        public void Validator_CollectsAllBalanceErrorsAtOnce()
        {
            WriteBalance("{ \"secondsPerGameDay\": 10, \"speedMultipliers\": [2, 1], \"startHour\": 30 }");
            var result = DataLoader.LoadAll(_dir);
            Assert.AreEqual(3, result.Errors.Count, string.Join("\n", result.Errors.Select(e => e.ToString())));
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
