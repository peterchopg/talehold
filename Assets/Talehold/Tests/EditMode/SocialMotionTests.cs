using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Main3D;
using UnityEngine;

namespace Talehold.Tests.EditMode
{
    /// <summary>상호작용 동작 (21.5 묶음 4): 주먹·치료·어깨 짚기가 제 클립을 쓴다.</summary>
    public sealed class SocialMotionTests
    {
        [Test]
        public void PunchTreatConsoleUseTheirOwnClips()
        {
            var cfg = Main3DConfig.Parse(File.ReadAllText(Path.Combine(Application.streamingAssetsPath, "Data", "view3d.json")));
            string motions = Path.Combine(Application.dataPath, "Art3D", "Trial2", "Motions");
            foreach (var (motion, state) in new[] { ("punch", "Punch"), ("treat", "Treat"), ("console", "Console") })
            {
                Assert.IsTrue(cfg.Clips.TryGetValue(motion, out var s), $"{motion} 클립 연결");
                Assert.AreEqual(state, s, motion);
                var clip = cfg.motionClips.FirstOrDefault(m => m.state == state);
                Assert.IsNotNull(clip, $"{state} 상태");
                Assert.IsTrue(File.Exists(Path.Combine(motions, clip.file + ".anim")), $"{clip.file}.anim이 있다");
            }
        }

        [Test]
        public void ComfortingInteractionsUseConsoleAndPickingUpKeepsReach()
        {
            var data = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data")).Data;
            foreach (var id in new[] { "comfort", "help", "reconcile", "apologize" })
                Assert.AreEqual("console", data.Interactions.First(i => i.Id == id).Motion, id);
            Assert.AreEqual("console", data.Actions.First(a => a.Id == "L8_Help").Motion);
            Assert.AreEqual("reach", data.Actions.First(a => a.Id == "L16_Haul").Motion, "줍기는 물건 집기에 남는다");
        }
    }
}
