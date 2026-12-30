using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Hexagonia.Expedition
{
    /// <summary>Шрифт, размер и выравнивание надписи HUD.</summary>
    internal sealed class HudStyle
    {
        internal readonly Font Font;
        internal readonly int Size;
        internal readonly TextAnchor Anchor;
        internal readonly bool Wrap;

        internal HudStyle(Font font, int size, TextAnchor anchor, bool wrap = false) =>
            (Font, Size, Anchor, Wrap) = (font, size, anchor, wrap);
    }

    /// <summary>
    /// Холст HUD с координатами от левого верхнего угла в единицах экрана 1024 × 576.
    /// Слои рисуются в порядке создания. Изменение в одном слое не пересобирает остальные.
    /// </summary>
    internal sealed class HudCanvas
    {
        private const float ReferenceWidth = 1024;
        private const float ReferenceHeight = 576;
        // Ниже терминала станции (1000) и меню рейса (1400).
        private const int SortingOrder = 500;
        private readonly Canvas _canvas;
        private readonly TextGenerator _measure = new();

        internal HudCanvas(Transform parent)
        {
            var root = new GameObject("HUD", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            root.transform.SetParent(parent, false);
            _canvas = root.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = SortingOrder;
            // Без привязки к пикселям мелкий текст размывается.
            _canvas.pixelPerfect = true;
            var scaler = root.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(ReferenceWidth, ReferenceHeight);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
        }

        /// <summary>Число пикселей экрана в единице холста.</summary>
        internal static float Scale => Mathf.Min(Screen.width / ReferenceWidth, Screen.height / ReferenceHeight);

        internal bool Visible { set { if (_canvas) _canvas.enabled = value; } }

        internal HudLayer AddLayer(string name) => new(_canvas.transform, name);

        /// <summary>Измеряет ширину надписи в одну строку.</summary>
        internal float Width(string text, HudStyle style)
        {
            var settings = Settings(style, 0);
            return _measure.GetPreferredWidth(text, settings) / settings.scaleFactor;
        }

        /// <summary>Измеряет высоту надписи с переносом по заданной ширине.</summary>
        internal float Height(string text, HudStyle style, float width)
        {
            var settings = Settings(style, width);
            return _measure.GetPreferredHeight(text, settings) / settings.scaleFactor;
        }

        private static TextGenerationSettings Settings(HudStyle style, float width) => new()
        {
            font = style.Font,
            fontSize = style.Size,
            textAnchor = style.Anchor,
            lineSpacing = 1,
            scaleFactor = Scale,
            generationExtents = new Vector2(width, 0),
            horizontalOverflow = style.Wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow,
            verticalOverflow = VerticalWrapMode.Overflow
        };
    }

    /// <summary>
    /// Принимает плашки и надписи кадра между <see cref="Begin"/> и <see cref="End"/> и меняет на холсте только то,
    /// что отличается от прошлого кадра. Более поздний элемент рисуется поверх предыдущих.
    /// </summary>
    internal sealed class HudLayer
    {
        private readonly RectTransform _root;
        private readonly List<Slot> _slots = new();
        private int _count, _shown;

        internal HudLayer(Transform canvas, string name)
        {
            // Вложенный Canvas отделяет часто меняющийся слой от неподвижных панелей.
            _root = (RectTransform)new GameObject(name, typeof(RectTransform), typeof(Canvas)).transform;
            _root.SetParent(canvas, false);
            _root.anchorMin = Vector2.zero;
            _root.anchorMax = Vector2.one;
            _root.offsetMin = _root.offsetMax = Vector2.zero;
        }

        internal void Begin() => _count = 0;

        internal void Fill(Rect area, Color tint) => Next().Fill(area, tint);

        /// <summary>Добавляет надпись. Угол в градусах отсчитывается по часовой стрелке вокруг середины области.</summary>
        internal void Text(Rect area, string value, Color tint, HudStyle style, float angle = 0) =>
            Next().Text(area, value, tint, style, angle);

        /// <summary>Скрывает элементы прошлого кадра, которых нет в этом.</summary>
        internal void End()
        {
            for (int i = _count; i < _shown; i++) _slots[i].Hide();
            _shown = _count;
        }

        private Slot Next()
        {
            if (_count == _slots.Count) _slots.Add(new Slot(_root));
            return _slots[_count++];
        }

        /// <summary>Место в порядке отрисовки: в разных кадрах на нём может быть плашка или надпись.</summary>
        private sealed class Slot
        {
            // Яркость текста в стандартном стиле IMGUI, под которую подобраны цвета HUD.
            private const float TextBrightness = 0.9f;
            private readonly RectTransform _root;
            private Image _fill;
            private Text _text;
            private Rect _fillArea, _textArea;
            private float _angle;

            internal Slot(Transform layer)
            {
                _root = (RectTransform)new GameObject("Элемент", typeof(RectTransform)).transform;
                _root.SetParent(layer, false);
                _root.anchorMin = _root.anchorMax = Vector2.up;
                _root.sizeDelta = Vector2.zero;
            }

            internal void Fill(Rect area, Color tint)
            {
                if (_text) _text.enabled = false;
                if (!_fill) _fill = Create<Image>("Плашка");
                _fill.enabled = true;
                // Цвета плашек заданы в линейном пространстве, а холст ждёт sRGB.
                _fill.color = tint.gamma;
                if (_fillArea == area) return;
                _fillArea = area;
                Place(_fill.rectTransform, area);
            }

            internal void Text(Rect area, string value, Color tint, HudStyle style, float angle)
            {
                if (_fill) _fill.enabled = false;
                if (!_text)
                {
                    _text = Create<Text>("Надпись");
                    _text.supportRichText = false;
                    _text.verticalOverflow = VerticalWrapMode.Overflow;
                }
                _text.enabled = true;
                _text.font = style.Font;
                _text.fontSize = style.Size;
                _text.alignment = style.Anchor;
                _text.horizontalOverflow = style.Wrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
                _text.color = new Color(tint.r * TextBrightness, tint.g * TextBrightness, tint.b * TextBrightness, tint.a);
                _text.text = value;
                if (_angle != angle)
                {
                    _angle = angle;
                    _text.rectTransform.localRotation = Quaternion.Euler(0, 0, -angle);
                }
                if (_textArea == area) return;
                _textArea = area;
                Place(_text.rectTransform, area);
            }

            internal void Hide()
            {
                if (_fill) _fill.enabled = false;
                if (_text) _text.enabled = false;
            }

            private T Create<T>(string name) where T : Graphic
            {
                var graphic = new GameObject(name, typeof(RectTransform), typeof(T)).GetComponent<T>();
                graphic.transform.SetParent(_root, false);
                graphic.rectTransform.sizeDelta = Vector2.zero;
                graphic.raycastTarget = false;
                return graphic;
            }

            private static void Place(RectTransform target, Rect area)
            {
                target.anchoredPosition = new Vector2(area.center.x, -area.center.y);
                target.sizeDelta = area.size;
            }
        }
    }
}
