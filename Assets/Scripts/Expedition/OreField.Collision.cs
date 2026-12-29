using System.Collections.Generic;
using UnityEngine;

namespace Undergrid.Expedition
{
    public sealed partial class OreField
    {
        private struct CollisionMotion
        {
            internal Rigidbody2D Body;
            internal Vector2 Center, Velocity, Acceleration;
            internal float Radius, Pitch, RimTravel;
            internal int Parent;
            internal bool WasContinuous, Protected, Interlocked, FastGroup;
        }

        private Rigidbody2D _collisionTow;
        private Rigidbody2D _collisionSupport;
        private Collider2D[] _collisionActors;
        private readonly List<CollisionMotion> _collisionMotions = new();
        private readonly List<Collider2D> _collisionOverlaps = new();
        private readonly List<ContactPoint2D> _contactPoints = new();
        private readonly Dictionary<Rigidbody2D, (int points, float depth)> _contactPairs = new();
        private readonly HashSet<Rigidbody2D> _overlapped = new();
        private float _overlapStep = -1;
        private const float OverlapDepth = 0.1f;
        private const float PlacementClearance = 0.5f;
        private const int PlacementRings = 3;
        private static readonly float[] PlacementAngles = { 0, 45, -45, 90, -90, 135, -135, 180 };
        private static readonly ContactFilter2D SolidColliders = new() { useTriggers = false };

        /// <summary>Указывает коллайдеры корабля, старателя и станции, которые могут ускорить астероид при контакте.</summary>
        internal void SetCollisionActors(Collider2D ship, Collider2D miner, Collider2D station)
        {
            _collisionActors = new[] { ship, miner, station };
        }

        /// <summary>Оставляет непрерывные столкновения у буксируемого тела и текущей опоры корабля.</summary>
        /// <param name="tow">Физическое тело груза, если трос прикреплён.</param>
        /// <param name="support">Текущая физическая опора корабля.</param>
        internal void ProtectFlightContacts(Rigidbody2D tow, Rigidbody2D support)
        {
            if (_collisionTow == tow && _collisionSupport == support) return;
            if (_collisionTow != tow)
            {
                _collisionTow = tow;
                if (tow) ProtectBody(tow);
            }

            if (_collisionSupport != support)
            {
                _collisionSupport = support;
                if (support && support.TryGetComponent<Asteroid>(out _)) ProtectBody(support);
            }

            // Новый груз или опора могут быть застрявшими, а их контур только что стал точным.
            RefreshCollisionModes();
        }

        private static void ProtectBody(Rigidbody2D body)
        {
            if (body.TryGetComponent<Asteroid>(out var rock)) rock.Geometry?.SetContourDetail(rock, true);
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        }

        /// <summary>Обновляет режимы столкновения по возможным контактам на следующем шаге Physics2D.</summary>
        internal void RefreshCollisionModes()
        {
            if (!_world.Streamed || _simulation.Count == 0) return;
            FindOverlappedContours();
            float step = Time.fixedDeltaTime;
            _collisionMotions.Clear();
            foreach (Asteroid rock in _simulation)
            {
                Rigidbody2D body = rock.Body;
                float radius = rock.RenderRadius + body.centerOfMass.magnitude + 2 * rock.CellScale;
                bool protect = body == _collisionTow || body == _collisionSupport ||
                    rock.IsContractSample || rock.IsFragment || rock.Excavated.Count != 0 || rock.Layout.Extent != 0 ||
                    rock.Kind is CelestialKind.Planetoid or CelestialKind.AlienBase;
                rock.Interlocked = FindInterlock(body, rock.Interlocked);
                AddCollisionMotion(body, radius, rock.CellScale, step, protect,
                    rock.Interlocked || _overlapped.Contains(body));
            }

            if (_collisionActors != null)
                foreach (Collider2D actor in _collisionActors)
                {
                    if (!actor || !actor.isActiveAndEnabled) continue;
                    Rigidbody2D body = actor.attachedRigidbody;
                    if (!body || !body.simulated) continue;
                    Bounds bounds = actor.bounds;
                    float radius = Vector2.Distance(body.worldCenterOfMass, bounds.center) + ((Vector2)bounds.extents).magnitude;
                    AddCollisionMotion(body, radius, 0, step, true, false);
                }

            for (int i = 0; i < _simulation.Count; i++)
            for (int j = i + 1; j < _collisionMotions.Count; j++)
            {
                CollisionMotion first = _collisionMotions[i];
                CollisionMotion second = _collisionMotions[j];
                float relativeLinearTravel = ((second.Velocity - first.Velocity).magnitude +
                    (second.Acceleration - first.Acceleration).magnitude * step) * step;
                float reach = first.Radius + second.Radius + relativeLinearTravel;
                if ((second.Center - first.Center).sqrMagnitude > reach * reach ||
                    !CanContactDetailedBody(first, second, relativeLinearTravel)) continue;

                float relativeTravel = relativeLinearTravel + first.RimTravel + second.RimTravel;
                bool fast = AsteroidCollisionMotion.RequiresContinuous(
                    Mathf.Min(first.Pitch, second.Pitch), relativeTravel, first.WasContinuous || second.WasContinuous);
                LinkCollisionGroup(i, j, fast);
            }

            // Удар быстрого соседа может ускорить тело в том же шаге, поэтому непрерывный режим
            // сохраняется для всей группы тел, способных передать этот импульс.
            for (int i = 0; i < _simulation.Count; i++)
            {
                CollisionMotion motion = _collisionMotions[i];
                // Постоянная защита опоры не превращает всю медленную группу в CCD.
                // Застрявшая пара остаётся без CCD всегда. Быстрый сосед, корабль и старатель
                // сохраняют свой непрерывный режим, поэтому не пролетают сквозь неё.
                CollisionDetectionMode2D next = !motion.Interlocked &&
                    (motion.Protected || _collisionMotions[CollisionRoot(i)].FastGroup)
                    ? CollisionDetectionMode2D.Continuous : CollisionDetectionMode2D.Discrete;
                if (motion.Body.collisionDetectionMode != next) motion.Body.collisionDetectionMode = next;
            }
        }

        /// <summary>Находит тела, чей новый контур уже пересекает соседа, до первого шага физики.</summary>
        /// <remarks>
        /// Спящие тела дрейфуют без столкновений и могут проснуться друг в друге, а замена контура удаляет
        /// прежние контакты. Physics2D сообщит о них только после шага, поэтому на этот шаг CCD отключается заранее.
        /// Дальше решение принимается по настоящим контактам. Обычному касанию один дискретный шаг не вредит.
        /// </remarks>
        private void FindOverlappedContours()
        {
            // За один шаг режимы могут обновляться повторно, например после перехода через шов сектора.
            if (_overlapStep != Time.fixedTime)
            {
                _overlapStep = Time.fixedTime;
                _overlapped.Clear();
            }

            foreach (Asteroid rock in _simulation)
            {
                // Застрявшую пару пробуем развести на каждом шаге: место рядом могло освободиться, а пара уйти с экрана.
                if (rock.ContourChanged || rock.Interlocked) MoveOutOfNeighbor(rock);
                if (!rock.ContourChanged) continue;
                rock.ContourChanged = false;
                rock.Body.Overlap(SolidColliders, _collisionOverlaps);
                foreach (Collider2D collider in _collisionOverlaps)
                {
                    Rigidbody2D neighbor = collider.attachedRigidbody;
                    if (!neighbor || neighbor == rock.Body || !neighbor.TryGetComponent<Asteroid>(out _)) continue;
                    _overlapped.Add(rock.Body);
                    _overlapped.Add(neighbor);
                }
            }
        }

        /// <summary>Разводит за экраном тело и соседа, внутри которого оно оказалось.</summary>
        /// <remarks>
        /// Физика такую пару не разводит: нормали контактов внутри зубчатого контура гасят друг друга.
        /// Крупное тело получает контур по секциям уже после пробуждения, поэтому проверяется каждая его смена.
        /// Двигаем меньшее тело, а если нельзя или некуда — второе.
        /// </remarks>
        private void MoveOutOfNeighbor(Asteroid rock)
        {
            Asteroid neighbor = null;
            rock.Body.Overlap(SolidColliders, _collisionOverlaps);
            foreach (Collider2D collider in _collisionOverlaps)
            {
                // Точное расстояние между изрытыми контурами занимает десятки миллисекунд, поэтому считается последним.
                if (collider.attachedRigidbody == rock.Body || !collider.TryGetComponent(out Asteroid other) ||
                    !CanSeparate(rock, other) || rock.Body.Distance(collider).distance > -OverlapDepth) continue;
                neighbor = other;
                break;
            }
            if (!neighbor) return;

            bool smaller = rock.RenderRadius <= neighbor.RenderRadius;
            if (!TryPlaceBeside(smaller ? rock : neighbor, smaller ? neighbor : rock))
                TryPlaceBeside(smaller ? neighbor : rock, smaller ? rock : neighbor);
        }

        private bool CanSeparate(Asteroid first, Asteroid second) =>
            first.RenderRadius <= LargeBodyRadius && second.RenderRadius <= LargeBodyRadius &&
            (CanRelocate(first) || CanRelocate(second));

        private bool CanRelocate(Asteroid rock) => rock.Body != _collisionTow && rock.Body != _collisionSupport &&
            !rock.IsContractSample && rock.CampaignSite == 0 && !InViewport(rock.Body.position, rock.RenderRadius, ViewMargin);

        /// <summary>Ставит тело на ближайшее свободное место рядом с соседом, сохраняя его скорость.</summary>
        /// <returns>Ложь, если тело или место видны игроку, тело нельзя двигать либо рядом всё занято.</returns>
        private bool TryPlaceBeside(Asteroid rock, Asteroid neighbor)
        {
            if (!CanRelocate(rock)) return false;

            Rigidbody2D body = rock.Body;
            Vector2 center = body.position;
            float radius = rock.RenderRadius;
            Vector2 origin = neighbor.Body.position;
            Vector2 away = center == origin ? Vector2.right : (center - origin).normalized;
            for (int ring = 0; ring < PlacementRings; ring++)
            {
                float distance = radius * (1 + ring) + neighbor.RenderRadius + PlacementClearance;
                foreach (float angle in PlacementAngles)
                {
                    Vector2 point = origin + (Vector2)(Quaternion.Euler(0, 0, angle) * away) * distance;
                    if (InViewport(point, radius, ViewMargin) || !IsFree(point, radius, body)) continue;
                    body.position = point;
                    return true;
                }
            }
            return false;
        }

        private bool IsFree(Vector2 point, float radius, Rigidbody2D body)
        {
            // Секции крупного соседа могли ещё не получить коллайдеры, поэтому сверяемся и с его габаритом.
            foreach (Asteroid rock in _simulation)
                if (rock.Body != body && (rock.Body.position - point).sqrMagnitude < Square(rock.RenderRadius + radius)) return false;
            gameObject.scene.GetPhysicsScene2D().OverlapCircle(point, radius, SolidColliders, _collisionOverlaps);
            foreach (Collider2D collider in _collisionOverlaps)
                if (collider.attachedRigidbody != body) return false;
            return true;
        }

        /// <summary>Ищет соседа, в контуре которого тело застряло на прошлом шаге физики.</summary>
        /// <remarks>
        /// Для такой пары непрерывный режим повторяет поиск момента удара по каждой точке контакта.
        /// При сотне точек один шаг Physics2D занимает сотни миллисекунд и не разводит тела.
        /// </remarks>
        private bool FindInterlock(Rigidbody2D body, bool wasInterlocked)
        {
            if (body.GetContacts(_contactPoints) < AsteroidCollisionMotion.MinInterlockPoints) return false;
            _contactPairs.Clear();
            foreach (ContactPoint2D contact in _contactPoints)
            {
                Rigidbody2D other = contact.rigidbody == body ? contact.otherRigidbody : contact.rigidbody;
                if (!other) continue;
                _contactPairs.TryGetValue(other, out var pair);
                _contactPairs[other] = (pair.points + 1, Mathf.Max(pair.depth, -contact.separation));
            }

            foreach (var pair in _contactPairs.Values)
                if (AsteroidCollisionMotion.IsInterlocked(pair.points, pair.depth, wasInterlocked)) return true;
            return false;
        }

        private bool CanContactDetailedBody(CollisionMotion first, CollisionMotion second, float relativeLinearTravel)
        {
            CollisionMotion large = first.Radius >= second.Radius ? first : second;
            CollisionMotion small = first.Radius >= second.Radius ? second : first;
            if (large.Radius < 6f || small.Radius * 2.5f >= large.Radius) return true;

            // Проверка по окружностям может связать тела через пустой участок силуэта большой глыбы.
            // Любая её возможная точка контакта сейчас находится внутри круга с запасом на движение пары.
            float reach = small.Radius + relativeLinearTravel + large.RimTravel + 2f * Physics2D.defaultContactOffset;
            gameObject.scene.GetPhysicsScene2D().OverlapCircle(small.Center, reach, SolidColliders, _collisionOverlaps);
            foreach (Collider2D collider in _collisionOverlaps)
                if (collider.attachedRigidbody == large.Body) return true;
            return false;
        }

        private void AddCollisionMotion(Rigidbody2D body, float radius, float pitch, float step, bool protect,
            bool interlocked)
        {
            float rimSpeed = Mathf.Abs(body.angularVelocity) * Mathf.Deg2Rad;
            if (body.inertia > 0) rimSpeed += Mathf.Abs(body.totalTorque) / body.inertia * step;
            _collisionMotions.Add(new CollisionMotion
            {
                Body = body, Center = body.worldCenterOfMass, Radius = radius, Pitch = pitch,
                Velocity = body.linearVelocity, Acceleration = body.totalForce / body.mass,
                RimTravel = rimSpeed * radius * step, Parent = _collisionMotions.Count,
                WasContinuous = body.collisionDetectionMode == CollisionDetectionMode2D.Continuous,
                Protected = protect, Interlocked = interlocked
            });
        }

        private int CollisionRoot(int index)
        {
            while (_collisionMotions[index].Parent != index) index = _collisionMotions[index].Parent;
            return index;
        }

        private void LinkCollisionGroup(int first, int second, bool fast)
        {
            first = CollisionRoot(first);
            second = CollisionRoot(second);
            CollisionMotion root = _collisionMotions[first];
            CollisionMotion neighbor = _collisionMotions[second];
            root.FastGroup |= fast || neighbor.FastGroup;
            if (first != second)
            {
                neighbor.Parent = first;
                _collisionMotions[second] = neighbor;
            }
            _collisionMotions[first] = root;
        }
    }
}
