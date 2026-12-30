using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>
    /// Разворачивает корабль носом в другую сторону вокруг его вертикальной оси.
    /// Вид собирается из борта и носовой части, как у повёрнутого бруска. Физическое тело не меняется.
    /// </summary>
    internal sealed class ShipTurn
    {
        private const float Seconds = 0.55f;
        // Самое широкое сечение кабины. Сужающийся нос при развороте уходит за него.
        private const float CabinOffset = 0.68f;
        private const float HalfWidth = 0.42f;
        private const float SideShade = 0.28f;
        private readonly SpriteRenderer _shell;
        private readonly SpriteRenderer _side;
        private readonly SpriteRenderer _front;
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

        internal ShipTurn(SpriteRenderer shell, Sprite front)
        {
            _shell = shell;
            _side = CreateView("Борт", shell.sprite);
            _front = CreateView("Нос", front);
            _front.sortingOrder++;
        }

        /// <summary>Начинает разворот. Повторный вызов во время разворота ничего не меняет.</summary>
        internal bool TryBegin()
        {
            if (Active) return false;
            _from = _shell.flipX ? -1 : 1;
            _elapsed = 0;
            return true;
        }

        /// <summary>Сразу завершает разворот, например при посадке или загрузке рейса.</summary>
        internal void Finish()
        {
            if (!Active) return;
            _elapsed = Seconds;
            _shell.flipX = _from > 0;
            Show(false);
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
            float nose = Nose, depth = Mathf.Sin(Angle);
            _shell.flipX = nose < 0;
            Show(true);
            _side.transform.localPosition = new Vector3(-Mathf.Sign(nose) * HalfWidth * depth, 0, 0);
            _side.transform.localScale = new Vector3(nose, 1, 1);
            float light = 1 - SideShade * depth;
            _side.color = new Color(light, light, light);
            _front.transform.localPosition = new Vector3(nose * CabinOffset, 0, 0);
            _front.transform.localScale = new Vector3(Mathf.Max(0.001f, depth), 1, 1);
            _front.color = new Color(1, 1, 1, Mathf.InverseLerp(0.25f, 0.65f, depth));
        }

        private void Show(bool turning)
        {
            _shell.enabled = !turning;
            _side.enabled = _front.enabled = turning;
        }

        private SpriteRenderer CreateView(string name, Sprite sprite)
        {
            var view = new GameObject(name).AddComponent<SpriteRenderer>();
            view.transform.SetParent(_shell.transform, false);
            view.sprite = sprite;
            view.sharedMaterial = _shell.sharedMaterial;
            view.sortingLayerID = _shell.sortingLayerID;
            view.sortingOrder = _shell.sortingOrder;
            view.enabled = false;
            return view;
        }
    }
}
