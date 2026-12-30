using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Переключает только физический контур обычного тела. Сетка и поверхность для посадки остаются исходными.</summary>
    internal sealed partial class AsteroidGeometry
    {
        private const int MinOutlinePoints = 24;
        private const float ErrorInPitches = 0.4f;
        // Больше зубца шва (0,433 шага), но меньше стороны гекса (0,5), поэтому спрямлённый шов не выходит за соседние клетки на поверхность.
        private const float SeamErrorInPitches = 0.45f;
        private Vector2[] _reduced;
        private bool _checkedOutline;
        internal bool Reduced { get; private set; }

        internal int ShapeCount
        {
            get
            {
                int result = _collider && _collider.enabled ? _collider.shapeCount : 0;
                foreach (var collider in _physics.Values)
                    if (collider && collider.enabled) result += collider.shapeCount;
                return result;
            }
        }

        // Начало грани и участок, который лежит за ней. Грани поверхности сюда не входят.
        private readonly Dictionary<Vector2Int, Vector2Int> _seams = new();
        private readonly List<Vector2Int> _loop = new();
        private static readonly List<Vector2Int> _straightened = new();
        private static readonly List<Vector2> _chain = new();
        private static readonly List<int> _kept = new();

        /// <summary>Убирает зубцы на внутренних швах между участками. Грани поверхности остаются точными.</summary>
        /// <remarks>
        /// Соседние участки обрабатывают один и тот же отрезок шва в одном направлении и получают одинаковую
        /// ломаную, поэтому между их коллайдерами нет щелей.
        /// </remarks>
        /// <param name="loop">Замкнутый контур в узлах решётки. Заменяется упрощённым.</param>
        /// <param name="seams">Участок за каждой внутренней гранью по её начальному узлу.</param>
        /// <param name="layout">Решётка, которая переводит узлы в координаты тела.</param>
        internal static void StraightenSeams(List<Vector2Int> loop, Dictionary<Vector2Int, Vector2Int> seams, HexLayout layout)
        {
            if (seams.Count == 0) return;
            int count = loop.Count, first = 0;
            while (first < count && SameSide(first - 1, first)) first++;
            if (first == count) return;

            _straightened.Clear();
            for (int offset = 0; offset < count;)
            {
                int start = first + offset, length = 1;
                _straightened.Add(At(start));
                if (!seams.ContainsKey(At(start)))
                {
                    offset++;
                    continue;
                }
                while (offset + length < count && SameSide(start, start + length)) length++;
                // У поверхности первая и последняя грань шва остаются на месте, чтобы контур не вышел наружу.
                int from = seams.ContainsKey(At(start - 1)) ? 0 : 1;
                int to = seams.ContainsKey(At(start + length)) ? length : length - 1;
                if (to - from < 2)
                    for (int i = 1; i < length; i++) _straightened.Add(At(start + i));
                else
                {
                    if (from == 1) _straightened.Add(At(start + 1));
                    AddStraight(start, from, to);
                    if (to < length) _straightened.Add(At(start + to));
                }
                offset += length;
            }
            loop.Clear();
            loop.AddRange(_straightened);

            Vector2Int At(int index) => loop[(index % count + count) % count];

            bool SameSide(int a, int b)
            {
                bool left = seams.TryGetValue(At(a), out var behindLeft);
                bool right = seams.TryGetValue(At(b), out var behindRight);
                return left == right && behindLeft == behindRight;
            }

            void AddStraight(int start, int from, int to)
            {
                Vector2Int a = At(start + from), b = At(start + to);
                bool reversed = a.x != b.x ? a.x > b.x : a.y > b.y;
                _chain.Clear();
                for (int i = from; i <= to; i++) _chain.Add(layout.Point(At(start + (reversed ? to + from - i : i))));
                LineUtility.Simplify(_chain, layout.Scale * SeamErrorInPitches, _kept);
                for (int i = 1; i < _kept.Count - 1; i++)
                    _straightened.Add(At(start + (reversed ? to - _kept[_kept.Count - 1 - i] : from + _kept[i])));
            }
        }

        // Убираем зубцы ряда гексов. Допуск меньше половины ширины одной клетки.
        internal static Vector2[] ReduceOutline(Vector2[] source, float pitch)
        {
            if (source.Length < MinOutlinePoints || pitch <= 0) return null;
            var closed = new List<Vector2>(source.Length + 1);
            closed.AddRange(source);
            closed.Add(source[0]);
            var result = new List<Vector2>();
            LineUtility.Simplify(closed, pitch * ErrorInPitches, result);
            if (result.Count < 4 || result[0] != result[^1]) return null;
            result.RemoveAt(result.Count - 1);
            if (result.Count * 4 > source.Length * 3) return null;
            return result.ToArray();
        }

        internal void SetContourDetail(Asteroid rock, bool exact)
        {
            if (IsSectioned || !_collider || _contours.Count != 1 || rock.Layout.Extent != 0) return;
            if (!exact && !Reduced)
            {
                if (!_checkedOutline)
                {
                    _reduced = ReduceOutline(_contours[0].Points, rock.CellScale);
                    _checkedOutline = true;
                }
                if (_reduced == null || rock.Body.IsTouchingLayers()) return;
                _collider.SetPath(0, _reduced);
                rock.ContourChanged = true;
                Reduced = true;
            }
            else if (exact && Reduced)
            {
                _collider.SetPath(0, _contours[0].Points);
                rock.ContourChanged = true;
                Reduced = false;
            }
        }
    }
}
