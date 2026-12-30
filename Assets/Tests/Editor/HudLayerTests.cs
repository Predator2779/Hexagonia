using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.UI;

namespace Undergrid.Tests
{
    /// <summary>Проверяет, что слой HUD показывает элементы последнего кадра и не трогает неизменные.</summary>
    public sealed class HudLayerTests
    {
        private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private GameObject _root;
        private object _layer, _style;

        [SetUp]
        public void CreateLayer()
        {
            _root = new GameObject("HUD test");
            object canvas = Create("HudCanvas", _root.transform);
            _layer = Call(canvas, "AddLayer", "Слой");
            _style = Create("HudStyle", Resources.Load<Font>("NotoSans-Regular"), 12, TextAnchor.MiddleLeft, false);
        }

        [TearDown]
        public void DestroyLayer() => UnityEngine.Object.DestroyImmediate(_root);

        [Test]
        public void EveryFrameShowsOnlyItsOwnElementsInOrder()
        {
            Draw(null, "Топливо", "50%", null);
            CollectionAssert.AreEqual(new[] { null, "Топливо", "50%", null }, Shown());
            Draw("Энергия", null);
            CollectionAssert.AreEqual(new[] { "Энергия", null }, Shown());
            Draw();
            CollectionAssert.IsEmpty(Shown());
            Draw(null, "Топливо", "50%", null);
            CollectionAssert.AreEqual(new[] { null, "Топливо", "50%", null }, Shown());
        }

        [Test]
        public void SameFrameDoesNotRebuildElements()
        {
            Draw(null, "Топливо", "50%");
            int rebuilt = 0;
            foreach (var graphic in _root.GetComponentsInChildren<Graphic>())
            {
                graphic.RegisterDirtyVerticesCallback(() => rebuilt++);
                graphic.RegisterDirtyLayoutCallback(() => rebuilt++);
            }
            Draw(null, "Топливо", "50%");
            Assert.AreEqual(0, rebuilt);
            Draw(null, "Топливо", "49%");
            Assert.Greater(rebuilt, 0);
        }

        [Test]
        public void ElementKeepsItsPlaceFromTheTopLeftCorner()
        {
            Draw(null, "Топливо");
            foreach (var graphic in _root.GetComponentsInChildren<Graphic>())
            {
                var rect = graphic.rectTransform;
                Assert.AreEqual(new Vector2(60, 20), rect.sizeDelta);
                Assert.AreEqual(new Vector2(40, -40), rect.anchoredPosition);
                Assert.AreEqual(Vector2.up, ((RectTransform)rect.parent).anchorMin);
            }
        }

        // Плашка обозначена null, надпись — своим текстом.
        private void Draw(params string[] elements)
        {
            Call(_layer, "Begin");
            foreach (string text in elements)
                if (text == null) Call(_layer, "Fill", new Rect(10, 30, 60, 20), Color.white);
                else Call(_layer, "Text", new Rect(10, 30, 60, 20), text, Color.white, _style, 0f);
            Call(_layer, "End");
        }

        private List<string> Shown() => _root.GetComponentsInChildren<Graphic>()
            .Where(graphic => graphic.enabled).Select(graphic => (graphic as Text)?.text).ToList();

        // Expedition находится в Assembly-CSharp, которая недоступна через ссылку asmdef тестов.
        private static object Create(string type, params object[] arguments) => Activator.CreateInstance(
            Type.GetType($"Undergrid.Expedition.{type}, Assembly-CSharp", true), Members, null, arguments, null);
        private static object Call(object target, string name, params object[] arguments) =>
            target.GetType().GetMethod(name, Members).Invoke(target, arguments);
    }
}
