using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class FirstFlight
    {
        private const float SoftBlockSeconds = 0.7f;
        private const float HardBlockSeconds = 3f;

        [SerializeField, Min(0.05f), Tooltip("Промежуток между ударами лопаты по мягкой породе, с. На общее время добычи не влияет")]
        private float _pickPeriod = 0.26f;
        [SerializeField, Min(0.05f), Tooltip("Промежуток между ударами лопаты по твёрдой породе, с. Чем дольше копается блок, тем реже и тяжелее удары")]
        private float _hardPickPeriod = 0.42f;
        [SerializeField, Min(0.05f), Tooltip("Промежуток между ударами бура, с. На общее время добычи не влияет")]
        private float _drillPeriod = 0.12f;
        [SerializeField, Min(0.05f), Tooltip("Промежуток между импульсами лазера, с. На общее время добычи не влияет")]
        private float _cutterPeriod = 0.1f;
        [SerializeField, Min(0), Tooltip("Сколько расколотый блок держится белым перед тем, как рассыпаться, с")]
        private float _breakDelay = 0.05f;
        [SerializeField, Min(0), Tooltip("Задержка между соседними блоками, которые лопаются от лазера, с")]
        private float _chainDelay = 0.07f;

        private readonly MiningRhythm _rhythm = new();
        /// <summary>Расколотые блоки, которые ещё не рассыпались, и время их разрушения.</summary>
        private readonly List<(RockCell cell, float time)> _cracked = new();
        private RockCell _target;
        private RockCell _aimCell;
        private Vector2 _toolContact;

        private float StrikePeriod(float blockSeconds) => _tool switch
        {
            MiningTool.Drill => _drillPeriod,
            MiningTool.Cutter => _cutterPeriod,
            _ => Mathf.Lerp(_pickPeriod, _hardPickPeriod, Mathf.InverseLerp(SoftBlockSeconds, HardBlockSeconds, blockSeconds))
        };

        private void Mine(RockCell cell, float seconds)
        {
            if (cell != _target) CancelDig();
            if (cell == null || !cell.Active || IsCracked(cell))
            {
                _rhythm.Rest(seconds);
                return;
            }
            if (cell.Owner.IsContractSample)
            {
                Notify("К-17 нужен целиком. Используйте трос");
                return;
            }

            string blocked = MissingMiningSkill(cell);
            if (blocked != null)
            {
                Notify(blocked);
                return;
            }

            if (_target == null)
            {
                _target = cell;
                float blockSeconds = cell.MiningSeconds / ToolSpeed(cell);
                _rhythm.Begin(blockSeconds, StrikePeriod(blockSeconds));
            }
            bool struck = _rhythm.Advance(seconds);
            Progress = _tool == MiningTool.Cutter ? _rhythm.SmoothProgress : _rhythm.Progress;
            if (!struck) return;

            Vector2 contact = _aimCell == cell ? _toolContact : cell.Owner.WorldCenter(cell);
            _effects.Strike(cell, contact, _miner.position, _field.OreTint(cell.Material), _tool, _rhythm.Progress);
            _pose.Recoil(_miner.transform.InverseTransformDirection(_miner.position - contact), _tool);
            if (!_rhythm.Finished) return;
            Crack(cell);
            CancelDig();
        }

        /// <summary>Назначает разрушение блока. Лазер раскалывает и соседей, они лопаются друг за другом.</summary>
        private void Crack(RockCell cell)
        {
            float time = Time.time + _breakDelay;
            _cracked.Add((cell, time));
            if (_tool != MiningTool.Cutter) return;
            foreach (RockCell extra in CutterTargets(cell))
                if (extra != null && extra.Active && !IsCracked(extra) && MissingMiningSkill(extra) == null)
                    _cracked.Add((extra, time += _chainDelay));
        }

        private bool IsCracked(RockCell cell)
        {
            foreach (var entry in _cracked)
                if (entry.cell == cell) return true;
            return false;
        }

        private void BreakCracked()
        {
            for (int i = 0; i < _cracked.Count;)
            {
                var (cell, time) = _cracked[i];
                if (Time.time < time)
                {
                    i++;
                    continue;
                }
                _cracked.RemoveAt(i);
                ExtractCell(cell);
            }
        }

        private void ExtractCell(RockCell cell)
        {
            if (!cell.Active || !cell.Owner) return;
            var material = cell.Material;
            Asteroid source = cell.Owner;
            int bodyCount = _field.Bodies.Count;
            Vector2 center = source.WorldCenter(cell);
            Vector2 velocity = source.Body.GetPointVelocity(center);
            if (!_field.TryExtract(cell, Cargo)) return;

            _mined += cell.Yield;
            Color tint = _field.OreTint(material);
            Physics2D.SyncTransforms();
            _effects.Drop(tint, Vector3.one * cell.Diameter, DropExit(center), velocity, _miner.position,
                _field.CargoType(material), cell.Yield);
            _effects.RockBreak(center, _miner.position, velocity, tint, cell);
            if (_field.Bodies.Count > bodyCount) ShowSplit(source, bodyCount, center, velocity);
        }

        private void ShowSplit(Asteroid source, int firstPiece, Vector2 center, Vector2 velocity)
        {
            Asteroid largest = _field.Bodies[firstPiece];
            for (int i = firstPiece + 1; i < _field.Bodies.Count; i++)
                if (_field.Bodies[i].Area > largest.Area) largest = _field.Bodies[i];
            Vector2 apart = largest.Body.worldCenterOfMass - source.Body.worldCenterOfMass;
            _effects.Split(center, apart, velocity, source.Survey.Tint, Mathf.Min(largest.Area, source.Area));
            Notify("Раскол! Вернитесь на борт и зацепите обломок клавишей T");
        }

        private Vector2 DropExit(Vector2 cellCenter)
        {
            Vector2 towardMiner = _miner.position - cellCenter;
            float travel = Mathf.Max(0, towardMiner.magnitude - 0.50f);
            for (float distance = 0; distance <= travel; distance += 0.08f)
            {
                Vector2 point = cellCenter + towardMiner.normalized * distance;
                if (!Physics2D.OverlapCircle(point, 0.08f, _field.RockMask)) return point;
            }
            return cellCenter;
        }

        private void CancelDig()
        {
            _target = null;
            _rhythm.Stop();
            Progress = 0;
        }
    }
}
