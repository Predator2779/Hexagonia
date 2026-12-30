using System;

namespace Hexagonia.Expedition
{
    /// <summary>
    /// Считает вращение корабля. Короткое нажатие поворачивает корпус, и он сам останавливается.
    /// После долгого нажатия скорость переходит порог, и вращение продолжается по инерции до торможения.
    /// </summary>
    public sealed class HullSpin
    {
        private const float QuickAcceleration = 260f;
        private const float SlowAcceleration = 10f;
        private const float TrimAcceleration = 40f;
        private const float BrakeAcceleration = 90f;
        private const float StopSpeed = 10f;
        private readonly float _turnSpeed, _launchSpeed, _topSpeed;

        /// <summary>Скорость вращения, градусы в секунду. Положительная направлена против часовой стрелки.</summary>
        public float Speed { get; private set; }

        /// <summary>Вращение запущено и не остановится без торможения.</summary>
        public bool Launched { get; private set; }

        /// <summary>Работа маневровых сопел от −1 до 1.</summary>
        public float Jet { get; private set; }

        /// <param name="turnSpeed">Скорость обычного поворота, градусы в секунду.</param>
        /// <param name="launchSpeed">Порог, после которого вращение продолжается само, градусы в секунду.</param>
        /// <param name="topSpeed">Наибольшая скорость вращения, градусы в секунду.</param>
        public HullSpin(float turnSpeed, float launchSpeed, float topSpeed) =>
            (_turnSpeed, _launchSpeed, _topSpeed) = (turnSpeed, launchSpeed, topSpeed);

        /// <summary>Пересчитывает скорость за шаг физики.</summary>
        /// <param name="input">Нажатие поворота: 1 — против часовой стрелки, −1 — по часовой, 0 — нет.</param>
        /// <param name="braking">Игрок держит тормоз.</param>
        /// <param name="seconds">Длительность шага, с.</param>
        public void Advance(int input, bool braking, float seconds)
        {
            if (Launched) Coast(input, braking, seconds);
            else Turn(input, seconds);
        }

        /// <summary>Мгновенно прекращает вращение, например при касании опоры.</summary>
        public void Stop()
        {
            Speed = Jet = 0;
            Launched = false;
        }

        private void Turn(int input, float seconds)
        {
            Jet = input != 0 ? input : -Math.Sign(Speed);
            if (Speed * input < _turnSpeed)
            {
                Speed = Approach(Speed, input * _turnSpeed, QuickAcceleration * seconds);
                return;
            }
            Speed += input * SlowAcceleration * seconds;
            Launched = Math.Abs(Speed) >= _launchSpeed;
        }

        private void Coast(int input, bool braking, float seconds)
        {
            int direction = Math.Sign(Speed);
            if (braking || input == -direction)
            {
                Jet = -direction;
                Speed = Approach(Speed, 0, (braking ? BrakeAcceleration : TrimAcceleration) * seconds);
                if (Math.Abs(Speed) < StopSpeed) Launched = false;
                return;
            }
            Jet = input;
            Speed = Approach(Speed, input == 0 ? Speed : direction * _topSpeed, SlowAcceleration * seconds);
        }

        private static float Approach(float value, float target, float step) =>
            Math.Abs(target - value) <= step ? target : value + Math.Sign(target - value) * step;
    }
}
