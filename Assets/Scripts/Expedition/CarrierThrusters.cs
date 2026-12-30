using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Управляет соплами перевозчика по фактической тяге и скорости поворота.</summary>
    [RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
    public sealed class CarrierThrusters : MonoBehaviour
    {
        private const float VisibleThrust = 0.08f;
        private const float ReferenceAcceleration = 3.2f;

        [SerializeField, Tooltip("Группа сопел. Поворачивается вместе с носом корабля.")]
        private Transform _nozzles;

        [SerializeField] private ParticleSystem _rear, _front, _down, _up;
        [SerializeField] private ParticleSystem _noseDown, _noseUp, _tailUp, _tailDown;
        [SerializeField] private ParticleSystem _rearBoost, _frontBoost;

        private ParticleSystem[] _systems;
        private float[] _rates;
        private bool[] _emissionEnabled;
        private Quaternion _nozzleRotation;
        private Rigidbody2D _body;
        private SpriteRenderer _hull;

        private void Awake()
        {
            _body = GetComponent<Rigidbody2D>();
            _hull = GetComponent<SpriteRenderer>();
            _nozzleRotation = _nozzles.localRotation;
            _systems = new[] { _rear, _front, _down, _up, _noseDown, _noseUp, _tailUp, _tailDown, _rearBoost, _frontBoost };
            _rates = new float[_systems.Length];
            _emissionEnabled = new bool[_systems.Length];
            for (int i = 0; i < _systems.Length; i++)
            {
                if (!_systems[i]) continue;
                var emission = _systems[i].emission;
                _rates[i] = emission.rateOverTimeMultiplier;
                _emissionEnabled[i] = emission.enabled;
            }
        }

        private void OnEnable()
        {
            foreach (var system in _systems)
            {
                if (!system) continue;
                var emission = system.emission;
                emission.enabled = false;
                emission.rateOverTimeMultiplier = 0;
                system.Play(false);
            }
        }

        private void OnDisable()
        {
            foreach (var system in _systems)
                if (system) system.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        /// <summary>Включает сопла, которые дают заданное ускорение и поворот.</summary>
        /// <param name="localAcceleration">Ускорение в координатах корпуса, м/с².</param>
        /// <param name="turn">Работа маневровых сопел на поворот от −1 до 1.</param>
        /// <param name="boost">Основные двигатели работают на форсаже.</param>
        /// <param name="heading">Угол носа вокруг вертикальной оси: 0 — вправо, 180 — влево.</param>
        /// <param name="yaw">Струи разворота: положительные у носа, отрицательные у хвоста.</param>
        internal void UpdateThrust(Vector2 localAcceleration, float turn, bool boost, float heading, float yaw)
        {
            float mirror = _hull.flipX ? -1f : 1f;
            _nozzles.localRotation = _nozzleRotation * Quaternion.Euler(0, heading, 0);
            float along = localAcceleration.x * mirror / ReferenceAcceleration;
            float across = localAcceleration.y / ReferenceAcceleration;
            float rotation = turn * mirror;

            Drive(0, boost ? 0 : along);
            Drive(1, boost ? 0 : -along);
            Drive(2, across);
            Drive(3, -across);
            Drive(4, Mathf.Max(rotation, yaw));
            Drive(5, Mathf.Max(-rotation, yaw));
            Drive(6, Mathf.Max(rotation, -yaw));
            Drive(7, Mathf.Max(-rotation, -yaw));
            Drive(8, boost ? along : 0);
            Drive(9, boost ? -along : 0);
        }

        private void Drive(int index, float thrust)
        {
            ParticleSystem system = _systems[index];
            if (!system) return;
            var emission = system.emission;
            bool firing = _emissionEnabled[index] && thrust > VisibleThrust;
            emission.enabled = firing;
            emission.rateOverTimeMultiplier = firing ? _rates[index] * Mathf.Clamp01(thrust) : 0;
            var main = system.main;
            if (main.emitterVelocityMode == ParticleSystemEmitterVelocityMode.Custom)
                main.emitterVelocity = _body.GetPointVelocity(system.transform.position);
        }
    }
}
