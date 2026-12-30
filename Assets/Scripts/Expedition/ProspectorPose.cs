using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Анимирует только спрайт старателя, сохраняя физику и ориентацию камеры.</summary>
    internal sealed class ProspectorPose
    {
        private readonly SpriteRenderer _view;
        private const float RecoilDecay = 13f;
        private float _lean;
        private Vector2 _recoil;

        internal bool Flip { get => _view.flipX; set => _view.flipX = value; }

        internal ProspectorPose(SpriteRenderer source)
        {
            var visual = new GameObject("Поза старателя");
            visual.transform.SetParent(source.transform, false);
            _view = visual.AddComponent<SpriteRenderer>();
            _view.sprite = source.sprite;
            _view.color = source.color;
            _view.sharedMaterial = source.sharedMaterial;
            _view.sortingLayerID = source.sortingLayerID;
            _view.sortingOrder = source.sortingOrder;
            source.enabled = false;
        }

        /// <summary>Отводит фигурку от породы после удара. Физическое тело остаётся на месте: слабая гравитация не удержала бы его.</summary>
        /// <param name="away">Направление от породы в координатах старателя.</param>
        /// <param name="tool">Инструмент задаёт силу отдачи.</param>
        internal void Recoil(Vector2 away, FirstFlight.MiningTool tool)
        {
            _recoil = tool switch
            {
                FirstFlight.MiningTool.Drill => Random.insideUnitCircle * 0.016f + away.normalized * 0.008f,
                FirstFlight.MiningTool.Cutter => away.normalized * 0.006f,
                _ => away.normalized * 0.055f
            };
        }

        internal void Draw(Vector2 localThrust)
        {
            float desired = Mathf.Clamp(-localThrust.x * 2f, -11f, 11f);
            _lean = Mathf.Lerp(_lean, desired, 1 - Mathf.Exp(-11f * Time.deltaTime));
            _recoil *= Mathf.Exp(-RecoilDecay * Time.deltaTime);
            _view.transform.localPosition = _recoil;
            _view.transform.localRotation = Quaternion.Euler(0, 0, _lean);
        }
    }
}
