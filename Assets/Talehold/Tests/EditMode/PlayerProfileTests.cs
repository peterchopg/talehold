using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Log;
using Talehold.Sim.Run;
using Talehold.View.Front;
using UnityEngine;
using LogType = Talehold.Sim.Log.LogType;

namespace Talehold.Tests
{
    /// <summary>플레이어 프로필 (22.10, 22.12 단계 2): 첫 판 판정·끝낸 판·깨진 파일.</summary>
    public class PlayerProfileTests
    {
        static GameData _data;
        string _dir;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [SetUp] public void MakeDir() { _dir = Path.Combine(Path.GetTempPath(), "talehold_profile_" + System.Guid.NewGuid().ToString("N")); Directory.CreateDirectory(_dir); }
        [TearDown] public void RemoveDir() { if (Directory.Exists(_dir)) Directory.Delete(_dir, true); }

        string P => Path.Combine(_dir, "profile.json");

        [Test]
        public void NoFile_IsTheFirstRun()
        {
            var p = PlayerProfile.Load(P);
            Assert.IsTrue(p.IsFirstRun, "시작한 판이 없으면 첫 판");
            Assert.IsTrue(p.TutorialByDefault, "끝낸 판이 없으면 온보딩 켬");
            Assert.IsFalse(p.openingSeen);
        }

        [Test]
        public void StartingAndFinishingARun_IsRemembered()
        {
            var p = PlayerProfile.Load(P);
            p.RunStarted();
            p.Save(P);
            var again = PlayerProfile.Load(P);
            Assert.IsFalse(again.IsFirstRun, "한 판을 시작하면 더는 첫 판이 아니다");
            Assert.IsTrue(again.TutorialByDefault, "끝내기 전에는 온보딩을 계속 켠다");

            again.RunFinished("23일째 무너졌다");
            again.Save(P);
            var done = PlayerProfile.Load(P);
            Assert.AreEqual(1, done.runsFinished);
            Assert.IsFalse(done.TutorialByDefault, "판 하나를 끝내면 온보딩은 기본으로 끈다");
            Assert.AreEqual("23일째 무너졌다", done.lastRunSummary);
        }

        [Test]
        public void BrokenFile_IsTreatedAsFirstRun()
        {
            File.WriteAllText(P, "{ 이건 json이 아니다");
            Assert.IsTrue(PlayerProfile.Load(P).IsFirstRun);
            File.WriteAllText(P, "{\"runsStarted\": -3, \"runsFinished\": 5}");
            var odd = PlayerProfile.Load(P);
            Assert.AreEqual(0, odd.runsStarted, "음수는 0");
            Assert.AreEqual(0, odd.runsFinished, "끝낸 판은 시작한 판을 넘지 않는다");
        }

        [Test]
        public void Summary_SaysHowItEnded()
        {
            var w = NewRun.Create(_data, 9UL, "first_winter", RunPhase.Life);
            StringAssert.Contains("버텨", PlayerProfile.Summarize(w, _data));
            w.Log.Record(w.Clock.Tick, LogType.Phase, nameof(RunPhase.Fallen), 1, null);
            StringAssert.Contains("무너졌다", PlayerProfile.Summarize(w, _data));
        }
    }
}
