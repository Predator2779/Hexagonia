using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет, что в узком проходе старатель идёт по полу и не перескакивает на потолок.</summary>
    public sealed class NarrowPassageTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const int RockLayer = 30;
        private const int Steps = 100;
        private const float Step = 0.02f;
        private const float MinerRadius = 0.24f;

        // Во всех проходах потолок оказывается к старателю ближе пола или вровень с ним.
        [TestCase(0.49f)]
        [TestCase(0.51f)]
        [TestCase(0.54f)]
        public void WalkerKeepsFloorUnderBoots(float height)
        {
            SimulationMode2D mode = Physics2D.simulationMode;
            var fieldRoot = new GameObject("Field") { layer = RockLayer };
            var rock = new GameObject("Rock", typeof(Rigidbody2D), typeof(PolygonCollider2D)) { layer = RockLayer };
            var miner = new GameObject("Miner", typeof(Rigidbody2D), typeof(CircleCollider2D));
            fieldRoot.SetActive(false);
            try
            {
                Physics2D.simulationMode = SimulationMode2D.Script;
                float half = height * 0.5f;
                rock.GetComponent<Rigidbody2D>().bodyType = RigidbodyType2D.Static;
                rock.GetComponent<PolygonCollider2D>().points = new Vector2[]
                {
                    new(-4, -2), new(4, -2), new(4, 2), new(-4, 2), new(-4, half), new(3, half), new(3, -half), new(-4, -half)
                };
                miner.GetComponent<CircleCollider2D>().radius = MinerRadius;
                var body = miner.GetComponent<Rigidbody2D>();
                body.gravityScale = 0;
                miner.transform.position = new Vector2(-2, MinerRadius - half);
                body.position = miner.transform.position;
                Physics2D.SyncTransforms();

                var fieldType = Type.GetType("Hexagonia.Expedition.OreField, Assembly-CSharp", true);
                var motorType = fieldType.Assembly.GetType("Hexagonia.Expedition.ProspectorMotor", true);
                object motor = Activator.CreateInstance(motorType, Members, null,
                    new object[] { body, fieldRoot.AddComponent(fieldType) }, null);
                motorType.GetMethod("Reset", Members).Invoke(motor, null);
                MethodInfo move = motorType.GetMethod("Move", Members);
                PropertyInfo walking = motorType.GetProperty("Walking", Members);
                FieldInfo normal = motorType.GetField("_normal", Members);

                for (int i = 0; i < Steps; i++)
                {
                    move.Invoke(motor, new object[]
                    {
                        Vector2.right, i == 0, false, 0f, 3.8f, 16f, true, false, false, false, 1f, false
                    });
                    Assert.IsTrue((bool)walking.GetValue(motor), $"Опора потеряна на шаге {i}");
                    Assert.Greater(((Vector2)normal.GetValue(motor)).y, 0.5f, $"Переход на потолок на шаге {i}");
                    Physics2D.Simulate(Step);
                }
                Assert.Greater(body.position.x, 0.5f);
            }
            finally
            {
                Physics2D.simulationMode = mode;
                Object.DestroyImmediate(miner);
                Object.DestroyImmediate(rock);
                Object.DestroyImmediate(fieldRoot);
            }
        }
    }
}
