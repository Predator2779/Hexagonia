using DG.Tweening;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Плавно сближает корабль с опорой и удерживает его в её локальных координатах.</summary>
    internal sealed class ShipParking
    {
        private const float QuickestLanding = 0.75f;
        private const float LandingTurnRate = 130f;
        private const float LandingTravelRate = 3.2f;
        private const float GroundDepth = 2f;
        // Косинус наибольшего угла между корпусом и общей линией поверхности.
        private const float SteepestBerth = 0.86f;
        private const float LegProbePeriod = 0.5f;
        private const int HullSamples = 35;
        private const int TiltPasses = 3;
        private const float FarBerthPenalty = 0.1f;
        private const float LiftSpeed = 1.2f;
        private const float MaxTouchImpulse = 0.2f;
        private const float MaxLandingSpeed = 3.5f;
        private static readonly float[] HullProbes = { 0, -0.26f, 0.26f, -0.44f, 0.44f };
        private static readonly float[] BerthShifts = { 0, -0.4f, 0.4f, -0.8f, 0.8f, -1.3f, 1.3f, -1.9f, 1.9f, -2.5f, 2.5f };
        private readonly System.Collections.Generic.List<Collider2D> _around = new();
        private readonly float[] _heights = new float[HullSamples];
        private readonly Rigidbody2D _ship;
        private readonly Rigidbody2D _station;
        private readonly CapsuleCollider2D _hull;
        private readonly Vector2 _hullSize;
        private readonly int _surfaceMask;
        private readonly float _hullRadius;
        private readonly float _extraReach;
        private Rigidbody2D _support;
        private Collider2D _ignoredSurface;
        private readonly System.Collections.Generic.List<Collider2D> _ignoredChunks = new();
        private readonly System.Collections.Generic.List<Collider2D> _attached = new();
        private Vector2 _localCenter;
        private Vector2 _startLocal;
        private float _localAngle;
        private float _startAngle;
        private float _elapsed;
        private float _touchImpulse;
        private Vector2 _velocity;
        private Vector2 _approachCenter;
        private Vector2 _approachUp;
        private Vector2 _controlLocal;
        private float _landingSeconds;
        private Vector2 _legs;
        private float _nextLegProbe;

        /// <summary>Поверхность рядом есть, но корабль движется относительно неё слишком быстро.</summary>
        internal bool TooFast { get; private set; }

        internal bool IsParked { get; private set; }
        internal bool IsLanding { get; private set; }
        internal bool HoldsShip => IsParked || IsLanding;
        internal Rigidbody2D Support => _support;
        internal void RestoreParked(Rigidbody2D support, Vector2 center, float rotation)
        {
            Collider2D surface = support.GetComponent<Collider2D>();
            if (!surface) surface = support.GetComponentInChildren<Collider2D>();
            Attach(support, center, rotation, surface);
            IsParked = true;
            IsLanding = false;
        }

        internal bool AtStation => IsParked && _support == _station;
        internal Vector2 Up => Rotate(Vector2.up, _ship.rotation);

        internal ShipParking(Rigidbody2D ship, Rigidbody2D station, int surfaceMask, float extraReach)
        {
            _ship = ship;
            _station = station;
            _surfaceMask = surfaceMask;
            _hull = ship.GetComponent<CapsuleCollider2D>();
            _hullSize = Vector2.Scale(_hull.size, new Vector2(Mathf.Abs(ship.transform.lossyScale.x),
                Mathf.Abs(ship.transform.lossyScale.y)));
            _hullRadius = _hullSize.y * 0.5f;
            _extraReach = extraReach;
        }

        /// <summary>Ищет место посадки: сначала под днищем, затем ближайшую поверхность с любой стороны.</summary>
        /// <param name="facing">Куда смотрит нос: 1 — вправо, −1 — влево.</param>
        /// <param name="hit">Точка поверхности под местом посадки.</param>
        internal bool TryFindSurface(int facing, out RaycastHit2D hit)
        {
            TooFast = false;
            return TryFindBelow(facing, out hit) || TryFindAround(facing, out hit);
        }

        private bool TryFindAround(int facing, out RaycastHit2D hit)
        {
            hit = default;
            var filter = new ContactFilter2D();
            filter.SetLayerMask(_surfaceMask);
            Physics2D.OverlapCircle(_ship.position, _hullRadius + _extraReach, filter, _around);
            float nearest = float.PositiveInfinity;
            Vector2 target = Vector2.zero;
            foreach (Collider2D surface in _around)
            {
                if (!surface.attachedRigidbody) continue;
                Vector2 point = surface.ClosestPoint(_ship.position);
                float distance = (point - _ship.position).sqrMagnitude;
                if (distance >= nearest || distance < 0.0001f) continue;
                nearest = distance;
                target = point;
            }
            if (float.IsPositiveInfinity(nearest)) return false;

            Vector2 toward = (target - _ship.position).normalized;
            hit = Physics2D.Raycast(_ship.position, toward, Mathf.Sqrt(nearest) + 0.1f, _surfaceMask);
            return hit.rigidbody && hit.fraction > 0 && CanTouch(hit) && FindBerth(hit, HorizonAt(hit), facing);
        }

        private Vector2 HorizonAt(RaycastHit2D hit) => hit.rigidbody.TryGetComponent(out Asteroid rock)
            ? rock.Horizon(hit.point, hit.normal, _hullSize.x) : hit.normal;

        private bool CanTouch(RaycastHit2D hit)
        {
            Vector2 relative = _ship.linearVelocity - hit.rigidbody.GetPointVelocity(hit.point);
            bool slow = relative.sqrMagnitude <= MaxLandingSpeed * MaxLandingSpeed;
            TooFast |= !slow;
            return slow;
        }

        private bool TryFindBelow(int facing, out RaycastHit2D hit)
        {
            Vector2 up = Up;
            Vector2 across = -Vector2.Perpendicular(up);
            foreach (float probe in HullProbes)
            {
                Vector2 origin = _ship.position + across * (_hullSize.x * probe);
                hit = Physics2D.Raycast(origin, -up, _hullRadius + _extraReach, _surfaceMask);
                if (!hit.rigidbody || hit.fraction <= 0 || Vector2.Dot(hit.normal, up) < 0.22f) continue;

                Vector2 normal = HorizonAt(hit);
                if (Vector2.Dot(normal, up) < 0.43f || !CanTouch(hit)) continue;
                if (FindBerth(hit, normal, facing)) return true;
            }
            hit = default;
            return false;
        }

        /// <summary>Выбирает место, где обе опоры достают до породы. Если под кораблём такое есть, в сторону не сдвигается.</summary>
        private bool FindBerth(RaycastHit2D surface, Vector2 up, int facing)
        {
            float best = float.PositiveInfinity;
            foreach (float shift in BerthShifts)
            {
                float penalty = Mathf.Abs(shift) * FarBerthPenalty;
                if (penalty >= best || !TryBerth(surface, up, facing, shift, out Vector2 center, out Vector2 tilted, out float gap)) continue;
                if (gap + penalty >= best) continue;
                best = gap + penalty;
                _approachCenter = center;
                _approachUp = tilted;
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>Наклоняет корпус по двум опорам и поднимает его над самым высоким бугром под днищем.</summary>
        /// <param name="gap">Сколько опорам в сумме не хватает до породы, м.</param>
        private bool TryBerth(RaycastHit2D surface, Vector2 up, int facing, float shift, out Vector2 center, out Vector2 tilted, out float gap)
        {
            center = default;
            tilted = up;
            gap = 0;
            Vector2 origin = _ship.position - Vector2.Perpendicular(up) * shift;
            float right = facing > 0 ? LandingGear.FrontReach : LandingGear.RearReach;
            float left = facing > 0 ? LandingGear.RearReach : LandingGear.FrontReach;
            if (!MeasureGround(surface, origin, up, -left, right, out float leftGround, out float rightGround)) return false;
            // Наклон меняет точки под опорами, поэтому уточняется в несколько проходов.
            for (int pass = 0; pass < TiltPasses; pass++)
            {
                Vector2 next = Rotate(tilted, LandingFit.Tilt(leftGround, rightGround, left + right));
                if (Vector2.Dot(next, up) < SteepestBerth) break;
                tilted = next;
                if (!MeasureGround(surface, origin, tilted, -left, right, out leftGround, out rightGround)) return false;
            }

            float belly = LandingFit.Belly(Mathf.Max(_heights), leftGround, rightGround);
            gap = Mathf.Max(0, belly - leftGround - LandingFit.LongestLeg) + Mathf.Max(0, belly - rightGround - LandingFit.LongestLeg);
            Vector2 across = -Vector2.Perpendicular(tilted);
            center = surface.point + across * Vector2.Dot(origin - surface.point, across)
                + tilted * (belly + LandingGear.Belly);
            float angle = Vector2.SignedAngle(Vector2.up, tilted);
            if (Physics2D.OverlapCapsule(center + tilted * (_hullRadius * 0.25f), _hullSize * 0.8f, _hull.direction, angle, _surfaceMask))
                return false;
            var obstruction = Physics2D.Linecast(_ship.position, center, _surfaceMask);
            return !obstruction.rigidbody || obstruction.rigidbody == surface.rigidbody;
        }

        /// <summary>Измеряет высоту поверхности под корпусом и под каждой опорой относительно найденной точки.</summary>
        /// <returns><c>false</c>, если под кораблём оказалось другое тело.</returns>
        private bool MeasureGround(RaycastHit2D surface, Vector2 center, Vector2 up, float left, float right, out float leftGround, out float rightGround)
        {
            leftGround = rightGround = 0;
            Vector2 across = -Vector2.Perpendicular(up);
            Vector2 offset = center - surface.point;
            float top = Mathf.Max(Vector2.Dot(offset, up), _hullRadius + LandingFit.LongestLeg);
            Vector2 origin = surface.point + across * Vector2.Dot(offset, across) + up * top;
            for (int i = 0; i < HullSamples; i++)
            {
                float x = Mathf.Lerp(-0.5f, 0.5f, i / (HullSamples - 1f)) * (_hullSize.x - _hullRadius);
                if (!Ground(x, out _heights[i])) return false;
            }
            return Ground(left, out leftGround) && Ground(right, out rightGround);

            bool Ground(float x, out float height)
            {
                var hit = Physics2D.Raycast(origin + across * x, -up, top + GroundDepth, _surfaceMask);
                height = hit ? top - hit.distance : -GroundDepth;
                return !hit || hit.rigidbody == surface.rigidbody;
            }
        }

        /// <summary>Возвращает длину передней и задней опоры, м. В полёте обе убраны.</summary>
        /// <param name="facing">Куда смотрит нос: 1 — вправо, −1 — влево.</param>
        internal Vector2 LegLengths(int facing)
        {
            if (!HoldsShip) return Vector2.zero;
            if (IsParked && Time.time >= _nextLegProbe)
            {
                // Породу под опорой могли выкопать, поэтому длина время от времени проверяется заново.
                _nextLegProbe = Time.time + LegProbePeriod;
                _legs = new Vector2(ProbeLeg(_ship.position, Up, LandingGear.FrontReach * facing),
                    ProbeLeg(_ship.position, Up, -LandingGear.RearReach * facing));
            }
            return IsLanding && _elapsed < _landingSeconds * 0.35f ? Vector2.zero : _legs;
        }

        private float ProbeLeg(Vector2 center, Vector2 up, float x)
        {
            Vector2 origin = center - Vector2.Perpendicular(up) * x;
            var hit = Physics2D.Raycast(origin, -up, LandingGear.Belly + LandingFit.LongestLeg, _surfaceMask);
            return hit ? LandingFit.Leg(hit.distance, LandingGear.Belly) : LandingFit.LongestLeg;
        }

        /// <summary>Начинает посадку на место, найденное последним поиском.</summary>
        internal void Park(RaycastHit2D surface, int facing)
        {
            var support = surface.rigidbody;
            if (!support) return;
            Vector2 relative = _ship.linearVelocity - support.GetPointVelocity(surface.point);
            float closing = Mathf.Max(0, -Vector2.Dot(relative, _approachUp));
            _touchImpulse = Mathf.Min(MaxTouchImpulse, closing * _ship.mass * 0.05f);
            float angle = Vector2.SignedAngle(Vector2.up, _approachUp);
            float turn = Mathf.Abs(Mathf.DeltaAngle(_ship.rotation, angle));
            _landingSeconds = QuickestLanding + turn / LandingTurnRate +
                Vector2.Distance(_ship.position, _approachCenter) / LandingTravelRate * 0.5f;
            // При большом довороте корабль сначала отходит от породы, чтобы нос её не задел.
            Vector2 control = _approachCenter + _approachUp * (0.9f + 3.5f * Mathf.Sin(Mathf.Min(turn, 90f) * Mathf.Deg2Rad));
            _legs = new Vector2(ProbeLeg(_approachCenter, _approachUp, LandingGear.FrontReach * facing),
                ProbeLeg(_approachCenter, _approachUp, -LandingGear.RearReach * facing));
            Attach(support, _approachCenter, angle, surface.collider);
            _controlLocal = Rotate(control - support.position, -support.rotation);
            _elapsed = 0;
            IsLanding = true;
        }

        internal void ParkAtStation(Vector2 center)
        {
            Attach(_station, center, 0, _station.GetComponentInChildren<Collider2D>());
            IsParked = true;
            _ship.position = center;
            _ship.rotation = 0;
            _ship.transform.SetPositionAndRotation(center, Quaternion.identity);
        }

        private void Attach(Rigidbody2D support, Vector2 center, float rotation, Collider2D surface)
        {
            RestoreContact();
            _nextLegProbe = 0;
            _support = support;
            _localCenter = Rotate(center - support.position, -support.rotation);
            _startLocal = Rotate(_ship.position - support.position, -support.rotation);
            _localAngle = Mathf.DeltaAngle(support.rotation, rotation);
            _startAngle = Mathf.DeltaAngle(support.rotation, _ship.rotation);
            _velocity = support.GetPointVelocity(center);
            _ship.linearVelocity = Vector2.zero;
            _ship.angularVelocity = 0;
            _ship.bodyType = RigidbodyType2D.Kinematic;
            IsParked = IsLanding = false;

            // Управляемый контакт не даёт решателю физики вытолкнуть корабль с опоры в момент фиксации.
            if (support.TryGetComponent<Asteroid>(out var asteroid) && asteroid.Geometry?.IsSectioned == true)
            {
                IgnoreChunks();
                return;
            }
            _ignoredSurface = surface;
            if (_ignoredSurface) Physics2D.IgnoreCollision(_hull, _ignoredSurface);
        }

        private void IgnoreChunks()
        {
            _support.GetComponents(_attached);
            foreach (var chunk in _attached)
            {
                if (!chunk.enabled || Physics2D.GetIgnoreCollision(_hull, chunk)) continue;
                Physics2D.IgnoreCollision(_hull, chunk);
                if (!_ignoredChunks.Contains(chunk)) _ignoredChunks.Add(chunk);
            }
        }

        internal void Follow()
        {
            if (!HoldsShip) return;
            if (!_support || !_support.gameObject.activeInHierarchy)
            {
                Lift(false);
                return;
            }

            if (!_ignoredSurface && _support != _station) IgnoreChunks();
            float phase = 1, tilt = 1;
            if (IsLanding)
            {
                _elapsed += Time.fixedDeltaTime;
                float time = Mathf.Clamp01(_elapsed / _landingSeconds);
                phase = DOVirtual.EasedValue(0f, 1f, time, Ease.InOutSine);
                // Днище доворачивается раньше, чем корабль опускается.
                tilt = Mathf.SmoothStep(0, 1, time / 0.7f);
            }
            Vector2 offset = Vector2.Lerp(Vector2.Lerp(_startLocal, _controlLocal, phase),
                Vector2.Lerp(_controlLocal, _localCenter, phase), phase);
            float angle = _support.rotation + Mathf.LerpAngle(_startAngle, _localAngle, tilt);
            Vector2 next = _support.position + Rotate(offset, _support.rotation);
            _velocity = _support.GetPointVelocity(next);
            _ship.MovePositionAndRotation(next, angle);

            if (!IsLanding || _elapsed < _landingSeconds) return;
            IsLanding = false;
            IsParked = true;
            if (_support.bodyType == RigidbodyType2D.Dynamic)
                _support.AddForce(-Rotate(Vector2.up, angle) * _touchImpulse, ForceMode2D.Impulse);
        }

        internal void Lift(bool launch = true)
        {
            RestoreContact();
            _ship.bodyType = RigidbodyType2D.Dynamic;
            _ship.linearVelocity = _velocity + (launch ? Up * LiftSpeed : Vector2.zero);
            IsParked = IsLanding = false;
            _support = null;
        }

        internal void RestoreContact()
        {
            if (_hull && _ignoredSurface) Physics2D.IgnoreCollision(_hull, _ignoredSurface, false);
            _ignoredSurface = null;
            foreach (var chunk in _ignoredChunks)
                if (chunk && _hull) Physics2D.IgnoreCollision(_hull, chunk, false);
            _ignoredChunks.Clear();
        }

        private static Vector2 Rotate(Vector2 direction, float degrees) =>
            Quaternion.Euler(0, 0, degrees) * direction;
    }
}
