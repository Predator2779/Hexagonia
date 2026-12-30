using NUnit.Framework;
using Hexagonia.Expedition;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет прогноз столкновения при постоянной скорости.</summary>
    public sealed class CollisionCourseTests
    {
        [Test]
        public void HeadOnCourseCountsDistanceBetweenSurfaces() =>
            Assert.AreEqual(5f, CollisionCourse.SecondsToContact(100f, 0, 15f, 0, 25f), 0.001f);

        [Test]
        public void PassingByIsSafeAndGrazingIsNot()
        {
            Assert.IsTrue(float.IsPositiveInfinity(CollisionCourse.SecondsToContact(100f, 26f, 15f, 0, 25f)));
            Assert.Less(CollisionCourse.SecondsToContact(100f, 24f, 15f, 0, 25f), 100f / 15f);
        }

        [Test]
        public void MovingAwayOrStandingStillIsSafe()
        {
            Assert.IsTrue(float.IsPositiveInfinity(CollisionCourse.SecondsToContact(100f, 0, -15f, 0, 25f)));
            Assert.IsTrue(float.IsPositiveInfinity(CollisionCourse.SecondsToContact(100f, 0, 0, 0, 25f)));
        }

        [Test]
        public void OverlappingCirclesTouchAtOnce() =>
            Assert.AreEqual(0, CollisionCourse.SecondsToContact(10f, 0, -1f, 0, 25f));
    }
}
