using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, что деление на удары не меняет скорость добычи.</summary>
    public sealed class MiningRhythmTests
    {
        private const float Frame = 1f / 64f;

        [TestCase(0.36f, 3)]
        [TestCase(0.12f, 10)]
        public void ContinuousDiggingTakesBlockTimeForAnyTool(float period, int strikes)
        {
            const float blockSeconds = 1.25f;
            const int blocks = 8;
            var rhythm = new MiningRhythm();
            int frames = 0;
            for (int block = 0; block < blocks; block++)
            {
                rhythm.Begin(blockSeconds, period);
                Assert.AreEqual(strikes, rhythm.Strikes);
                int landed = 0;
                while (!rhythm.Finished)
                {
                    if (rhythm.Advance(Frame)) landed++;
                    frames++;
                }
                Assert.AreEqual(strikes, landed);
            }
            Assert.AreEqual(blockSeconds * blocks, frames * Frame, 2 * Frame);
        }

        [Test]
        public void RestedToolStrikesAtOnceButGivesOnlyOneStrike()
        {
            var rhythm = new MiningRhythm();
            rhythm.Rest(60f);
            rhythm.Begin(1.2f, 0.4f);
            Assert.IsTrue(rhythm.Advance(Frame));
            Assert.IsFalse(rhythm.Advance(Frame));
            Assert.AreEqual(1, rhythm.Landed);
        }

        [Test]
        public void ChangingTargetLosesStrikesAndCannotSpeedUpDigging()
        {
            var rhythm = new MiningRhythm();
            int strikes = 0;
            const int frames = 640;
            for (int i = 0; i < frames; i++)
            {
                if (i % 5 == 0)
                {
                    rhythm.Stop();
                    Assert.AreEqual(0, rhythm.Progress);
                    rhythm.Begin(1.2f, 0.4f);
                }
                if (rhythm.Advance(Frame)) strikes++;
            }
            Assert.LessOrEqual(strikes, frames * Frame / 0.4f);
        }
    }
}
