using System;

namespace Hexagonia.Expedition
{
    /// <summary>Делит тягу корабля между двигателями: задний самый мощный, передний немного слабее, маневровые самые слабые.</summary>
    public static class ShipEngines
    {
        /// <summary>Доля тяги переднего двигателя от заднего.</summary>
        public const float Front = 0.8f;

        /// <summary>Доля тяги маневровых двигателей от заднего.</summary>
        public const float Side = 0.7f;

        /// <summary>Возвращает наибольшее ускорение вдоль заданного направления, при котором ни один двигатель не перегружен.</summary>
        /// <param name="along">Составляющая единичного направления вдоль носа.</param>
        /// <param name="across">Составляющая единичного направления поперёк корпуса.</param>
        /// <param name="rear">Ускорение от заднего двигателя, м/с².</param>
        /// <param name="mainShare">Доля тяги заднего и переднего двигателей в плоскости полёта. Во время разворота меньше единицы.</param>
        public static float Reach(float along, float across, float rear, float mainShare = 1f)
        {
            float main = rear * mainShare * (along > 0 ? 1f : Front);
            float limit = float.PositiveInfinity;
            if (Math.Abs(along) > 0.001f) limit = main / Math.Abs(along);
            if (Math.Abs(across) > 0.001f) limit = Math.Min(limit, rear * Side / Math.Abs(across));
            return float.IsPositiveInfinity(limit) ? 0 : limit;
        }
    }
}
