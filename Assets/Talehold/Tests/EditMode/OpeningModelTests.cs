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

        [Test]
        public void Slides_MapOverlaysThenDiorama()
        {
            CollectionAssert.AreEqual(new[] { OpeningMap.Plain, OpeningMap.West, OpeningMap.Embers, null }, OpeningModel.Slides(_data).Select(x => x.Map));
        }

        static OpeningMapBalance Small()
        {
            var b = _data.Balance.Front.OpeningMap;
            return new OpeningMapBalance
            {
                Width = 192, Height = 108, NoiseScale = b.NoiseScale, Octaves = b.Octaves, Land = b.Land, Falloff = b.Falloff, Coast = b.Coast,
                Paper = b.Paper, Sea = b.Sea, LandTint = b.LandTint, Ink = b.Ink, Mark = b.Mark, Ember = b.Ember,
                MarkRadius = b.MarkRadius, EmberRadius = b.EmberRadius, West = b.West, Embers = b.Embers, Slides = b.Slides,
            };
        }

        [Test]
        public void Map_IsTheSameEveryTimeWithLandSeaAndMarks()
        {
            var b = Small();
            var plain = OpeningMap.Pixels(b, OpeningMap.Plain);
            CollectionAssert.AreEqual(plain, OpeningMap.Pixels(b, OpeningMap.Plain), "무작위 없이 매번 같은 지도");
            Assert.IsTrue(OpeningMap.IsLand(b, 0.5f, 0.5f), "가운데는 대륙");
            Assert.IsFalse(OpeningMap.IsLand(b, 0.03f, 0.5f), "가장자리는 바다");

            var west = OpeningMap.Pixels(b, OpeningMap.West);
            int cx = Mathf.RoundToInt(b.West[0] * b.Width), cy = Mathf.RoundToInt(b.West[1] * b.Height);
            Assert.AreEqual(OpeningMap.Hex(b.Mark), west[cy * b.Width + cx], "서쪽 해안 붉은 표시");
            Assert.AreEqual(plain[5 * b.Width + 100], west[5 * b.Width + 100], "표시 밖은 그대로");

            var embers = OpeningMap.Pixels(b, OpeningMap.Embers);
            var e = b.Embers[0];
            Assert.AreEqual(OpeningMap.Hex(b.Ember), embers[Mathf.RoundToInt(e[1] * b.Height) * b.Width + Mathf.RoundToInt(e[0] * b.Width)], "불씨");
        }
    }
}
