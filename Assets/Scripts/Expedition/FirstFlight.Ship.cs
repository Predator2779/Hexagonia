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

        private const float RestSpeed = 1.5f;
        private const float CameraCarrySeconds = 0.7f;
        private const float CameraSpinAcceleration = 90f;

        [SerializeField, Tooltip("Кадры разворота корабля от борта до вида спереди, в один ряд")] private Texture2D _carrierTurn;
        [SerializeField, Min(1), Tooltip("Скорость обычного поворота корабля, градусы в секунду")] private float _shipTurnSpeed = 65f;
        [SerializeField, Min(1), Tooltip("Порог, после которого корабль продолжает вращаться сам, градусы в секунду")] private float _spinLaunchSpeed = 85f;
        [SerializeField, Min(1), Tooltip("Наибольшая скорость вращения корабля, градусы в секунду")] private float _spinTopSpeed = 120f;
        private HullSpin _spin;
        private Vector2 _cameraCarry;
        private float _cameraCarryShare;
        private float _cameraSpin;
        private readonly List<Collider2D> _nearbyRock = new();
        private ShipTurn _shipTurn;
        private LandingGear _gear;
        /// <summary>Направление тяги в осях корпуса: X — вправо, Y — вверх.</summary>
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
            _throttle = new Vector2(Axis(KeyCode.D, KeyCode.A), Axis(KeyCode.W, KeyCode.S));
            _braking = Input.GetKey(KeyCode.Space);
            if (_boost && _throttle == Vector2.zero) _throttle.x = ShipFacing;
            if (Input.GetKeyDown(KeyCode.R) && !_parking.HoldsShip) _shipTurn.TryBegin();

            if (LandPressed && _parking.HoldsShip)
            {
                _seekSurface = false;
                _parking.Lift();
                if (!_flightKeysShown) Notify("WASD · Полёт     Q/E · Поворот     Пробел · Тормоз");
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
                Notify(_parking.TooFast ? "Слишком быстро для посадки. Тормозите пробелом" :
                    _parking.NearSurface ? "Поверните корабль днищем к поверхности: Q/E" : "Подлетите ближе к поверхности");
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

        /// <summary>Корабль стоит на опоре или почти не движется относительно ближайшей породы.</summary>
        private bool ShipAtRest => _parking.HoldsShip ||
            !_spin.Launched && (_ship.linearVelocity - NearbyVelocity()).sqrMagnitude < RestSpeed * RestSpeed;

        /// <summary>Вращает корабль. Запущенное вращение продолжается и без пилота в кресле.</summary>
        private void SpinShip(bool steering)
        {
            if (_parking.HoldsShip)
            {
                _spin.Stop();
                return;
            }
            bool launched = _spin.Launched;
            _spin.Advance(steering ? Mathf.RoundToInt(_turnInput) : 0, steering && _braking, Time.fixedDeltaTime);
            if (!launched && _spin.Launched) Notify("Вращение запущено. Пробел остановит его");
            if (_spin.Speed != 0) _ship.MoveRotation(_ship.rotation + _spin.Speed * Time.fixedDeltaTime);
        }

        /// <summary>Переносит камеру вместе с кораблём, чтобы на палубе и при вращении она не отставала.</summary>
        private void CarryCamera(float seconds)
        {
            float target = _spin.Launched ? _spin.Speed : 0;
            _cameraSpin = Mathf.MoveTowards(_cameraSpin, target, CameraSpinAcceleration * seconds);
            _cameraAngle += _cameraSpin * seconds;

            bool riding = InsideCarrier && !_parking.HoldsShip;
            _cameraCarryShare = Mathf.MoveTowards(_cameraCarryShare, riding ? 1 : 0, seconds / CameraCarrySeconds);
            _cameraCarry = _parking.HoldsShip ? Vector2.zero : _ship.linearVelocity * _cameraCarryShare;
        }

        private void FlyShip()
        {
            float rear = _shipAcceleration * (1f + Contract.Bonus(RecoveryContract.Gear.Drive, 0.35f, 0.085f))
                / (1 + _cable.LoadRatio);
            Vector2 drive = _braking ? Brake(rear * BoostPower) : Thrust(rear * (_boost ? BoostPower : 1f));
            _ship.AddForce((drive + _field.GravityAt(_ship.position, 0.5f)) * _ship.mass);
            _cable.AssistPull(drive);
            if (_braking) _shipEffort = drive.magnitude / rear;
        }

        private Vector2 Thrust(float rear)
        {
            // Пока нос смотрит на игрока, вбок тянут маневровые, затем снова основные двигатели.
            float main = _throttle.x * ShipFacing > 0 ? 1f : ShipEngines.Front;
            float along = _throttle.x * Mathf.Lerp(ShipEngines.Side, main, Mathf.Abs(_shipTurn.Nose));
            Vector2 engines = _ship.transform.TransformDirection(new Vector2(along, _throttle.y * ShipEngines.Side)) * rear;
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
            _carrierThrusters?.UpdateThrust(_carrierThrust, _spin.Jet, _boost || _braking,
                _shipTurn.Heading, _shipTurn.Yaw);
        }
    }
}
