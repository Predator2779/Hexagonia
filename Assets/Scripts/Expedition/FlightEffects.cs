using System.Text;
using System.Collections.Generic;
using DG.Tweening;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Показывает направление инструмента, свободную руду и отклик на действия в рейсе.</summary>
    internal sealed partial class FlightEffects
    {
        internal static readonly Color ScanColor = new(0.39f, 0.92f, 0.88f);
        internal static readonly Color SaleColor = new(1f, 0.76f, 0.35f);
        private const float DashLength = 0.105f;
        private const float DashPeriod = 0.18f;
        private const float PickupDelay = 0.5f;
        private const float PickupChainSeconds = 1.3f;
        private const int LongestPickupChain = 7;
        // Свободные куски крупнее выкопанных, чтобы их было видно из корабля.
        private const float FreeSize = 0.27f;
        private const float LargeFreeSize = 0.36f;
        private const float FreeSpin = 25f;
        // Ступени мажорной пентатоники: подряд собранные куски звучат всё выше и не фальшивят.
        private static readonly float[] PickupPitch = { 1f, 1.122f, 1.26f, 1.498f, 1.682f, 2f, 2.245f, 2.52f };
        // В настройках Physics2D куски этого слоя не сталкиваются между собой: в плотной куче один шаг физики занимал десятки миллисекунд.
        private const string OreLayer = "Loose Ore";
        private Sprite _nugget;
        private Texture2D _nuggetTexture;
        private const int RingSegments = 24;
        private readonly Transform _root;
        private readonly Rigidbody2D _miner;
        private readonly Material _material;
        private readonly LineRenderer[] _dashes = new LineRenderer[24];
        private readonly ParticleSystem _vapor;
        private readonly FlightSounds _audio;
        private readonly PhysicsMaterial2D _bounce;
        private readonly int _oreObstacles = Physics2D.GetLayerCollisionMask(LayerMask.NameToLayer(OreLayer));
        private readonly List<LooseOre> _ore = new();
        private readonly List<LooseOre> _nearOre = new();
        private int _pickupChain;
        private float _lastPickup = float.NegativeInfinity;

        private sealed class LooseOre
        {
            internal Transform View;
            internal Rigidbody2D Body;
            internal float ReadyAt;
            internal Vector2 DormantVelocity;
            internal CargoKind Kind;
            internal int Count;
            /// <summary>Кусок не выкопан игроком, а дрейфует сам, поэтому не тормозит.</summary>
            internal bool Drifting;
            internal Vector2 Position => View.gameObject.activeSelf ? Body.position : (Vector2)View.position;
        }

        internal FlightEffects(Transform root, Rigidbody2D miner, Material material)
        {
            _root = root;
            _miner = miner;
            _material = material;
            _audio = new FlightSounds(root.gameObject);
            _bounce = new PhysicsMaterial2D("Руда") { bounciness = 0.5f, friction = 0.15f };
            for (int i = 0; i < _dashes.Length; i++)
            {
                _dashes[i] = CreateLine("Пунктир инструмента", 2);
                _dashes[i].widthMultiplier = 0.019f;
                _dashes[i].sortingOrder = 160;
                _dashes[i].enabled = false;
            }

            _vapor = CreateVapor();
            _debris = new RockDebris(root, material, Nugget().texture);
        }

        internal void Drop(Color color, Vector3 scale, Vector2 center, Vector2 drift,
            Vector2 miner, CargoKind kind, int count)
        {
            float size = Mathf.Max(0.085f, scale.x * 0.36f);
            Vector2 forward = (miner - center).normalized;
            LooseOre drop = AddOre(color, size, center + forward * Mathf.Max(0.09f, scale.x * 0.45f), kind, count);
            drop.Body.linearVelocity = drift + forward * 1.7f + Random.insideUnitCircle * 0.23f;
            drop.Body.angularVelocity = Random.Range(-230f, 230f);
            _nearOre.Add(drop);
        }

        /// <summary>Добавляет кусок руды, который дрейфует в космосе сам по себе.</summary>
        internal void AddFreeOre(in FreeOre ore)
        {
            LooseOre piece = AddOre(CargoTint(ore.Kind), ore.Units > 1 ? LargeFreeSize : FreeSize, ore.Position, ore.Kind, ore.Units);
            piece.Drifting = true;
            piece.Body.linearDamping = piece.Body.angularDamping = 0;
            piece.View.rotation = Quaternion.Euler(0, 0, Random.Range(0f, 60f));
            // До ближайшей проверки кусок спит: районы открываются далеко от игрока.
            piece.DormantVelocity = ore.Velocity;
            piece.View.gameObject.SetActive(false);
        }

        private LooseOre AddOre(Color color, float size, Vector2 position, CargoKind kind, int count)
        {
            SpriteRenderer view = CreateSprite("Свободная руда");
            view.gameObject.layer = LayerMask.NameToLayer(OreLayer);
            view.sprite = Nugget();
            view.color = Color.Lerp(color, new Color(1f, 0.95f, 0.81f), 0.32f);
            Bounds bounds = view.sprite.bounds;
            view.transform.position = position;
            view.transform.localScale = Vector3.one * size;
            view.sortingOrder = 32;
            var body = view.gameObject.AddComponent<Rigidbody2D>();
            body.gravityScale = 0;
            body.mass = 0.012f;
            body.linearDamping = 2.2f;
            body.angularDamping = 1.1f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            var collider = view.gameObject.AddComponent<CircleCollider2D>();
            collider.radius = Mathf.Max(bounds.size.x, bounds.size.y) * 0.22f;
            collider.offset = bounds.center;
            collider.sharedMaterial = _bounce;
            Physics2D.IgnoreCollision(collider, _miner.GetComponent<Collider2D>());
            var drop = new LooseOre { View = view.transform, Body = body, Kind = kind, Count = count, ReadyAt = Time.time + PickupDelay };
            _ore.Add(drop);
            return drop;
        }

        internal void UpdateDropInterest(Camera view, Vector2 observer, Vector2 carrier, float sectorRadius)
        {
            _nearOre.Clear();
            float viewRange = view.orthographicSize * Mathf.Sqrt(1f + view.aspect * view.aspect) + 6f;
            Vector2 cameraCenter = view.transform.position;
            foreach (LooseOre ore in _ore)
            {
                bool wasActive = ore.View.gameObject.activeSelf;
                Vector2 center = SectorWrap.Nearest(ore.Position, observer, sectorRadius);
                bool near = (center - cameraCenter).sqrMagnitude <= viewRange * viewRange ||
                    (center - observer).sqrMagnitude <= 20f * 20f || (center - carrier).sqrMagnitude <= 15f * 15f;
                // Пока кусок спал, на его место мог приплыть астероид. Ждём, пока он пройдёт.
                near &= wasActive || !ore.Drifting || !Physics2D.OverlapPoint(center, _oreObstacles);
                if (near != wasActive)
                {
                    if (!near)
                    {
                        ore.DormantVelocity = ore.Body.linearVelocity;
                        ore.View.gameObject.SetActive(false);
                    }
                    else
                    {
                        SectorWrap.Move(ore.Body, center);
                        ore.View.gameObject.SetActive(true);
                        ore.Body.linearVelocity = ore.DormantVelocity;
                        if (ore.Drifting) ore.Body.angularVelocity = Random.Range(-FreeSpin, FreeSpin);
                    }
                }
                if (near) _nearOre.Add(ore);
            }
        }

        internal void WrapDrops(Vector2 observer, Vector2 shift, float edge)
        {
            foreach (LooseOre ore in _ore)
            {
                Vector2 current = ore.Position;
                Vector2 next = SectorWrap.Nearest(current + shift, observer, edge);
                if ((next - current).sqrMagnitude > 1f) SectorWrap.Move(ore.Body, next);
            }
            if (shift == Vector2.zero) return;
            RockDebris.Shift(_vapor, shift);
            _debris.Shift(shift);
        }

        internal List<RunArchive.Drop> CaptureDrops()
        {
            var result = new List<RunArchive.Drop>(_ore.Count);
            foreach (LooseOre ore in _ore)
                result.Add(new RunArchive.Drop
                {
                    id = ore.Kind.Id, name = ore.Kind.Name, value = ore.Kind.Value, count = ore.Count,
                    position = ore.Position,
                    velocity = ore.View.gameObject.activeSelf ? ore.Body.linearVelocity : ore.DormantVelocity,
                    drifting = ore.Drifting
                });
            return result;
        }

        internal void RestoreDrop(RunArchive.Drop data)
        {
            var kind = new CargoKind(data.id, data.name, data.value);
            if (data.drifting)
            {
                AddFreeOre(new FreeOre(kind, Mathf.Max(1, data.count), data.position, data.velocity));
                return;
            }
            Drop(CargoTint(kind), Vector3.one * 0.32f, data.position, data.velocity, data.position, kind, Mathf.Max(1, data.count));
            _ore[^1].Body.linearVelocity = data.velocity;
        }

        internal static Color CargoTint(CargoKind kind) => kind.Id.ToLowerInvariant() switch
        {
            "stone" => new Color(0.61f, 0.67f, 0.79f),
            "copper" => new Color(0.98f, 0.54f, 0.27f),
            "silver" => new Color(0.65f, 0.89f, 1f),
            "amethyst" => new Color(0.81f, 0.56f, 1f),
            "coal" => new Color(0.40f, 0.44f, 0.52f),
            "gold" => new Color(1f, 0.74f, 0.28f),
            "platinum" => new Color(0.77f, 0.92f, 0.92f),
            "crystal" => new Color(0.34f, 1f, 0.85f),
            "iron" => new Color(0.68f, 0.60f, 0.52f),
            _ => SaleColor
        };

        private Sprite Nugget()
        {
            if (_nugget) return _nugget;
            const int side = 17;
            _nuggetTexture = new Texture2D(side, side, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point };
            var pixels = new Color32[side * side];
            for (int y = 0; y < side; y++)
            for (int x = 0; x < side; x++)
            {
                Vector2 local = new((x + 0.5f) / side - 0.5f, (y + 0.5f) / side - 0.5f);
                float edge = Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.x * 0.5f) + Mathf.Abs(local.y) * 0.8660254f);
                if (edge > HexLayout.HalfWidth) continue;
                byte tone = edge > HexLayout.HalfWidth - 0.055f
                    ? (y > side / 2 ? (byte)255 : (byte)160)
                    : (y > side / 2 ? (byte)240 : (byte)211);
                pixels[y * side + x] = new Color32(tone, tone, tone, 255);
            }
            _nuggetTexture.SetPixels32(pixels);
            _nuggetTexture.Apply();
            _nugget = Sprite.Create(_nuggetTexture, new Rect(0, 0, side, side), Vector2.one * 0.5f, side);
            return _nugget;
        }

        internal void Play(FlightSounds.Cue cue) => _audio.Play(cue);

        internal void Release()
        {
            _debris.Release();
            Object.Destroy(_bounce);
            _audio.Release();
            Object.Destroy(_nugget);
            Object.Destroy(_nuggetTexture);
        }

        internal string NameAt(Vector2 point, float reach)
        {
            float nearest = reach * reach;
            string name = null;
            foreach (LooseOre ore in _nearOre)
            {
                float distance = (ore.Body.position - point).sqrMagnitude;
                if (distance > nearest) continue;
                nearest = distance;
                name = ore.Count > 1 ? $"{ore.Kind.Name} ×{ore.Count}" : ore.Kind.Name;
            }
            return name;
        }

        internal string Collect(Sortie cargo, float radius)
        {
            if (cargo.OnBoard) return null;
            StringBuilder picked = null;
            for (int i = _nearOre.Count - 1; i >= 0; i--)
            {
                LooseOre drop = _nearOre[i];
                if (Time.time < drop.ReadyAt || (drop.Body.position - _miner.position).sqrMagnitude > radius * radius)
                    continue;
                int amount = cargo.Collect(drop.Kind, drop.Count);
                if (amount == 0) continue;

                drop.Count -= amount;
                Vector2 catchPoint = drop.Body.position;
                for (int particle = 0; particle < 4; particle++)
                    Emit(catchPoint, Random.insideUnitCircle * 1.25f, CargoTint(drop.Kind), 0.22f, 0.038f);
                picked ??= new StringBuilder();
                if (picked.Length > 0) picked.Append("   ");
                picked.Append('+').Append(amount).Append(' ').Append(drop.Kind.Name);
                if (drop.Count > 0) continue;

                _nearOre.RemoveAt(i);
                _ore.Remove(drop);
                drop.Body.simulated = false;
                Transform view = drop.View;
                Vector3 start = view.position;
                view.DOKill();
                DOTween.Sequence()
                    .Join(DOVirtual.Float(0f, 1f, 0.20f, fraction =>
                    {
                        if (_miner) view.position = Vector3.Lerp(start, _miner.transform.position, fraction);
                    }).SetEase(Ease.InCubic))
                    .Join(view.DOScale(0, 0.20f).SetEase(Ease.InQuad))
                    .OnComplete(() => Object.Destroy(view.gameObject))
                    .SetLink(view.gameObject);
            }
            if (picked == null) return null;
            _pickupChain = Time.time - _lastPickup < PickupChainSeconds ? Mathf.Min(_pickupChain + 1, LongestPickupChain) : 0;
            _lastPickup = Time.time;
            _audio.Play(FlightSounds.Cue.Pickup, PickupPitch[_pickupChain]);
            return picked.ToString();
        }

        internal void Exhaust(Rigidbody2D body, Vector2 acceleration, float turn, bool boost)
        {
            Vector2 local = body.transform.InverseTransformDirection(acceleration);
            Vector2 rotationArm = Vector2.up;
            for (int i = 0; i < 4; i++)
            {
                Vector2 direction = Quaternion.Euler(0, 0, i * 90f) * Vector2.right;
                float force = Vector2.Dot(local, direction);
                if (force > 0.3f) Jet(body, -direction * 0.19f, -direction, force, boost);
            }

            if (Mathf.Abs(turn) < 0.1f) return;
            Vector2 tangent = -Vector2.Perpendicular(rotationArm) * Mathf.Sign(turn);
            float strength = Mathf.Abs(turn) * 2f;
            rotationArm *= 0.19f;
            Jet(body, rotationArm, tangent, strength);
            Jet(body, -rotationArm, -tangent, strength);
        }

        private void Jet(Rigidbody2D body, Vector2 nozzle, Vector2 direction, float strength, bool boost = false)
        {
            Vector2 exhaust = body.transform.TransformDirection(direction);
            Vector2 p = body.transform.TransformPoint(nozzle);
            float amount = Mathf.Clamp01(strength / 8f);
            var mist = boost ? new Color(1f, 0.67f, 0.35f, 0.88f) : new Color(0.61f, 0.84f, 1f, 0.65f);
            int count = Mathf.FloorToInt(amount * 2.5f + Random.value);
            for (int i = 0; i < count; i++)
                Emit(p, body.GetPointVelocity(p) + exhaust * (1.3f + (boost ? 5.2f : 2.8f) * amount) + Random.insideUnitCircle * 0.36f,
                    mist, 0.16f + 0.075f * amount, Random.Range(0.028f, 0.053f));
        }

        private void Emit(Vector2 position, Vector2 velocity, Color tint, float life, float size)
        {
            _vapor.Emit(new ParticleSystem.EmitParams
            {
                position = position,
                velocity = velocity,
                startColor = tint,
                startLifetime = life,
                startSize = size
            }, 1);
        }

        private ParticleSystem CreateVapor()
        {
            var obj = new GameObject("Струи и осколки");
            obj.transform.SetParent(_root, false);
            var particles = obj.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = particles.main;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 320;
            var emission = particles.emission;
            emission.enabled = false;
            var shape = particles.shape;
            shape.enabled = false;
            var color = particles.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0.95f, 0), new GradientAlphaKey(0, 1) });
            color.color = fade;
            var renderer = obj.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 5;
            particles.Play();
            return particles;
        }

        private SpriteRenderer CreateSprite(string name)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
            var sprite = obj.AddComponent<SpriteRenderer>();
            sprite.sortingOrder = 5;
            return sprite;
        }

        private LineRenderer CreateLine(string name, int count)
        {
            var obj = new GameObject(name);
            obj.transform.SetParent(_root, false);
            var line = obj.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.sharedMaterial = _material;
            line.positionCount = count;
            line.sortingOrder = 4;
            return line;
        }
    }
}
