using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests.EditMode
{
    /// <summary>재고 그릇 보기와 짐 모양 (21.5 묶음 3).</summary>
    public sealed class StockLookTests
    {
        static Main3DConfig Config() => Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));

        static readonly Main3DConfig.StockStep[] EmptyFull =
        {
            new Main3DConfig.StockStep { min = 0, model = "crate" },
            new Main3DConfig.StockStep { min = 1, model = "vegcrate" },
        };

        [Test]
        public void NearestHolderFillsFirstAndEachHolderTakesItsShare()
        {
            Assert.AreEqual(0, Main3DConfig.StockLook.StepIndex(EmptyFull, 0, 0, 10), "재고가 없으면 빈 그릇");
            Assert.AreEqual(1, Main3DConfig.StockLook.StepIndex(EmptyFull, 5, 0, 10), "가장 가까운 그릇부터 찬다");
            Assert.AreEqual(0, Main3DConfig.StockLook.StepIndex(EmptyFull, 5, 1, 10), "두 번째 그릇은 아직 비었다");
            Assert.AreEqual(1, Main3DConfig.StockLook.StepIndex(EmptyFull, 11, 1, 10), "몫을 넘으면 다음 그릇이 찬다");
            Assert.AreEqual(0, Main3DConfig.StockLook.StepIndex(EmptyFull, 11, 2, 10));
        }

        [Test]
        public void StockLooksUseKnownItemsPlacesAndModels()
        {
            var cfg = Config();
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            Assert.IsTrue(cfg.stockLooks.Length > 0, "재고 그릇 규칙이 있다");
            string props = Path.Combine(Application.dataPath, "Art3D", "Trial2", "Props");
            foreach (var look in cfg.stockLooks)
            {
                Assert.Contains(look.item, ItemIds.All.ToList(), $"품목 {look.item}");
                Assert.IsTrue(data.Facilities.Values.Any(list => list.Any(f => f.Id == look.place)), $"장소 {look.place}");
                Assert.Greater(look.perHolder, 0);
                foreach (var h in look.holders)
                {
                    Assert.GreaterOrEqual(h.steps.Length, 2, $"{h.kind}: 빈 모델과 찬 모델");
                    Assert.AreEqual(0, h.steps[0].min, $"{h.kind}: 0번 단계는 빈 모델");
                    for (int i = 1; i < h.steps.Length; i++) Assert.Greater(h.steps[i].min, h.steps[i - 1].min, $"{h.kind}: 단계는 min 오름차순");
                    foreach (var s in h.steps) Assert.IsTrue(Directory.Exists(Path.Combine(props, s.model)), $"모델 {s.model}이 있다");
                }
            }
        }

        [Test]
        public void FoodCargoIsAVegetableBasket()
        {
            var held = Config().HeldOfItem(ItemIds.Food);
            Assert.IsNotNull(held, "식량 짐 손 소품");
            Assert.AreEqual("hand_basket", held.model);
        }
    }
}
