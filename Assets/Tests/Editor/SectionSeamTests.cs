using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

namespace Undergrid.Tests
{
    /// <summary>Проверяет контуры участков крупного астероида после спрямления внутренних швов.</summary>
    public sealed class SectionSeamTests
    {
        private const BindingFlags Members = BindingFlags.Static | BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const float Pitch = 0.4f;
        private const float HexArea = 0.64951905f * Pitch * Pitch;
        private static readonly Type Geometry = Type.GetType("Undergrid.Expedition.AsteroidGeometry, Assembly-CSharp", true);
        private static readonly Type LayoutType = Type.GetType("Undergrid.Expedition.HexLayout, Assembly-CSharp", true);
        private readonly object _layout = Activator.CreateInstance(LayoutType, Members, null, new object[] { Pitch, 0, 0f, 0f, 0f }, null);

        [TestCase(3.2f)]
        [TestCase(5.6f)]
        [TestCase(0.9f)]
        public void StraightSeamsCoverTheRockOnceAndKeepItsSurface(float sectionSize)
        {
            var slots = Rock();
            int before = 0, after = 0;
            var polygons = new List<Vector2[]>();
            var surface = new HashSet<(Vector2Int, Vector2Int)>();
            var kept = new HashSet<(Vector2Int, Vector2Int)>();
            foreach (var section in slots.GroupBy(key => Section(key, sectionSize)))
            {
                var edges = new Dictionary<Vector2Int, Vector2Int>();
                var seams = new Dictionary<Vector2Int, Vector2Int>();
                Collect(section, slots, sectionSize, edges, seams);
                foreach (var edge in edges)
                    if (!seams.ContainsKey(edge.Key)) surface.Add((edge.Key, edge.Value));
                foreach (var loop in Loops(edges))
                {
                    before += loop.Count;
                    Geometry.GetMethod("StraightenSeams", Members).Invoke(null, new[] { loop, seams, _layout });
                    after += loop.Count;
                    for (int i = 0; i < loop.Count; i++) kept.Add((loop[i], loop[(i + 1) % loop.Count]));
                    if (loop.Count > 2) polygons.Add(loop.Select(Point).ToArray());
                }
            }

            Assert.IsTrue(surface.IsSubsetOf(kept), "Грань поверхности изменилась");
            Assert.Less(after, before);
            Debug.Log($"Точек контура {before} -> {after}, граней поверхности {surface.Count}");
            Assert.AreEqual(slots.Count * HexArea, -polygons.Sum(Area), 0.01f);

            var random = new System.Random(5);
            var cells = slots.ToList();
            for (int i = 0; i < 4000; i++)
            {
                // Круг внутри клетки: точка породы, куда бы ни прошёл шов.
                float angle = (float)random.NextDouble() * 2 * Mathf.PI, reach = (float)random.NextDouble() * 0.42f * Pitch;
                Vector2 point = Point(Center(cells[random.Next(cells.Count)])) + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * reach;
                Assert.AreEqual(1, polygons.Count(polygon => Contains(polygon, point)), $"Точка {point}");
            }
        }

        // Круглая глыба с пещерой и выемкой, которые пересекают швы.
        private HashSet<(int q, int r)> Rock()
        {
            var slots = new HashSet<(int q, int r)>();
            for (int r = -40; r <= 40; r++)
            for (int q = -60; q <= 60; q++)
            {
                Vector2 point = Point(Center((q, r)));
                if (point.magnitude > 9 || (point - new Vector2(1.5f, 2)).magnitude < 1.7f ||
                    point.x > 0 && Mathf.Abs(point.y + 3.2f) < 0.6f) continue;
                slots.Add((q, r));
            }
            return slots;
        }

        private void Collect(IEnumerable<(int q, int r)> keys, HashSet<(int q, int r)> slots, float size,
            Dictionary<Vector2Int, Vector2Int> edges, Dictionary<Vector2Int, Vector2Int> seams)
        {
            var corners = (Vector2Int[])Geometry.GetField("Corners", Members).GetValue(null);
            var neighbors = ((int q, int r)[])Geometry.GetField("Neighbors", Members).GetValue(null);
            foreach (var key in keys)
                for (int i = 0; i < 6; i++)
                {
                    var other = (key.q + neighbors[i].q, key.r + neighbors[i].r);
                    bool solid = slots.Contains(other);
                    if (solid && Section(other, size) == Section(key, size)) continue;
                    edges.Add(Center(key) + corners[i], Center(key) + corners[(i + 1) % 6]);
                    if (solid) seams.Add(Center(key) + corners[i], Section(other, size));
                }
        }

        private static IEnumerable<List<Vector2Int>> Loops(Dictionary<Vector2Int, Vector2Int> edges)
        {
            while (edges.Count > 0)
            {
                var loop = new List<Vector2Int>();
                Vector2Int point = edges.Keys.First();
                while (edges.Remove(point, out var next))
                {
                    loop.Add(point);
                    point = next;
                }
                yield return loop;
            }
        }

        private Vector2Int Section((int q, int r) key, float size) => Vector2Int.FloorToInt(Point(Center(key)) / size);
        private static Vector2Int Center((int q, int r) key) => (Vector2Int)LayoutType.GetMethod("KeyCenter", Members).Invoke(null, new object[] { key });
        private Vector2 Point(Vector2Int corner) => (Vector2)LayoutType.GetMethod("Point", Members).Invoke(_layout, new object[] { corner });

        private static float Area(Vector2[] points)
        {
            float sum = 0;
            for (int i = 0; i < points.Length; i++)
            {
                Vector2 next = points[(i + 1) % points.Length];
                sum += points[i].x * next.y - points[i].y * next.x;
            }
            return sum * 0.5f;
        }

        private static bool Contains(Vector2[] points, Vector2 at)
        {
            bool inside = false;
            for (int i = 0, j = points.Length - 1; i < points.Length; j = i++)
                if (points[i].y > at.y != points[j].y > at.y &&
                    at.x < (points[j].x - points[i].x) * (at.y - points[i].y) / (points[j].y - points[i].y) + points[i].x) inside = !inside;
            return inside;
        }
    }
}
