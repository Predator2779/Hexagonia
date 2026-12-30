using System;
using System.Collections.Generic;

namespace Hexagonia.Expedition
{
    /// <summary>Составляет находки, которые дрейфуют в открытом космосе: свободные куски руды и цельные глыбы.</summary>
    public static class DriftingFinds
    {
        /// <summary>Радиус круга, в который помещается скопление, м.</summary>
        public const float ClusterRadius = 3.2f;
        /// <summary>Радиус круга, в который помещается одиночная находка, м.</summary>
        public const float SingleRadius = 1.2f;
        private const float Spacing = 0.75f;
        private const int PlacementTrials = 12;
        private const int LargestLump = 3;

        // Коды пород совпадают с кодами клеток в сохранении. Дорогая руда попадается реже.
        private static readonly (int code, int weight)[] Ores =
        {
            (1, 27), (5, 24), (4, 20), (2, 12), (3, 8), (6, 4), (8, 3), (7, 2)
        };

        /// <summary>Часть находки.</summary>
        public readonly struct Piece
        {
            /// <summary>Положение относительно центра находки, м.</summary>
            public readonly float X, Y;
            /// <summary>Сколько гексов в глыбе. Ноль означает свободный кусок, который можно сразу подобрать.</summary>
            public readonly int Cells;
            /// <summary>Сколько единиц руды в свободном куске.</summary>
            public readonly int Units;

            internal Piece(float x, float y, int cells, int units) => (X, Y, Cells, Units) = (x, y, cells, units);
        }

        /// <summary>Выбирает породу находки.</summary>
        /// <returns>Код породы, всегда рудный.</returns>
        public static int PickOre(Random random)
        {
            int total = 0;
            foreach (var ore in Ores) total += ore.weight;
            int roll = random.Next(total);
            foreach (var ore in Ores)
            {
                if (roll < ore.weight) return ore.code;
                roll -= ore.weight;
            }
            return Ores[0].code;
        }

        /// <summary>Раскладывает части находки так, чтобы они не касались друг друга.</summary>
        /// <param name="random">Генератор района. При одинаковом зерне находка повторяется.</param>
        /// <param name="cluster">Скопление из глыб и кусков или одиночная находка.</param>
        public static List<Piece> Compose(Random random, bool cluster)
        {
            int lumps = cluster ? random.Next(1, 3) : random.Next(2);
            int loose = cluster ? random.Next(4, 8) : lumps == 0 ? random.Next(1, 3) : 0;
            float radius = cluster ? ClusterRadius : SingleRadius;
            var pieces = new List<Piece>(lumps + loose);
            for (int i = 0; i < lumps + loose; i++)
            {
                bool lump = i < lumps;
                float reach = lump ? radius * 0.4f : radius - Spacing * 0.5f;
                for (int trial = 0; trial < PlacementTrials; trial++)
                {
                    double angle = random.NextDouble() * Math.PI * 2;
                    double distance = reach * Math.Sqrt(random.NextDouble());
                    float x = (float)(Math.Cos(angle) * distance), y = (float)(Math.Sin(angle) * distance);
                    if (!IsFree(pieces, x, y, lump)) continue;
                    pieces.Add(new Piece(x, y, lump ? random.Next(1, LargestLump + 1) : 0, lump ? 0 : random.Next(4) == 0 ? 2 : 1));
                    break;
                }
            }
            return pieces;
        }

        private static bool IsFree(List<Piece> pieces, float x, float y, bool lump)
        {
            foreach (Piece piece in pieces)
            {
                float gap = Spacing * (1 + (lump ? 0.5f : 0) + (piece.Cells > 0 ? 0.5f : 0));
                if ((piece.X - x) * (piece.X - x) + (piece.Y - y) * (piece.Y - y) < gap * gap) return false;
            }
            return true;
        }
    }
}
