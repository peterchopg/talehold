using System.IO;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>밭 칸을 땅에 심기 (21 밭 칸 보기, 2026-11-26 사용자 플레이).</summary>
    public class FarmSunkTests
    {
        [Test]
        public void PlotsAndCropsSinkPartlyIntoTheGround()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            var look = cfg.farmPlots;
            Assert.Greater(look.plotSink, 0f, "흙 블록이 땅 위에 솟지 않는다");
            Assert.Less(look.plotSink, 0.7f, "고랑 윗면은 보여야 밭 칸으로 읽힌다(0.8은 조각만 남았다)");
            Assert.Greater(look.cropSink, 0f, "작물에 붙은 흙은 묻힌다");
            Assert.Less(look.cropSink, 0.5f, "작물 줄기는 보인다");
        }
    }
}
