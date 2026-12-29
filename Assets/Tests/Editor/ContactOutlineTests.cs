using System;
using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Undergrid.Expedition.Tests
{
    /// <summary>Сверяет выпуклые формы Box2D и область опоры на зубчатой границе.</summary>
    public sealed class ContactOutlineTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static Type Find(string type) => Type.GetType("Undergrid.Expedition." + type + ", Assembly-CSharp", true);

        private static Vector2[] Outline() => Outline(160, 10, 0.15f);

        private static Vector2[] Outline(int count, float radius, float tooth)
        {
            var points = new Vector2[count];
            for (int i = 0; i < points.Length; i++)
            {
                float a = 2 * Mathf.PI * i / points.Length;
                points[i] = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (radius + (i % 2) * tooth);
            }
            return points;
        }

        [Test]
        public void ReducedBoundaryStaysWithinToleranceAndPreservesWinding()
        {
            var source = Outline();
            var simplify = Find("AsteroidGeometry").GetMethod("ReduceOutline", BindingFlags.Static | BindingFlags.NonPublic);
            var reduced = (Vector2[])simplify.Invoke(null, new object[] { source, 0.8f });
            Assert.NotNull(reduced);
            Assert.Less(reduced.Length, source.Length / 2);
            foreach (Vector2 point in source)
            {
                float dist = float.PositiveInfinity;
                for (int i = 0; i < reduced.Length; i++)
                {
                    Vector2 start = reduced[i], end = reduced[(i + 1) % reduced.Length];
                    Vector2 d = end - start;
                    Assert.Greater(start.x * end.y - start.y * end.x, 0f);
                    var closest = start + d * Mathf.Clamp01(Vector2.Dot(point - start, d) / d.sqrMagnitude);
                    dist = Mathf.Min(dist, (point - closest).magnitude);
                }
                Assert.LessOrEqual(dist, 0.3201f);
            }
            Assert.IsNull(simplify.Invoke(null, new object[] { new Vector2[6], 1f }));
        }

        private static IEnumerator WaitForNextStep()
        {
            float step = Time.fixedTime;
            for (int i = 0; i < 600 && Time.fixedTime == step; i++) yield return null;
            Assert.AreNotEqual(step, Time.fixedTime);
        }

        [UnityTest]
        public IEnumerator SlowSupportKeepsCcdLocalUntilFastImpact()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("CCD group", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var root = new GameObject("Field");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            try
            {
                var fieldType = Find("OreField");
                var field = root.AddComponent(fieldType);
                var world = fieldType.GetField("_world", Members);
                world.SetValue(field, world.FieldType.GetMethod("Defaults", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, null));
                var simulation = (IList)fieldType.GetField("_simulation", Members).GetValue(field);
                var bodies = new Rigidbody2D[3];
                for (int i = 0; i < bodies.Length; i++)
                {
                    var obj = new GameObject($"Rock {i}");
                    SceneManager.MoveGameObjectToScene(obj, scene);
                    var rock = obj.AddComponent(Find("Asteroid"));
                    var layout = rock.GetType().GetProperty("Layout", Members);
                    layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                        new object[] { 0.4f, 0, 0f, 0f, 0f }, null));
                    bodies[i] = obj.GetComponent<Rigidbody2D>();
                    bodies[i].position = Vector2.right * (i * 1.5f);
                    obj.AddComponent<CircleCollider2D>().radius = 0.75f;
                    simulation.Add(rock);
                }
                Physics2D.SyncTransforms();
                fieldType.GetMethod("ProtectFlightContacts", Members).Invoke(field, new object[] { null, bodies[0] });
                var refresh = fieldType.GetMethod("RefreshCollisionModes", Members);
                refresh.Invoke(field, null);
                Assert.AreEqual(CollisionDetectionMode2D.Continuous, bodies[0].collisionDetectionMode);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[1].collisionDetectionMode);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[2].collisionDetectionMode);

                // Удар по дальнему концу цепи должен вернуть CCD всем возможным получателям импульса.
                bodies[2].linearVelocity = Vector2.left * 18;
                refresh.Invoke(field, null);
                foreach (var body in bodies)
                    Assert.AreEqual(CollisionDetectionMode2D.Continuous, body.collisionDetectionMode);
                bodies[2].linearVelocity = Vector2.zero;
                refresh.Invoke(field, null);
                Assert.AreEqual(CollisionDetectionMode2D.Discrete, bodies[1].collisionDetectionMode);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }

        /// <summary>Собирает поле с двумя астероидами, которые проснулись внутри друг друга.</summary>
        private static (Component field, Rigidbody2D[] bodies) CreateWokenPair(Scene scene)
        {
            var root = new GameObject("Field");
            root.SetActive(false);
            SceneManager.MoveGameObjectToScene(root, scene);
            var fieldType = Find("OreField");
            var field = root.AddComponent(fieldType);
            var world = fieldType.GetField("_world", Members);
            world.SetValue(field, world.FieldType.GetMethod("Defaults", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, null));
            var simulation = (IList)fieldType.GetField("_simulation", Members).GetValue(field);
            var bodies = new Rigidbody2D[2];
            for (int i = 0; i < bodies.Length; i++)
            {
                var obj = new GameObject($"Rock {i}");
                SceneManager.MoveGameObjectToScene(obj, scene);
                var rock = obj.AddComponent(Find("Asteroid"));
                // У заготовки нет поверхности для отрисовки.
                ((Behaviour)rock).enabled = false;
                var layout = rock.GetType().GetProperty("Layout", Members);
                layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                    new object[] { 0.4f, 0, 0f, 0f, 0f }, null));
                rock.GetType().GetProperty("RenderRadius", Members).SetValue(rock, i == 0 ? 4.8f : 1.7f);
                bodies[i] = obj.GetComponent<Rigidbody2D>();
                obj.AddComponent<PolygonCollider2D>().points = i == 0 ? Outline(160, 4.5f, 0.3f) : Outline(60, 1.5f, 0.2f);
                simulation.Add(rock);
                // Пробуждение проходит тем же путём, что и в поле.
                var wake = rock.GetType().GetMethod("SetFieldActive", Members);
                wake.Invoke(rock, new object[] { false });
                obj.transform.position = Vector2.right * (i * 3.6f);
                wake.Invoke(rock, new object[] { true });
            }
            Physics2D.SyncTransforms();
            return (field, bodies);
        }

        [UnityTest]
        public IEnumerator VisibleOverlappingBodiesUseDiscreteDetectionUntilSeparated()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("Interlocked pair", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            try
            {
                var (field, bodies) = CreateWokenPair(scene);
                // Буксир и опора требуют CCD всегда. Застрявшая пара — единственное исключение.
                field.GetType().GetMethod("ProtectFlightContacts", Members).Invoke(field, new object[] { bodies[1], bodies[0] });
                var refresh = field.GetType().GetMethod("RefreshCollisionModes", Members);
                // До первого шага контактов ещё нет. Повторное обновление в том же шаге не возвращает CCD.
                for (int i = 0; i < 2; i++)
                {
                    refresh.Invoke(field, null);
                    foreach (var body in bodies)
                        Assert.AreEqual(CollisionDetectionMode2D.Discrete, body.collisionDetectionMode);
                }
                Assert.AreEqual(3.6f, bodies[1].position.x - bodies[0].position.x, 0.001f);

                // Дальше пару удерживают уже настоящие контакты.
                Assert.IsTrue(scene.GetPhysicsScene2D().Simulate(0.02f));
                yield return WaitForNextStep();
                refresh.Invoke(field, null);
                foreach (var body in bodies)
                    Assert.AreEqual(CollisionDetectionMode2D.Discrete, body.collisionDetectionMode);

                bodies[1].position = Vector2.right * 30;
                bodies[0].linearVelocity = bodies[1].linearVelocity = Vector2.zero;
                Assert.IsTrue(scene.GetPhysicsScene2D().Simulate(0.02f));
                yield return WaitForNextStep();
                refresh.Invoke(field, null);
                foreach (var body in bodies)
                    Assert.AreEqual(CollisionDetectionMode2D.Continuous, body.collisionDetectionMode);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator OffscreenBodyMovesOutWhenNeighborGetsItsContourLater()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("Offscreen wake", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            try
            {
                var (field, bodies) = CreateWokenPair(scene);
                field.GetType().GetField("_viewCenter", Members).SetValue(field, Vector2.right * 1000);
                field.GetType().GetField("_viewRight", Members).SetValue(field, Vector2.right);
                field.GetType().GetField("_viewUp", Members).SetValue(field, Vector2.up);
                bodies[1].linearVelocity = Vector2.up * 0.1f;
                // Кратчайший выход занят, тело должно выбрать другое направление.
                var obstacle = new GameObject("Obstacle");
                SceneManager.MoveGameObjectToScene(obstacle, scene);
                obstacle.transform.position = Vector2.right * 7;
                obstacle.AddComponent<CircleCollider2D>().radius = 0.5f;
                // Крупное тело просыпается без контура и получает его на следующих шагах.
                var contour = bodies[0].GetComponent<PolygonCollider2D>();
                contour.enabled = false;
                Physics2D.SyncTransforms();
                var refresh = field.GetType().GetMethod("RefreshCollisionModes", Members);
                refresh.Invoke(field, null);
                Assert.AreEqual(3.6f, bodies[1].position.x, 0.001f);

                contour.enabled = true;
                var rock = bodies[0].GetComponent(Find("Asteroid"));
                rock.GetType().GetProperty("ContourChanged", Members).SetValue(rock, true);
                refresh.Invoke(field, null);

                Assert.AreEqual(Vector2.zero, bodies[0].position);
                Assert.AreEqual(7f, bodies[1].position.magnitude, 0.01f);
                Assert.Greater(Vector2.Distance(bodies[1].position, obstacle.transform.position), 1.7f + 0.5f);
                Assert.AreEqual(Vector2.up * 0.1f, bodies[1].linearVelocity);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }

        [UnityTest]
        public IEnumerator ColliderRestoresExactPathWithoutChangingMomentum()
        {
            yield return new EnterPlayMode();
            Scene scene = SceneManager.CreateScene("Contour switch", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var obj = new GameObject("Test asteroid");
            SceneManager.MoveGameObjectToScene(obj, scene);
            var resources = Activator.CreateInstance(Find("SurfaceResources"));
            try
            {
                var rock = obj.AddComponent(Find("Asteroid"));
                var layout = rock.GetType().GetProperty("Layout", Members);
                layout.SetValue(rock, Activator.CreateInstance(layout.PropertyType, Members, null,
                    new object[] { 0.8f, 0, 0f, 0f, 0f }, null));
                var type = Find("AsteroidGeometry");
                var geometry = Activator.CreateInstance(type, Members, null,
                    new object[] { obj, resources, null, false, 0.8f }, null);
                rock.GetType().GetProperty("Geometry", Members).SetValue(rock, geometry);
                var outline = Outline();
                var contours = (IList)type.GetField("_contours", Members).GetValue(geometry);
                var contour = type.GetNestedType("SurfaceContour", BindingFlags.NonPublic);
                contours.Add(Activator.CreateInstance(contour, Members, null,
                    new object[] { new System.Collections.Generic.List<Vector2>(outline) }, null));
                var collider = obj.GetComponent<PolygonCollider2D>();
                collider.points = outline;
                var rb = obj.GetComponent<Rigidbody2D>();
                rb.mass = 17;
                rb.centerOfMass = new Vector2(1, 0);
                rb.inertia = 22;
                rb.angularVelocity = 8;
                rb.linearVelocity = Vector2.left;
                Physics2D.SyncTransforms();
                int full = collider.shapeCount;
                var change = type.GetMethod("SetContourDetail", Members);
                change.Invoke(geometry, new object[] { rock, false });
                int coarse = collider.shapeCount;
                Debug.Log($"EVOLUTION_VERIFY Box2D shapes {full} -> {coarse}");
                Assert.That(coarse, Is.InRange(1, full - 1));
                change.Invoke(geometry, new object[] { rock, true });
                Assert.That(collider.shapeCount, Is.EqualTo(full));
                CollectionAssert.AreEqual(outline, collider.GetPath(0));
                Assert.That(rb.linearVelocity, Is.EqualTo(Vector2.left));
                Assert.AreEqual(8f, rb.angularVelocity);
                Assert.AreEqual(17f, rb.mass);
                Assert.AreEqual(22f, rb.inertia);
                Assert.AreEqual(Vector2.right, rb.centerOfMass);
            }
            finally
            {
                resources.GetType().GetMethod("Close", Members).Invoke(resources, null);
                SceneManager.UnloadSceneAsync(scene);
            }
            yield return new ExitPlayMode();
        }
    }
}