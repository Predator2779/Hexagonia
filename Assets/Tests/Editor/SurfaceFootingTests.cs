using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет, что старатель встаёт только на породу под ногами и ровно по линии соседних гексов.</summary>
    public sealed class SurfaceFootingTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private const int RockLayer = 30;
        private const int Reach = 12;
        private const float MinerRadius = 0.24f;
        private static readonly Type FieldType = Type.GetType("Hexagonia.Expedition.OreField, Assembly-CSharp", true);
        private static readonly Type LayoutType = Find("HexLayout");
        private static readonly Type RockType = Find("Asteroid");
        private static readonly Type MotorType = Find("ProspectorMotor");

        [Test]
        public void StraightRowsGiveSteadyUp([Values(0.15f, 0.18f, 0.405f)] float scale, [Values] bool wall)
        {
            object layout = Layout(scale);
            object slots = Slots(wall);
            MethodInfo up = Find("SurfaceLine").GetMethod("Up", Members);
            Vector2 expected = wall ? Vector2.right : Vector2.up;
            for (int i = -20; i <= 20; i++)
            {
                float along = i * scale * 0.1f;
                Vector2 contact = wall ? new Vector2(scale * 0.3f, along) : new Vector2(along, scale * 0.4f);
                var result = (Vector2)up.Invoke(null, new[] { layout, slots, contact, Vector2.zero });
                Assert.Less(Vector2.Angle(expected, result), 0.5f, $"Наклон в точке {contact}");
            }
        }

        [TestCase(false, 0f, true)]
        [TestCase(false, 40f, true)]
        [TestCase(false, 90f, false)]
        [TestCase(false, 180f, false)]
        [TestCase(true, 0f, false)]
        [TestCase(true, 180f, false)]
        [TestCase(true, -90f, true)]
        public void MinerLandsOnlyFeetFirst(bool wall, float rotation, bool lands)
        {
            const float scale = 0.18f;
            var fieldRoot = new GameObject("Field") { layer = RockLayer };
            var rock = new GameObject("Rock", typeof(Rigidbody2D), typeof(PolygonCollider2D)) { layer = RockLayer };
            var miner = new GameObject("Miner", typeof(Rigidbody2D), typeof(CircleCollider2D));
            fieldRoot.SetActive(false);
            try
            {
                object slots = Slots(wall);
                BuildRock(rock, slots, scale);
                miner.GetComponent<CircleCollider2D>().radius = MinerRadius;
                var body = miner.GetComponent<Rigidbody2D>();
                object motor = Activator.CreateInstance(MotorType, Members, null,
                    new object[] { body, fieldRoot.AddComponent(FieldType) }, null);
                PropertyInfo walking = MotorType.GetProperty("Walking", Members);
                for (int i = -10; i <= 10; i++)
                {
                    float along = i * scale * 0.1f;
                    float away = scale * 0.5f + MinerRadius + 0.02f;
                    MotorType.GetMethod("Reset", Members).Invoke(motor, null);
                    miner.transform.SetPositionAndRotation(wall ? new Vector2(away, along) : new Vector2(along, away),
                        Quaternion.Euler(0, 0, rotation));
                    body.position = miner.transform.position;
                    body.rotation = rotation;
                    Physics2D.SyncTransforms();
                    MotorType.GetMethod("Move", Members).Invoke(motor, new object[]
                    {
                        Vector2.zero, true, false, 0f, 3.8f, 16f, true, false, false, false, 1f, false
                    });
                    Assert.AreEqual(lands, (bool)walking.GetValue(motor), $"Сдвиг {along}");
                }
            }
            finally
            {
                Object.DestroyImmediate(miner);
                Object.DestroyImmediate(rock);
                Object.DestroyImmediate(fieldRoot);
            }
        }

        private static Type Find(string name) => FieldType.Assembly.GetType("Hexagonia.Expedition." + name);

        private static object Layout(float scale) =>
            Activator.CreateInstance(LayoutType, Members, null, new object[] { scale, 0, 0f, 0f, 0f }, null);

        // Пол занимает нижнюю половину, отвесная стена — левую. Обе границы проходят у начала координат.
        private static object Slots(bool wall)
        {
            var slots = (IDictionary)Activator.CreateInstance(RockType.GetField("Slots", Members).FieldType);
            for (int r = -Reach; r <= Reach; r++)
            for (int q = -Reach * 2; q <= Reach * 2; q++)
            {
                int column = 2 * q + r;
                if (Mathf.Abs(column) > Reach * 2 || (wall ? column > 0 : r > 0)) continue;
                slots.Add((q, r), null);
            }
            return slots;
        }

        private static void BuildRock(GameObject rock, object slots, float scale)
        {
            var body = rock.GetComponent<Rigidbody2D>();
            body.bodyType = RigidbodyType2D.Static;
            Component asteroid = rock.AddComponent(RockType);
            RockType.GetProperty("Body", Members).SetValue(asteroid, body);
            RockType.GetProperty("Layout", Members).SetValue(asteroid, Layout(scale));
            RockType.GetField("Slots", Members).SetValue(asteroid, slots);

            var collider = rock.GetComponent<PolygonCollider2D>();
            var keys = ((IDictionary)slots).Keys;
            collider.pathCount = keys.Count;
            int path = 0;
            foreach (var (q, r) in keys.Cast<(int q, int r)>())
            {
                var corners = new Vector2[6];
                for (int i = 0; i < corners.Length; i++)
                    corners[i] = new Vector2((2 * q + r) * 0.4330127f, r * 0.75f) * scale +
                        (Vector2)(Quaternion.Euler(0, 0, -60 * i) * Vector2.up * (scale * 0.5f));
                collider.SetPath(path++, corners);
            }
        }
    }
}
