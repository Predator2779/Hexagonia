using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Рисует переднюю и заднюю опоры корабля. Каждая выдвигается до своей точки на поверхности.</summary>
    internal sealed class LandingGear
    {
        /// <summary>Расстояние от центра корабля до передней опоры, м.</summary>
        internal const float FrontReach = 1.5f;

        /// <summary>Расстояние от центра корабля до задней опоры, м.</summary>
        internal const float RearReach = 1.27f;

        /// <summary>Расстояние от центра корабля до днища, м.</summary>
        internal const float Belly = 0.74f;
        private const float Stowed = 0.09f;
        private const float ExtendSpeed = 1.9f;
        private const float PadThickness = 0.0625f;
        private const float SleeveLength = 0.09f;
        private static readonly Color SleeveColor = new Color32(0x57, 0x75, 0x84, 0xff);
        private static readonly Color PistonColor = new Color32(0x34, 0x4e, 0x61, 0xff);
        private static readonly Color PadColor = new Color32(0x8d, 0xa5, 0xab, 0xff);
        private readonly Sprite _block;
        private readonly Leg _front, _rear;
        private readonly float _scale;

        private sealed class Leg
        {
            internal Transform Sleeve, Piston, Pad;
            internal float Length = Stowed;
        }

        internal LandingGear(SpriteRenderer shell)
        {
            _scale = Mathf.Abs(shell.transform.lossyScale.y);
            _block = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.one * 0.5f, 1);
            _front = CreateLeg(shell);
            _rear = CreateLeg(shell);
        }

        /// <summary>Двигает опоры к нужной длине и ставит их под корпус.</summary>
        /// <param name="nose">Проекция носа на плоскость полёта из <see cref="ShipTurn.Nose"/>.</param>
        /// <param name="lengths">Длина передней и задней опоры, м. Ноль убирает опору.</param>
        internal void Draw(float nose, Vector2 lengths, float seconds)
        {
            // При развороте ширина опор сжимается вместе с бортом.
            float width = Mathf.Max(0.35f, Mathf.Abs(nose));
            Place(_front, nose * FrontReach, width, lengths.x, seconds);
            Place(_rear, -nose * RearReach, width, lengths.y, seconds);
        }

        internal void Release() => Object.Destroy(_block);

        private void Place(Leg leg, float offset, float width, float length, float seconds)
        {
            leg.Length = Mathf.MoveTowards(leg.Length, Mathf.Max(Stowed, length), ExtendSpeed * seconds);
            float x = offset / _scale, belly = -Belly / _scale, reach = leg.Length / _scale;
            float sleeve = Mathf.Min(SleeveLength, reach);
            Stretch(leg.Sleeve, x, belly - sleeve * 0.5f, 0.44f * width, sleeve);
            Stretch(leg.Piston, x, belly - reach * 0.5f, 0.19f * width, reach);
            Stretch(leg.Pad, x, belly - reach + PadThickness * 0.5f, 0.53f * width, PadThickness);
        }

        private static void Stretch(Transform part, float x, float y, float width, float height)
        {
            part.localPosition = new Vector3(x, y, 0);
            part.localScale = new Vector3(width, height, 1);
        }

        private Leg CreateLeg(SpriteRenderer shell) => new()
        {
            Piston = CreatePart(shell, PistonColor, 3),
            Sleeve = CreatePart(shell, SleeveColor, 2),
            Pad = CreatePart(shell, PadColor, 2)
        };

        private Transform CreatePart(SpriteRenderer shell, Color color, int depth)
        {
            var part = new GameObject("Опора").AddComponent<SpriteRenderer>();
            part.transform.SetParent(shell.transform, false);
            part.sprite = _block;
            part.color = color;
            part.sharedMaterial = shell.sharedMaterial;
            part.sortingLayerID = shell.sortingLayerID;
            part.sortingOrder = shell.sortingOrder - depth;
            return part.transform;
        }
    }
}
