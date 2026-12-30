using System;

namespace Hexagonia.Expedition
{
    /// <summary>Подбирает наклон корпуса и длину двух опор под рельеф.</summary>
    public static class LandingFit
    {
        /// <summary>Наибольшая длина выдвинутой опоры, м.</summary>
        public const float LongestLeg = 0.75f;

        /// <summary>Длина опоры на ровной площадке, м.</summary>
        public const float UsualLeg = 0.34f;
        private const float Clearance = 0.06f;
        private const float SteepestTilt = 25f;

        /// <summary>Возвращает наклон корпуса по двум точкам опоры, градусы.</summary>
        /// <param name="left">Высота поверхности под левой опорой, м.</param>
        /// <param name="right">Высота поверхности под правой опорой, м.</param>
        /// <param name="span">Расстояние между опорами, м.</param>
        public static float Tilt(float left, float right, float span)
        {
            float angle = (float)(Math.Atan2(right - left, span) * 180 / Math.PI);
            return Math.Max(-SteepestTilt, Math.Min(SteepestTilt, angle));
        }

        /// <summary>Возвращает высоту днища: корпус не задевает бугры, а опоры по возможности достают до породы.</summary>
        /// <param name="highest">Самая высокая точка поверхности под корпусом, м.</param>
        /// <param name="left">Высота поверхности под левой опорой, м.</param>
        /// <param name="right">Высота поверхности под правой опорой, м.</param>
        public static float Belly(float highest, float left, float right)
        {
            float comfortable = Math.Min((left + right) * 0.5f + UsualLeg, Math.Min(left, right) + LongestLeg);
            return Math.Max(highest + Clearance, comfortable);
        }

        /// <summary>Возвращает длину опоры от днища до поверхности, м.</summary>
        public static float Leg(float belly, float ground) => Math.Max(0, Math.Min(LongestLeg, belly - ground));
    }
}
