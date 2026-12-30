using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Физика одной связной группы. Гексы хранятся как данные, участки поверхности разделяют один Rigidbody2D.</summary>
    [RequireComponent(typeof(Rigidbody2D))]
    public sealed class Asteroid : MonoBehaviour
    {
        private const float CellInertia = 0.1f;
        private const float MeshUpdateInterval = 0.11f;
        private const float LargeMeshUpdateInterval = 0.20f;
        private double _mass, _weightedX, _weightedY, _moment;
        private bool _meshDirty;
        private float _nextMeshUpdate;
        private Vector2 _distantVelocity;
        private float _distantSpin;
        internal Dictionary<(int q, int r), RockCell> Cells = new();
        internal Dictionary<(int q, int r), RockCell> Slots = new();
        internal HashSet<(int q, int r)> Excavated = new();
        internal HashSet<(int q, int r)> Caves = new();
        internal ChunkConnectivity Connectivity;
        internal OreField Field;
        internal int BodyId;
        internal IEnumerator<int> Reading;
        internal RunArchive.Body PackedGeology { get; set; }
        internal AsteroidSurvey Survey { get; set; }
        internal AsteroidGeometry Geometry { get; set; }
        internal HexLayout Layout { get; set; }
        internal float CellScale => Layout.Scale;
        internal Vector2 Low { get; private set; } = Vector2.positiveInfinity;
        internal Vector2 High { get; private set; } = Vector2.negativeInfinity;

        internal void Add(RockCell cell)
        {
            Low = Vector2.Min(Low, cell.Center - Vector2.one * cell.Diameter);
            High = Vector2.Max(High, cell.Center + Vector2.one * cell.Diameter);
            Cells.Add(cell.Key, cell);
            Slots.Add(cell.Key, cell);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots) Slots.Add(key, cell);
            cell.Owner = this;
        }

        internal void AssignSlot(RockCell cell, (int q, int r) key)
        {
            Slots.Add(key, cell);
            (cell.ExtraSlots ??= new()).Add(key);
        }

        internal void Remove(RockCell cell)
        {
            Connectivity?.Remove(cell.Key);
            Cells.Remove(cell.Key);
            Slots.Remove(cell.Key);
            if (cell.ExtraSlots != null)
                foreach (var key in cell.ExtraSlots)
                {
                    Connectivity?.Remove(key);
                    Slots.Remove(key);
                }
        }

        // Transform сглажен для показа и отстаёт от физики до одного шага. Точки лучей и контактов переводим через Rigidbody2D.
        internal Vector2 WorldCenter(RockCell cell) => Body.GetRelativePoint(cell.Center);
        internal Vector2 Horizon(Vector2 contact, Vector2 outward, float span)
        {
            if (Geometry == null) return outward;
            Vector2 normal = Geometry.Horizon(Body.GetPoint(contact), Body.GetVector(outward), span);
            return Body.GetRelativeVector(normal);
        }

        /// <summary>Возвращает верх для старателя: перпендикуляр к линии между соседними гексами у точки опоры.</summary>
        /// <param name="contact">Точка опоры в мире.</param>
        /// <param name="outward">Результат, если рядом с точкой нет поверхности.</param>
        internal Vector2 FootingUp(Vector2 contact, Vector2 outward) =>
            Body.GetRelativeVector(SurfaceLine.Up(Layout, Slots, Body.GetPoint(contact), Body.GetVector(outward)));

        internal int CampaignSite { get; set; }
        internal CelestialKind Kind { get; set; }
        internal bool IsDebris { get; set; }
        /// <summary>Код породы, если тело целиком состоит из одной руды. У остальных тел ноль.</summary>
        internal int LumpCode { get; set; }
        internal bool HasTunnels { get; set; }
        internal bool IsFragment { get; set; }
        internal bool IsContractSample { get; set; }
        internal int Profile { get; set; }
        internal string DisplayName { get; set; }
        public Rigidbody2D Body { get; private set; }
        internal bool ImageOnly { get; private set; }
        internal bool KeepPhysics = true;
        /// <summary>Тело застряло в другом и временно считается без непрерывного столкновения.</summary>
        internal bool Interlocked { get; set; }
        /// <summary>Физический контур создан заново, поэтому контактов с соседями ещё нет.</summary>
        internal bool ContourChanged { get; set; }
        private Vector2 _imageCenter;
        private float _imageAngle, _imageTime;

        internal void SetImageOnly(bool value)
        {
            if (value == ImageOnly) return;
            if (value)
            {
                _distantVelocity = Body.linearVelocity;
                _distantSpin = Body.angularVelocity;
                _imageCenter = Body.worldCenterOfMass;
                _imageAngle = Body.rotation;
                _imageTime = Time.fixedTime;
                Body.simulated = false;
            }
            else
            {
                MoveImage(Time.fixedTime);
                Body.simulated = true;
                ContourChanged = true;
                Body.linearVelocity = _distantVelocity;
                Body.angularVelocity = _distantSpin;
            }
            ImageOnly = value;
        }

        private void MoveImage(float time)
        {
            float elapsed = time - _imageTime;
            float angle = _imageAngle + elapsed * _distantSpin;
            Quaternion rotation = Quaternion.Euler(0, 0, angle);
            Vector2 position = _imageCenter + elapsed * _distantVelocity - (Vector2)(rotation * Body.centerOfMass);
            Body.position = position;
            Body.rotation = angle;
            transform.SetPositionAndRotation(position, rotation);
        }

        internal Vector2 DriftVelocity => gameObject.activeSelf && !ImageOnly ? Body.linearVelocity : _distantVelocity;
        internal float DormantSince { get; private set; }
        internal float DriftSpin => gameObject.activeSelf && !ImageOnly ? Body.angularVelocity : _distantSpin;
        public int Value { get; private set; }
        public int OreCount { get; private set; }
        public float Radius { get; private set; }
        internal float Area { get; private set; }
        internal float RenderRadius { get; private set; }

        internal Vector2 DormantPosition(float now) => (Vector2)transform.position + _distantVelocity * Mathf.Max(0, now - DormantSince);
        internal float DormantRotation(float now) => Mathf.Repeat(transform.eulerAngles.z + _distantSpin * Mathf.Max(0, now - DormantSince), 360f);

        private void Awake()
        {
            Body = GetComponent<Rigidbody2D>();
            Body.gravityScale = 0;
            Body.linearDamping = 0;
            Body.angularDamping = 0.025f;
            Body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            // Корабль и камера движутся плавно между шагами физики. Без сглаживания астероид дрожит относительно них.
            Body.interpolation = RigidbodyInterpolation2D.Interpolate;
        }

        internal void SetFieldActive(bool active)
        {
            if (gameObject.activeSelf == active) return;
            if (!active)
            {
                SetImageOnly(false);
                _distantVelocity = Body.linearVelocity;
                _distantSpin = Body.angularVelocity;
                DormantSince = Time.time;
                gameObject.SetActive(false);
                return;
            }

            // При выключении Rigidbody2D может потерять свою скорость. Возвращаем движение из данных поля.
            gameObject.SetActive(true);
            ContourChanged = true;
            Body.linearVelocity = _distantVelocity;
            Body.angularVelocity = _distantSpin;
        }

        internal void CaptureStatistics(RunArchive.Body stored)
        {
            stored.mass = (float)_mass;
            stored.massCenter = WeightedCenter();
            stored.inertia = InertiaAt(stored.massCenter);
            stored.radius = Radius;
            stored.renderRadius = RenderRadius;
            stored.area = Area;
            stored.oreUnits = OreCount;
            stored.value = Value;
        }

        internal void RestoreStatistics(RunArchive.Body stored, OreField field)
        {
            _backingGap = field.BackingGap;
            _density = field.BodyDensity;
            _mass = stored.mass;
            _weightedX = stored.massCenter.x * _mass;
            _weightedY = stored.massCenter.y * _mass;
            _moment = stored.inertia + _mass * stored.massCenter.sqrMagnitude;
            SetMass();
            Radius = stored.radius;
            RenderRadius = stored.renderRadius;
            Area = stored.area;
            OreCount = stored.oreUnits;
            Value = stored.value;
        }

        internal void ForgetLiveCells()
        {
            Connectivity = null;
            Cells = new Dictionary<(int, int), RockCell>();
            Slots = new Dictionary<(int, int), RockCell>();
            Excavated = new HashSet<(int, int)>();
            Caves = new HashSet<(int, int)>();
        }

        internal void ReleaseDetail()
        {
            Geometry?.Release();
            Geometry = null;
            Survey.Release();
        }

        internal void RebuildDetail(Vector2? localFocus)
        {
            Geometry.Rebuild(this, _backingGap, localFocus);
            SetMass();
        }

        private void LateUpdate()
        {
            // Сглаженные тела показаны с отставанием на шаг физики, изображение держим в том же времени.
            if (ImageOnly) MoveImage(Time.time - Time.fixedDeltaTime);
            if (_meshDirty && Geometry != null && Time.time >= _nextMeshUpdate)
            {
                long started = Field.StartStreamStep();
                RefreshGeometry();
                Field.EndStreamStep(started, true);
            }
            if (Survey.NeedsUpload || Geometry?.HasPending == true) Field.QueueDetail(this);
            Survey.Draw();
        }

        internal bool AdvanceDetail()
        {
            if (Survey.NeedsUpload) Survey.ApplyExcavation();
            else Geometry?.StepSection(_backingGap);
            return Geometry?.HasPending == true;
        }

        private void RefreshGeometry()
        {
            if (!_meshDirty || Geometry == null || Time.time < _nextMeshUpdate) return;
            Geometry.RebuildCuts(this, _backingGap);
            SetMass();
            _meshDirty = false;
            _nextMeshUpdate = Time.time + (Geometry.IsSectioned ? LargeMeshUpdateInterval : MeshUpdateInterval);
        }

        private int _backingGap;
        private float _density = 1f;

        internal void ApplyCut(RockCell cell, float weight)
        {
            _mass -= weight;
            _weightedX -= (double)cell.Center.x * weight;
            _weightedY -= (double)cell.Center.y * weight;
            _moment -= weight * (cell.Center.sqrMagnitude + CellInertia);
            Area -= cell.Area;
            Value -= cell.Material.Value * cell.Yield;
            if (cell.Material.Value > 0) OreCount -= cell.Yield;
            SetMass();
            Geometry?.MarkCut(this, cell, _backingGap);
            _meshDirty = true;
            RefreshGeometry();
        }

        /// <summary>Обновляет тело после раскола, не перестраивая его нетронутую часть.</summary>
        /// <param name="field">Поле с массами пород.</param>
        /// <param name="removed">Выкопанная клетка, которая разделила тело.</param>
        /// <param name="pieces">Обломки с породой, которая ушла из этого тела.</param>
        internal void ApplySplit(OreField field, RockCell removed, List<Asteroid> pieces)
        {
            Recalculate(field);
            Geometry?.RebuildSplit(this, removed, pieces, _backingGap);
            // Замена коллайдеров сбрасывает центр масс и момент инерции.
            SetMass();
        }

        private void SetMass()
        {
            // В сохранении лежит масса по составу. Плотность применяется здесь, поэтому прежние рейсы получают её без пересчёта.
            Vector2 center = WeightedCenter();
            Body.mass = (float)_mass * _density;
            Body.centerOfMass = center;
            Body.inertia = InertiaAt(center) * _density;
        }

        private float InertiaAt(Vector2 center) => Mathf.Max(0.001f, (float)(_moment - _mass * center.sqrMagnitude));

        private Vector2 WeightedCenter() => new((float)(_weightedX / _mass), (float)(_weightedY / _mass));

        private void OnDestroy()
        {
            Reading?.Dispose();
            Survey?.Release();
            Geometry?.Release();
        }

        // Центр и момент считаем по составу и координатам гексов.
        internal void Recalculate(OreField field)
        {
            foreach (int step in Measure(field)) { }
        }

        internal IEnumerable<int> Measure(OreField field)
        {
            int processed = 0;
            // Сохранение может прийтись на середину подсчёта, поэтому поля меняются только в конце.
            double mass = 0, moment = 0, weightedX = 0, weightedY = 0;
            int value = 0, oreCount = 0;
            float area = 0, radius = 0;
            foreach (RockCell cell in Cells.Values)
            {
                if ((++processed & 255) == 0) yield return 0;
                float weight = field.MassOf(cell);
                mass += weight;
                moment += weight * (cell.Center.sqrMagnitude + CellInertia);
                area += cell.Area;
                weightedX += (double)cell.Center.x * weight;
                weightedY += (double)cell.Center.y * weight;
                value += cell.Material.Value * cell.Yield;
                if (cell.Material.Value > 0) oreCount += cell.Yield;
            }

            var center = new Vector2((float)(weightedX / mass), (float)(weightedY / mass));
            foreach (RockCell cell in Cells.Values)
            {
                if ((++processed & 255) == 0) yield return 0;
                Vector2 offset = cell.Center - center;
                radius = Mathf.Max(radius, offset.magnitude + cell.Radius);
            }

            (_mass, _moment, _weightedX, _weightedY) = (mass, moment, weightedX, weightedY);
            (Value, OreCount, Area, Radius) = (value, oreCount, area, radius);
            _backingGap = field.BackingGap;
            _density = field.BodyDensity;
            RenderRadius = Radius + center.magnitude;
            _meshDirty = false;
            _nextMeshUpdate = Time.time + MeshUpdateInterval;
            SetMass();
        }

    }
}
