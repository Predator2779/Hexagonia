using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Ориентирует старателя относительно ближайшей поверхности и переносит его вместе с ней.</summary>
    internal sealed class ProspectorMotor
    {
        private const float GripGap = 0.12f;
        private const float BootClearance = 0.034f;
        private const float BootDepth = 0.5f;
        private const float BootSpread = 0.5f;
        // Косинусы наибольшего угла между верхом старателя и породой, на которую он встаёт или переходит.
        private const float LandingSlope = 0.42f;
        private const float WalkingSlope = 0.2f;
        private const float LargestLean = 45f;
        private const float WalkSpeed = 1.85f;
        private const float AlignmentSpeed = 105f;
        private const float NormalDamping = 6f;
        private const float HopReturnAcceleration = 7.5f;
        private const float LongJumpAfter = 0.28f;
        private const float DetachSpeed = 1.3f;
        private const float DetachCoast = 1.6f;
        private const float RegripSeconds = 1.6f;
        private const float RegripReach = 0.85f;
        private const float RegripSpeed = 1.5f;
        private bool _gripped;
        private float _regripUntil;
        private Rigidbody2D _hopSupport;
        private Vector2 _hopNormal;
        private float _hopElapsed, _coastAfterJump;
        private bool _shortHop;
        private Vector2 _surfaceUp;
        private Rigidbody2D _lastGround;
        private float _groundAngle;
        internal Vector2 Thrust { get; private set; }
        private readonly Collider2D[] _neighbors = new Collider2D[48];
        private readonly Vector2[] _probes = new Vector2[3];
        private readonly List<Vector2> _footing = new();
        private readonly Rigidbody2D _body;
        private readonly OreField _field;
        private readonly float _radius;
        private readonly ContactFilter2D _filter;
        private float _releaseTime;
        private Vector2 _normal;
        private float _gap;
        private Vector2 _contact;
        private Asteroid _groundRock;
        private Rigidbody2D _ground;

        internal Rigidbody2D Ground => Walking ? _ground : null;
        internal bool IsHopping => _hopSupport;
        /// <summary>Старатель потерял опору и сам возвращается к ближайшей породе.</summary>
        internal bool Regripping => !Walking && Time.fixedTime < _regripUntil;
        internal bool Walking => _ground && _ground.gameObject.activeInHierarchy;

        /// <summary>Под сапогами есть порода, на которую можно встать.</summary>
        internal bool CanLand => !Walking && TryFindFooting(out _, out _, out _, out _);

        private Vector2 BodyUp => Quaternion.Euler(0, 0, _body.rotation) * Vector2.up;

        internal ProspectorMotor(Rigidbody2D body, OreField field)
        {
            _body = body;
            _field = field;
            _radius = body.GetComponent<CircleCollider2D>().radius;
            _filter = new ContactFilter2D();
            _filter.SetLayerMask(field.RockMask);
        }

        internal void Reset()
        {
            _ground = null;
            _groundRock = null;
            _normal = _surfaceUp = Vector2.up;
            _lastGround = null;
            _releaseTime = 0;
            _hopSupport = null;
            _coastAfterJump = 0;
            _gripped = false;
            _regripUntil = 0;
        }

        internal void Move(Vector2 input, bool land, bool boost, float turn,
            float speed, float surfaceTolerance, bool powered = true, bool emergency = false,
            bool jump = false, bool holdJump = false, float jetPower = 1f, bool detach = false)
        {
            if (Walking && jump && powered && !boost)
            {
                _hopSupport = _ground;
                _hopNormal = _ground.transform.InverseTransformDirection(_surfaceUp);
                _hopElapsed = 0;
                _shortHop = false;
                Vector2 tangential = -Vector2.Perpendicular(_surfaceUp) * input.x * WalkSpeed;
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + _surfaceUp * 1.65f + tangential;
                _ground = null;
                _gripped = false;
            }
            if (_hopSupport && !(boost && powered) && ContinueHop(holdJump, turn)) return;
            _hopSupport = null;

            if (Walking && detach)
            {
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + _surfaceUp * DetachSpeed;
                _ground = null;
                _gripped = false;
                _coastAfterJump = DetachCoast;
                _releaseTime = Time.fixedTime + 0.35f;
            }
            if (Walking && (boost && powered || emergency))
            {
                Vector2 direction = (_surfaceUp * Mathf.Max(0.6f, 1f + input.y * 0.45f)
                    - Vector2.Perpendicular(_surfaceUp) * input.x * 0.7f).normalized;
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) + direction * speed;
                _ground = null;
                _gripped = false;
                _releaseTime = Time.fixedTime + 0.3f;
            }

            Rigidbody2D previous = _ground;
            if (boost) _regripUntil = 0;
            if (!boost && Time.fixedTime >= _releaseTime && (land || Walking || Regripping)) FindSupport();
            if (_gripped && !Walking)
            {
                // Опору не отпускали: породу под ногами выкопали или она откололась.
                _gripped = false;
                _regripUntil = Time.fixedTime + RegripSeconds;
            }
            if (Regripping && PullToSurface()) return;
            if (Walking)
            {
                _gripped = true;
                _regripUntil = 0;
                if (_lastGround == _ground)
                    _surfaceUp = Quaternion.Euler(0, 0, Mathf.DeltaAngle(_groundAngle, _ground.rotation)) * _surfaceUp;
                else if (previous != _ground)
                    _surfaceUp = SampleHorizon();

                _groundAngle = _ground.rotation;
                _lastGround = _ground;
                Vector2 target = SampleHorizon();
                float change = Vector2.Angle(_surfaceUp, target);
                if (change > Mathf.Max(1f, surfaceTolerance * 0.2f))
                    _surfaceUp = Vector2.Lerp(_surfaceUp, target, 1 - Mathf.Exp(-NormalDamping * Time.fixedDeltaTime)).normalized;
                float angle = Vector2.SignedAngle(Vector2.up, _surfaceUp);
                _body.MoveRotation(Mathf.MoveTowardsAngle(_body.rotation, angle, AlignmentSpeed * Time.fixedDeltaTime));
                // Сапоги следуют контакту. Направление корпуса задаёт сглаженный горизонт.
                Vector2 tangent = -Vector2.Perpendicular(_normal);
                if (Vector2.Dot(tangent, -Vector2.Perpendicular(_surfaceUp)) < 0) tangent = -tangent;
                float correction = Mathf.Clamp((BootClearance - _gap) * 22f, -1.5f, 1f);
                _body.linearVelocity = _ground.GetPointVelocity(_body.position) +
                    tangent * (WalkSpeed * input.x) + _normal * correction;
                Thrust = Vector2.zero;
                return;
            }

            if (!powered)
            {
                Thrust = Vector2.zero;
                _body.AddForce(_field.GravityAt(_body.position) * _body.mass);
                return;
            }

            if (turn != 0) _body.MoveRotation(_body.rotation + turn);
            Vector2 gravity = _field.GravityAt(_body.position);
            if (_coastAfterJump > 0) _coastAfterJump -= Time.fixedDeltaTime;
            if (_coastAfterJump > 0 && !boost && input.sqrMagnitude < 0.01f)
            {
                _body.AddForce(gravity * _body.mass);
                Thrust = Vector2.zero;
                return;
            }
            Thrust = boost
                ? Accelerate(_body, input, _body.transform.up, gravity, 7.5f * jetPower)
                : Steer(_body, input * speed, gravity, 8f);
        }

        /// <summary>Подтягивает старателя к породе под ногами, пока сапоги снова не коснутся её.</summary>
        /// <returns><c>false</c>, если снизу нет породы.</returns>
        private bool PullToSurface()
        {
            int count = Physics2D.OverlapCircle(_body.position, _radius + RegripReach, _filter, _neighbors);
            float best = float.PositiveInfinity;
            Vector2 offset = Vector2.zero;
            Rigidbody2D support = null;
            Vector2 up = BodyUp;
            Vector2 boots = _body.position - up * (_radius * BootDepth);
            for (int i = 0; i < count; i++) Consider(_neighbors[i], _neighbors[i].ClosestPoint(boots));
            // Ближайшая точка коллайдера может лежать сбоку или сверху, даже если порода есть прямо под ногами.
            var below = Physics2D.Raycast(_body.position, -up, _radius + RegripReach, _field.RockMask);
            if (below) Consider(below.collider, below.point);

            void Consider(Collider2D surface, Vector2 point)
            {
                Vector2 toward = point - _body.position;
                float distance = toward.sqrMagnitude;
                if (!surface.attachedRigidbody || distance >= best || distance < 0.000001f ||
                    !LiesBelow(surface.attachedRigidbody, point, -toward.normalized, up)) return;
                best = distance;
                offset = toward;
                support = surface.attachedRigidbody;
            }
            if (!support)
            {
                _regripUntil = 0;
                return false;
            }
            Vector2 desired = support.GetPointVelocity(_body.position) + offset.normalized * RegripSpeed;
            _body.linearVelocity = Vector2.MoveTowards(_body.linearVelocity, desired, 12f * Time.fixedDeltaTime);
            Thrust = Vector2.zero;
            return true;
        }

        private bool ContinueHop(bool holdJump, float turn)
        {
            if (!_hopSupport.gameObject.activeInHierarchy) return false;
            _hopElapsed += Time.fixedDeltaTime;
            _shortHop |= !holdJump;
            Vector2 up = _hopSupport.transform.TransformDirection(_hopNormal);
            if (!_shortHop && _hopElapsed >= LongJumpAfter)
            {
                _coastAfterJump = 0.85f;
                _releaseTime = Time.fixedTime + 0.22f;
                return false;
            }

            Vector2 relative = _body.linearVelocity - _hopSupport.GetPointVelocity(_body.position);
            if (_shortHop && _hopElapsed >= 0.16f && Vector2.Dot(relative, up) <= 0f)
            {
                FindSupport();
                if (Walking || _hopElapsed > 1.1f) return false;
            }
            float acceleration = _shortHop ? -HopReturnAcceleration : _hopElapsed > 0.08f ? 8f : 0f;
            _body.AddForce(up * (acceleration * _body.mass));
            if (turn != 0) _body.MoveRotation(_body.rotation + turn);
            Thrust = Vector2.zero;
            return true;
        }

        private Vector2 SampleHorizon()
        {
            if (!_groundRock) return _normal;
            float lean = Vector2.SignedAngle(_normal, _groundRock.FootingUp(_contact, _normal));
            // В тупике шириной в один гекс линия заворачивает на стенку, поэтому наклон относительно опоры ограничен.
            return Quaternion.Euler(0, 0, Mathf.Clamp(lean, -LargestLean, LargestLean)) * _normal;
        }

        /// <summary>
        /// Проверяет, что порода лежит под ногами. Одной точки мало: у отвесной стены есть зубцы, повёрнутые вверх,
        /// поэтому учитывается и линия между соседними гексами.
        /// </summary>
        private static bool LiesBelow(Rigidbody2D support, Vector2 point, Vector2 normal, Vector2 up)
        {
            if (Vector2.Dot(up, normal) < LandingSlope) return false;
            return !support.TryGetComponent(out Asteroid rock) || Vector2.Dot(up, rock.FootingUp(point, normal)) >= LandingSlope;
        }

        /// <summary>
        /// Ищет породу от трёх точек у сапог. Коллайдер сообщает одну ближайшую точку, поэтому поиск от центра
        /// старателя находил бы потолок вместо пола.
        /// </summary>
        /// <param name="support">Тело, на которое можно встать.</param>
        /// <param name="nearest">Нормаль ближайшей опоры.</param>
        /// <param name="contact">Точка ближайшей опоры.</param>
        /// <param name="best">Запас до потери контакта, м.</param>
        private bool TryFindFooting(out Rigidbody2D support, out Vector2 nearest, out Vector2 contact, out float best)
        {
            int count = Physics2D.OverlapCircle(_body.position, _radius + GripGap, _filter, _neighbors);
            Vector2 up = Walking ? _normal : BodyUp;
            Vector2 side = Vector2.Perpendicular(up) * (_radius * BootSpread);
            _probes[0] = _body.position - up * (_radius * BootDepth);
            _probes[1] = _probes[0] + side;
            _probes[2] = _probes[0] - side;
            support = null;
            nearest = contact = Vector2.zero;
            best = float.NegativeInfinity;
            _footing.Clear();
            for (int i = 0; i < count * _probes.Length; i++)
            {
                Collider2D surface = _neighbors[i / _probes.Length];
                Vector2 point = surface.ClosestPoint(_probes[i % _probes.Length]);
                _footing.Add(point);
                Vector2 outwards = _body.position - point;
                float distance = outwards.magnitude;
                if (distance < 0.001f || !surface.attachedRigidbody) continue;
                Vector2 normal = outwards / distance;
                float weight = Mathf.Max(0.001f, _radius + GripGap - distance);
                if (weight <= best) continue;
                // Порода сбоку и над головой не должна перехватывать опору.
                if (Walking ? Vector2.Dot(up, normal) < WalkingSlope : !LiesBelow(surface.attachedRigidbody, point, normal, up)) continue;
                best = weight;
                support = surface.attachedRigidbody;
                nearest = normal;
                contact = point;
            }
            return support;
        }

        private void FindSupport()
        {
            if (TryFindFooting(out Rigidbody2D support, out Vector2 nearest, out Vector2 contact, out float best))
                _contact = contact;
            bool landing = support && _ground != support;
            if (_ground != support) _groundRock = support ? support.GetComponent<Asteroid>() : null;
            _ground = support;
            if (!support) return;
            _gap = GripGap - best;

            // Смешиваем нормали соседних граней на швах, чтобы камера не дёргалась на каждом гексе.
            Vector2 sum = Vector2.zero;
            for (int i = 0; i < _footing.Count; i++)
            {
                if (_neighbors[i / _probes.Length].attachedRigidbody != support) continue;
                Vector2 delta = _body.position - _footing[i];
                if (Vector2.Dot(delta.normalized, nearest) < WalkingSlope) continue;
                sum += delta.normalized * Mathf.Max(0.001f, _radius + GripGap - delta.magnitude);
            }
            _normal = sum.normalized;
            if (landing && support.bodyType == RigidbodyType2D.Dynamic)
            {
                Vector2 approach = _body.linearVelocity - support.GetPointVelocity(_body.position);
                float closingSpeed = Mathf.Min(0, Vector2.Dot(approach, _normal));
                float reducedMass = _body.mass * support.mass / (_body.mass + support.mass);
                support.AddForceAtPosition(_normal * (closingSpeed * reducedMass), _body.position, ForceMode2D.Impulse);
            }
        }

        /// <summary>Разгоняет тело с постоянной тягой.</summary>
        /// <param name="body">Тело старателя.</param>
        /// <param name="input">Желаемое направление. При нулевом тяга продолжает текущее движение.</param>
        /// <param name="forward">Направление для старта с места.</param>
        /// <param name="gravity">Притяжение, которое действует вместе с тягой.</param>
        /// <param name="thrust">Ускорение, м/с².</param>
        /// <returns>Ускорение от тяги без притяжения.</returns>
        internal static Vector2 Accelerate(Rigidbody2D body, Vector2 input, Vector2 forward, Vector2 gravity,
            float thrust)
        {
            Vector2 heading = input.sqrMagnitude > 0.01f ? input.normalized :
                body.linearVelocity.sqrMagnitude > 0.09f ? body.linearVelocity.normalized : forward;
            Vector2 acceleration = heading * thrust;
            body.AddForce((acceleration + gravity) * body.mass);
            return acceleration;
        }

        internal static Vector2 Steer(Rigidbody2D body, Vector2 desired, Vector2 gravity, float limit)
        {

            // Тяга ограничена, чтобы удары и масса буксируемого тела влияли на разгон.
            Vector2 acceleration = Vector2.ClampMagnitude((desired - body.linearVelocity) * 3f, limit);
            body.AddForce((acceleration + gravity) * body.mass);
            return acceleration;
        }
    }
}
