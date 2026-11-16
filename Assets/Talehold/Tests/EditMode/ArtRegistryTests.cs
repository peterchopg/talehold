using NUnit.Framework;
using Talehold.Data;
using Talehold.View.Art;
using UnityEngine;

namespace Talehold.Tests
{
    /// <summary>아트 받을 구조 (09 9.7 구현 규칙).</summary>
    public class ArtRegistryTests
    {
        [TestCase("Assets/Art/Characters/garon/garon_front.png", ArtKind.Character, "garon", "front")]
        [TestCase("Assets/Art/Characters/old_bron/old_bron_back.psb", ArtKind.Character, "old_bron", "back")]
        [TestCase("Assets/Art/Characters/garon/garon_sheet.png", ArtKind.Character, "garon", "sheet")]
        [TestCase("Assets/Art/Characters/garon/garon_raw.png", ArtKind.Character, "garon", "raw")]
        [TestCase("Assets/Art/Enemies/raider/raider_front.png", ArtKind.Enemy, "raider", "front")]
        [TestCase("Assets/Art/Portraits/garon_joy.png", ArtKind.Portrait, "garon", "joy")]
        [TestCase("Assets/Art/Portraits/old_bron_calm.png", ArtKind.Portrait, "old_bron", "calm")]
        [TestCase("Assets/Art/Portraits/adjutant_urgent.png", ArtKind.Portrait, "adjutant", "urgent")]
        [TestCase("Assets/Art/Buildings/farm_lv1.png", ArtKind.Building, "farm", "lv1")]
        [TestCase("Assets/Art/Buildings/training_ground_broken.png", ArtKind.Building, "training_ground", "broken")]
        [TestCase("Assets/Art/Tiles/grass_01.png", ArtKind.Tile, "grass_01", "")]
        [TestCase("Assets/Art/Icons/resource_food.png", ArtKind.Icon, "resource_food", "")]
        public void ParsesNamingRule(string path, ArtKind kind, string id, string variant)
        {
            var key = ArtNames.Parse(path);
            Assert.IsTrue(key.HasValue, path);
            Assert.AreEqual(new ArtKey(kind, id, variant), key.Value);
        }

        [TestCase("Assets/Art/Characters/garon/bron_front.png")]   // 폴더와 파일 앞부분이 다름
        [TestCase("Assets/Art/Characters/garon/garon_side.png")]   // 방향은 front·back
        [TestCase("Assets/Art/Characters/garon_front.png")]        // 폴더가 없음
        [TestCase("Assets/Art/Portraits/garon.png")]               // 감정 없음
        [TestCase("Assets/Art/Unknown/x.png")]
        [TestCase("Assets/Art/Tiles/grass.jpg")]
        [TestCase("Assets/Other/Tiles/grass.png")]
        [TestCase(null)]
        public void RejectsOffRuleNames(string path)
        {
            Assert.IsFalse(ArtNames.Parse(path).HasValue, path ?? "null");
        }

        static Sprite Dummy()
        {
            var tex = new Texture2D(4, 4);
            return Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0f), 128f);
        }

        [Test]
        public void LookupFallsBackToCalmThenNull()
        {
            var registry = ScriptableObject.CreateInstance<ArtRegistry>();
            var calm = Dummy();
            var joy = Dummy();
            var body = Dummy();
            registry.SetEntries(new[]
            {
                new ArtRegistry.Entry { Kind = ArtKind.Portrait, Id = "garon", Variant = EmotionIds.Calm, Sprite = calm },
                new ArtRegistry.Entry { Kind = ArtKind.Portrait, Id = "garon", Variant = EmotionIds.Joy, Sprite = joy },
                new ArtRegistry.Entry { Kind = ArtKind.Character, Id = "garon", Variant = "front", Sprite = body },
            });
            Assert.AreSame(joy, registry.Portrait("garon", EmotionIds.Joy));
            Assert.AreSame(calm, registry.Portrait("garon", EmotionIds.Anger), "그 감정이 없으면 calm");
            Assert.AreSame(body, registry.Character("garon"));
            Assert.IsNull(registry.Character("bron"), "없으면 null → 화이트박스 (9.8)");
            Assert.IsNull(registry.Portrait("bron", EmotionIds.Joy));
            Assert.IsNull(registry.Enemy("raider"));
        }

        [Test]
        public void EmptyRegistryMeansWhitebox()
        {
            var registry = ScriptableObject.CreateInstance<ArtRegistry>();
            Assert.AreEqual(0, registry.Entries.Count);
            Assert.IsNull(registry.Character("garon"));
            Assert.IsNotNull(ArtRegistry.Current, "Resources에 없어도 빈 레지스트리");
        }
    }
}
