using System.Collections.Generic;
using Grid;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Свободный кусок руды, который дрейфует в космосе и ждёт, пока его подберут.</summary>
    internal readonly struct FreeOre
    {
        internal readonly CargoKind Kind;
        internal readonly int Units;
        internal readonly Vector2 Position, Velocity;

        internal FreeOre(CargoKind kind, int units, Vector2 position, Vector2 velocity) =>
            (Kind, Units, Position, Velocity) = (kind, units, position, velocity);
    }

    public sealed partial class OreField
    {
        private const float FindArea = 10000f;
        private const float LumpPitch = 0.5f;
        private const float LumpShade = 0.72f;
        private const int FindTrials = 18;

        [SerializeField, Range(0, 10), Tooltip("Сколько находок свободной руды приходится в среднем на участок 100 × 100 м")]
        private float _findDensity = 2f;
        [SerializeField, Range(0, 1), Tooltip("Доля скоплений среди находок. Остальные находки одиночные")]
        private float _findClusterShare = 0.35f;

        /// <summary>Тела, которые уже размещены в строящемся районе.</summary>
        private readonly List<(Vector2 point, float extent)> _placements = new();
        private readonly Queue<FreeOre> _freeOre = new();

        /// <summary>Отдаёт следующий свободный кусок из недавно открытых районов.</summary>
        internal bool TryTakeFreeOre(out FreeOre ore) => _freeOre.TryDequeue(out ore);

        // Находки ставятся вместе с отметкой о готовности района, поэтому после загрузки не появляются второй раз.
        private void PlaceFinds(int region)
        {
            var random = new System.Random(unchecked(_seed * 7919 ^ region * 19349663));
            Vector2 low = RegionMin(region % _regionsPerAxis, region / _regionsPerAxis);
            int count = Mathf.FloorToInt(_findDensity * _regionSize * _regionSize / FindArea + Range(random, 0, 1));
            for (int i = 0; i < count; i++)
            {
                bool cluster = random.NextDouble() < _findClusterShare;
                float extent = cluster ? DriftingFinds.ClusterRadius : DriftingFinds.SingleRadius;
                for (int trial = 0; trial < FindTrials; trial++)
                {
                    Vector2 center = low + new Vector2(Range(random, extent, _regionSize - extent), Range(random, extent, _regionSize - extent));
                    if (!SpaceAvailable(center, extent, _placements)) continue;
                    _placements.Add((center, extent));
                    PlaceFind(random, center, cluster);
                    break;
                }
            }
        }

        private void PlaceFind(System.Random random, Vector2 center, bool cluster)
        {
            ElementDefinition material = MaterialAt(DriftingFinds.PickOre(random));
            // Части скопления летят вместе, иначе оно рассеется раньше, чем его найдут.
            Vector2 drift = Direction(Range(random, 0, Mathf.PI * 2f)) * (_world.driftSpeed * Range(random, 0.4f, 1.3f));
            foreach (DriftingFinds.Piece piece in DriftingFinds.Compose(random, cluster))
            {
                Vector2 point = SectorWrap.Nearest(center + new Vector2(piece.X, piece.Y), _observer, _sectorRadius);
                if (piece.Cells == 0) _freeOre.Enqueue(new FreeOre(CargoType(material), piece.Units, point, drift));
                else PlaceLump(random, point, drift, material, piece.Cells);
            }
        }

        private void PlaceLump(System.Random random, Vector2 point, Vector2 drift, ElementDefinition material, int cells)
        {
            Asteroid lump = CreateBody(point, Quaternion.Euler(0, 0, Range(random, 0, 360)), 0, new HexLayout(LumpPitch));
            lump.IsDebris = true;
            lump.LumpCode = MaterialCode(material);
            ApplyAppearance(lump);
            AddCell(lump, 0, 0, material);
            if (cells > 1) AddCell(lump, 1, 0, material);
            if (cells > 2) AddCell(lump, 0, 1, material);
            lump.Recalculate(this);
            _simulation.Remove(lump);
            lump.Body.linearVelocity = drift;
            lump.Body.angularVelocity = Range(random, -_world.spinSpeed, _world.spinSpeed) * 4;
            lump.SetFieldActive(false);
        }
    }
}
