using NUnit.Framework;
using UnityEngine;
using Talehold.View;

namespace Talehold.Tests
{
    /// <summary>번들 글꼴 (07 7.12): OS 글꼴 없이도 한글이 나온다.</summary>
    public class FontBundleTests
    {
        [TestCase(WhiteboxSprites.BodyFont)]
        [TestCase("NanumMyeongjo-Regular")]
        public void BundledFont_LoadsAndHasHangul(string name)
        {
            var font = Resources.Load<Font>("Fonts/" + name);
            Assert.IsNotNull(font, $"Resources/Fonts/{name}.ttf가 있어야");
            Assert.IsTrue(font.HasCharacter('성'), "한글 글자가 있어야");
            Assert.IsTrue(font.HasCharacter('A'), "라틴 글자가 있어야");
        }

        [Test]
        public void LoadFont_PrefersBundledOverOs()
        {
            var font = WhiteboxSprites.LoadFont(new[] { "NoSuchBundledFont", WhiteboxSprites.BodyFont, "Arial" });
            Assert.AreEqual(Resources.Load<Font>("Fonts/" + WhiteboxSprites.BodyFont), font, "목록에서 번들에 있는 첫 글꼴");
        }
    }
}
