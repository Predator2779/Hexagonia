using System;

namespace Hexagonia.Expedition
{
    /// <summary>Находит, когда два круга встретятся, если их скорости не изменятся.</summary>
    public static class CollisionCourse
    {
        /// <summary>Возвращает время до касания в секундах. Бесконечность означает, что курсы расходятся.</summary>
        /// <param name="x">Положение препятствия относительно корабля по X, м.</param>
        /// <param name="y">Положение препятствия относительно корабля по Y, м.</param>
        /// <param name="closingX">Скорость корабля относительно препятствия по X, м/с.</param>
        /// <param name="closingY">Скорость корабля относительно препятствия по Y, м/с.</param>
        /// <param name="reach">Сумма радиусов корабля и препятствия, м.</param>
        public static float SecondsToContact(float x, float y, float closingX, float closingY, float reach)
        {
            float gap = x * x + y * y - reach * reach;
            if (gap <= 0) return 0;
            float approach = x * closingX + y * closingY;
            if (approach <= 0) return float.PositiveInfinity;
            float speed = closingX * closingX + closingY * closingY;
            float depth = approach * approach - speed * gap;
            // Меньший корень в этой записи не теряет точность, когда препятствие почти касается корабля.
            return depth < 0 ? float.PositiveInfinity : gap / (approach + (float)Math.Sqrt(depth));
        }
    }
}
