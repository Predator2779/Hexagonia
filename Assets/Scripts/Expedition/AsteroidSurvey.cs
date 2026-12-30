using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Состояние блока под инструментом в координатах тела.</summary>
    internal readonly struct ToolMark
    {
        /// <summary>Значение вспышки, при котором блок целиком белеет перед разрушением.</summary>
        internal const float Shattered = 2f;
        internal readonly Vector2 Cell, Bite;
        internal readonly float Size, Progress, Flash;
        internal readonly bool Hot;

        /// <param name="cell">Центр блока.</param>
        /// <param name="bite">Место первого удара, от него расходятся трещины.</param>
        /// <param name="size">Диаметр блока.</param>
        /// <param name="progress">Доля выполненной работы.</param>
        /// <param name="flash">Вспышка от удара, от нуля до единицы, или <see cref="Shattered"/>.</param>
        /// <param name="hot">Блок раскалён лазером.</param>
        internal ToolMark(Vector2 cell, Vector2 bite, float size, float progress, float flash, bool hot) =>
            (Cell, Bite, Size, Progress, Flash, Hot) = (cell, bite, size, progress, flash, hot);
    }

    /// <summary>Хранит карту вскрытой породы и последний импульс сканера в координатах тела.</summary>
    internal sealed class AsteroidSurvey
    {
        internal float Extent { get; }
        private readonly int _resolution;
        internal const float DigRadius = 0.78f;
        private const float DigFeather = 0.31f;
        private const float GrowTime = 0.36f;
        private const float FadeTime = 1.1f;
        private static readonly int Excavation = Shader.PropertyToID("_Excavation");
        private static readonly int HasExcavation = Shader.PropertyToID("_HasExcavation");
        private static readonly int Tool = Shader.PropertyToID("_Tool");
        private static readonly int ToolBite = Shader.PropertyToID("_ToolBite");
        private static readonly int Scan = Shader.PropertyToID("_Scan");
        /// <summary>Степень вскрытия породы, один байт на точку: шейдер читает только красный канал.</summary>
        private Texture2D _mask;
        private bool _maskDirty;
        private Vector2 _scanCenter;
        private float _scanRadius;
        private float _scanStart;
        private float _scanEnd;

        private readonly Shader _shader;
        internal Color Tint { get; set; }
        internal Material Material { get; private set; }

        internal AsteroidSurvey(Shader shader, AsteroidSurvey source, float extent)
        {
            Extent = source?.Extent ?? Mathf.Max(40f, extent);
            _resolution = Extent > 100f ? 512 : 256;
            _shader = shader;
            if (source == null) return;
            _scanCenter = source._scanCenter;
            _scanRadius = source._scanRadius;
            _scanStart = source._scanStart;
            _scanEnd = source._scanEnd;
        }

        private System.Collections.Generic.HashSet<(int q, int r)>.Enumerator _excavations;
        private bool _restoring;
        internal bool Scanning => _scanEnd > Time.time;
        internal bool NeedsUpload => _maskDirty;

        private Asteroid _owner;
        private bool _shared;

        private void CreateMaterial(Asteroid body)
        {
            _owner = body;
            Material = body.Field.Surfaces.Shell(_shader, Tint);
            _shared = true;
            if (Scanning) MakeLocal();
        }

        private void MakeLocal()
        {
            if (!_shared) return;
            _shared = false;
            Material = new Material(Material);
            Material.SetFloat("_ExcavationExtent", Extent);
            _owner.Geometry?.SetMaterial(Material);
        }

        internal bool PrepareVisuals(Asteroid body)
        {
            if (!Material)
            {
                CreateMaterial(body);
                _excavations = body.Excavated.GetEnumerator();
                _restoring = true;
            }
            if (_restoring)
            {
                for (int i = 0; i < 32; i++)
                {
                    if (!_excavations.MoveNext())
                    {
                        _excavations.Dispose();
                        _excavations = default;
                        _restoring = false;
                        break;
                    }
                    MarkExcavation(body.Layout.Center(_excavations.Current));
                }
                if (_restoring || _maskDirty) return false;
            }
            if (!_maskDirty) return true;
            ApplyExcavation();
            return false;
        }

        internal void LoadVisuals(Asteroid body)
        {
            if (Material) return;
            CreateMaterial(body);
            foreach (var key in body.Excavated) MarkExcavation(body.Layout.Center(key));
        }

        /// <summary>Передаёт обломку готовую карту выработки исходного тела вместо повторной отметки каждой клетки.</summary>
        internal void CopyExcavation(AsteroidSurvey source, Asteroid body)
        {
            if (Material || !source._mask) return;
            CreateMaterial(body);
            CreateMask();
            _mask.GetRawTextureData<byte>().CopyFrom(source._mask.GetRawTextureData<byte>());
            _maskDirty = true;
        }

        private void AllocateMask()
        {
            CreateMask();
            var pixels = _mask.GetRawTextureData<byte>();
            for (int i = 0; i < pixels.Length; i++) pixels[i] = 0;
        }

        private void CreateMask()
        {
            MakeLocal();
            _mask = new Texture2D(_resolution, _resolution, TextureFormat.R8, false, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Clamp
            };
            Material.SetTexture(Excavation, _mask);
            Material.SetFloat(HasExcavation, 1f);
        }

        internal void MarkExcavation(Vector2 center)
        {
            if (!Material) return;
            if (!_mask) AllocateMask();
            _maskDirty = true;
            float pixelsPerUnit = _resolution / Extent;
            Vector2 pixel = (center / Extent + Vector2.one * 0.5f) * _resolution - Vector2.one * 0.5f;
            int xMin = Mathf.Max(0, Mathf.FloorToInt(pixel.x - DigRadius * pixelsPerUnit));
            int xMax = Mathf.Min(_resolution - 1, Mathf.CeilToInt(pixel.x + DigRadius * pixelsPerUnit));
            int yMin = Mathf.Max(0, Mathf.FloorToInt(pixel.y - DigRadius * pixelsPerUnit));
            int yMax = Mathf.Min(_resolution - 1, Mathf.CeilToInt(pixel.y + DigRadius * pixelsPerUnit));

            var pixels = _mask.GetRawTextureData<byte>();
            for (int y = yMin; y <= yMax; y++)
            for (int x = xMin; x <= xMax; x++)
            {
                float distance = Vector2.Distance(new Vector2(x, y), pixel) / pixelsPerUnit;
                float edge = Mathf.InverseLerp(DigRadius - DigFeather, DigRadius, distance);
                byte reveal = (byte)Mathf.RoundToInt((1 - Mathf.SmoothStep(0, 1, edge)) * byte.MaxValue);
                int index = y * _resolution + x;
                if (reveal > pixels[index]) pixels[index] = reveal;
            }
        }

        internal void ApplyExcavation()
        {
            if (!_maskDirty) return;
            _mask.Apply(false);
            _maskDirty = false;
        }

        internal void Pulse(Vector2 center, float radius, float duration)
        {
            _scanCenter = center;
            _scanRadius = radius;
            _scanStart = Time.time;
            _scanEnd = _scanStart + duration;
        }

        internal bool IsVisible(Vector2 local)
        {
            Vector2 uv = local / Extent + Vector2.one * 0.5f;
            if (_mask && _mask.GetPixelBilinear(uv.x, uv.y).r >= 0.4f) return true;
            float age = Time.time - _scanStart;
            float distance = _scanRadius * Mathf.SmoothStep(0, 1, Mathf.Clamp01(age / GrowTime));
            return _scanEnd - Time.time > 0.45f && (local - _scanCenter).sqrMagnitude <= distance * distance;
        }

        /// <summary>Показывает след инструмента на одном блоке. Значение по умолчанию убирает след.</summary>
        internal void ShowTool(in ToolMark mark)
        {
            if (!Material || (_shared && mark.Progress == 0)) return;
            MakeLocal();
            Material.SetVector(Tool, new Vector4(mark.Cell.x, mark.Cell.y, mark.Progress, mark.Flash));
            Material.SetVector(ToolBite, new Vector4(mark.Bite.x, mark.Bite.y, mark.Size, mark.Hot ? 1 : 0));
        }

        internal void Draw()
        {
            if (!Material) return;
            if (_scanEnd == 0) return;
            MakeLocal();
            float growth = Mathf.SmoothStep(0, 1, Mathf.Clamp01((Time.time - _scanStart) / GrowTime));
            float fade = Mathf.SmoothStep(0, 1, Mathf.Clamp01((_scanEnd - Time.time) / FadeTime));
            Material.SetVector(Scan, new Vector4(_scanCenter.x, _scanCenter.y, _scanRadius * growth, fade));
            if (fade == 0) _scanEnd = 0;
        }

        internal void Release()
        {
            if (!_shared) Object.Destroy(Material);
            _owner = null;
            _shared = false;
            Object.Destroy(_mask);
            _excavations.Dispose();
            _excavations = default;
            _restoring = false;
            Material = null;
            _mask = null;
            _maskDirty = false;
        }
    }
}
