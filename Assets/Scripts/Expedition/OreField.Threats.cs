using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Ожидаемое столкновение корабля.</summary>
    internal readonly struct CourseThreat
    {
        /// <summary>Время до касания, с.</summary>
        internal readonly float Seconds;
        /// <summary>Скорость сближения, м/с.</summary>
        internal readonly float Speed;
        /// <summary>Масса препятствия в тоннах.</summary>
        internal readonly float Mass;
        /// <summary>Место будущего удара на препятствии в его текущем положении.</summary>
        internal readonly Vector2 Point;

        internal CourseThreat(float seconds, float speed, float mass, Vector2 point) =>
            (Seconds, Speed, Mass, Point) = (seconds, speed, mass, point);
    }

    public sealed partial class OreField
    {
        private const float CourseStep = 0.7f;
        private static readonly float[] CourseRays = { 0, -0.47f, 0.47f, -0.94f, 0.94f, -1.4f, 1.4f };
        private readonly HashSet<RunArchive.Body> _onCourse = new();

        /// <summary>
        /// Собирает астероиды, с которыми столкнётся корабль, если не изменит скорость.
        /// Загруженные тела проверяются по клеткам породы, далёкие — по описанному кругу.
        /// </summary>
        /// <param name="origin">Центр корабля.</param>
        /// <param name="velocity">Скорость корабля, м/с.</param>
        /// <param name="reach">Радиус круга, который закрывает корпус при любом повороте, м.</param>
        /// <param name="horizon">На сколько секунд вперёд смотреть.</param>
        /// <param name="tow">Груз на тросе. Он летит вместе с кораблём и угрозой не считается.</param>
        /// <param name="threats">Список, в который добавляются угрозы.</param>
        internal void CollectThreats(Vector2 origin, Vector2 velocity, float reach, float horizon, Asteroid tow,
            List<CourseThreat> threats)
        {
            float now = Time.time;
            foreach (Asteroid rock in _bodies)
            {
                if (rock == tow) continue;
                float angle = rock.gameObject.activeSelf ? rock.Body.rotation : rock.DormantRotation(now);
                Vector2 center = CenterOfMass(PositionOf(rock, now), angle, rock.Body.centerOfMass, origin);
                Vector2 closing = velocity - rock.DriftVelocity;
                float seconds = Contact(center - origin, closing, reach + rock.Radius);
                if (seconds < horizon && rock.PackedGeology == null && rock.Slots.Count > 0)
                    seconds = SurfaceContact(rock, angle, origin - center, closing, reach, seconds, horizon);
                Report(seconds, closing, rock.Body.mass);
            }
            if (_driftIndex == null) return;

            _onCourse.Clear();
            float range = (velocity.magnitude + Mathf.Max(_world.fastSpeed, _world.driftSpeed)) * horizon + reach;
            _driftIndex.Query(origin, range, now, _onCourse);
            foreach (var data in _onCourse)
            {
                Vector2 center = CenterOfMass(StoredPosition(data, now), data.rotation + (now - data.epoch) * data.spin,
                    data.massCenter, origin);
                Vector2 closing = velocity - data.velocity;
                Report(Contact(center - origin, closing, reach + data.radius), closing, data.mass * _bodyDensity);
            }

            void Report(float seconds, Vector2 closing, float mass)
            {
                if (seconds < horizon)
                    threats.Add(new CourseThreat(seconds, closing.magnitude, mass, origin + closing * seconds));
            }
        }

        private static float Contact(Vector2 offset, Vector2 closing, float reach) =>
            CollisionCourse.SecondsToContact(offset.x, offset.y, closing.x, closing.y, reach);

        private Vector2 CenterOfMass(Vector2 position, float angle, Vector2 local, Vector2 origin) =>
            SectorWrap.Nearest(position + (Vector2)(Quaternion.Euler(0, 0, angle) * local), origin, _sectorRadius);

        // Ведём переднюю дугу корпуса сквозь породу. Коллайдеры далёких участков ещё не построены, а клетки уже известны.
        private static float SurfaceContact(Asteroid rock, float angle, Vector2 start, Vector2 closing, float reach,
            float from, float horizon)
        {
            float speed = closing.magnitude;
            if (speed < 0.01f) return float.PositiveInfinity;
            float heading = Mathf.Atan2(closing.y, closing.x);
            Vector2 pivot = rock.Body.centerOfMass;
            float last = Mathf.Min(horizon, from + 2 * (rock.Radius + reach) / speed);
            for (float seconds = from; seconds <= last; seconds += CourseStep / speed)
            {
                Quaternion toRock = Quaternion.Euler(0, 0, -(angle + rock.DriftSpin * seconds));
                Vector2 center = start + closing * seconds;
                foreach (float ray in CourseRays)
                {
                    Vector2 edge = center + reach * new Vector2(Mathf.Cos(heading + ray), Mathf.Sin(heading + ray));
                    if (rock.Slots.ContainsKey(rock.Layout.NearestKey(pivot + (Vector2)(toRock * edge)))) return seconds;
                }
            }
            return float.PositiveInfinity;
        }
    }
}
