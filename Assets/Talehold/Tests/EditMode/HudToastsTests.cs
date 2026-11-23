using NUnit.Framework;
using Talehold.View.Ui;

namespace Talehold.Tests.EditMode
{
    /// <summary>장원 HUD 소식 쪽지(07 7.3 Main3D 1층).</summary>
    public sealed class HudToastsTests
    {
        [Test]
        public void FirstListIsAlreadySeen_NewOnesToastNewestFirst()
        {
            var t = new HudToasts(2, 7f);
            t.Update(new long[] { 5, 3 }, 0f, false);
            Assert.IsEmpty(t.Visible, "불러온 옛 소식은 띄우지 않는다");
            Assert.AreEqual(0, t.Unread(new long[] { 5, 3 }));

            t.Update(new long[] { 9, 8, 7, 5, 3 }, 1f, false);
            CollectionAssert.AreEqual(new long[] { 9, 8 }, t.Visible, "최근 것 먼저, 최대 2개");
            Assert.AreEqual(3, t.Unread(new long[] { 9, 8, 7, 5, 3 }));
        }

        [Test]
        public void ToastsExpireAndSuppressWhileFeedOpen()
        {
            var t = new HudToasts(2, 7f);
            t.Update(new long[0], 0f, false);
            t.Update(new long[] { 1 }, 1f, false);
            CollectionAssert.AreEqual(new long[] { 1 }, t.Visible);
            t.Update(new long[] { 1 }, 8.5f, false);
            Assert.IsEmpty(t.Visible, "7초 뒤 사라진다");

            t.Update(new long[] { 2, 1 }, 9f, true);
            Assert.IsEmpty(t.Visible, "소식 판이 펴져 있으면 쪽지를 띄우지 않는다");
            t.Update(new long[] { 2, 1 }, 9.5f, false);
            Assert.IsEmpty(t.Visible, "이미 본 소식은 판을 접어도 다시 뜨지 않는다");
        }

        [Test]
        public void MarkAllReadClearsUnreadAndToasts()
        {
            var t = new HudToasts(2, 7f);
            t.Update(new long[0], 0f, false);
            t.Update(new long[] { 4, 3 }, 1f, false);
            t.MarkAllRead();
            Assert.IsEmpty(t.Visible);
            Assert.AreEqual(0, t.Unread(new long[] { 4, 3 }));
            t.Update(new long[] { 6, 4, 3 }, 2f, false);
            Assert.AreEqual(1, t.Unread(new long[] { 6, 4, 3 }));
            t.Dismiss(6);
            Assert.IsEmpty(t.Visible);
        }
    }
}
