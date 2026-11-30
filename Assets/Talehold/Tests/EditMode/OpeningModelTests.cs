using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Front;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>오프닝 네 장 (22.4, 22.12 단계 6).</summary>
    public class OpeningModelTests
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
        public void Slides_FourCaptionsLastOnDiorama()
        {
            var slides = OpeningModel.Slides(_data);
            Assert.AreEqual(4, slides.Count);
            CollectionAssert.AreEqual(Enumerable.Range(1, 4).Select(i => _data.Strings.Get("opening." + i)), slides.Select(s => s.Text));
            CollectionAssert.AreEqual(new[] { false, false, false, true }, slides.Select(s => s.Diorama), "마지막 장만 요새 디오라마");
            Assert.IsTrue(slides.All(s => s.Seconds == _data.Balance.Front.OpeningSlideSeconds));
            StringAssert.Contains("스트롱홀드", slides.Last().Text);
        }

        [Test]
        public void AutoPlay_OnlyUntilSeen()
        {
            var p = new PlayerProfile();
            Assert.IsTrue(OpeningModel.AutoPlay(p), "처음엔 저절로");
            p.openingSeen = true;
            Assert.IsFalse(OpeningModel.AutoPlay(p), "본 뒤엔 다시 보기로만");
        }
    }
}
