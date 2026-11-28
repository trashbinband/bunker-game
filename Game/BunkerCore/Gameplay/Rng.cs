using System;
using System.Collections.Generic;

namespace Bunker.Gameplay
{
    /// <summary>
    /// Детерминированный ГСЧ (SplitMix64). Один seed — одна и та же партия на любом клиенте и платформе
    /// (System.Random в Mono/Unity и .NET может отличаться — для сетевой игры это недопустимо).
    /// </summary>
    public class Rng
    {
        ulong _state;
        public Rng(ulong seed) { _state = seed; }

        public ulong NextULong()
        {
            ulong z = (_state += 0x9E3779B97F4A7C15UL);
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }

        /// <summary>[0, 1)</summary>
        public double NextDouble() => (NextULong() >> 11) * (1.0 / (1UL << 53));

        /// <summary>[min, max] включительно.</summary>
        public int Range(int min, int max) => min + (int)(NextULong() % (ulong)(max - min + 1));

        public int Range(int[] minMax) => Range(minMax[0], minMax[1]);

        public T Pick<T>(IReadOnlyList<T> items) => items[Range(0, items.Count - 1)];

        public T PickWeighted<T>(IReadOnlyList<T> items, Func<T, float> weight)
        {
            double total = 0;
            foreach (var it in items) total += Math.Max(0, weight(it));
            double roll = NextDouble() * total;
            foreach (var it in items)
            {
                roll -= Math.Max(0, weight(it));
                if (roll < 0) return it;
            }
            return items[items.Count - 1];
        }

        public void Shuffle<T>(IList<T> list)
        {
            for (int i = list.Count - 1; i > 0; i--)
            {
                int j = Range(0, i);
                (list[i], list[j]) = (list[j], list[i]);
            }
        }
    }
}
