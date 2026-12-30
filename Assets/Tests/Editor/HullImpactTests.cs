using NUnit.Framework;
using Undergrid.Expedition;

namespace Undergrid.Tests
{
    /// <summary>Проверяет зависимость урона корпусу от скорости и массы препятствия.</summary>
    public sealed class HullImpactTests
    {
        private const float HalfMass = 60f;

        [Test]
        public void LightDebrisHurtsLessThanHeavyBodyAndStation()
        {
            float pebble = Damage(14f, 6f), rock = Damage(14f, 240f), station = Damage(14f, float.PositiveInfinity);
            Assert.Less(pebble, rock * 0.2f);
            Assert.Less(rock, station);
            Assert.AreEqual(station * 0.5f, Damage(14f, HalfMass), 0.001f);
        }

        [Test]
        public void SafeSpeedAndLimitHoldForAnyMass()
        {
            Assert.AreEqual(0, Damage(6f, float.PositiveInfinity));
            Assert.AreEqual(22f, Damage(100f, float.PositiveInfinity), 0.001f);
            Assert.LessOrEqual(Damage(100f, 1e6f), 22f);
        }

        private static float Damage(float speed, float mass) =>
            HullImpact.Damage(speed, 6f, 0.25f, 22f, HullImpact.Weight(mass, HalfMass));
    }
}
