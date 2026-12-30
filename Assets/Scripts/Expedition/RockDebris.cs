using UnityEngine;

namespace Undergrid.Expedition
{
    /// <summary>Показывает осколки и пыль породы. В невесомости они медленно расходятся и гаснут, не участвуя в физике.</summary>
    internal sealed class RockDebris
    {
        private const int DustSide = 32;
        private readonly ParticleSystem _shards;
        private readonly ParticleSystem _dust;
        private readonly Material _shardMaterial;
        private readonly Material _dustMaterial;
        private readonly Texture2D _dustTexture;

        internal RockDebris(Transform root, Material source, Texture shard)
        {
            _dustTexture = CreateDust();
            _shardMaterial = Textured(source, shard);
            _dustMaterial = Textured(source, _dustTexture);
            _shards = Create(root, "Осколки породы", _shardMaterial, 420, 34, 0.55f, 1f, 0.55f);
            _dust = Create(root, "Пыль породы", _dustMaterial, 160, 33, 0.1f, 0.45f, 1f);
        }

        /// <summary>Разбрасывает осколки от точки.</summary>
        /// <param name="center">Место разрушения.</param>
        /// <param name="spread">Радиус, внутри которого появляются осколки.</param>
        /// <param name="outward">Общее направление разлёта, длина задаёт скорость.</param>
        /// <param name="velocity">Скорость породы, с которой осколки продолжают двигаться.</param>
        /// <param name="tint">Цвет породы.</param>
        /// <param name="count">Число осколков.</param>
        /// <param name="size">Размер самого крупного осколка в метрах.</param>
        internal void Shards(Vector2 center, float spread, Vector2 outward, Vector2 velocity, Color tint, int count, float size)
        {
            float speed = outward.magnitude;
            for (int i = 0; i < count; i++)
            {
                Vector2 offset = Random.insideUnitCircle;
                _shards.Emit(new ParticleSystem.EmitParams
                {
                    position = center + offset * spread,
                    velocity = velocity + outward * Random.Range(0.1f, 1f) + (offset + Random.insideUnitCircle * 0.5f) * (0.25f + speed * 0.55f),
                    startColor = Color.Lerp(tint, Color.white, Random.Range(0f, 0.28f)),
                    startLifetime = Random.Range(0.9f, 2.1f),
                    startSize = size * Random.Range(0.3f, 1f),
                    rotation = Random.Range(0f, 360f),
                    angularVelocity = Random.Range(-260f, 260f)
                }, 1);
            }
        }

        /// <summary>Поднимает облако пыли вдоль отрезка. Для точечного облака отрезок нулевой.</summary>
        internal void Dust(Vector2 center, Vector2 halfLine, Vector2 velocity, Color tint, int count, float size)
        {
            tint = Color.Lerp(tint, new Color(0.72f, 0.74f, 0.78f), 0.45f);
            tint.a = 0.34f;
            for (int i = 0; i < count; i++)
                _dust.Emit(new ParticleSystem.EmitParams
                {
                    position = center + halfLine * Random.Range(-1f, 1f) + Random.insideUnitCircle * (size * 0.25f),
                    velocity = velocity + Random.insideUnitCircle * (0.15f + size * 0.4f),
                    startColor = tint,
                    startLifetime = Random.Range(0.7f, 1.5f),
                    startSize = size * Random.Range(0.6f, 1.2f)
                }, 1);
        }

        /// <summary>Переносит частицы вместе с миром при пересечении границы сектора.</summary>
        internal void Shift(Vector2 offset)
        {
            Shift(_shards, offset);
            Shift(_dust, offset);
        }

        internal static void Shift(ParticleSystem system, Vector2 offset)
        {
            var particles = new ParticleSystem.Particle[system.particleCount];
            int count = system.GetParticles(particles);
            for (int i = 0; i < count; i++) particles[i].position += (Vector3)offset;
            system.SetParticles(particles, count);
        }

        internal void Release()
        {
            Object.Destroy(_shardMaterial);
            Object.Destroy(_dustMaterial);
            Object.Destroy(_dustTexture);
        }

        private static Material Textured(Material source, Texture texture) =>
            source ? new Material(source) { mainTexture = texture } : null;

        private static ParticleSystem Create(Transform root, string name, Material material, int limit, int order,
            float solidUntil, float startScale, float endScale)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(root, false);
            var particles = obj.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = limit;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(1, solidUntil), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var size = particles.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, startScale, 1, endScale));
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.sortingOrder = order;
            particles.Play();
            return particles;
        }

        private static Texture2D CreateDust()
        {
            var texture = new Texture2D(DustSide, DustSide, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[DustSide * DustSide];
            for (int y = 0; y < DustSide; y++)
            for (int x = 0; x < DustSide; x++)
            {
                float radius = new Vector2((x + 0.5f) / DustSide - 0.5f, (y + 0.5f) / DustSide - 0.5f).magnitude * 2f;
                pixels[y * DustSide + x] = new Color32(255, 255, 255, (byte)(255 * Mathf.SmoothStep(1, 0, radius)));
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return texture;
        }
    }
}
