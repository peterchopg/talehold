using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>설정 (07 7.14 구현 규칙 1차).</summary>
    public class GameSettingsTests
    {
        static GameData _data;
        string _path;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [SetUp] public void Path0() => _path = Path.Combine(Path.GetTempPath(), "talehold-settings-" + System.Guid.NewGuid().ToString("N"), "settings.json");
        [TearDown] public void Clean() { var d = Path.GetDirectoryName(_path); if (Directory.Exists(d)) Directory.Delete(d, true); }

        SettingsBalance B => _data.Balance.Settings;

        [Test]
        public void MissingOrBroken_UsesBalanceDefaults()
        {
            var s = GameSettings.Load(_path, B);
            Assert.AreEqual(B.PauseOnPanels, s.pauseOnPanels);
            Assert.AreEqual(B.AutoPauseMin, s.autoPauseMin);
            Assert.AreEqual(B.BubbleSeconds, s.bubbleSeconds);
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllText(_path, "{ broken");
            Assert.AreEqual(B.Volume, GameSettings.Load(_path, B).masterVolume, "깨진 파일은 기본값");
        }

        [Test]
        public void SaveLoad_RoundTripsAndClamps()
        {
            var s = GameSettings.Defaults(B);
            s.edgeScroll = true;
            s.uiScale = 9f;          // 범위 밖
            s.bubbleSeconds = 0.5f;  // 범위 밖
            s.autoPauseMin = 7;      // 고를 수 없는 값
            s.Save(_path);
            var back = GameSettings.Load(_path, B);
            Assert.IsTrue(back.edgeScroll);
            Assert.AreEqual(B.UiScaleMax, back.uiScale);
            Assert.AreEqual(B.BubbleMin, back.bubbleSeconds);
            Assert.AreEqual(B.AutoPauseMin, back.autoPauseMin);
        }

        [Test]
        public void AutoPause_ByImportance()
        {
            var s = GameSettings.Defaults(B);
            s.autoPauseMin = 4;
            Assert.IsFalse(s.PausesOn(3));
            Assert.IsTrue(s.PausesOn(4));
            s.autoPauseMin = 0;
            Assert.IsFalse(s.PausesOn(5), "끔");
            CollectionAssert.Contains(B.AutoPauseOptions, B.AutoPauseMin);
            foreach (int o in B.AutoPauseOptions) Assert.IsTrue(_data.Strings.Has("settings.autoPause." + o));
        }
    }
}
