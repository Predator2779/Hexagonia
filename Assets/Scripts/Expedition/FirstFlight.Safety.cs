using UnityEngine;

namespace Hexagonia.Expedition
{
    public sealed partial class FirstFlight
    {
        [SerializeField, Min(0), Tooltip("Скорость без повреждений корпуса при ударе, м/с")]
        private float _safeImpactSpeed = 6f;
        [SerializeField, Min(0.1f), Tooltip("Множитель урона за квадрат скорости выше безопасной")]
        private float _impactDamage = 0.25f;
        [SerializeField, Range(1, 100), Tooltip("Наибольший урон корпусу за один удар, %")]
        private float _maxImpactDamage = 22f;
        [SerializeField, Min(1), Tooltip("Масса препятствия, при которой урон вдвое меньше полного, т. Более лёгкие обломки бьют слабее")]
        private float _halfImpactMass = 60f;
        private const float ImpactGraceSeconds = 0.75f;
        private const float MinHullDamage = 0.5f;
        private float _nextHullImpact;
        private bool _shipLost;
        internal float Hull { get; private set; } = 100;

        private void OnShipImpact(ShipImpact impact)
        {
            if (!_running || _parking.HoldsShip || _shipLost) return;
            float weight = HullImpact.Weight(impact.ObstacleMass, _halfImpactMass);
            if (Cargo.OnBoard) _effects.ShipImpact(impact, weight, impact.Speed / _boostSpeed);
            if (Time.fixedTime < _nextHullImpact) return;
            float damage = HullDamage(impact.Speed, weight);
            if (damage < MinHullDamage) return;
            _nextHullImpact = Time.fixedTime + ImpactGraceSeconds;
            _spin.Stop();
            Hull = Mathf.Max(0, Hull - damage);
            _shipLost = Hull <= 0;
            if (!_shipLost && damage >= 2f)
                Notify($"Удар по корпусу · −{damage:0}%");
        }

        private float HullDamage(float speed, float weight) =>
            HullImpact.Damage(speed, _safeImpactSpeed, _impactDamage, _maxImpactDamage, weight) *
            (1f - Contract.Bonus(RecoveryContract.Gear.Armor, 0.30f, 0.035f));

        private void RecoverShip()
        {
            _shipLost = false;
            _cable.Release();
            _port.IsOpen = false;
            if (InsideStation) _port.Exit();
            _climbing = false;
            _cabin.Close();
            _miner.simulated = false;
            _motor.Reset();
            _parking.ParkAtStation(_port.Dock);
            Cargo.LoseFlightCargo();
            ReturnLostSource();
            Cargo.EnterShip();
            Fuel = Hull = _oxygen = 100;
            SitAtHelm();
            _cameraVelocity = Vector2.zero;
            _camera.transform.position = new Vector3(_ship.position.x, _ship.position.y, -10);
            _cameraAngle = _ship.rotation;
            Notify("Аварийный возврат. Груз ранца и трюма потерян");
            QueueSave();
        }

        private void ReceiveLooseCargo()
        {
            var bodies = _field.ActiveBodies;
            for (int i = bodies.Count - 1; i >= 0; i--)
            {
                Asteroid body = bodies[i];
                if (body != Tow && (!_parking.HoldsShip || _parking.Support != body.Body) &&
                    !body.IsContractSample && InRecoveryBay(body))
                    StoreFragment(body);
            }
        }
    }
}
