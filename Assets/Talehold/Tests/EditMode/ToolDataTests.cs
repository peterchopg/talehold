using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Talehold.Data;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>도구·무기 얹기 데이터와 기준점 검증 (09 9.18.11 구현 규칙 단계 ①).</summary>
    public class ToolDataTests
    {
        static GameData Load()
        {
            var result = DataLoader.LoadAll(Path.Combine(Application.streamingAssetsPath, "Data"));
            Assert.IsTrue(result.IsValid, string.Join("\n", result.Errors.Select(e => e.ToString())));
            return result.Data;
        }

        static List<string> Errors(GameData data)
        {
            var errors = new List<DataError>();
            Validator.Validate(data, errors);
            return errors.Select(e => e.ToString()).ToList();
        }

        [Test]
        public void ToolsWeaponsAndMotionsAreLinked()
        {
            var data = Load();
            Assert.AreEqual(3, data.Tools.Tool("hammer").Angles.Count, "망치는 시험 그림 3장");
            Assert.AreEqual(2, data.Tools.Tool("hoe").Angles[1].Grip.Length);
            foreach (var w in data.Weapons.Weapons.Where(w => w.Id != data.Weapons.DefaultWeapon))
                Assert.IsNotNull(data.Tools.Tool(w.Id), $"무기 {w.Id}의 손 그림 항목");
            Assert.AreEqual(WeaponVerbs.Thrust, data.Weapons.Weapon("spear").Verb);
            Assert.AreEqual(WeaponVerbs.Shoot, data.Weapons.Weapon("bow").Verb);
            Assert.AreEqual("hammer", data.Motions.Motion("strike").Tool);
            Assert.AreEqual("hoe", data.Motions.Motion("dig").Tool);
            Assert.AreEqual(ToolSlots.Weapon, data.Motions.Motion("attack").Tool);
            Assert.IsNull(data.Motions.Motion("talk").Tool, "대화는 얹지 않는다");
        }

        [Test]
        public void ValidatorCatchesBadToolsAndRefs()
        {
            var data = Load();
            data.Tools.Tools.Add(new ToolDef { Id = "broken", Length = 0, Angles = { new ToolAngleDef { Sprite = "x", Grip = new[] { 1, 1 } } } });
            data.Tools.Tools.Add(new ToolDef { Id = "hammer", Length = 5 });
            data.Motions.Motion("stir").Tool = "spoon";
            data.Weapons.Weapon("axe").Verb = "throw";
            data.Tools.Tools.RemoveAll(t => t.Id == "sword");
            string all = string.Join("\n", Errors(data));
            StringAssert.Contains("도구 'broken': length는 양수", all);
            StringAssert.Contains("도구 'broken': angles는 0개", all);
            StringAssert.Contains("도구 'hammer': id가 비었거나 중복", all);
            StringAssert.Contains("tool 'spoon'가 tools.json에 없습니다", all);
            StringAssert.Contains("무기 'axe': verb 'throw'", all);
            StringAssert.Contains("무기 'sword'의 손 그림 항목이 없습니다", all);
        }

        [Test]
        public void AnchorsAreCheckedAgainstSheetsAndCells()
        {
            var data = Load();
            var good = new CharacterAnchorsDef { Id = "garon" };
            good.Sheets["life"] = new List<AnchorDef>
            {
                new AnchorDef { Row = 0, Col = 0, Hand = new[] { 24, 13 }, Fist = new[] { 21, 10, 6, 6 }, Angle = 0 },
            };
            data.Anchors["garon"] = good;
            Assert.IsFalse(Errors(data).Any(e => e.Contains("anchors/")), "올바른 기준점은 통과");
            Assert.AreEqual(24, good.At("life", 0, 0).Hand[0]);
            Assert.IsNull(good.At("life", 0, 1));

            var bad = new CharacterAnchorsDef { Id = "nobody" };
            bad.Sheets["nosheet"] = new List<AnchorDef>();
            bad.Sheets["life"] = new List<AnchorDef>
            {
                new AnchorDef { Row = 9, Col = 0, Hand = new[] { 1, 1 }, Fist = new[] { 0, 0, 4, 4 } },
                new AnchorDef { Row = 0, Col = 1, Hand = new[] { 40, 10 }, Fist = new[] { 0, 0, 4, 4 }, Angle = 3 },
                new AnchorDef { Row = 0, Col = 2, Hand = new[] { 20, 20 }, Fist = new[] { 0, 0, 4, 4 } },
                new AnchorDef { Row = 0, Col = 2, Hand = new[] { 2, 2 }, Fist = new[] { 0, 0, 4, 4 } },
            };
            data.Anchors["nobody"] = bad;
            string all = string.Join("\n", Errors(data));
            StringAssert.Contains("원형 'nobody'가 archetypes.json에 없습니다", all);
            StringAssert.Contains("시트 'nosheet'가 motions.json에 없습니다", all);
            StringAssert.Contains("life (9,0): 칸이 시트 밖", all);
            StringAssert.Contains("life (0,1): hand는 칸", all);
            StringAssert.Contains("life (0,1): angle은", all);
            StringAssert.Contains("life (0,2): fist가 hand를 품어야", all);
            StringAssert.Contains("life (0,2): 같은 칸이 두 번", all);
        }
    }
}
