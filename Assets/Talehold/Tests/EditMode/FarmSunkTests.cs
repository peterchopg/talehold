using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>밭 칸 보기: 땅에 칠하기 (21 밭 칸 보기, 2026-11-26 사용자 플레이).</summary>
    public class FarmSunkTests
    {
        static Main3DConfig.FarmPlotLook Look() =>
            Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json"))).farmPlots;

        [Test]
        public void FarmPlotsArePaintedIntoTheTerrain()
        {
            var look = Look();
            Assert.AreEqual("terrain", look.style, "원래 땅 질감으로 칸을 칠한다(흙 블록·고랑 바닥은 이질적이었다)");
            foreach (var state in new[] { "tilled", "planted", "sprout", "wet", "stubble", "withered" })
                Assert.IsNotNull(look.PaintOf(state), state + " 칠이 있다");
        }

        [Test]
        public void PaintUsesOnlyExistingGroundTextures()
        {
            var look = Look();
            var ground = Main3DPlan.GroundNames;
            foreach (var layer in look.paintLayers)
                Assert.Contains(layer.from, ground, layer.name + "은 기존 땅 질감에서 만든다(화풍 유지)");
            var names = ground.Concat(look.paintLayers.Select(l => l.name)).ToArray();
            foreach (var p in look.paint)
                foreach (var part in p.mix)
                    Assert.Contains(part.Split(':')[0], names, p.state + "의 " + part);
        }

        [Test]
        public void CropsRiseFromTheGroundAndTipsShowOnly()
        {
            var look = Look();
            Assert.Greater(look.cropSinkGround, 0f, "작물에 붙은 흙은 묻힌다");
            Assert.Less(look.cropSinkGround, 0.5f, "줄기는 보인다");
            Assert.Greater(look.tipSink, 0.5f, "새싹·그루터기는 끝만 나온다");
            Assert.Less(look.tipSink, 1f);
        }
    }
}
