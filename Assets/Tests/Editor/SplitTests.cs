using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Undergrid.Expedition;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, что частичное обновление после раскола совпадает с полной перестройкой тела.</summary>
    public sealed class SplitTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const int Width = 60;
        private const int CutRow = 24;
        private const int MaxSteps = 10000;

        [UnityTest]
        public IEnumerator SplitUpdatesColliderMeshMaskAndCompositionOfBothParts()
        {
            yield return new EnterPlayMode();
            var root = new GameObject("Isolated split field");
            root.SetActive(false);
            var materials = new List<ScriptableObject>();
            var pending = Type.GetType("Undergrid.Expedition.RunArchive, Assembly-CSharp", true)
                .GetField("_pending", BindingFlags.Static | BindingFlags.NonPublic);
            try
            {
                var fieldType = Type.GetType("Undergrid.Expedition.OreField, Assembly-CSharp", true);
                var field = root.AddComponent(fieldType);
                ((Behaviour)field).enabled = false;
                foreach (string name in new[] { "_rock", "_ore", "_silver", "_amethyst", "_iron", "_coal", "_gold", "_platinum", "_crystal" })
                {
                    var slot = fieldType.GetField(name, Members);
                    var material = ScriptableObject.CreateInstance(slot.FieldType);
                    slot.FieldType.GetField("Id").SetValue(material, name);
                    materials.Add(material);
                    slot.SetValue(field, material);
                }
                fieldType.GetField("_shellShader", Members).SetValue(field,
                    AssetDatabase.LoadAssetAtPath<Shader>("Assets/Scripts/Expedition/AsteroidShell.shader"));

                // Поле, ожидающее сохранение, не создаёт пояс. Включённым оно нужно, чтобы обломки проходили Awake.
                pending.SetValue(null, Activator.CreateInstance(pending.FieldType, true));
                root.SetActive(true);

                object body = CreateBody(field, fieldType, materials[0]);
                Drain(body);
                var cargo = new Sortie(10000, 10000, 10000);
                cargo.LeaveShip();
                var bodies = (IList)fieldType.GetField("_bodies", Members).GetValue(field);
                var extract = fieldType.GetMethod("TryExtract", Members);
                int total = Count(body, "Cells");
                float cellMass = Component(body).GetComponent<Rigidbody2D>().mass / total;

                // Одиночная выработка вдали от разреза попадает на карту обеих частей, но в данные только своей.
                Vector2 pit = Center(body, (10, 5)), intact = Center(body, (40, 5));
                Assert.IsTrue((bool)extract.Invoke(field, new[] { Cell(body, (10, 5)), cargo }));
                // Задняя стенка широкой выемки держится на нижнем крае, который уйдёт с обломком,
                // и заходит в следующий ряд участков.
                int dug = Width + 1;
                for (int r = CutRow + 1; r <= CutRow + 23; r++)
                for (int q = 12; q <= 38; q++, dug++)
                    Assert.IsTrue((bool)extract.Invoke(field, new[] { Cell(body, (q, r)), cargo }));
                Drain(body);
                for (int q = 0; q < Width; q++)
                {
                    Assert.AreEqual(1, bodies.Count);
                    // В игре вырезы применяются несколько раз в секунду, а здесь всё идёт в одном кадре.
                    if (q == Width - 1) Call(Get(body, "Geometry"), "RebuildCuts", body, 25);
                    Assert.IsTrue((bool)extract.Invoke(field, new[] { Cell(body, (q, CutRow)), cargo }));
                }

                Assert.AreEqual(2, bodies.Count);
                object piece = bodies[1];
                Assert.AreEqual(total - dug, Count(body, "Cells") + Count(piece, "Cells"));
                Assert.AreEqual(Width * CutRow - 1, Count(piece, "Cells"));
                Assert.AreEqual(dug, Count(body, "Excavated"));
                Assert.That(Count(piece, "Excavated"), Is.InRange(Width + 1, dug - 1));
                Assert.AreEqual(cellMass * Count(body, "Cells"), Component(body).GetComponent<Rigidbody2D>().mass, 0.01f);
                Assert.AreEqual(cellMass * Count(piece, "Cells"), Component(piece).GetComponent<Rigidbody2D>().mass, 0.01f);

                // По этой карте игра решает, назвать ли породу под курсором.
                foreach (object part in new[] { body, piece })
                {
                    Assert.IsTrue((bool)Call(Get(part, "Survey"), "IsVisible", pit));
                    Assert.IsFalse((bool)Call(Get(part, "Survey"), "IsVisible", intact));
                }

                // Коллайдер исходного тела не ждёт очереди: в области обломка его уже нет.
                Vector2 inside = Center(piece, (Width / 2, 5));
                foreach (var collider in Component(body).GetComponents<PolygonCollider2D>())
                    Assert.IsFalse(collider.enabled && Enumerable.Range(0, collider.pathCount).Any(i => Contains(collider.GetPath(i), inside)));

                // Выработка сразу после раскола не должна оставить дальний участок без коллайдера.
                Assert.IsTrue((bool)extract.Invoke(field, new[] { CellBesideDroppedCollider(body), cargo }));
                Call(Get(body, "Geometry"), "RebuildCuts", body, 25);

                foreach (object part in new[] { body, piece })
                {
                    Drain(part);
                    var colliders = Outlines(part);
                    var meshes = Surfaces(part);
                    var mask = Mask(part);
                    Vector2 center = Component(part).GetComponent<Rigidbody2D>().centerOfMass;

                    object geometry = Get(part, "Geometry");
                    geometry.GetType().GetMethod("Rebuild", Members).Invoke(geometry, new object[] { part, 25, null });
                    Drain(part);
                    CollectionAssert.AreEquivalent(Outlines(part), colliders);
                    CollectionAssert.AreEquivalent(Surfaces(part), meshes);

                    object survey = Get(part, "Survey");
                    survey.GetType().GetMethod("Release", Members).Invoke(survey, null);
                    survey.GetType().GetMethod("LoadVisuals", Members).Invoke(survey, new[] { part });
                    CollectionAssert.AreEqual(Mask(part), mask);
                    Call(part, "Recalculate", field);
                    Assert.Less(Vector2.Distance(center, Component(part).GetComponent<Rigidbody2D>().centerOfMass), 0.001f);
                }
            }
            finally
            {
                pending.SetValue(null, null);
                UnityEngine.Object.Destroy(root);
                foreach (var material in materials) UnityEngine.Object.Destroy(material);
            }
            yield return new ExitPlayMode();
        }

        private static object CreateBody(Component field, Type fieldType, ScriptableObject rock)
        {
            var create = fieldType.GetMethod("CreateBody", Members);
            var layout = Activator.CreateInstance(create.GetParameters()[3].ParameterType, Members, null,
                new object[] { 0.2f, 0, 0f, 0f, 0f }, null);
            object body = create.Invoke(field, new[] { Vector3.zero, Quaternion.identity, 0, layout, null, 0f });
            var add = fieldType.GetMethod("AddCell", Members);
            for (int r = 0; r < Width; r++)
            for (int q = 0; q < Width; q++)
                add.Invoke(field, new[] { body, q, r, rock, false, 0f });
            Call(body, "Recalculate", field);
            fieldType.GetMethod("BuildGeometry", Members).Invoke(field, new[] { body, (object)new Vector2(2, 0.5f) });
            return body;
        }

        // Сценарии Expedition находятся в Assembly-CSharp, которая недоступна через ссылку asmdef тестов.
        private static object Get(object target, string name) => target.GetType().GetProperty(name, Members) is { } property
            ? property.GetValue(target) : target.GetType().GetField(name, Members).GetValue(target);
        private static object Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, Members).Invoke(target, arguments);
        private static Component Component(object body) => (Component)body;
        private static object Cell(object body, (int, int) key) => ((IDictionary)Get(body, "Cells"))[key];
        private static int Count(object body, string name)
        {
            object set = Get(body, name);
            return (int)set.GetType().GetProperty("Count").GetValue(set);
        }

        // Клетка лежит в соседнем участке, поэтому её выработка обновляет только сетку участка без коллайдера.
        private static object CellBesideDroppedCollider(object body)
        {
            object geometry = Get(body, "Geometry");
            var sectionAt = geometry.GetType().GetMethod("SectionAt", Members);
            var stale = (HashSet<Vector2Int>)Get(geometry, "_stale");
            var physics = (IDictionary)Get(geometry, "_physics");
            var cells = (IDictionary)Get(body, "Cells");
            foreach ((int q, int r) key in cells.Keys)
            foreach (var next in new[] { (key.q + 1, key.r), (key.q - 1, key.r), (key.q, key.r + 1), (key.q, key.r - 1) })
            {
                if (!cells.Contains(next)) continue;
                var own = (Vector2Int)sectionAt.Invoke(geometry, new object[] { Center(body, key) });
                var other = (Vector2Int)sectionAt.Invoke(geometry, new object[] { Center(body, next) });
                if (own != other && stale.Contains(other) && !physics.Contains(other)) return cells[key];
            }
            Assert.Fail("После раскола нет участка, который ждёт коллайдер в очереди");
            return null;
        }

        private static Vector2 Center(object body, (int, int) key)
        {
            object cell = Cell(body, key);
            return (Vector2)cell.GetType().GetField("Center", Members).GetValue(cell);
        }

        private static void Drain(object body)
        {
            object geometry = Get(body, "Geometry");
            var step = geometry.GetType().GetMethod("StepSection", Members);
            for (int i = 0; (bool)Get(geometry, "HasPending"); i++)
            {
                Assert.Less(i, MaxSteps);
                step.Invoke(geometry, new object[] { 25 });
            }
        }

        private static List<string> Outlines(object body) => Component(body).GetComponents<PolygonCollider2D>()
            .Where(collider => collider.enabled)
            .SelectMany(collider => Enumerable.Range(0, collider.pathCount).Select(i => Describe(collider.GetPath(i)))).ToList();

        // Обход одного контура может начинаться с любой его точки.
        private static string Describe(Vector2[] path)
        {
            var points = path.Select(point => $"{point.x:0.000};{point.y:0.000}").ToList();
            points.Sort();
            return string.Join(" ", points);
        }

        private static List<string> Surfaces(object body)
        {
            object geometry = Get(body, "Geometry");
            var result = new List<string>();
            foreach (DictionaryEntry item in (IDictionary)Get(geometry, "_sections"))
            {
                var mesh = (Mesh)Get(item.Value, "_mesh");
                var data = new List<Vector4>();
                mesh.GetUVs(0, data);
                // По границам Unity решает, попал ли участок в кадр. Неверные границы делают породу невидимой.
                var bounds = mesh.bounds;
                Assert.Less(Vector3.Distance(mesh.vertices.Aggregate(Vector3.Min), bounds.min), 0.001f, "Участок " + item.Key);
                Assert.Less(Vector3.Distance(mesh.vertices.Aggregate(Vector3.Max), bounds.max), 0.001f, "Участок " + item.Key);
                var points = mesh.vertices.Select((point, i) => $"{point.x:0.00};{point.y:0.00};{data[i].x:0.0};{data[i].y:0};{data[i].z:0}").ToList();
                points.Sort();
                result.Add(item.Key + " " + string.Join(" ", points));
            }
            return result;
        }

        // Вне границ обломка скопированная карта хранит чужую выработку, которая на нём не видна.
        private static List<Color32> Mask(object body)
        {
            object survey = Get(body, "Survey");
            var mask = (Texture2D)Get(survey, "_mask");
            float extent = (float)Get(survey, "Extent");
            Vector2 low = ((Vector2)Get(body, "Low") / extent + Vector2.one * 0.5f) * mask.width;
            Vector2 high = ((Vector2)Get(body, "High") / extent + Vector2.one * 0.5f) * mask.width;
            var pixels = mask.GetPixels32();
            return Enumerable.Range(0, pixels.Length).Where(i =>
                i % mask.width >= low.x && i % mask.width <= high.x && i / mask.width >= low.y && i / mask.width <= high.y)
                .Select(i => pixels[i]).ToList();
        }

        private static bool Contains(Vector2[] path, Vector2 point)
        {
            bool inside = false;
            for (int i = 0, j = path.Length - 1; i < path.Length; j = i++)
                if (path[i].y > point.y != path[j].y > point.y &&
                    point.x < (path[j].x - path[i].x) * (point.y - path[i].y) / (path[j].y - path[i].y) + path[i].x) inside = !inside;
            return inside;
        }
    }
}
