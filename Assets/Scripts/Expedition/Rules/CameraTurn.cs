using System;

namespace Hexagonia.Expedition
{
    /// <summary>Доводит поворот камеры до цели: малое отклонение почти не замечает, большое догоняет быстро.</summary>
    public static class CameraTurn
    {
        private const float SlowRate = 0.35f;
        private const float FastRate = 6f;
        private const float FullSpeedAngle = 35f;

        /// <summary>Возвращает поворот камеры за кадр.</summary>
        /// <param name="error">Угол от камеры до цели со знаком, градусы.</param>
        /// <param name="slack">Люфт: внутри него камера доводится едва заметно, градусы.</param>
        /// <param name="seconds">Длительность кадра, с.</param>
        public static float Step(float error, float slack, float seconds)
        {
            float share = Math.Max(0, Math.Min(1, (Math.Abs(error) - slack) / Math.Max(1f, FullSpeedAngle - slack)));
            float rate = SlowRate + (FastRate - SlowRate) * share;
            return error * (1f - (float)Math.Exp(-rate * Math.Max(0, seconds)));
        }
    }
}
