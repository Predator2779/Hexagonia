using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>
    /// Считает смещение камеры от ударов. Величины заданы в долях половины высоты экрана,
    /// поэтому тряска одинаково заметна при любом масштабе.
    /// </summary>
    internal sealed class CameraShake
    {
        private const float KickDecay = 15f;
        private const float LargestKick = 0.05f;
        private const float RumbleDecay = 1.1f;
        private const float RumbleReach = 0.05f;
        private const float RumbleFrequency = 17f;
        private Vector2 _kick;
        private float _rumble;

        /// <summary>Коротко толкает камеру в мировом направлении.</summary>
        internal void Kick(Vector2 shift) => _kick = Vector2.ClampMagnitude(_kick + shift, LargestKick);

        /// <summary>Запускает затухающую дрожь. Более слабый толчок не прерывает и не усиливает текущую.</summary>
        /// <param name="strength">Сила от нуля до единицы.</param>
        internal void Rumble(float strength) => _rumble = Mathf.Max(_rumble, Mathf.Clamp01(strength));

        /// <summary>Продвигает затухание и возвращает смещение камеры для этого кадра.</summary>
        internal Vector2 Advance(float seconds)
        {
            _kick *= Mathf.Exp(-KickDecay * seconds);
            _rumble = Mathf.MoveTowards(_rumble, 0, RumbleDecay * seconds);
            if (_rumble == 0) return _kick;
            float time = Time.time * RumbleFrequency;
            var noise = new Vector2(Mathf.PerlinNoise(time, 3.7f) - 0.5f, Mathf.PerlinNoise(8.1f, time) - 0.5f);
            return _kick + noise * (2f * RumbleReach * _rumble * _rumble);
        }
    }
}
