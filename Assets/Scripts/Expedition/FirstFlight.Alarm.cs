using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Предупреждает о столкновении, когда корабль летит без пилота, а игрок ходит по палубе.</summary>
    public sealed partial class FirstFlight
    {
        private const float CoursePeriod = 0.25f;
        private const float AlarmHoldSeconds = 0.6f;
        private const float HullReach = 2.45f;
        private const float HeavyWeight = 0.5f;
        private const float FastBeep = 0.3f;
        private const float SlowBeep = 1.1f;
        private const float GlowFade = 4f;

        [SerializeField, Min(1), Tooltip("За сколько секунд до удара включается сигнал, если игрок не за штурвалом")]
        private float _alarmSeconds = 8f;
        private readonly List<CourseThreat> _threats = new();
        private readonly List<RaycastHit2D> _courseHits = new();
        private float _nextCourseCheck, _alarmUntil, _impactAt, _nextBeep, _lastBeep;

        /// <summary>Корабль идёт на столкновение.</summary>
        internal bool ImpactAlarm => Time.time < _alarmUntil;

        /// <summary>Удар повредит корпус.</summary>
        internal bool ImpactDangerous { get; private set; }

        /// <summary>Время до удара, с.</summary>
        internal float ImpactSeconds => Mathf.Max(0, _impactAt - Time.time);

        /// <summary>Место будущего удара.</summary>
        internal Vector2 ImpactPoint { get; private set; }

        // Сигнал включается только на палубе, а гаснет, когда курс стал безопасным. За штурвалом он остаётся без звука.
        private void WatchCourse()
        {
            if (_parking.HoldsShip || !InsideCarrier && !ImpactAlarm)
            {
                _alarmUntil = 0;
                _cabin.Glow(0);
                return;
            }
            if (Time.time >= _nextCourseCheck)
            {
                _nextCourseCheck = Time.time + CoursePeriod;
                if (TryFindImpact(out CourseThreat threat, out bool dangerous)) RaiseAlarm(threat, dangerous);
            }
            if (ImpactAlarm && ImpactDangerous && Time.time >= _nextBeep)
            {
                _lastBeep = Time.time;
                _nextBeep = Time.time + Mathf.Lerp(FastBeep, SlowBeep, ImpactSeconds / _alarmSeconds);
                if (InsideCarrier) _effects.Play(FlightSounds.Cue.Alarm);
            }
            _cabin.Glow(ImpactAlarm && ImpactDangerous ? Mathf.Exp(-GlowFade * (Time.time - _lastBeep)) : 0);
        }

        private void RaiseAlarm(CourseThreat threat, bool dangerous)
        {
            bool worse = !ImpactAlarm || dangerous && !ImpactDangerous;
            _alarmUntil = Time.time + AlarmHoldSeconds;
            _impactAt = Time.time + threat.Seconds;
            ImpactPoint = threat.Point;
            ImpactDangerous = dangerous;
            if (!worse) return;
            _nextBeep = 0;
            // Окно трюма закрывает и палубу, и предупреждение.
            if (dangerous) _port.IsOpen = false;
            else _effects.Play(FlightSounds.Cue.Lock);
        }

        /// <summary>Выбирает ближайший опасный удар, а если таких нет — ближайшее касание тяжёлого тела.</summary>
        private bool TryFindImpact(out CourseThreat nearest, out bool dangerous)
        {
            _threats.Clear();
            _field.CollectThreats(_ship.position, _ship.linearVelocity, HullReach, _alarmSeconds, Tow, _threats);
            AddStation();

            nearest = default;
            dangerous = false;
            bool found = false;
            foreach (CourseThreat threat in _threats)
            {
                float weight = HullImpact.Weight(threat.Mass, _halfImpactMass);
                bool harmful = HullDamage(threat.Speed, weight) >= MinHullDamage;
                if (!harmful && (weight < HeavyWeight || threat.Speed < RestSpeed)) continue;
                if (found && (dangerous && !harmful || dangerous == harmful && threat.Seconds >= nearest.Seconds)) continue;
                (nearest, dangerous, found) = (threat, harmful, true);
            }
            return found;
        }

        private void AddStation()
        {
            Rigidbody2D station = _port.Support;
            Vector2 closing = _ship.linearVelocity - station.linearVelocity;
            float speed = closing.magnitude;
            if (speed < RestSpeed) return;
            var filter = new ContactFilter2D { useTriggers = false };
            filter.SetLayerMask(1 << _port.Platform.gameObject.layer);
            Physics2D.CircleCast(_ship.position, HullReach, closing / speed, filter, _courseHits, speed * _alarmSeconds);
            foreach (RaycastHit2D hit in _courseHits)
            {
                if (hit.rigidbody != station || Vector2.Dot(hit.normal, closing) >= 0) continue;
                _threats.Add(new CourseThreat(hit.distance / speed, speed, station.mass, hit.point));
                return;
            }
        }
    }
}
