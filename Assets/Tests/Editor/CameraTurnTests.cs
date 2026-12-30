using NUnit.Framework;
using Hexagonia.Expedition;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет люфт и скорость доводки камеры.</summary>
    public sealed class CameraTurnTests
    {
        [Test]
        public void CameraIgnoresPebblesAndCatchesUpWithBigTurns()
        {
            const float slack = 8f, frame = 1f / 60f;
            float pebble = CameraTurn.Step(5f, slack, frame) / 5f, turn = CameraTurn.Step(60f, slack, frame) / 60f;
            Assert.Greater(turn, pebble * 10f);
            Assert.AreEqual(-CameraTurn.Step(40f, slack, frame), CameraTurn.Step(-40f, slack, frame), 0.0001f);
            Assert.LessOrEqual(CameraTurn.Step(90f, slack, 10f), 90f);
        }

        [Test]
        public void CameraTurnDoesNotDependOnFrameRateInsideSlack()
        {
            float smooth = 6f, coarse = 6f;
            for (int i = 0; i < 120; i++) smooth -= CameraTurn.Step(smooth, 8f, 1f / 120f);
            for (int i = 0; i < 30; i++) coarse -= CameraTurn.Step(coarse, 8f, 1f / 30f);
            Assert.AreEqual(smooth, coarse, 0.01f);
        }
    }
}
