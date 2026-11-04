using NUnit.Framework;
using Talehold.Sim.Core;

namespace Talehold.Tests
{
    public class RngTests
    {
        [Test]
        public void Pcg32_MatchesReferenceOutput()
        {
            // pcg32 reference demo: pcg32_srandom_r(&rng, 42u, 54u)
            var rng = new Pcg32(42UL, 54UL);
            uint[] expected = { 0xa15c02b7, 0x7b47f409, 0xba1d3330, 0x83d2f293, 0xbfa4784b, 0xcbed606e };
            foreach (var e in expected)
                Assert.AreEqual(e, rng.NextUInt());
        }

        [Test]
        public void SameSeed_SameSequence()
        {
            var a = new Rng(1234UL);
            var b = new Rng(1234UL);
            for (int i = 0; i < 1000; i++)
                Assert.AreEqual(a[RngStream.AI].NextUInt(), b[RngStream.AI].NextUInt());
        }

        [Test]
        public void Streams_AreIndependent()
        {
            var a = new Rng(1234UL);
            var b = new Rng(1234UL);

            // a에서만 Combat 스트림을 많이 소비해도 AI 스트림은 영향을 받지 않아야 한다.
            for (int i = 0; i < 500; i++) a[RngStream.Combat].NextUInt();

            for (int i = 0; i < 100; i++)
                Assert.AreEqual(b[RngStream.AI].NextUInt(), a[RngStream.AI].NextUInt());

            Assert.AreNotEqual(new Rng(1UL)[RngStream.AI].NextUInt(), new Rng(1UL)[RngStream.Social].NextUInt());
        }

        [Test]
        public void NextInt_StaysInBounds()
        {
            var rng = new Pcg32(7UL, 1UL);
            for (int i = 0; i < 10000; i++)
            {
                int v = rng.Range(-3, 5);
                Assert.That(v, Is.InRange(-3, 4));
            }
        }

        [Test]
        public void Snapshot_RestoresSequence()
        {
            var rng = new Pcg32(99UL, 3UL);
            for (int i = 0; i < 10; i++) rng.NextUInt();

            var (state, inc) = rng.Snapshot;
            var restored = Pcg32.FromSnapshot(state, inc);
            for (int i = 0; i < 100; i++)
                Assert.AreEqual(rng.NextUInt(), restored.NextUInt());
        }
    }
}
