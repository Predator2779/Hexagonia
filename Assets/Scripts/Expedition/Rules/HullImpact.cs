using System;

namespace Undergrid.Expedition
{
    /// <summary>Считает урон корпусу от скорости удара и массы препятствия.</summary>
    public static class HullImpact
    {
        /// <summary>Возвращает долю полной силы удара: лёгкий обломок отлетает, тяжёлое тело останавливает корабль.</summary>
        /// <param name="mass">Масса препятствия в тоннах. Бесконечность означает неподвижную опору.</param>
        /// <param name="halfMass">Масса, при которой сила удара вдвое меньше полной.</param>
        public static float Weight(float mass, float halfMass) =>
            float.IsPositiveInfinity(mass) ? 1f : Math.Max(0, mass) / (Math.Max(0, mass) + Math.Max(0.001f, halfMass));

        /// <summary>Возвращает урон в процентах корпуса до учёта брони.</summary>
        /// <param name="speed">Скорость сближения, м/с.</param>
        /// <param name="safeSpeed">Скорость, до которой удар безвреден.</param>
        /// <param name="factor">Урон за квадрат скорости выше безопасной.</param>
        /// <param name="limit">Наибольший урон за один удар.</param>
        /// <param name="weight">Доля силы удара из <see cref="Weight"/>.</param>
        public static float Damage(float speed, float safeSpeed, float factor, float limit, float weight)
        {
            float excess = Math.Max(0, speed - safeSpeed);
            return Math.Min(limit, excess * excess * factor) * weight;
        }
    }
}
