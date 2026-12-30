using System;
using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет, что астероид на экране движется так же плавно, как корабль и старатель.</summary>
    public sealed class AsteroidMotionTests
    {
        // Кадров больше, чем шагов физики, поэтому часть кадров приходится между шагами.
        private const int FrameRate = 120;
        private const int Frames = 40;

        [UnityTest]
        public IEnumerator DrawnRockKeepsPaceWithShipBetweenPhysicsSteps()
        {
            yield return new EnterPlayMode();
            var ship = new GameObject("Ship", typeof(Rigidbody2D));
            var rock = new GameObject("Rock");
            Time.captureFramerate = FrameRate;
            try
            {
                var carrier = ship.GetComponent<Rigidbody2D>();
                carrier.interpolation = RigidbodyInterpolation2D.Interpolate;
                var asteroid = (Behaviour)rock.AddComponent(Type.GetType("Hexagonia.Expedition.Asteroid, Assembly-CSharp", true));
                // Породы у тела нет, поэтому его обновление выключаем: проверяется только движение.
                asteroid.enabled = false;
                foreach (var body in new[] { carrier, rock.GetComponent<Rigidbody2D>() })
                {
                    body.gravityScale = 0;
                    body.linearVelocity = Vector2.right * 5;
                }
                float start = ship.transform.position.x;
                for (int i = 0; i < Frames; i++)
                {
                    yield return null;
                    Assert.AreEqual(ship.transform.position.x, rock.transform.position.x, 0.001f, "Кадр " + i);
                }
                Assert.Greater(ship.transform.position.x, start + 1);
            }
            finally
            {
                Time.captureFramerate = 0;
                Object.Destroy(ship);
                Object.Destroy(rock);
            }
            yield return new ExitPlayMode();
        }
    }
}
