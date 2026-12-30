using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using Hexagonia.Expedition;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace Hexagonia.Tests
{
    /// <summary>Проверяет состав дрейфующих находок, их размещение в поле и сохранение.</summary>
    public sealed class DriftingFindsTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
        private const int Seeds = 300;
        private static readonly string[] OreFields = { "_ore", "_silver", "_amethyst", "_iron", "_coal", "_gold", "_platinum", "_crystal" };

        [Test]
        public void FindsRepeatForSameSeed([Values] bool cluster)
        {
            for (int seed = 0; seed < Seeds; seed++)
            {
                Assert.AreEqual(DriftingFinds.PickOre(new System.Random(seed)), DriftingFinds.PickOre(new System.Random(seed)));
                CollectionAssert.AreEqual(DriftingFinds.Compose(new System.Random(seed), cluster),
                    DriftingFinds.Compose(new System.Random(seed), cluster));
            }
        }

        [Test]
        public void PiecesStayApartInsideTheFind([Values] bool cluster)
        {
            float radius = cluster ? DriftingFinds.ClusterRadius : DriftingFinds.SingleRadius;
            for (int seed = 0; seed < Seeds; seed++)
            {
                var pieces = DriftingFinds.Compose(new System.Random(seed), cluster);
                Assert.IsNotEmpty(pieces);
                if (cluster) Assert.IsTrue(pieces.Any(p => p.Cells > 0) && pieces.Any(p => p.Cells == 0), $"Зерно {seed}");
                for (int i = 0; i < pieces.Count; i++)
                {
                    var piece = pieces[i];
                    Assert.LessOrEqual(new Vector2(piece.X, piece.Y).magnitude, radius);
                    Assert.IsTrue(piece.Cells > 0 ? piece.Units == 0 : piece.Units > 0);
                    for (int j = 0; j < i; j++)
                        Assert.GreaterOrEqual(Vector2.Distance(new Vector2(piece.X, piece.Y), new Vector2(pieces[j].X, pieces[j].Y)), 0.74f);
                }
            }
        }

        [Test]
        public void EveryOreIsFoundAndCommonOreIsMoreFrequent()
        {
            var random = new System.Random(5);
            var counts = new int[OreFields.Length + 1];
            for (int i = 0; i < 5000; i++) counts[DriftingFinds.PickOre(random)]++;
            Assert.Zero(counts[0], "Пустая порода не находка");
            Assert.IsTrue(counts.Skip(1).All(count => count > 0));
            Assert.Greater(counts[1], counts[7] * 4, "Медь встречается намного чаще платины");
        }

        [UnityTest]
        public IEnumerator FieldPlacesOreAndSaveKeepsIt()
        {
            yield return new EnterPlayMode();
            var assembly = Type.GetType("Hexagonia.Expedition.OreField, Assembly-CSharp", true).Assembly;
            var fieldType = assembly.GetType("Hexagonia.Expedition.OreField", true);
            var archive = assembly.GetType("Hexagonia.Expedition.RunArchive", true);
            var bodyType = assembly.GetType("Hexagonia.Expedition.Asteroid", true);
            var pending = archive.GetField("_pending", Members);
            var root = new GameObject("Field");
            var effectsRoot = new GameObject("Effects");
            var miner = new GameObject("Miner", typeof(Rigidbody2D), typeof(CircleCollider2D));
            try
            {
                // С ожидающим снимком поле готовит районы, но не создаёт стартовые тела.
                pending.SetValue(null, Activator.CreateInstance(pending.FieldType));
                root.SetActive(false);
                var field = root.AddComponent(fieldType);
                SetMaterial(field, "_rock", "stone", 0);
                foreach (string name in OreFields) SetMaterial(field, name, name.Substring(1), 5);
                root.SetActive(true);
                pending.SetValue(null, null);

                for (int region = 0; region < 40; region++) Call(field, "PlaceFinds", region);

                var lumps = ((IEnumerable)fieldType.GetField("_bodies", Members).GetValue(field)).Cast<Component>().ToArray();
                Assert.IsNotEmpty(lumps);
                foreach (Component lump in lumps)
                {
                    int code = (int)bodyType.GetProperty("LumpCode", Members).GetValue(lump);
                    var cells = ((IDictionary)bodyType.GetField("Cells", Members).GetValue(lump)).Values.Cast<object>().ToArray();
                    Assert.That(cells.Length, Is.InRange(1, 3));
                    object material = Call(field, "MaterialAt", code);
                    foreach (object cell in cells)
                        Assert.AreSame(material, cell.GetType().GetField("Material", Members).GetValue(cell));
                    Assert.Greater(((Vector2)bodyType.GetProperty("DriftVelocity", Members).GetValue(lump)).magnitude, 0);
                }

                object data = Call(field, "CaptureBody", lumps[0], Time.time);
                data = JsonUtility.FromJson(JsonUtility.ToJson(data), data.GetType());
                object restored = Call(field, "RestoreBody", data, 9, 4);
                foreach (string name in new[] { "LumpCode", "DisplayName", "IsDebris" })
                    Assert.AreEqual(bodyType.GetProperty(name, Members).GetValue(lumps[0]), bodyType.GetProperty(name, Members).GetValue(restored));

                var effectsType = assembly.GetType("Hexagonia.Expedition.FlightEffects", true);
                object first = CreateEffects(effectsType, effectsRoot, miner), second = CreateEffects(effectsType, effectsRoot, miner);
                var take = fieldType.GetMethod("TryTakeFreeOre", Members);
                int loose = 0;
                for (var arguments = new object[1]; (bool)take.Invoke(field, arguments); loose++)
                    Call(first, "AddFreeOre", arguments[0]);
                Assert.Greater(loose, 0);
                var saved = (IList)Call(first, "CaptureDrops");
                Assert.AreEqual(loose, saved.Count);
                foreach (object drop in saved)
                    Call(second, "RestoreDrop", JsonUtility.FromJson(JsonUtility.ToJson(drop), drop.GetType()));
                var loaded = (IList)Call(second, "CaptureDrops");
                Assert.AreEqual(loose, loaded.Count);
                for (int i = 0; i < loose; i++) Assert.AreEqual(JsonUtility.ToJson(saved[i]), JsonUtility.ToJson(loaded[i]));
                Assert.IsTrue((bool)saved[0].GetType().GetField("drifting").GetValue(saved[0]));
            }
            finally
            {
                pending.SetValue(null, null);
                Object.Destroy(root);
                Object.Destroy(effectsRoot);
                Object.Destroy(miner);
            }
            yield return new ExitPlayMode();
        }

        private static object CreateEffects(Type type, GameObject root, GameObject miner) => Activator.CreateInstance(type, Members, null,
            new object[] { root.transform, miner.GetComponent<Rigidbody2D>(), null }, null);

        private static void SetMaterial(object field, string name, string id, int value)
        {
            var target = field.GetType().GetField(name, Members);
            var material = ScriptableObject.CreateInstance(target.FieldType);
            target.FieldType.GetField("Id").SetValue(material, id);
            target.FieldType.GetField("Value").SetValue(material, value);
            target.SetValue(field, material);
        }

        private static object Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, Members).Invoke(target, arguments);
    }
}
