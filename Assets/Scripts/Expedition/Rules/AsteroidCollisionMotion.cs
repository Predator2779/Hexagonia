namespace Undergrid.Expedition
{
    /// <summary>Определяет необходимость непрерывного столкновения по скорости сближения двух поверхностей.</summary>
    public static class AsteroidCollisionMotion
    {
        private const float MaxRelativeTravelInPitches = 0.25f;
        private const float MaxRelativeTravel = 0.05f;
        private const float DiscreteEntryRatio = 0.75f;
        private const int InterlockPoints = 24;
        private const float InterlockDepth = 0.1f;
        private const float InterlockExitRatio = 0.5f;

        /// <summary>Меньшее число точек контакта пары не может означать сцепление.</summary>
        public const int MinInterlockPoints = (int)(InterlockPoints * InterlockExitRatio);

        /// <summary>Сравнивает относительное перемещение за шаг с частью ребра меньшего гекса.</summary>
        /// <param name="smallestPitch">Меньший шаг двух сеток в метрах.</param>
        /// <param name="relativeTravel">Верхняя оценка относительного перемещения поверхностей за шаг.</param>
        /// <param name="wasContinuous">Хотя бы одно тело использовало непрерывное столкновение.</param>
        /// <returns>Требуется ли непрерывное обнаружение столкновения пары.</returns>
        public static bool RequiresContinuous(float smallestPitch, float relativeTravel, bool wasContinuous)
        {
            float limit = System.Math.Min(smallestPitch * MaxRelativeTravelInPitches, MaxRelativeTravel);
            if (wasContinuous) limit *= DiscreteEntryRatio;
            return !(relativeTravel < limit);
        }

        /// <summary>Определяет, что два тела уже застряли друг в друге и непрерывное столкновение их не разделит.</summary>
        /// <param name="points">Число точек контакта пары.</param>
        /// <param name="depth">Наибольшая глубина взаимного проникновения в метрах.</param>
        /// <param name="wasInterlocked">Тело уже считалось застрявшим на прошлом шаге.</param>
        /// <returns>Нужно ли перевести пару на дискретное столкновение.</returns>
        public static bool IsInterlocked(int points, float depth, bool wasInterlocked)
        {
            float ratio = wasInterlocked ? InterlockExitRatio : 1f;
            return points >= InterlockPoints * ratio && depth >= InterlockDepth * ratio;
        }
    }
}
