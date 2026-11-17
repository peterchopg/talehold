using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Art;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>손 위치 고르기의 순수 부분 (09 9.18.11 구현 규칙 단계 ③).</summary>
    public class AnchorPickerTests
    {
        [Test]
        public void HandCandidatesFindSkinBlobsLargestFirst()
        {
            // 2칸 × 1줄 시트(칸 4×6). 둘째 칸에 피부색 덩어리 둘: 큰 것(얼굴) 6픽셀, 작은 것(주먹) 4픽셀.
            int w = 8, h = 6, cw = 4, ch = 6;
            var px = new Color32[w * h];
            var skin = new Color32(150, 140, 80, 255);
            void Put(int col, int x, int y) => px[(h - 1 - y) * w + col * cw + x] = skin; // 왼쪽 위 원점 → 텍스처 순서
            foreach (var (x, y) in new[] { (0, 0), (1, 0), (2, 0), (0, 1), (1, 1), (2, 1) }) Put(1, x, y);
            foreach (var (x, y) in new[] { (2, 4), (3, 4), (2, 5), (3, 5) }) Put(1, x, y);
            px[(h - 1 - 3) * w + 1] = new Color32(20, 20, 20, 255); // 다른 칸의 어두운 점은 무시

            var blobs = HandCandidates.Find(px, w, h, 1, 0, cw, ch, skin, 10);
            Assert.AreEqual(2, blobs.Count);
            Assert.AreEqual(6, blobs[0].Size, "큰 덩어리(대개 얼굴)가 먼저");
            Assert.AreEqual((2, 4), (blobs[1].X, blobs[1].Y), "작은 덩어리의 가운데 (2.5, 4.5)는 짝수 쪽으로 반올림");
            Assert.AreEqual(0, HandCandidates.Find(px, w, h, 0, 0, cw, ch, skin, 10).Count, "첫 칸에는 없다");
            Assert.AreEqual(skin, HandCandidates.PixelAt(px, w, h, 1, 0, cw, ch, 3, 5));
        }

        [Test]
        public void AnchorsJsonRoundTripsInStableOrder()
        {
            var def = new CharacterAnchorsDef { Id = "pia", ToolSet = "child" };
            AnchorsJson.Set(def, "work", new AnchorDef { Row = 1, Col = 0, Hand = new[] { 5, 6 }, Fist = new[] { 2, 3, 6, 6 }, Angle = 2, Behind = true });
            AnchorsJson.Set(def, "work", new AnchorDef { Row = 0, Col = 2, Hand = new[] { 7, 8 }, Fist = new[] { 4, 5, 6, 6 }, Angle = 1 });
            AnchorsJson.Set(def, "battle", new AnchorDef { Row = 0, Col = 0, Hand = new[] { 1, 1 }, Fist = new[] { 0, 0, 4, 4 } });
            AnchorsJson.Set(def, "work", new AnchorDef { Row = 0, Col = 2, Hand = new[] { 9, 9 }, Fist = new[] { 6, 6, 6, 6 }, Angle = 0 });
            string json = AnchorsJson.Write(def);

            var back = JsonData.Parse<CharacterAnchorsDef>(json);
            Assert.AreEqual("child", back.ToolSet);
            Assert.AreEqual(2, back.Sheets["work"].Count, "같은 칸은 바꾼다");
            Assert.AreEqual(9, back.At("work", 0, 2).Hand[0]);
            Assert.IsTrue(back.At("work", 1, 0).Behind);
            Assert.Less(json.IndexOf("\"battle\""), json.IndexOf("\"work\""), "시트는 이름 순");
            Assert.Less(json.IndexOf("\"row\": 0, \"col\": 2"), json.IndexOf("\"row\": 1, \"col\": 0"), "칸은 줄·칸 순");
            Assert.AreEqual(json, AnchorsJson.Write(back), "다시 써도 같다");

            AnchorsJson.Remove(back, "battle", 0, 0);
            StringAssert.DoesNotContain("battle", AnchorsJson.Write(back), "빈 시트는 쓰지 않는다");
        }

        [Test]
        public void FistAroundStaysInsideTheCell()
        {
            CollectionAssert.AreEqual(new[] { 21, 10, 6, 6 }, AnchorsJson.FistAround(24, 13, 32, 48));
            CollectionAssert.AreEqual(new[] { 0, 0, 3, 3 }, AnchorsJson.FistAround(0, 0, 32, 48), "왼쪽 위 가장자리");
            var r = AnchorsJson.FistAround(31, 47, 32, 48);
            Assert.LessOrEqual(r[0] + r[2], 32);
            Assert.LessOrEqual(r[1] + r[3], 48);
        }

        [Test]
        public void ExistingGaronAnchorsRewriteUnchangedInContent()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            var garon = result.Data.Anchors["garon"];
            var again = JsonData.Parse<CharacterAnchorsDef>(AnchorsJson.Write(garon));
            Assert.AreEqual(garon.Sheets["work"].Count, again.Sheets["work"].Count);
            foreach (var a in garon.Sheets["work"])
                CollectionAssert.AreEqual(a.Hand, again.At("work", a.Row, a.Col).Hand);
        }
    }
}
