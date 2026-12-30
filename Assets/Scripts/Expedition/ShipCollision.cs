using System;
using UnityEngine;

namespace Hexagonia.Expedition
{
    /// <summary>Описывает удар корпуса о препятствие.</summary>
    internal readonly struct ShipImpact
    {
        /// <summary>Скорость сближения вдоль нормали, м/с.</summary>
        internal readonly float Speed;
        /// <summary>Масса препятствия в тоннах, для неподвижной опоры бесконечность.</summary>
        internal readonly float ObstacleMass;
        internal readonly Vector2 Point, Normal;

        internal ShipImpact(float speed, float obstacleMass, Vector2 point, Vector2 normal) =>
            (Speed, ObstacleMass, Point, Normal) = (speed, obstacleMass, point, normal);
    }

    /// <summary>Передаёт управляющему рейсом силу и место удара по корпусу перевозчика.</summary>
    internal sealed class ShipCollision : MonoBehaviour
    {
        private Action<ShipImpact> _impact;

        internal void Initialize(Action<ShipImpact> impact) => _impact = impact;

        private void OnCollisionEnter2D(Collision2D collision)
        {
            float closing = 0;
            ContactPoint2D hardest = default;
            for (int i = 0; i < collision.contactCount; i++)
            {
                ContactPoint2D contact = collision.GetContact(i);
                float speed = Mathf.Abs(Vector2.Dot(collision.relativeVelocity, contact.normal));
                if (speed <= closing) continue;
                closing = speed;
                hardest = contact;
            }
            if (closing <= 0) return;
            Rigidbody2D obstacle = collision.rigidbody;
            float mass = obstacle && obstacle.bodyType == RigidbodyType2D.Dynamic ? obstacle.mass : float.PositiveInfinity;
            _impact?.Invoke(new ShipImpact(closing, mass, hardest.point, hardest.normal));
        }
    }
}
