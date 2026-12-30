using System.Collections.Generic;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Находит линию между соседними гексами поверхности, по которой ставится старатель.</summary>
    internal static class SurfaceLine
    {
        private const float HalfReach = 0.35f;
        private const float EdgeInPitches = 0.5f;
        // Наклоны граней ровного ряда повторяются через две грани, поэтому линия охватывает чётное их число и не качается на зубцах.
        private const int EdgesPerTooth = 2;

        /// <summary>Возвращает направление от породы, перпендикулярное линии соседних гексов.</summary>
        /// <remarks>
        /// Обход идёт по самой поверхности, поэтому потолок и дальняя стенка узкого хода на линию не влияют.
        /// </remarks>
        /// <param name="layout">Решётка тела.</param>
        /// <param name="slots">Занятые породой места решётки.</param>
        /// <param name="contact">Точка опоры в координатах тела.</param>
        /// <param name="outward">Результат, если рядом с точкой нет поверхности.</param>
        internal static Vector2 Up(HexLayout layout, Dictionary<(int q, int r), RockCell> slots, Vector2 contact, Vector2 outward)
        {
            if (!TryFindEdge(layout, slots, contact, out var key, out int side, out Vector2 start)) return outward;
            float tooth = layout.Scale * EdgeInPitches * EdgesPerTooth;
            float reach = Mathf.Ceil(HalfReach / tooth) * tooth;
            Vector2 chord = Follow(layout, slots, key, side, start, reach, 1) - Follow(layout, slots, key, side, start, reach, -1);
            return chord.sqrMagnitude < 0.0001f ? outward : Vector2.Perpendicular(chord.normalized);
        }

        private static bool TryFindEdge(HexLayout layout, Dictionary<(int q, int r), RockCell> slots, Vector2 contact,
            out (int q, int r) key, out int side, out Vector2 start)
        {
            key = default;
            side = 0;
            start = default;
            float best = float.PositiveInfinity;
            var origin = layout.NearestKey(contact);
            for (int r = origin.r - 1; r <= origin.r + 1; r++)
            for (int q = origin.q - 1; q <= origin.q + 1; q++)
            {
                if (!slots.ContainsKey((q, r))) continue;
                for (int i = 0; i < 6; i++)
                {
                    if (slots.ContainsKey(Beside((q, r), i))) continue;
                    Vector2 first = Corner(layout, (q, r), i);
                    Vector2 edge = Corner(layout, (q, r), i + 1) - first;
                    Vector2 point = first + edge * Mathf.Clamp01(Vector2.Dot(contact - first, edge) / edge.sqrMagnitude);
                    float distance = (contact - point).sqrMagnitude;
                    if (distance >= best) continue;
                    best = distance;
                    key = (q, r);
                    side = i;
                    start = point;
                }
            }
            return !float.IsPositiveInfinity(best);
        }

        /// <summary>Проходит вдоль поверхности заданное расстояние.</summary>
        /// <param name="turn">1 — по часовой стрелке вокруг породы, −1 — против.</param>
        private static Vector2 Follow(HexLayout layout, Dictionary<(int q, int r), RockCell> slots,
            (int q, int r) key, int side, Vector2 from, float reach, int turn)
        {
            while (true)
            {
                Vector2 to = Corner(layout, key, turn > 0 ? side + 1 : side);
                float length = Vector2.Distance(from, to);
                if (length >= reach) return Vector2.Lerp(from, to, reach / length);
                reach -= length;
                from = to;
                // В каждом углу сходятся три места: порода, пустота и третье, от которого зависит поворот поверхности.
                var next = Beside(key, side + turn);
                if (slots.ContainsKey(next))
                {
                    key = next;
                    side = (side + 6 - turn) % 6;
                }
                else side = (side + 6 + turn) % 6;
            }
        }

        private static (int q, int r) Beside((int q, int r) key, int side)
        {
            var offset = AsteroidGeometry.Neighbors[(side + 6) % 6];
            return (key.q + offset.q, key.r + offset.r);
        }

        private static Vector2 Corner(HexLayout layout, (int q, int r) key, int index) =>
            layout.Point(HexLayout.KeyCenter(key) + AsteroidGeometry.Corners[index % 6]);
    }
}
