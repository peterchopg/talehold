using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.Sim.Combat;
using Talehold.Sim.Core;
using Talehold.Sim.Run;
using Talehold.View.Battle;
using Talehold.View.Front;
using Talehold.View.Info;
using Talehold.View.Portraits;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>
    /// View는 Sim 상태를 읽기만 한다 (08 8.2). 화면 모델을 계속 불러도 같은 입력의 세계와 상태 해시가 같아야 한다.
    /// 저장 재생(08 8.8)이 어긋나지 않게 지키는 시험.
    /// </summary>
    public class ViewReadOnlyTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        static World NewWorld()
        {
            var m = new RunSetupModel(_data, "first_winter", 845533803, true);
            m.SetLordName("하린");
            return m.Build(RunPhase.Prologue);
        }

        /// <summary>화면이 한 프레임에 부르는 읽기 모델들.</summary>
        static void ReadEverything(World w)
        {
            var campaign = _data.Campaign("first_winter");
            foreach (var c in w.Characters.All) ResidentInfo.Build(w, _data, c.Id, allLife: true);
            PortraitList.Build(w, _data);
            PhasePanel.Model(w, _data);
            DeploymentBoard.Start(w, _data);
            int ch = Chapters.Index(w, campaign);
            if (ch >= 0) { ChapterModel.For(w, _data, campaign, ch); ChapterModel.StripOf(w, _data, campaign); }
            ChronicleBook.Build(w, _data);
            ResumeModel.For(w, _data);
            PrologueModel.Shots(w, _data, true);
            RunSetupModel.StartingPairs(w);
            Talehold.View.Jobs.JobBoardModel.Rows(w, _data);
            Talehold.View.Fortress.FacilityBoardModel.Rows(w);
            Talehold.View.Ui.GuideModel.FoodWhy(w, _data, -1);
        }

        /// <summary>같은 입력으로 웨이브 1까지 치른다. read가 참이면 매 30틱마다 화면 모델을 모두 부른다.</summary>
        static World Play(bool read)
        {
            var w = NewWorld();
            w.Enqueue(new AcknowledgeCommand()); // 부임 장면 끝
            long guard = 4_000_000;
            bool acked = false;
            while (guard-- > 0)
            {
                var phase = w.Run.Phase;
                if (phase == RunPhase.WaveAlert) w.Enqueue(new ConfirmDeploymentCommand());
                if (phase == RunPhase.BattleResult && !acked) { w.Enqueue(new AcknowledgeCommand()); acked = true; }
                w.Tick();
                if (read && w.Ticks % 30 == 0) ReadEverything(w);
                if (acked && w.Run.Phase == RunPhase.Life && w.Clock.Day >= 8) break;
                if (w.Run.Phase == RunPhase.Chronicle || w.Run.Phase == RunPhase.Over) break;
            }
            return w;
        }

        [Test]
        public void ReadingEveryScreenModel_DoesNotChangeTheWorld()
        {
            var quiet = Play(read: false);
            var watched = Play(read: true);
            Assert.AreEqual(quiet.Ticks, watched.Ticks);
            Assert.AreEqual(StateHasher.HashText(quiet), StateHasher.HashText(watched), "화면 모델을 읽어도 상태가 같아야 한다 (08 8.2)");
        }

        [Test]
        public void SaveAfterWave_LoadsToTheSameState()
        {
            var w = Play(read: false);
            Assert.GreaterOrEqual(w.Clock.Day, 8, "웨이브 1을 치르고 생활로 돌아와야 시험이 된다");
            var save = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
            var loaded = Talehold.Sim.Save.SaveBuilder.Load(_data, Talehold.Data.SaveSerializer.FromJson(Talehold.Data.SaveSerializer.ToJson(save)));
            Assert.AreEqual(StateHasher.HashText(w), StateHasher.HashText(loaded), "웨이브를 치른 판도 저장 → 이어하기가 같은 상태 (08 8.8)");
        }
            [Test]
        public void DebugToolFlag_SurvivesSaveAndLoad()
        {
            var w = NewWorld();
            w.Enqueue(new AcknowledgeCommand());
            for (int i = 0; i < 200; i++) w.Tick();
            w.Run.MarkDebugUsed(); // 디버그 도구가 Command 밖에서 켠다
            for (int i = 0; i < 50; i++) w.Tick();
            var save = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
            Assert.IsTrue(save.DebugUsed);
            var loaded = Talehold.Sim.Save.SaveBuilder.Load(_data, Talehold.Data.SaveSerializer.FromJson(Talehold.Data.SaveSerializer.ToJson(save)));
            Assert.IsTrue(loaded.Run.DebugUsed, "디버그를 쓴 판도 이어할 수 있어야 한다 (08 8.8)");
        }

        [Test]
        public void MenuLine_UsesSavedChapterAndNextWave()
        {
            var w = Play(read: false); // 웨이브 1 뒤 생활
            var save = Talehold.Sim.Save.SaveBuilder.Build(w, _data, 0);
            Assert.AreEqual(1, save.Chapter, "웨이브 1을 치르면 2장");
            Assert.AreEqual(_data.Campaign("first_winter").Waves[1].Day, save.NextWaveDay);
            save.Day = 7; // 웨이브 날 저장이어도 날짜 어림 대신 적힌 값을 쓴다
            StringAssert.Contains("2장 첫 상처 · 7일 · 다음 웨이브 D-" + (save.NextWaveDay - 7), FrontMenuModel.ContinueLine(_data, save));
        }
    }
}
