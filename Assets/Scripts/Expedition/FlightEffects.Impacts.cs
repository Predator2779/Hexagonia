using DG.Tweening;
using UnityEngine;

namespace Undergrid.Expedition
{
    internal sealed partial class FlightEffects
    {
        private const float FlashSeconds = 0.16f;
        private const float LargeSplitArea = 6f;
        private const float WeakImpact = 0.06f;
        private const float ImpactPause = 0.12f;
        private static readonly Color HotColor = new(1f, 0.55f, 0.2f);
        private readonly CameraShake _shake = new();
        private readonly RockDebris _debris;
        private Asteroid _aimAsteroid;
        private RockCell _bittenCell;
        private Vector2 _bite;
        private float _toolFlashUntil;
        private float _nextImpact;

        /// <summary>Возвращает смещение камеры в долях половины высоты экрана.</summary>
        internal Vector2 AdvanceShake(float seconds) => _shake.Advance(seconds);

        /// <summary>Показывает прицельную линию и состояние блока под инструментом.</summary>
        /// <param name="visible">Старатель вне корабля и может копать.</param>
        /// <param name="origin">Положение старателя на экране.</param>
        /// <param name="end">Точка касания породы.</param>
        /// <param name="target">Блок, который копают или который вот-вот рассыплется.</param>
        /// <param name="progress">Доля выполненной работы.</param>
        /// <param name="cracked">Последний удар уже нанесён, блок держится белым перед разрушением.</param>
        /// <param name="tool">Выбранный инструмент.</param>
        internal void Aim(bool visible, Vector2 origin, Vector2 end, RockCell target, float progress, bool cracked,
            FirstFlight.MiningTool tool)
        {
            Vector2 ray = end - origin;
            Vector2 direction = ray.normalized;
            float distance = ray.magnitude;
            float flash = ToolFlash();

            bool laser = tool == FirstFlight.MiningTool.Cutter && progress > 0;
            Color tint = laser ? new Color(0.39f, 0.96f, 1f) : progress > 0 ? SaleColor : ScanColor;
            for (int i = 0; i < _dashes.Length; i++)
            {
                float start = 0.26f + i * DashPeriod;
                LineRenderer dash = _dashes[i];
                dash.enabled = visible && start < distance && (!laser || i == 0);
                if (!dash.enabled) continue;
                // Луч толстеет по мере нагрева и мерцает.
                dash.widthMultiplier = laser ? Mathf.Lerp(0.03f, 0.075f, progress) * (0.85f + 0.3f * flash)
                    : Mathf.Lerp(0.018f, 0.031f, flash);
                dash.startColor = dash.endColor = Color.Lerp(tint, Color.white, flash * 0.7f);
                dash.SetPosition(0, origin + start * direction);
                dash.SetPosition(1, laser ? end : origin + Mathf.Min(start + DashLength, distance) * direction);
            }

            Asteroid asteroid = visible && target != null && target.Active && (progress > 0 || cracked) ? target.Owner : null;
            if (_aimAsteroid && _aimAsteroid != asteroid) _aimAsteroid.Survey.ShowTool(default);
            _aimAsteroid = asteroid;
            if (!asteroid) return;
            asteroid.Survey.ShowTool(new ToolMark(target.Center, _bittenCell == target ? _bite : target.Center,
                target.Diameter, cracked ? 1 : progress, cracked ? ToolMark.Shattered : flash,
                tool == FirstFlight.MiningTool.Cutter));
        }

        /// <summary>Отмечает удар инструмента: скол, вспышка, осколки, звук и толчок камеры.</summary>
        /// <param name="progress">Доля нанесённых ударов вместе с этим. Последний удар звучит ниже и громче.</param>
        internal void Strike(RockCell cell, Vector2 contact, Vector2 miner, Color tint, FirstFlight.MiningTool tool, float progress)
        {
            _toolFlashUntil = Time.time + FlashSeconds;
            if (_bittenCell != cell)
            {
                // Трещины расходятся от первого скола, даже если прицел потом сдвинулся.
                _bittenCell = cell;
                _bite = cell.Owner.Body.GetPoint(contact);
            }
            bool last = progress >= 1f;
            bool ore = cell.Material.Value > 0;
            Vector2 outward = (miner - contact).normalized;
            Vector2 velocity = cell.Owner.Body.GetPointVelocity(contact);
            switch (tool)
            {
                case FirstFlight.MiningTool.Drill:
                    _audio.Play(FlightSounds.Cue.Drill, 0.8f + 0.55f * progress);
                    _shake.Kick(Random.insideUnitCircle * (0.004f + 0.004f * progress));
                    Sparks(contact, outward, velocity, Color.Lerp(tint, HotColor, 0.7f), 7, 1.7f);
                    if (Random.value < 0.4f) _debris.Shards(contact, 0.02f, outward * 0.8f, velocity, tint, 1, 0.05f);
                    break;
                case FirstFlight.MiningTool.Cutter:
                    _audio.Play(FlightSounds.Cue.Laser, 0.85f + 0.7f * progress);
                    Sparks(contact, outward, velocity, Color.Lerp(HotColor, Color.white, progress * 0.6f), 4, 0.9f);
                    break;
                default:
                    _audio.Play(FlightSounds.StrikeOf(cell.Material.Id), last ? 0.8f : 1f, last ? 1.35f : 1f);
                    _shake.Kick(-outward * (last ? 0.018f : 0.009f));
                    Sparks(contact, outward, velocity, Color.Lerp(tint, SaleColor, 0.6f), 8, 0.9f);
                    _debris.Shards(contact, 0.03f, outward * 0.9f, velocity, tint, 3, 0.07f);
                    _debris.Dust(contact, Vector2.zero, velocity + outward * 0.2f, tint, 1, 0.16f);
                    break;
            }
            if (ore) Sparks(contact, outward, velocity, Color.Lerp(tint, Color.white, 0.35f), 3, 1.4f);
        }

        /// <summary>Рассыпает блок на осколки. Руда дополнительно вспыхивает своим цветом и звенит.</summary>
        internal void RockBreak(Vector2 center, Vector2 miner, Vector2 velocity, Color tint, RockCell cell)
        {
            Vector2 outward = (miner - center).normalized;
            float size = cell.Diameter;
            bool ore = cell.Material.Value > 0;
            _audio.Play(FlightSounds.BreakOf(cell.Material.Id), Mathf.Lerp(1.15f, 0.75f, size / 0.8f));
            _debris.Shards(center, size * 0.35f, outward * 0.75f, velocity, tint,
                Mathf.RoundToInt(Mathf.Lerp(8, 24, size / 0.8f)), Mathf.Clamp(size * 0.42f, 0.06f, 0.24f));
            _debris.Dust(center, Vector2.zero, velocity, tint, 3, Mathf.Clamp(size * 1.4f, 0.22f, 0.9f));
            _shake.Kick(outward * Mathf.Lerp(0.016f, 0.036f, size / 0.8f));
            if (!ore) return;
            Pulse(center, Color.Lerp(tint, Color.white, 0.25f), Mathf.Clamp(size * 2.2f, 0.3f, 0.9f));
            Sparks(center, outward, velocity, Color.Lerp(tint, Color.white, 0.4f), 12, 2.6f);
        }

        /// <summary>Отмечает раскол астероида гулом, пылью вдоль трещины и долгой тряской.</summary>
        /// <param name="center">Блок, после которого тело разделилось.</param>
        /// <param name="apart">Направление от одной части к другой.</param>
        /// <param name="velocity">Скорость породы в этой точке.</param>
        /// <param name="tint">Цвет корки.</param>
        /// <param name="area">Площадь меньшей части в м². От неё зависит сила эффекта.</param>
        internal void Split(Vector2 center, Vector2 apart, Vector2 velocity, Color tint, float area)
        {
            float strength = Mathf.Sqrt(Mathf.Clamp01(area / LargeSplitArea));
            Vector2 crack = Vector2.Perpendicular(apart.normalized) * Mathf.Clamp(Mathf.Sqrt(area), 0.3f, 4f);
            tint = Color.Lerp(tint, Color.white, 0.25f);
            _audio.Play(FlightSounds.Cue.Rumble, Mathf.Lerp(1.5f, 0.85f, strength), Mathf.Lerp(0.35f, 1f, strength));
            _shake.Rumble(Mathf.Lerp(0.3f, 1f, strength));
            _debris.Dust(center, crack, velocity, tint, Mathf.RoundToInt(Mathf.Lerp(5, 30, strength)), Mathf.Lerp(0.3f, 0.9f, strength));
            for (float along = -1f; along <= 1f; along += 0.25f)
                _debris.Shards(center + crack * along, 0.12f, Vector2.zero, velocity, tint,
                    Mathf.RoundToInt(Mathf.Lerp(1, 5, strength)), Mathf.Lerp(0.07f, 0.2f, strength));
        }

        /// <summary>Показывает удар корабля: чем тяжелее препятствие и выше скорость, тем сильнее дрожь и ниже звук.</summary>
        /// <param name="impact">Место и скорость удара.</param>
        /// <param name="weight">Доля полной силы удара от массы препятствия.</param>
        /// <param name="speed">Доля от наибольшей скорости корабля.</param>
        internal void ShipImpact(in ShipImpact impact, float weight, float speed)
        {
            float strength = Mathf.Clamp01(speed) * Mathf.Sqrt(weight);
            if (strength < WeakImpact || Time.time < _nextImpact) return;
            _nextImpact = Time.time + ImpactPause;
            _audio.Play(FlightSounds.Cue.Impact, Mathf.Lerp(1.7f, 0.8f, weight), Mathf.Lerp(0.2f, 1f, strength));
            _shake.Kick(impact.Normal * (0.05f * strength));
            _shake.Rumble(0.25f + 0.75f * strength);
            var dust = new Color(0.5f, 0.53f, 0.6f);
            _debris.Dust(impact.Point, Vector2.Perpendicular(impact.Normal) * 0.4f, Vector2.zero, dust, 4 + (int)(14 * strength), 0.6f + strength);
            _debris.Shards(impact.Point, 0.2f, impact.Normal * (0.6f + strength), Vector2.zero, dust, 4 + (int)(16 * strength), 0.12f + 0.12f * strength);
        }

        private void Sparks(Vector2 center, Vector2 outward, Vector2 velocity, Color tint, int count, float spread)
        {
            for (int i = 0; i < count; i++)
                Emit(center, velocity + outward * Random.Range(1.0f, 3.5f) + Random.insideUnitCircle * spread,
                    tint, Random.Range(0.12f, 0.32f), Random.Range(0.034f, 0.066f));
        }

        private float ToolFlash() => Mathf.Clamp01((_toolFlashUntil - Time.time) / FlashSeconds);

        /// <summary>Расширяет и гасит кольцо вокруг точки.</summary>
        internal void Pulse(Vector2 center, Color color, float radius)
        {
            LineRenderer line = CreateLine("Импульс", RingSegments);
            line.loop = true;
            line.widthMultiplier = 0.045f;
            DOVirtual.Float(0f, 1f, 0.38f, fraction =>
            {
                Color fade = new(color.r, color.g, color.b, 1 - fraction);
                line.startColor = line.endColor = fade;
                for (int i = 0; i < RingSegments; i++)
                {
                    float angle = i * (2 * Mathf.PI / RingSegments);
                    Vector2 normal = new(Mathf.Cos(angle), Mathf.Sin(angle));
                    line.SetPosition(i, center + normal * radius * fraction);
                }
            }).SetEase(Ease.OutCubic).OnComplete(() => Object.Destroy(line.gameObject)).SetLink(line.gameObject);
        }
    }
}
