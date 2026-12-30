using System;

namespace Hexagonia.Expedition
{
    /// <summary>
    /// Делит добычу блока на удары. Замах копится и между блоками, поэтому первый удар после паузы наносится сразу,
    /// а общая скорость добычи зависит только от времени блока, а не от числа ударов.
    /// </summary>
    public sealed class MiningRhythm
    {
        private const float ShortestSeconds = 0.01f;
        private float _interval = ShortestSeconds;
        private float _swing;

        /// <summary>Сколько ударов нужно текущему блоку. Ноль означает, что блок не выбран.</summary>
        public int Strikes { get; private set; }
        /// <summary>Сколько ударов уже нанесено.</summary>
        public int Landed { get; private set; }
        public bool Finished => Strikes > 0 && Landed >= Strikes;
        /// <summary>Доля нанесённых ударов от нуля до единицы.</summary>
        public float Progress => Strikes == 0 ? 0 : (float)Landed / Strikes;
        /// <summary>Доля работы с учётом текущего замаха. Растёт плавно, подходит для нагрева лазером.</summary>
        public float SmoothProgress => Strikes == 0 ? 0 : Math.Min(1f, (Landed + _swing / _interval) / Strikes);

        /// <summary>Начинает новый блок, сохраняя уже сделанный замах.</summary>
        /// <param name="seconds">Полное время добычи блока.</param>
        /// <param name="period">Желаемый промежуток между ударами в секундах.</param>
        public void Begin(float seconds, float period)
        {
            seconds = Math.Max(ShortestSeconds, seconds);
            Strikes = Math.Max(1, (int)Math.Round(seconds / period));
            Landed = 0;
            _interval = seconds / Strikes;
            _swing = Math.Min(_swing, _interval);
        }

        /// <summary>Продвигает замах и наносит не больше одного удара.</summary>
        /// <returns><c>true</c>, если удар нанесён.</returns>
        public bool Advance(float seconds)
        {
            if (Strikes == 0 || Finished) return false;
            _swing += seconds;
            if (_swing < _interval) return false;
            _swing -= _interval;
            Landed++;
            return true;
        }

        /// <summary>Готовит следующий замах, пока инструмент не касается породы.</summary>
        public void Rest(float seconds) => _swing += seconds;

        /// <summary>Сбрасывает незаконченный блок. Замах сохраняется.</summary>
        public void Stop() => Strikes = Landed = 0;
    }
}
