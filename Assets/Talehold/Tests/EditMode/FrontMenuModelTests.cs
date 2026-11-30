using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>메인 메뉴 문구 (22.3, 22.12 단계 3): 이어하기 한 줄.</summary>
    public class FrontMenuModelTests
    {
        static GameData _data;

        [OneTimeSetUp]
        public void LoadData()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            _data = result.Data;
        }

        [Test]
        public void ChapterByDay_CountsWavesBeforeThatDay()
        {
            var c = _data.Campaign("first_winter");
            Assert.AreEqual(0, FrontMenuModel.ChapterByDay(c, 1));
            Assert.AreEqual(0, FrontMenuModel.ChapterByDay(c, 7), "웨이브 1의 날에는 아직 1장으로 어림한다");
            Assert.AreEqual(1, FrontMenuModel.ChapterByDay(c, 8));
            Assert.AreEqual(8, FrontMenuModel.ChapterByDay(c, 89));
            Assert.AreEqual(-1, FrontMenuModel.ChapterByDay(null, 5));
        }

        [Test]
        public void ContinueLine_ShowsChapterDayAndNextWave()
        {
            Assert.AreEqual("스트롱홀드 · 1장 부임 · 5일 · 다음 웨이브 D-2",
                FrontMenuModel.ContinueLine(_data, new SaveData { Campaign = "first_winter", Day = 5 }));
            Assert.AreEqual("스트롱홀드 · 2장 첫 상처 · 8일 · 다음 웨이브 D-8",
                FrontMenuModel.ContinueLine(_data, new SaveData { Campaign = "first_winter", Day = 8 }));
            Assert.AreEqual("스트롱홀드 · 3일", FrontMenuModel.ContinueLine(_data, new SaveData { Day = 3 }), "캠페인이 없으면 날짜만");
            Assert.AreEqual("가론 스트롱홀드 · 3일", FrontMenuModel.ContinueLine(_data, new SaveData { Day = 3, LordName = "가론" }), "영주 이름이 있으면 요새 이름에 붙는다 (22.6)");
        }

        [Test]
        public void Incompatible_SaysWhyContinueIsOff()
        {
            var ok = new SaveData { Version = Talehold.Sim.Save.SaveBuilder.Version, DataHash = _data.ContentHashHex };
            Assert.IsNull(FrontMenuModel.Incompatible(_data, ok));
            Assert.AreEqual("front.continue.stale.data", FrontMenuModel.Incompatible(_data, new SaveData { Version = ok.Version, DataHash = "0" }));
            Assert.AreEqual("front.continue.stale.version", FrontMenuModel.Incompatible(_data, new SaveData { Version = -1, DataHash = ok.DataHash }));
            Assert.IsTrue(_data.Strings.Has("front.continue.stale.data"));
        }
    }
}
