using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Undergrid.Expedition;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, с чем сталкиваются куски добытой руды.</summary>
    public sealed class LooseOreTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        // Слой поля астероидов и опоры станции в сцене Expedition.
        private const int RockLayer = 2;

        [UnityTest]
        public IEnumerator PiledOreRestsOnRockWithoutPushingOtherOre()
        {
            yield return new EnterPlayMode();
            var scene = SceneManager.CreateScene("Loose ore", new CreateSceneParameters(LocalPhysicsMode.Physics2D));
            var root = new GameObject("Effects");
            var miner = new GameObject("Miner", typeof(Rigidbody2D), typeof(CircleCollider2D));
            var rock = new GameObject("Rock", typeof(BoxCollider2D)) { layer = RockLayer };
            foreach (var item in new[] { root, miner, rock }) SceneManager.MoveGameObjectToScene(item, scene);
            try
            {
                miner.transform.position = Vector2.up * 20;
                rock.transform.localScale = new Vector3(10, 1, 1);
                var type = Type.GetType("Undergrid.Expedition.FlightEffects, Assembly-CSharp", true);
                var effects = Activator.CreateInstance(type, Members, null,
                    new object[] { root.transform, miner.GetComponent<Rigidbody2D>(), null }, null);
                var drop = type.GetMethod("Drop", Members);
                for (int i = 0; i < 2; i++)
                    drop.Invoke(effects, new object[]
                    {
                        Color.white, Vector3.one * 0.32f, new Vector2(0, 1), Vector2.zero, new Vector2(0, 0),
                        new CargoKind("stone", "Порода", 1), 1
                    });

                var pieces = root.GetComponentsInChildren<Rigidbody2D>();
                Assert.AreEqual(2, pieces.Length);
                foreach (var piece in pieces)
                {
                    piece.position = new Vector2(0, 1);
                    piece.linearVelocity = Vector2.down * 2;
                    piece.angularVelocity = 0;
                }
                bool landed = false;
                for (int step = 0; step < 60; step++)
                {
                    Assert.IsTrue(scene.GetPhysicsScene2D().Simulate(0.02f));
                    landed |= AllTouch(pieces, rock.GetComponent<Collider2D>());
                    Assert.IsFalse(pieces[0].IsTouching(pieces[1].GetComponent<Collider2D>()));
                }
                Assert.IsTrue(landed, "Руда прошла сквозь породу");
                Assert.IsTrue(pieces.All(piece => piece.position.y > 0.5f));
                Assert.AreEqual(pieces[0].position, pieces[1].position);
            }
            finally { SceneManager.UnloadSceneAsync(scene); }
            yield return new ExitPlayMode();
        }

        // Замыкание в самом тесте не переживает перезагрузку домена при входе в Play Mode.
        private static bool AllTouch(Rigidbody2D[] pieces, Collider2D surface) => pieces.All(piece => piece.IsTouching(surface));
    }
}
