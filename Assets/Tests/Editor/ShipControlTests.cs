using System;
using NUnit.Framework;
using Hexagonia.Expedition;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет тягу двигателей и подбор посадки под рельеф.</summary>
    public sealed class ShipControlTests
    {
        private const float Rear = 6f;

        [Test]
        public void RearEngineIsStrongestAndManoeuvringEnginesAreWeakest()
        {
            float rear = ShipEngines.Reach(1, 0, Rear), front = ShipEngines.Reach(-1, 0, Rear), side = ShipEngines.Reach(0, 1, Rear);
            Assert.AreEqual(Rear, rear, 0.001f);
            Assert.Less(front, rear);
            Assert.Less(side, front);
        }

        [Test]
        public void DiagonalThrustNeverOverloadsAnyEngine()
        {
            for (int degrees = 0; degrees < 360; degrees += 5)
            {
                float along = (float)Math.Cos(degrees * Math.PI / 180), across = (float)Math.Sin(degrees * Math.PI / 180);
                float reach = ShipEngines.Reach(along, across, Rear);
                float main = along > 0 ? Rear : Rear * ShipEngines.Front;
                Assert.LessOrEqual(Math.Abs(along) * reach, main + 0.001f);
                Assert.LessOrEqual(Math.Abs(across) * reach, Rear * ShipEngines.Side + 0.001f);
                Assert.Greater(reach, 0);
            }
        }

        [Test]
        public void MainEnginesDoNotPushInPlaneWhileNoseFacesPlayer()
        {
            Assert.AreEqual(0, ShipEngines.Reach(1, 0, Rear, 0f), 0.001f);
            Assert.AreEqual(Rear * ShipEngines.Side, ShipEngines.Reach(0, 1, Rear, 0f), 0.001f);
        }

        [TestCase(0f, 0f, 0f)]
        [TestCase(0.1f, -0.2f, 0.1f)]
        [TestCase(0.3f, 0.3f, 0f)]
        [TestCase(0.5f, 0f, 0f)]
        public void LandingLeavesNoGapAndKeepsHullAboveGround(float highest, float left, float right)
        {
            float belly = LandingFit.Belly(highest, left, right);
            Assert.Greater(belly, highest);
            Assert.AreEqual(left, belly - LandingFit.Leg(belly, left), 0.001f);
            Assert.AreEqual(right, belly - LandingFit.Leg(belly, right), 0.001f);
        }

        [Test]
        public void HullTiltsTowardsLowerSupportWithinLimit()
        {
            Assert.AreEqual(0, LandingFit.Tilt(0.2f, 0.2f, 2.8f), 0.001f);
            Assert.Greater(LandingFit.Tilt(0f, 0.4f, 2.8f), 0);
            Assert.Less(LandingFit.Tilt(0.4f, 0f, 2.8f), 0);
            Assert.LessOrEqual(LandingFit.Tilt(-5f, 5f, 2.8f), 25f);
        }
    }
}
