using NUnit.Framework;
using Hexagonia.Expedition;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет поворот корабля, запуск вращения и его торможение.</summary>
    public sealed class HullSpinTests
    {
        private const float Step = 0.02f;
        private HullSpin _spin;

        [SetUp]
        public void SetUp() => _spin = new HullSpin(65f, 85f, 120f);

        [Test]
        public void QuarterTurnStopsByItself()
        {
            float turned = 0;
            while (turned < 90f) turned += Hold(1, Step);
            Assert.IsFalse(_spin.Launched);
            Hold(0, 0.5f);
            Assert.AreEqual(0, _spin.Speed);
        }

        [Test]
        public void LongHoldLaunchesSpinThatKeepsGoing()
        {
            Hold(-1, 3f);
            Assert.IsTrue(_spin.Launched);
            float speed = _spin.Speed;
            Hold(0, 60f);
            Assert.Less(speed, -85f);
            Assert.AreEqual(speed, _spin.Speed, 0.001f);
        }

        [Test]
        public void BrakeStopsSpinAndShortBrakeOnlySlowsIt()
        {
            Hold(1, 3f);
            Hold(0, 0.4f, true);
            Assert.IsTrue(_spin.Launched);
            Assert.That(_spin.Speed, Is.InRange(30f, 70f));
            Hold(0, 2f, true);
            Assert.IsFalse(_spin.Launched);
            Assert.AreEqual(0, _spin.Speed);
        }

        [Test]
        public void OppositeKeyTrimsSpin()
        {
            Hold(1, 3f);
            Hold(-1, 1f);
            Assert.IsTrue(_spin.Launched);
            float slow = _spin.Speed;
            Hold(0, 5f);
            Assert.That(slow, Is.InRange(30f, 65f));
            Assert.AreEqual(slow, _spin.Speed, 0.001f);
        }

        [Test]
        public void SpinNeverExceedsTopSpeed()
        {
            Hold(1, 60f);
            Assert.AreEqual(120f, _spin.Speed, 0.001f);
        }

        private float Hold(int input, float seconds, bool braking = false)
        {
            float turned = 0;
            for (int i = 0; i < (int)(seconds / Step + 0.5f); i++)
            {
                _spin.Advance(input, braking, Step);
                turned += _spin.Speed * Step;
            }
            return turned;
        }
    }
}
