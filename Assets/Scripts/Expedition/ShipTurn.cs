using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>
    /// Разворачивает корабль носом в другую сторону вокруг его вертикальной оси.
    /// Показывает нарисованные кадры от борта до вида спереди, вторая половина разворота зеркальна. Физическое тело не меняется.
    /// </summary>
    internal sealed class ShipTurn
    {
        private const float Seconds = 0.7f;
        private const int Frames = 6;
        private readonly SpriteRenderer _shell;
        private readonly Sprite _side;
        private readonly Sprite[] _frames = new Sprite[Frames];
        private float _elapsed = Seconds;
        private float _from = 1;

        /// <summary>Корабль сейчас разворачивается.</summary>
        internal bool Active => _elapsed < Seconds;

        /// <summary>Проекция носа на плоскость полёта: 1 — вправо, −1 — влево, 0 — на игрока.</summary>
        internal float Nose => Active ? _from * Mathf.Cos(Angle) : _shell.flipX ? -1 : 1;

        /// <summary>Угол носа вокруг вертикальной оси, градусы: 0 — вправо, 180 — влево.</summary>
        internal float Heading => Mathf.Acos(Mathf.Clamp(Nose, -1, 1)) * Mathf.Rad2Deg;

        /// <summary>Струи маневровых: положительные разгоняют разворот, отрицательные гасят.</summary>
        internal float Yaw => !Active ? 0 : _elapsed < Seconds * 0.35f ? 1 : _elapsed > Seconds * 0.65f ? -1 : 0;

        private float Angle => Mathf.PI * Mathf.SmoothStep(0, 1, _elapsed / Seconds);

        /// <param name="shell">Спрайт корпуса, вид сбоку.</param>
        /// <param name="sheet">Кадры в один ряд с равным шагом угла. Последний показывает корабль спереди.</param>
        internal ShipTurn(SpriteRenderer shell, Texture2D sheet)
        {
            _shell = shell;
            _side = shell.sprite;
            float width = (float)sheet.width / Frames;
            for (int i = 0; i < Frames; i++)
                _frames[i] = Sprite.Create(sheet, new Rect(i * width, 0, width, sheet.height), Vector2.one * 0.5f,
                    _side.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        }

        /// <summary>Начинает разворот. Повторный вызов во время разворота ничего не меняет.</summary>
        internal void TryBegin()
        {
            if (Active) return;
            _from = _shell.flipX ? -1 : 1;
            _elapsed = 0;
        }

        /// <summary>Сразу завершает разворот, например при посадке или загрузке рейса.</summary>
        internal void Finish()
        {
            if (!Active) return;
            _elapsed = Seconds;
            _shell.flipX = _from > 0;
            _shell.sprite = _side;
        }

        internal void Advance(float seconds)
        {
            if (!Active) return;
            if (_elapsed + seconds >= Seconds)
            {
                Finish();
                return;
            }
            _elapsed += seconds;
            float nose = Nose;
            _shell.flipX = nose < 0;
            int frame = Mathf.RoundToInt(Mathf.Acos(Mathf.Abs(nose)) / (Mathf.PI * 0.5f) * Frames);
            _shell.sprite = frame == 0 ? _side : _frames[frame - 1];
        }

        internal void Release()
        {
            foreach (Sprite frame in _frames) Object.Destroy(frame);
        }
    }
}
