using System;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, что плотность утяжеляет тело в физике, но не меняет массу в сохранении.</summary>
    public sealed class AsteroidMassTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private const float StoredMass = 30f, StoredInertia = 12f, Density = 3f;

        [Test]
        public void DensityAppliesToOldSavesWithoutChangingStoredMass()
        {
            var fieldRoot = new GameObject("Field");
            var rock = new GameObject("Rock", typeof(Rigidbody2D));
            fieldRoot.SetActive(false);
            try
            {
                var fieldType = Type.GetType("Undergrid.Expedition.OreField, Assembly-CSharp", true);
                var rockType = fieldType.Assembly.GetType("Undergrid.Expedition.Asteroid", true);
                var storedType = fieldType.Assembly.GetType("Undergrid.Expedition.RunArchive+Body", true);
                var field = fieldRoot.AddComponent(fieldType);
                fieldType.GetField("_bodyDensity", Members).SetValue(field, Density);
                var asteroid = rock.AddComponent(rockType);
                var body = rock.GetComponent<Rigidbody2D>();
                rockType.GetProperty("Body", Members).SetValue(asteroid, body);
                object loaded = Activator.CreateInstance(storedType), saved = Activator.CreateInstance(storedType);
                storedType.GetField("mass").SetValue(loaded, StoredMass);
                storedType.GetField("inertia").SetValue(loaded, StoredInertia);

                rockType.GetMethod("RestoreStatistics", Members).Invoke(asteroid, new[] { loaded, field });
                rockType.GetMethod("CaptureStatistics", Members).Invoke(asteroid, new[] { saved });

                Assert.AreEqual(StoredMass * Density, body.mass, 0.01f);
                Assert.AreEqual(StoredInertia * Density, body.inertia, 0.01f);
                Assert.AreEqual(StoredMass, (float)storedType.GetField("mass").GetValue(saved), 0.01f);
                Assert.AreEqual(StoredInertia, (float)storedType.GetField("inertia").GetValue(saved), 0.01f);
            }
            finally
            {
                Object.DestroyImmediate(rock);
                Object.DestroyImmediate(fieldRoot);
            }
        }
    }
}
