using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    public sealed partial class FirstFlight
    {
        private const float BoostPower = 1.9f;
        private const float SurfaceNoticeRange = 9f;
        private const float DockProbePeriod = 0.1f;
        private const float SeekSeconds = 1.2f;

        [SerializeField, Tooltip("Кадры разворота корабля от борта до вида спереди, в один ряд")] private Texture2D _carrierTurn;
        private readonly List<Collider2D> _nearbyRock = new();
        private ShipTurn _shipTurn;
        private LandingGear _gear;
        /// <summary>Рычаги тяги: X — вперёд и назад вдоль носа, Y — вверх и вниз относительно корпуса.</summary>
        private Vector2 _throttle;
        private bool _braking;
        private float _shipEffort;
        private float _nextDockProbe;
        private bool _seekSurface;
        private float _seekUntil;
        private bool _flightKeysShown;

        private Vector2 ShipForward => (Vector2)_ship.transform.right * (_shipSprite.flipX ? -1 : 1);

        private static bool LandHeld => Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl) || Input.GetKey(KeyCode.C);
        private static bool LandPressed => Input.GetKeyDown(KeyCode.LeftControl) || Input.GetKeyDown(KeyCode.RightControl) || Input.GetKeyDown(KeyCode.C);

        private void ReadShipControls()
        {
            _throttle = new Vector2(Axis(KeyCode.W, KeyCode.S), Axis(KeyCode.E, KeyCode.Q));
            _turnInput = Axis(KeyCode.A, KeyCode.D);
            _braking = Input.GetKey(KeyCode.Space);
            if (_boost && _throttle == Vector2.zero) _throttle.x = 1;
            if (Input.GetKeyDown(KeyCode.R) && !_parking.HoldsShip) _shipTurn.TryBegin();

            if (LandPressed && _parking.HoldsShip)
            {
                _seekSurface = false;
                _parking.Lift();
                if (!_flightKeysShown) Notify("W/S · Тяга     A/D · Наклон     Q/E · Сдвиг");
                _flightKeysShown = true;
                return;
            }
            ProbeDock();
            if (LandPressed) _seekSurface = true;
            if (!LandHeld && !LandPressed) _seekSurface = false;
            if (!_seekSurface || _parking.HoldsShip || _shipTurn.Active) return;
            if (_canDock)
            {
                _seekSurface = false;
                _parking.Park(_landingSurface, ShipFacing);
            }
            else if (LandPressed)
                Notify(_parking.TooFast ? "Слишком быстро для посадки. Тормозите пробелом" : "Подлетите ближе к поверхности");
        }

        private void ProbeDock()
        {
            if (_parking.HoldsShip)
            {
                _canDock = false;
                return;
            }
            if (Time.time < _nextDockProbe && !LandPressed) return;
            _nextDockProbe = Time.time + DockProbePeriod;
            _canDock = _parking.TryFindSurface(ShipFacing, out _landingSurface) &&
                (!Tow || _landingSurface.rigidbody != Tow.Body);
        }

        private int ShipFacing => _shipSprite.flipX ? -1 : 1;

        /// <summary>Одна клавиша отпускает поверхность или ищет её, пока старатель подлетает.</summary>
        private void ReadMinerGrip()
        {
            if (LandPressed)
            {
                _seekSurface = !Walking;
                _seekUntil = Time.time + SeekSeconds;
                _detach |= Walking;
            }
            if (Walking || !LandHeld && Time.time >= _seekUntil) _seekSurface = false;
            _land = _seekSurface;
        }

        private void FlyShip()
        {
            _shipTurnRate = Mathf.MoveTowards(_shipTurnRate, _turnInput * _turnSpeed,
                Time.fixedDeltaTime * _turnSpeed / _shipTurnTime);
            if (_shipTurnRate != 0) _ship.MoveRotation(_ship.rotation + _shipTurnRate * Time.fixedDeltaTime);

            float rear = _shipAcceleration * (1f + Contract.Bonus(RecoveryContract.Gear.Drive, 0.35f, 0.085f))
                / (1 + _cable.LoadRatio);
            Vector2 drive = _braking ? Brake(rear * BoostPower) : Thrust(rear * (_boost ? BoostPower : 1f));
            _ship.AddForce((drive + _field.GravityAt(_ship.position, 0.5f)) * _ship.mass);
            _cable.AssistPull(drive);
            if (_braking) _shipEffort = drive.magnitude / rear;
        }

        private Vector2 Thrust(float rear)
        {
            float mainShare = Mathf.Abs(_shipTurn.Nose);
            float along = _throttle.x * mainShare * (_throttle.x > 0 ? 1f : ShipEngines.Front);
            Vector2 engines = (ShipForward * along + (Vector2)_ship.transform.up * (_throttle.y * ShipEngines.Side)) * rear;
            // Сопла показывают работу двигателя и на предельной скорости, когда разгона уже нет.
            _carrierThrust = _ship.transform.InverseTransformDirection(engines);
            _shipEffort = _throttle == Vector2.zero ? 0 : _boost ? BoostPower : 1f;

            // Быстрее предела корабль не разгоняется, но и не тормозит сам: лишняя скорость остаётся от форсажа.
            float limit = _boost ? _boostSpeed : _shipSpeed / (1 + 0.6f * _cable.LoadRatio);
            float ceiling = Mathf.Max(limit, _ship.linearVelocity.magnitude);
            Vector2 next = Vector2.ClampMagnitude(_ship.linearVelocity + engines * Time.fixedDeltaTime, ceiling);
            return (next - _ship.linearVelocity) / Time.fixedDeltaTime;
        }

        /// <summary>Гасит скорость относительно ближайшей породы, а вдали от неё — относительно сектора.</summary>
        private Vector2 Brake(float rear)
        {
            Vector2 excess = NearbyVelocity() - _ship.linearVelocity;
            _carrierThrust = Vector2.zero;
            if (excess.sqrMagnitude < 0.0001f) return Vector2.zero;
            Vector2 direction = excess.normalized;
            float reach = ShipEngines.Reach(Vector2.Dot(direction, ShipForward), Vector2.Dot(direction, _ship.transform.up),
                rear, Mathf.Abs(_shipTurn.Nose));
            Vector2 drive = direction * Mathf.Min(reach, excess.magnitude / Time.fixedDeltaTime);
            _carrierThrust = _ship.transform.InverseTransformDirection(drive);
            return drive;
        }

        private Vector2 NearbyVelocity()
        {
            var filter = new ContactFilter2D();
            filter.SetLayerMask(_field.RockMask);
            Physics2D.OverlapCircle(_ship.position, SurfaceNoticeRange, filter, _nearbyRock);
            float nearest = float.PositiveInfinity;
            Vector2 velocity = Vector2.zero;
            foreach (Collider2D rock in _nearbyRock)
            {
                Rigidbody2D body = rock.attachedRigidbody;
                if (!body || Tow && body == Tow.Body) continue;
                Vector2 point = rock.ClosestPoint(_ship.position);
                float distance = (point - _ship.position).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                velocity = body.GetPointVelocity(point);
            }
            return velocity;
        }

        private void DrawShip()
        {
            if (_parking.HoldsShip || !IsPiloting) _shipTurn.Finish();
            _shipTurn.Advance(Time.deltaTime);
            _gear.Draw(_shipTurn.Nose, _parking.LegLengths(ShipFacing), Time.deltaTime);
            _carrierThrusters?.UpdateThrust(_carrierThrust, _shipTurnRate / _turnSpeed, _boost || _braking,
                _shipTurn.Heading, _shipTurn.Yaw);
        }
    }
}
