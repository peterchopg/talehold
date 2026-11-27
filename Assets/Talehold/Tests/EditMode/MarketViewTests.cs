using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>장터 보기: 좌판 위 물건·가격판 글자 (13.6 장터 단계 16).</summary>
    public class MarketViewTests
    {
        static Main3DConfig Cfg() => Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
        static Dictionary<string, int> Stock(int food, int material) => new Dictionary<string, int> { ["food"] = food, ["material"] = material };

        [Test]
        public void StallGoodsFollowTheOwnersStockAndEmptyMeansNothing()
        {
            var look = Cfg().stallGoods;
            Assert.IsNotNull(look);
            Assert.AreEqual("stall", look.furniture);
            Assert.AreEqual(3, look.slots.Length, "판매대 칸 3");
            Assert.IsEmpty(Main3DPlan.StallGoods(look, Stock(0, 0)), "재고가 없으면 빈 좌판(부족이 보인다)");
            Assert.IsEmpty(Main3DPlan.StallGoods(look, null), "좌판 주인이 없으면 빈 좌판");
            CollectionAssert.AreEqual(new[] { "cabbage" }, Main3DPlan.StallGoods(look, Stock(5, 0)).Select(g => g.model));
            CollectionAssert.AreEqual(new[] { "cabbage", "breadbasket" }, Main3DPlan.StallGoods(look, Stock(12, 0)).Select(g => g.model));
            CollectionAssert.AreEqual(new[] { "cabbage", "breadbasket", "hand_sack" }, Main3DPlan.StallGoods(look, Stock(40, 0)).Select(g => g.model), "많을수록 더 쌓인다");
            var mixed = Main3DPlan.StallGoods(look, Stock(40, 3));
            CollectionAssert.AreEqual(new[] { "cabbage", "hand_planks", "breadbasket" }, mixed.Select(g => g.model), "품목을 번갈아 채운다(자재도 보인다)");
            CollectionAssert.AreEqual(new[] { 0, 1, 2 }, mixed.Select(g => g.slot), "칸을 앞에서부터");
        }

        [Test]
        public void PriceBoardShowsTodaysPriceRatioAndStockOnHover()
        {
            var cfg = Cfg();
            Assert.AreEqual("price_board", cfg.priceBoard.furniture);
            Assert.AreEqual(("오늘 식량 2닢", "제값"), Main3DPlan.PriceBoardText("식량", 2, 2, 40, 48, false));
            Assert.AreEqual(("오늘 식량 3닢", "▲ ×1.5 모자람"), Main3DPlan.PriceBoardText("식량", 3, 2, 20, 48, false));
            Assert.AreEqual(("오늘 식량 1닢", "▼ ×0.5 넘침"), Main3DPlan.PriceBoardText("식량", 1, 2, 400, 48, false));
            StringAssert.Contains("재고 20 / 목표 48", Main3DPlan.PriceBoardText("식량", 3, 2, 20, 48, true).body, "올려 두면 재고와 목표");
        }
    }
}
