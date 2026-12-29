using System.Collections.Generic;

namespace Undergrid.Expedition
{
    /// <summary>Проверяет дальние обходы вокруг тоннеля. Один бит соответствует одному опорному слоту блока 8 × 8.</summary>
    public sealed class ChunkConnectivity
    {
        private const ulong Left = 0x0101010101010101UL;
        private const ulong Right = Left << 7;
        private const ulong Bottom = 255;
        private const ulong Top = Bottom << 56;
        private readonly Dictionary<(int, int), ulong> _solid = new();
        private readonly Dictionary<(int, int), ulong> _seen = new();
        private readonly Queue<(int x, int y)> _work = new();

        private static ulong Bit((int q, int r) key) => 1UL << ((key.q & 7) + 8 * (key.r & 7));
        private static (int, int) Block((int q, int r) key) => (key.q >> 3, key.r >> 3);

        /// <summary>Индексирует исходную сетку при первой сложной выработке.</summary>
        public ChunkConnectivity(IEnumerable<(int q, int r)> keys)
        {
            foreach (var key in keys)
            {
                var block = Block(key);
                _solid.TryGetValue(block, out ulong bits);
                _solid[block] = bits | Bit(key);
            }
        }

        /// <summary>Удаляет опорный слот разрушенного или отделившегося гекса.</summary>
        public void Remove((int q, int r) key) => _solid[Block(key)] &= ~Bit(key);

        /// <summary>Находит части, отделившиеся от тела после удаления породы.</summary>
        /// <param name="boundary">Оставшиеся клетки, соседние с удалённой.</param>
        /// <returns>Отделившиеся части от большей к меньшим. Самая крупная часть остаётся телом и не возвращается.</returns>
        public List<List<(int q, int r)>> Detached(ICollection<(int q, int r)> boundary)
        {
            var parts = new List<(int count, Dictionary<(int x, int y), ulong> blocks)>();
            foreach (var key in boundary)
            {
                bool known = false;
                foreach (var part in parts)
                    known |= part.blocks.TryGetValue(Block(key), out ulong mask) && (mask & Bit(key)) != 0;
                if (known) continue;
                Flood(key);
                int count = 0;
                foreach (ulong bits in _seen.Values) count += Count(bits);
                parts.Add((count, new Dictionary<(int x, int y), ulong>(_seen)));
            }
            parts.Sort((first, second) => second.count.CompareTo(first.count));

            var result = new List<List<(int q, int r)>>();
            for (int i = 1; i < parts.Count; i++)
            {
                var cells = new List<(int q, int r)>(parts[i].count);
                foreach (var block in parts[i].blocks)
                    for (int bit = 0; bit < 64; bit++)
                        if ((block.Value & 1UL << bit) != 0)
                            cells.Add((block.Key.x * 8 + (bit & 7), block.Key.y * 8 + (bit >> 3)));
                result.Add(cells);
            }
            return result;
        }

        private static int Count(ulong bits)
        {
            int count = 0;
            for (; bits != 0; bits &= bits - 1) count++;
            return count;
        }

        /// <summary>Ищет связь между всеми соседями выработки, включая переходы по диагонали через углы чанков.</summary>
        public bool Connected(ICollection<(int q, int r)> boundary)
        {
            foreach (var key in boundary)
            {
                Flood(key);
                break;
            }
            foreach (var key in boundary)
                if (!_seen.TryGetValue(Block(key), out ulong mask) || (mask & Bit(key)) == 0) return false;
            return true;
        }

        private void Flood((int q, int r) start)
        {
            _seen.Clear();
            _work.Clear();
            Enter(Block(start), Bit(start));
            while (_work.Count > 0)
            {
                var (x, y) = _work.Dequeue();
                ulong bits = _seen[(x, y)];
                ulong solid = _solid[(x, y)];
                ulong previous;
                do
                {
                    previous = bits;
                    ulong east = (bits & ~Right) << 1;
                    ulong west = (bits & ~Left) >> 1;
                    bits |= solid & (east | west | ((bits | east) >> 8) | ((bits | west) << 8));
                } while (previous != bits);
                _seen[(x, y)] = bits;

                ulong left = (bits & Left) << 7;
                ulong right = (bits & Right) >> 7;
                ulong up = (bits & Top) >> 56;
                ulong down = (bits & Bottom) << 56;
                Enter((x - 1, y), left | left << 8);
                Enter((x + 1, y), right | right >> 8);
                Enter((x, y + 1), up | (up & ~Left) >> 1);
                Enter((x, y - 1), down | (down & ~Right) << 1);
                Enter((x - 1, y + 1), left >> 56);
                Enter((x + 1, y - 1), right << 56);
            }
        }

        private void Enter((int, int) block, ulong bits)
        {
            if (bits == 0 || !_solid.TryGetValue(block, out ulong solid)) return;
            _seen.TryGetValue(block, out ulong seen);
            ulong next = seen | (solid & bits);
            if (seen == next) return;
            _seen[block] = next;
            _work.Enqueue(block);
        }
    }
}
